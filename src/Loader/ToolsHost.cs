using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.Internal;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

namespace MyTools.Loader;

internal static class ToolsHost
{
    const string CommandGroup = "MYTOOLS_COMMANDS";
    static readonly string[] LoaderCommandNames = { "MYTOOLS", "MYRELOAD" };
    static readonly Regex commandName = new Regex(@"\A[A-Za-z][A-Za-z0-9_-]{0,254}\z");
    static readonly string year = typeof(ToolsHost).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
        .Single(metadata => metadata.Key == "Civil3DYear").Value;

    static string repoRoot;
    static bool hotReloadEnabled;
    static PublishedBuild loadedBuild;
    static PublishedBuild pendingBuild;
    static List<Tool> tools = new List<Tool>();
    static readonly Dictionary<string, Tool> registered = new Dictionary<string, Tool>(StringComparer.OrdinalIgnoreCase);
    static bool registryHealthy = true;
    static long nextRetryAt;
    static long nextCheckAt;
    static readonly List<string> waitingMessages = new List<string>();
    static readonly Stopwatch idleClock = Stopwatch.StartNew();

    sealed class Tool
    {
        public string Name;
        public string Description;
        public CommandFlags Flags;
        public Type Type;
        public MethodInfo Method;
        public CommandCallback Callback; // Keep the native callback rooted.
    }

    public static void Start()
    {
        AcApp.Idle += OnIdle;
        try
        {
            string contents = Path.GetDirectoryName(typeof(ToolsHost).Assembly.Location);
            string pathFile = Path.Combine(contents, "repo-path.txt");
            if (!LocalPath.HasFile(pathFile))
            {
                Say("MyTools: run Setup.cmd in your MyTools folder.");
                return;
            }

            string root = LocalPath.RequireDirectory(File.ReadAllText(pathFile).TrimEnd('\r', '\n'));
            bool automatic = LocalPath.HasFile(Path.Combine(contents, "hot-reload.enabled"));
            repoRoot = root;
            hotReloadEnabled = automatic;
#if NETFRAMEWORK
            PublishedBuild.StartResolving();
#endif
        }
        catch (System.Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException)
        {
            Say("MyTools: the configured workspace is unavailable or is not a local, unlinked folder. Run setup again.");
        }
    }

    public static void Reload(bool force)
    {
        if (repoRoot == null)
        {
            if (force)
                Say("MyTools: run Setup.cmd in your MyTools folder.");
            return;
        }

        try
        {
            PublishedBuild candidate = PublishedBuild.ReadCurrent(repoRoot, year);
            if (candidate == null)
            {
                if (force)
                    Say($"MyTools: build the project for Civil 3D {year}, then type MYRELOAD.");
                return;
            }
            if (!force && registryHealthy && candidate.Id == loadedBuild?.Id)
                return;

            if (pendingBuild?.Id != candidate.Id)
                pendingBuild = candidate;
            var found = FindTools(pendingBuild.Load());
            if (!TryRegister(found))
                return;

            tools = found;
            loadedBuild = candidate;
            pendingBuild = null;
            registryHealthy = true;
            nextRetryAt = 0;
            Say($"MyTools: {tools.Count} command(s) ready from the build at " +
                $"{candidate.PublishedAt.ToLocalTime():HH:mm:ss}. Type MYTOOLS to list them.");
        }
        catch (System.Exception ex)
        {
            RetryLater($"MyTools: couldn't load the build ({ex.GetType().Name}). " +
                (registryHealthy ? "Previous commands are unchanged." : "Tools are paused."));
        }
    }

    static bool TryRegister(List<Tool> candidate)
    {
        try
        {
            ApplyRegistrations(candidate);
            return true;
        }
        catch (System.Exception)
        {
            try
            {
                ApplyRegistrations(tools);
                registryHealthy = true;
                RetryLater("MyTools: couldn't register the new commands. Previous commands are still active.");
            }
            catch (System.Exception)
            {
                registryHealthy = false;
                RetryLater("MyTools: command registration could not be restored. Tools are paused. Try MYRELOAD or restart Civil 3D.");
            }
            return false;
        }
    }

    static void ApplyRegistrations(List<Tool> target)
    {
        var desired = target.ToDictionary(tool => tool.Name, StringComparer.OrdinalIgnoreCase);
        // Add new names first so a conflict leaves existing registrations in place.
        foreach (Tool tool in target)
        {
            if (!registered.ContainsKey(tool.Name))
                Register(tool);
        }
        foreach (Tool previous in registered.Values.ToArray())
        {
            if (desired.TryGetValue(previous.Name, out Tool next) && next.Flags == previous.Flags)
                continue;

            Utils.RemoveCommand(CommandGroup, previous.Name);
            registered.Remove(previous.Name);
            if (next != null)
                Register(next);
        }
    }

