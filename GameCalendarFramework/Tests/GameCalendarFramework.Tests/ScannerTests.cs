using System.Reflection;
using SampleCalendarConsumer;
using static GameCalendarFramework.Tests.TestRunner;
using FileDirectory = System.IO.Directory;

namespace GameCalendarFramework.Tests;

internal static class ScannerTests
{
    public static void Run(TestRunner tests)
    {
        var root = FindProjectRoot();
        string frameworkFolder = Stage(root, CalendarFrameworkInfo.ModId, root.FullName, typeof(ModEntry).Assembly,
            "README.md", "docs/API.md", "Localization/en.csv", "Localization/zh.csv", "Textures/Items/calendar.png");
        string consumerFolder = Stage(root, "sample_calendar_consumer", Path.Combine(root.FullName, "Examples", "SampleCalendarConsumer"),
            typeof(SampleCalendarConsumerMod).Assembly);

        // Unity's startup is absent here. Seed the loader's in-memory catalogue with the actual
        // installed game assemblies, and parse the exact staged manifests with its public tool entry.
        var flags = BindingFlags.Static | BindingFlags.NonPublic;
        var knownAssemblies = (HashSet<string>)typeof(ModLoader).GetField("gameAssemblyNames", flags).GetValue(null);
        knownAssemblies.UnionWith(FileDirectory.EnumerateFiles(Program.ManagedDir, "*.dll").Select(Path.GetFileNameWithoutExtension));
        ModManifest framework = ReadManifest(frameworkFolder);
        ModManifest consumer = ReadManifest(consumerFolder);
        var registeredFramework = new LoadedMod { Manifest = framework, FolderPath = frameworkFolder };
        var registry = (List<LoadedMod>)typeof(ModLoader).GetField("mods", flags).GetValue(null);
        registry.Add(registeredFramework);
        try
        {
            tests.Run("ASSET: staged icon and pixel format", () => IconTests.Run(root.FullName, frameworkFolder));
            tests.Run("MODSCANNER 01: game_calendar_framework", () => Scan(frameworkFolder, framework));
            tests.Run("MODSCANNER 02: sample_calendar_consumer with manifest prerequisite", () =>
            {
                Equal(CalendarFrameworkInfo.ModId, consumer.Prerequisites.Single());
                Equal("GameCalendarFramework", ModLoader.PrerequisiteAssemblyNames(consumer).Single());
                Scan(consumerFolder, consumer);
            });
        }
        finally
        {
            registry.Remove(registeredFramework);
        }
    }

    private static DirectoryInfo FindProjectRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GameCalendarFramework.csproj")))
                return dir;
        }

        throw new DirectoryNotFoundException("GameCalendarFramework project root was not found.");
    }

    private static string Stage(DirectoryInfo root, string id, string source, Assembly assembly, params string[] resources)
    {
        string folder = Path.Combine(root.FullName, "package", id);
        FileDirectory.CreateDirectory(folder);
        string filename = Path.GetFileName(assembly.Location);
        File.Copy(assembly.Location, Path.Combine(folder, filename), overwrite: true);
        foreach (string file in resources.Prepend("manifest.xml"))
        {
            string target = Path.Combine(folder, file);
            FileDirectory.CreateDirectory(Path.GetDirectoryName(target));
            File.Copy(Path.Combine(source, file), target, overwrite: true);
        }

        var expected = resources.Append("manifest.xml").Append(filename).OrderBy(name => name);
        var actual = FileDirectory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace('\\', '/')).OrderBy(name => name);
        Equal(string.Join(",", expected), string.Join(",", actual));
        return folder;
    }

    private static ModManifest ReadManifest(string folder) => ModLoader.ParseManifestForTools(folder, out string problem)
        ?? throw new InvalidOperationException($"Cannot parse {folder}: {problem}");

    private static void Scan(string folder, ModManifest manifest)
    {
        var paths = ModLoader.ListedAssemblyPaths(folder, manifest);
        var allowed = paths.Select(Path.GetFileNameWithoutExtension).Concat(ModLoader.PrerequisiteAssemblyNames(manifest));
        ModScanResult result = ModScanner.Scan(paths, allowed, folder, localFolder: true);
        Console.WriteLine($"  {manifest.ID}: Refused={result.Refused}; Methods={result.MethodsScanned}; Capabilities={result.Capabilities.Count}; " +
            $"Findings={result.Findings.Count}; HardFlags={result.HardFlags.Count}; Pending={result.Pending.Count}; DeprecatedCapabilities={result.DeprecatedCapabilities.Count}");
        if (result.Refused || result.Capabilities.Count != 0 || result.Findings.Count != 0 || result.HardFlags.Count != 0 ||
            result.Pending.Count != 0 || result.DeprecatedCapabilities.Count != 0 || !string.IsNullOrEmpty(result.Error))
        {
            throw new InvalidOperationException($"{result.Error}\n{result.FormatFindings(100)}\n{string.Join("\n", result.Pending)}");
        }

        True(result.MethodsScanned > 0);
        Equal(0, manifest.Capabilities.Count);
    }
}
