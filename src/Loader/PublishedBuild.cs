using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
#if !NETFRAMEWORK
using System.Runtime.Loader;
#endif

namespace MyTools.Loader;

internal sealed class PublishedBuild
{
    public string Id { get; }
    public DateTime PublishedAt { get; }
    readonly string folder;
    readonly string year;
    Assembly assembly;

    PublishedBuild(string id, DateTime publishedAt, string folder, string year)
    {
        Id = id;
        PublishedAt = publishedAt;
        this.folder = folder;
        this.year = year;
    }

    public static PublishedBuild ReadCurrent(string repoRoot, string year)
    {
        string debug = Path.Combine(repoRoot, "build", year, "Debug");
        string receipt = Path.Combine(debug, "current.txt");
        if (!LocalPath.HasFile(receipt))
            return null;

        // The publisher replaces the receipt by rename. Read one complete version.
        using var stream = new FileStream(receipt, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var reader = new StreamReader(stream);
        if (stream.Length > 128)
            throw new IOException("The build receipt is invalid.");

        string[] fields = reader.ReadToEnd().TrimEnd('\r', '\n').Split(' ');
        if (fields.Length != 2 || !Guid.TryParseExact(fields[0], "N", out Guid id) ||
            !long.TryParse(fields[1], System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out long ticks) ||
            ticks <= 0 || ticks > DateTime.MaxValue.Ticks)
        {
            throw new IOException("The build receipt is invalid.");
        }

        string name = id.ToString("N");
        return new PublishedBuild(name, new DateTime(ticks, DateTimeKind.Utc), Path.Combine(debug, name), year);
    }

    public Assembly Load()
    {
        if (assembly == null)
            assembly = LoadAssembly();

        foreach (var metadata in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
        {
            if (metadata.Key == "Civil3DYear" && metadata.Value == year)
                return assembly;
        }

        throw new BadImageFormatException("The tools were built for a different Civil 3D year.");
    }

    Assembly LoadAssembly()
    {
        string path = Path.Combine(folder, "MyTools.dll");
        string pdbPath = Path.Combine(folder, "MyTools.pdb");
        LocalPath.RequireFile(path);
        byte[] dll = File.ReadAllBytes(path);
        byte[] pdb = LocalPath.HasFile(pdbPath) ? File.ReadAllBytes(pdbPath) : null;

#if NETFRAMEWORK
        Assembly loaded = pdb == null ? Assembly.Load(dll) : Assembly.Load(dll, pdb);
        lock (owners)
            owners[loaded] = this;
        return loaded;
#else
        var context = new BuildFolderContext(this);
        using var dllStream = new MemoryStream(dll);
        using var pdbStream = pdb == null ? null : new MemoryStream(pdb);
        return context.LoadFromStream(dllStream, pdbStream);
#endif
    }

    string FindDependency(AssemblyName name)
    {
        string simpleName = name.Name;
        if (string.IsNullOrEmpty(simpleName) || simpleName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            simpleName.Equals("MyTools", StringComparison.OrdinalIgnoreCase) ||
            simpleName.Equals("AcMgd", StringComparison.OrdinalIgnoreCase) ||
            simpleName.Equals("AcDbMgd", StringComparison.OrdinalIgnoreCase) ||
            simpleName.Equals("AcCoreMgd", StringComparison.OrdinalIgnoreCase) ||
            simpleName.Equals("AcWindows", StringComparison.OrdinalIgnoreCase) ||
            simpleName.Equals("AdWindows", StringComparison.OrdinalIgnoreCase) ||
            simpleName.StartsWith("Aec", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string culture = name.CultureName;
        if (!string.IsNullOrEmpty(culture) && culture.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        if (culture == "." || culture == "..")
            return null;
        string path = Path.Combine(folder, culture ?? "", simpleName + ".dll");
        if (!LocalPath.HasFile(path))
            return null;

#if NETFRAMEWORK
        var actual = AssemblyName.GetAssemblyName(path);
        if (!string.Equals(name.FullName, actual.FullName, StringComparison.OrdinalIgnoreCase))
            throw new FileLoadException("A build dependency has an unexpected assembly identity.");
#endif
        return path;
    }

#if NETFRAMEWORK
    static readonly Dictionary<Assembly, PublishedBuild> owners = new Dictionary<Assembly, PublishedBuild>();
    readonly Dictionary<string, Assembly> dependencies = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase);

    public static void StartResolving() => AppDomain.CurrentDomain.AssemblyResolve += ResolveDependency;

    static Assembly ResolveDependency(object sender, ResolveEventArgs args)
    {
        lock (owners)
        {
            if (args.RequestingAssembly == null || !owners.TryGetValue(args.RequestingAssembly, out PublishedBuild build))
                return null;
            if (build.dependencies.TryGetValue(args.Name, out Assembly assembly))
                return assembly;

            string path = build.FindDependency(new AssemblyName(args.Name));
            if (path == null)
                return null;

            assembly = Assembly.Load(File.ReadAllBytes(path));
            build.dependencies[args.Name] = assembly;
            owners[assembly] = build;
            return assembly;
        }
    }
#else
    sealed class BuildFolderContext : AssemblyLoadContext
    {
        readonly PublishedBuild build;

        public BuildFolderContext(PublishedBuild build) : base("MyTools " + build.Id) => this.build = build;

        protected override Assembly Load(AssemblyName name)
        {
            string path = build.FindDependency(name);
            if (path == null)
                return null;

            using var stream = new MemoryStream(File.ReadAllBytes(path));
            return LoadFromStream(stream);
        }
    }
#endif
}