    static void Register(Tool tool)
    {
        string name = tool.Name;
        tool.Callback = () =>
        {
            if (!registryHealthy)
            {
                Say("MyTools: tools are paused. Type MYRELOAD.");
                return;
            }

            Tool active = tools.Find(item => item.Name == name);
            if (active != null)
                Run(active);
        };
        Utils.AddCommand(CommandGroup, name, name, tool.Flags, tool.Callback);
        registered.Add(name, tool);
    }

    static void RetryLater(string message)
    {
        nextRetryAt = idleClock.ElapsedMilliseconds + 10000;
        Say(message);
    }

    public static void PrintList()
    {
        if (!registryHealthy)
            Say("MyTools: tools are paused. Type MYRELOAD or restart Civil 3D.");
        else if (loadedBuild == null)
            Say(repoRoot == null
                ? "MyTools: run Setup.cmd in your MyTools folder."
                : "MyTools: build the project, then type MYRELOAD.");
        else
        {
            Say($"Your tools (build from {loadedBuild.PublishedAt.ToLocalTime():MMM d, HH:mm}):");
            foreach (Tool tool in tools)
                Say($"  {tool.Name,-22}{tool.Description}");
        }

        if (repoRoot != null)
            Say(hotReloadEnabled ? "Automatic reload is on. MYRELOAD retries now." : "Type MYRELOAD to load a build.");
    }

    static void OnIdle(object sender, EventArgs e)
    {
        Document doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc != null && waitingMessages.Count > 0)
        {
            foreach (string message in waitingMessages)
                doc.Editor.WriteMessage("\n" + message);
            waitingMessages.Clear();
        }

        long now = idleClock.ElapsedMilliseconds;
        if (!hotReloadEnabled || doc == null || now < nextCheckAt || now < nextRetryAt ||
            !string.IsNullOrEmpty(doc.CommandInProgress))
        {
            return;
        }

        nextCheckAt = now + 1000;
        Reload(force: false);
    }

    static void Run(Tool tool)
    {
        var timer = Stopwatch.StartNew();
        string outcome = "Finished OK";
        try
        {
            object instance = tool.Method.IsStatic ? null : Activator.CreateInstance(tool.Type);
            tool.Method.Invoke(instance, null);
        }
        catch (System.Exception)
        {
            outcome = "FAILED";
            Say($"{tool.Name} stopped with an error.");
        }
        finally
        {
            WriteLog($"{tool.Name}: {outcome} in {timer.Elapsed.TotalSeconds:F1} s.");
        }
    }

    static void WriteLog(string result)
    {
        try
        {
            LocalPath.RequireDirectory(repoRoot);
            string folder = Path.Combine(repoRoot, "logs");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, "last-run.txt");
            LocalPath.HasFile(path); // Validate the parent and any existing file.
            File.WriteAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {result}{Environment.NewLine}");
        }
        catch (System.Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
    }

    static List<Tool> FindTools(Assembly assembly)
    {
        var found = new Dictionary<string, Tool>(StringComparer.OrdinalIgnoreCase);
        foreach (Type type in assembly.GetExportedTypes())
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance |
                         BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (CommandMethodAttribute attr in method.GetCustomAttributes(typeof(CommandMethodAttribute), false))
                {
                    if (attr.GlobalName == null || !commandName.IsMatch(attr.GlobalName))
                        throw new InvalidDataException("Invalid command name.");

                    string name = attr.GlobalName.ToUpperInvariant();
                    if (LoaderCommandNames.Contains(name) || found.ContainsKey(name))
                        throw new InvalidDataException($"{name} is reserved or defined more than once.");

                    if (method.IsAbstract || method.ContainsGenericParameters || method.GetParameters().Length != 0 ||
                        method.ReturnType != typeof(void) ||
                        method.IsDefined(typeof(AsyncStateMachineAttribute), false) ||
                        (!method.IsStatic && (type.IsAbstract || type.GetConstructor(Type.EmptyTypes) == null)))
                    {
                        throw new InvalidDataException($"{name} needs a synchronous parameterless void method " +
                            "and a public parameterless constructor for an instance command.");
                    }

                    var description = method.GetCustomAttribute<DescriptionAttribute>();
                    found.Add(name, new Tool
                    {
                        Name = name,
                        Description = description?.Description ?? "",
                        Flags = attr.Flags,
                        Type = type,
                        Method = method,
                    });
                }
            }
        }
        return found.Values.OrderBy(tool => tool.Name, StringComparer.Ordinal).ToList();
    }

    static void Say(string text)
    {
        Document doc = AcApp.DocumentManager.MdiActiveDocument;
        if (doc != null)
            doc.Editor.WriteMessage("\n" + text);
        else
            waitingMessages.Add(text);
    }
}
