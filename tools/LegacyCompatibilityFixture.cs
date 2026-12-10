using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Manager.Core.Services;
using ModAPI.Core;

internal static class LegacyCompatibilityFixture
{
    private static int _passed, _failed;
    private static readonly MethodInfo Inspect = typeof(ModEntry).Assembly
        .GetType("ModAPI.Core.PluginManager", true)
        .GetMethod("TryInspectAssemblies", BindingFlags.NonPublic | BindingFlags.Static);
    private const string RemovedMember = "ModAPI.Core.MMLog::RemovedForCompatibilityFixture";

    private static void Check(bool passes, string message)
    {
        if (passes)
        {
            _passed++;
            Console.WriteLine("PASS " + message);
        }
        else
        {
            _failed++;
            Console.WriteLine("FAIL " + message);
        }
    }

    private static void CheckPackage(string path, bool? expected)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        string root = Path.Combine(Environment.CurrentDirectory, name);
        string assemblies = Path.Combine(root, "Assemblies");
        Directory.CreateDirectory(assemblies);
        File.Copy(path, Path.Combine(assemblies, Path.GetFileName(path)));
        var entry = new ModEntry { Id = name, AssembliesPath = assemblies, RootPath = root };
        var arguments = new object[] { entry, null, null };
        bool admitted = (bool)Inspect.Invoke(null, arguments);
        var versions = new Dictionary<string, string> { { "ModAPI", "2.0.0.0" } };
        var constructor = typeof(ModDiscoveryService).GetConstructor(new[] { versions.GetType(), typeof(string) });
        var discovery = constructor == null ? new ModDiscoveryService(versions) :
            (ModDiscoveryService)constructor.Invoke(new object[] { versions, typeof(ModEntry).Assembly.Location });
        var report = discovery.DiscoverMod(root).ApiCompatibility;
        var modeProperty = report.GetType().GetProperty("RunsInLegacyMode");
        bool legacyMode = modeProperty != null && (bool)modeProperty.GetValue(report, null);

        Console.WriteLine(name + " classified " + (admitted ? "compatible" : "blocked") +
            (arguments[2] == null ? "" : " | " + arguments[2]));
        if (expected.HasValue)
            Check(admitted == expected.Value, name + " runtime classification");
        else
            Check(!admitted && (arguments[2] as string ?? "").Contains("ModAPI.UI.UIElementOptions"),
                name + " blocked with its missing type");
        Check(admitted == legacyMode && admitted != report.RequiresSmm2Update, name + " Manager agrees with runtime");
        if (name == "RemovedMember")
            Check((arguments[2] as string ?? "").Contains(RemovedMember), name + " identifies the missing member");
    }

    public static int Main(string[] args)
    {
        try
        {
            foreach (string path in args)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                CheckPackage(path, name == "ExpeditionFour" ? (bool?)null : name != "RemovedMember");
            }
            var inputNames = new HashSet<string>();
            foreach (string path in args)
                inputNames.Add(Path.GetFileNameWithoutExtension(path));
            Check(Array.TrueForAll(AppDomain.CurrentDomain.GetAssemblies(), a => !inputNames.Contains(a.GetName().Name)),
                "metadata inspection loads no mod assembly");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine(ex);
        }

        Console.WriteLine("Legacy compatibility: {0} passed, {1} failed.", _passed, _failed);
        return _failed == 0 ? 0 : 1;
    }
}
