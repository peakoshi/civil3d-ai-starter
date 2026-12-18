using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;
using Autodesk.AutoCAD.Internal;
using Autodesk.AutoCAD.Runtime;
using MyTools;
using MyTools.Loader;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

internal static class Program
{
    static readonly string root = Path.Combine(Path.GetTempPath(), "MyTools [" + Guid.NewGuid().ToString("N") + "]");
    static readonly string debug = Path.Combine(root, "build", "2027", "Debug");
    static readonly string receipt = Path.Combine(debug, "current.txt");
    static readonly string contents = Path.GetDirectoryName(typeof(Program).Assembly.Location);
    static readonly string config = Path.Combine(contents, "repo-path.txt");
    static readonly string marker = Path.Combine(contents, "hot-reload.enabled");
    static readonly string log = Path.Combine(root, "logs", "last-run.txt");
    static readonly string sample = "Private fixture name";
    static readonly string failed = "Private fixture stack detail";
    static readonly Autodesk.AutoCAD.ApplicationServices.Document doc = AcApp.DocumentManager.MdiActiveDocument;

    static void Main(string[] args)
    {
        Assert(!File.Exists(config) && !File.Exists(marker), "Unexpected loader config in the test output.");
        try
        {
            Directory.CreateDirectory(debug);
            File.WriteAllText(config, root);
            bool auto = args.Contains("--auto");
            if (auto)
                File.WriteAllText(marker, "");
            ToolsHost.Start();

            string first = NewBuild();
            MakeTools(first, "2027", new Spec("MYKEEP", sample), new Spec("MYERROR", failed, Throw: true));
            Publish(first);
            doc.CommandInProgress = "LINE";
            AcApp.RaiseIdle();
            Assert(Utils.Commands.Count == 0, "A build loaded during a command.");
            doc.CommandInProgress = "";
            AcApp.RaiseIdle();

            if (auto)
            {
                AssertNames("MYERROR", "MYKEEP");
                string retry = NewBuild();
                Publish(retry);
                ToolsHost.Reload(force: true);
                MakeTools(retry, "2027", new Spec("MYNEW"));
                Thread.Sleep(1100);
                AcApp.RaiseIdle();
                AssertNames("MYERROR", "MYKEEP");
                ToolsHost.Reload(force: true);
                AssertNames("MYNEW");
                Console.WriteLine("Opt-in idle reload, idle backoff and manual retry checks passed.");
                return;
            }

            Assert(Utils.Commands.Count == 0, "A build loaded without opt-in.");
            ToolsHost.Reload(force: true);
            AssertNames("MYERROR", "MYKEEP");
            Assert(ViaCommand("MYKEEP").Contains(sample), "Drawing output did not reach the editor.");
            Assert(File.ReadAllText(log).Contains("Finished OK") && !File.ReadAllText(log).Contains(sample),
                "The default log contains drawing data or is missing status.");
            string errorOutput = ViaCommand("MYERROR");
            Assert(errorOutput.Contains("stopped with an error") && !errorOutput.Contains(failed), "Raw exception escaped to the editor.");
            Assert(File.ReadAllText(log).Contains("FAILED") && !File.ReadAllText(log).Contains(failed),
                "The default log contains raw exceptions or is missing status.");

            string partial = NewBuild();
            File.WriteAllText(Path.Combine(partial, "MyTools.dll"), "truncated");
            Publish(partial);
            ToolsHost.Reload(force: false);
            AssertNames("MYERROR", "MYKEEP");
            File.Delete(Path.Combine(partial, "MyTools.dll"));
            MakeTools(partial, "2027", new Spec("MYKEEP", "build two"));
            ToolsHost.Reload(force: false);
            AssertNames("MYKEEP");
            Assert(ViaCommand("MYKEEP").Contains("build two"), "Same receipt did not retry after a read failure.");

            RejectBuild("2026", new Spec("MYWRONGYEAR"));
            RejectBuild("2027", new Spec("MYKEEP"), new Spec("mykeep"));
            RejectBuild("2027", new Spec("MYRELOAD"));
            RejectBuild("2027", new Spec("INVALID COMMAND"));
            RejectBuild("2027", new Spec("MYARGS", HasArgument: true));

            string retained = ListTools();
            File.WriteAllText(receipt, "..\\..\\Debug 1");
            ToolsHost.Reload(force: false);
            Assert(ListTools() == retained, "Invalid receipt changed the active build.");

            string collision = NewBuild();
            MakeTools(collision, "2027", new Spec("MYKEEP", "build three"), new Spec("MYSTAGED"), new Spec("MYZZFAIL"));
            Publish(collision);
            Utils.Refuse = (name, flags) => name == "MYZZFAIL";
            ToolsHost.Reload(force: false);
            AssertNames("MYKEEP");
            Assert(ListTools() == retained, "A registration error changed the active menu.");
            Assert(ViaCommand("MYKEEP").Contains("build two"), "A registration error changed the active callback.");
            Utils.Refuse = null;
            ToolsHost.Reload(force: false);
            AssertNames("MYKEEP", "MYSTAGED", "MYZZFAIL");
            Assert(ViaCommand("MYKEEP").Contains("build three"), "The registration retry did not commit the new callback.");

            string flagChange = NewBuild();
            MakeTools(flagChange, "2027", new Spec("MYKEEP", Flags: CommandFlags.Transparent),
                new Spec("MYSTAGED"), new Spec("MYZZFAIL"));
            Publish(flagChange);
            Utils.Refuse = (name, flags) => name == "MYKEEP" && flags == CommandFlags.Transparent;
            ToolsHost.Reload(force: false);
            AssertNames("MYKEEP", "MYSTAGED", "MYZZFAIL");
            Assert(ViaCommand("MYKEEP").Contains("build three"), "Rollback did not restore the replaced registration.");

            Utils.Refuse = (name, flags) => name == "MYKEEP";
            ToolsHost.Reload(force: false);
            Assert(ListTools().Contains("tools are paused"), "A failed rollback showed a partial command list.");
            Assert(ViaCommand("MYSTAGED").Contains("tools are paused"), "A partial registration invoked a command.");
            Utils.Refuse = null;
            ToolsHost.Reload(force: false);
            AssertNames("MYKEEP", "MYSTAGED", "MYZZFAIL");

            TestPaths();
            TestCsv();
            TestElevationInUcs();
            Console.WriteLine("Offline checks passed: manual reload, recovery, command validation, private logs, path guards, CSV, and picks in a UCS.");
        }
        finally
        {
            File.Delete(config);
            File.Delete(marker);
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    static void RejectBuild(string year, params Spec[] commands)
    {
        string current = ListTools();
        string folder = NewBuild();
        MakeTools(folder, year, commands);
        Publish(folder);
        ToolsHost.Reload(force: false);
        AssertNames("MYKEEP");
        Assert(ListTools() == current, "An invalid build changed the active menu.");
        Assert(ViaCommand("MYKEEP").Contains("build two"), "An invalid build changed the active callback.");
    }

    static void TestPaths()
    {
        Assert(string.Equals(LocalPath.RequireDirectory(root.ToLowerInvariant()), root, StringComparison.OrdinalIgnoreCase),
            "A valid path was rejected because of casing.");
        RejectPath("build\\Debug");
        RejectPath(@"\\example.invalid\share");
        RejectPath(Path.Combine(root, @"..\"));
        RejectPath(root + ":stream");

        string linked = Path.Combine(root, "link");
        var start = new ProcessStartInfo("cmd.exe", @"/d /c mklink /J link build") { WorkingDirectory = root };
        using var process = Process.Start(start);
        Assert(process.WaitForExit(4000) && process.ExitCode == 0, "Could not create a test junction.");
        try { RejectPath(Path.Combine(linked, "2027")); }
        finally { Directory.Delete(linked); }
    }

    static void RejectPath(string path)
    {
        try { LocalPath.RequireDirectory(path); }
        catch (IOException) { return; }
        throw new InvalidOperationException("Accepted an unsupported workspace path.");
    }

    static void TestCsv()
    {
        Assert(Csv.Text(null) == "\"\"", "Null CSV text.");
        Assert(Csv.Text("a,\"b\"\rc\n") == "\"a,\"\"b\"\"\rc\n\"", "CSV quoting or embedded line breaks.");
        foreach (string value in new[] { "=1+1", "  +1", "-3", "@A1", "\tvalue", "\rvalue", "\nvalue", " \tvalue", "\uFEFF=1", "\uFF1D1" })
            Assert(Csv.Text(value) == "\"'" + value + "\"", "Formula or control prefix remained unescaped.");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        Assert(Csv.Number(-3.25) == "-3.25", "A finite number did not remain an invariant CSV number.");
        try { Csv.Number(double.NaN); }
        catch (ArgumentOutOfRangeException) { return; }
        throw new InvalidOperationException("Non-finite CSV number was accepted.");
    }

    static void TestElevationInUcs()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        Ask.Picked = new Autodesk.Civil.DatabaseServices.Surface { Name = "EG", Elevation = (x, y) => x + y / 1000 };
        doc.Editor.CurrentUserCoordinateSystem = new Autodesk.AutoCAD.Geometry.Matrix3d(90, 5000, 2000);
        doc.Editor.Picks.Enqueue(new Autodesk.AutoCAD.Geometry.Point3d(10, 20, 0));
        doc.Editor.Messages.Clear();
        new MyTools.Commands.SurfaceElevation().Run();
        string output = string.Join("\n", doc.Editor.Messages);
        Assert(output.Contains("E 4980.00, N 2010.00: elevation 4982.01"),
            "MYELEVATION did not convert the picked point from the current UCS:" + output);
    }

    static string NewBuild() => Directory.CreateDirectory(Path.Combine(debug, Guid.NewGuid().ToString("N"))).FullName;

    static void Publish(string folder) => File.WriteAllText(receipt,
        Path.GetFileName(folder) + " " + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));

    sealed record Spec(string Name, string Text = "", bool Throw = false, bool HasArgument = false, CommandFlags Flags = CommandFlags.Modal);

    static void MakeTools(string folder, string year, params Spec[] commands)
    {
        var assembly = new PersistedAssemblyBuilder(new AssemblyName("MyTools"), typeof(object).Assembly);
        assembly.SetCustomAttribute(new CustomAttributeBuilder(
            typeof(AssemblyMetadataAttribute).GetConstructor(new[] { typeof(string), typeof(string) }),
            new object[] { "Civil3DYear", year }));
        var module = assembly.DefineDynamicModule("Main");
        TypeBuilder type = module.DefineType("Commands", TypeAttributes.Public);
        var commandAttribute = typeof(CommandMethodAttribute).GetConstructor(new[] { typeof(string), typeof(CommandFlags) });
        for (int i = 0; i < commands.Length; i++)
        {
            Spec command = commands[i];
            MethodBuilder method = type.DefineMethod("Command" + i, MethodAttributes.Public | MethodAttributes.Static,
                typeof(void), command.HasArgument ? new[] { typeof(string) } : Type.EmptyTypes);
            method.SetCustomAttribute(new CustomAttributeBuilder(commandAttribute, new object[] { command.Name, command.Flags }));
            ILGenerator il = method.GetILGenerator();
            il.Emit(OpCodes.Ldstr, command.Text);
            if (command.Throw)
            {
                il.Emit(OpCodes.Newobj, typeof(InvalidOperationException).GetConstructor(new[] { typeof(string) }));
                il.Emit(OpCodes.Throw);
            }
            else
            {
                il.Emit(OpCodes.Call, typeof(Out).GetMethod(nameof(Out.Line)));
                il.Emit(OpCodes.Ret);
            }
        }
        type.CreateType();
        assembly.Save(Path.Combine(folder, "MyTools.dll"));
    }

    static string ViaCommand(string name)
    {
        doc.Editor.Messages.Clear();
        Utils.Commands[name]();
        return string.Join("\n", doc.Editor.Messages);
    }

    static string ListTools()
    {
        doc.Editor.Messages.Clear();
        ToolsHost.PrintList();
        return string.Join("\n", doc.Editor.Messages);
    }

    static void AssertNames(params string[] names) =>
        Assert(Utils.Commands.Keys.OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(names), "Unexpected command list.");

    static void Assert(bool value, string message)
    {
        if (!value)
            throw new InvalidOperationException(message);
    }
}
