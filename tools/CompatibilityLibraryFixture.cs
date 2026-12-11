using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using Manager.Core.Models;
using Manager.Core.Services;

public enum HelperByteEnum : byte { Value = 1 }
public enum HelperIntEnum { Value = 1 }

public sealed class TypeArgumentAttribute : Attribute
{
    public Type Named;
    public Type[] NamedArray { get; set; }
    public TypeArgumentAttribute(Type value) { }
    public TypeArgumentAttribute(Type[] values) { }
    public TypeArgumentAttribute(object value) { }
    public TypeArgumentAttribute(string text) { }
    public TypeArgumentAttribute(HelperByteEnum value, Type type) { }
    public TypeArgumentAttribute(HelperIntEnum value, Type type) { }
}

internal static class CompatibilityLibraryFixture
{
    private const string MissingType = "ModAPI.Fixture.OptionalType";
    private const int LibrarySize = 40;

    public static int Main(string[] args)
    {
        string root = args[0];
        var old = BuildApi(Path.Combine(root, "old"), 1, true);
        BuildApi(Path.Combine(root, "api"), 2, false);
        BuildApi(Path.Combine(root, "restored"), 2, true, 1);
        string apiPath = Path.Combine(root, "api/ModAPI.dll");
        string attributes = Directory.CreateDirectory(Path.Combine(root, "attributes")).FullName;
        var expected = new Dictionary<string, bool>();

        Type attribute = typeof(TypeArgumentAttribute);
        var direct = attribute.GetConstructor(new[] { typeof(Type) });
        var array = attribute.GetConstructor(new[] { typeof(Type[]) });
        var boxed = attribute.GetConstructor(new[] { typeof(object) });
        var text = attribute.GetConstructor(new[] { typeof(string) });
        var property = attribute.GetProperty("NamedArray");
        var field = attribute.GetField("Named");
        var cases = new Dictionary<string, CustomAttributeBuilder>
        {
            { "fixed", new CustomAttributeBuilder(direct, new object[] { old[1] }) },
            { "array", new CustomAttributeBuilder(array, new object[] { new[] { old[0], old[1], null } }) },
            { "named-field", new CustomAttributeBuilder(direct, new object[] { null }, new[] { field }, new object[] { old[1] }) },
            { "named-array", new CustomAttributeBuilder(direct, new object[] { old[0] }, new[] { property }, new object[] { new[] { old[1] } }) },
            { "boxed-generic", new CustomAttributeBuilder(boxed, new object[] { typeof(List<>).MakeGenericType(old[1].MakeArrayType()) }) },
            { "plain-string", new CustomAttributeBuilder(text, new object[] { old[1].AssemblyQualifiedName }) },
            { "present-type", new CustomAttributeBuilder(direct, new object[] { old[0] }) }
        };
        foreach (var item in cases)
        {
            BuildMod(attributes, item.Key, old[0], item.Value);
            expected[item.Key] = item.Key == "plain-string" || item.Key == "present-type";
        }
        int failures = Refresh(attributes, apiPath, "attribute arguments", expected);
        string external = Directory.CreateDirectory(Path.Combine(root, "helper-enums")).FullName;
        foreach (object value in new object[] { HelperByteEnum.Value, HelperIntEnum.Value })
        {
            var constructor = attribute.GetConstructor(new[] { value.GetType(), typeof(Type) });
            string id = value.GetType().Name.ToLowerInvariant();
            BuildMod(external, id, old[0], new CustomAttributeBuilder(constructor, new[] { value, old[0] }));
        }
        var modsWithHelperEnums = new ModDiscoveryService(new Dictionary<string, string> { { "ModAPI", "2.0.0.0" } }, apiPath)
            .DiscoverMods(external);
        if (modsWithHelperEnums.Count != 2 || modsWithHelperEnums.Any(mod => !mod.RequiresSmm2Update ||
            !mod.ApiCompatibility.Summary.Contains("needs a 2.0 update") ||
            !(mod.ApiCompatibility.UnresolvedReference ?? "").Contains("enum whose storage could not be verified")))
        {
            Console.Error.WriteLine("FAIL unverified external enum storage must fail closed with a 2.0 update notice");
            failures++;
        }
        else
            Console.WriteLine("PASS legacy attributes with external byte and Int32 enums");
        var receipts = Path.Combine(Path.GetTempPath(), "SmmLegacyCompatibility");
        var attributeReceipts = Directory.GetFiles(receipts);
        if (attributeReceipts.Length != cases.Count || attributeReceipts.Any(p => !Path.GetFileName(p).StartsWith("4-")))
        {
            Console.Error.WriteLine("FAIL attribute receipts did not use the updated policy version");
            failures++;
        }

        string library = Directory.CreateDirectory(Path.Combine(root, "library")).FullName;
        expected.Clear();
        for (int i = 0; i < LibrarySize; i++)
        {
            string id = "mod" + i;
            bool compatible = i % 2 == 0;
            BuildMod(library, id, compatible ? old[0] : old[1]);
            expected[id] = compatible;
        }
        int prior = Directory.GetFiles(receipts).Length;
        failures += Refresh(library, apiPath, "empty library cache", expected);
        var initial = Directory.GetFiles(receipts);
        Require(initial.Length == prior + LibrarySize, "one receipt per distinct DLL");
        failures += Refresh(library, apiPath, "warm library cache", expected);
        Require(initial.OrderBy(p => p).SequenceEqual(Directory.GetFiles(receipts).OrderBy(p => p)), "warm refresh keeps receipts");

        // Make cache reuse observable. A fresh inspection cannot produce this
        // diagnostic, but a successful receipt read returns it unchanged.
        foreach (string path in initial.Except(attributeReceipts))
        {
            string contents = File.ReadAllText(path);
            if (contents.Contains("\nblock\n"))
                File.AppendAllText(path, " (fixture receipt)");
        }
        failures += Refresh(library, apiPath, "receipt reuse", expected, true);

        string replacement = Directory.CreateDirectory(Path.Combine(root, "replacement")).FullName;
        string changedDll = BuildMod(replacement, "changed", old[1]);
        File.Copy(changedDll, Path.Combine(library, "mod0/Assemblies/mod0.dll"), true);
        expected["mod0"] = false;
        failures += Refresh(library, apiPath, "one DLL replaced", expected);
        Require(Directory.GetFiles(receipts).Length == initial.Length + 1, "one DLL change earns one receipt");

        File.Copy(Path.Combine(root, "restored/ModAPI.dll"), apiPath, true);
        foreach (string id in expected.Keys.ToArray())
            expected[id] = true;
        failures += Refresh(library, apiPath, "ModAPI replaced", expected);
        Require(Directory.GetFiles(receipts).Length == initial.Length + 1 + LibrarySize, "API change invalidates all prior receipts");
        Console.WriteLine("{0} library packages, {1} attribute cases, {2} failures.", LibrarySize, cases.Count, failures);
        return failures == 0 ? 0 : 1;
    }

    private static Type[] BuildApi(string path, int major, bool includeOptional, int minor = 0)
    {
        Directory.CreateDirectory(path);
        var name = new AssemblyName("ModAPI") { Version = new Version(major, minor, 0, 0) };
        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(name, AssemblyBuilderAccess.RunAndSave, path);
        var module = assembly.DefineDynamicModule("ModAPI", "ModAPI.dll");
        Type anchor = module.DefineType("ModAPI.Fixture.Anchor", TypeAttributes.Public).CreateType();
        Type optional = includeOptional ? module.DefineType(MissingType, TypeAttributes.Public).CreateType() : null;
        assembly.Save("ModAPI.dll");
        return new[] { anchor, optional };
    }

    private static string BuildMod(string library, string id, Type parent, CustomAttributeBuilder attribute = null)
    {
        string package = Directory.CreateDirectory(Path.Combine(library, id)).FullName;
        Directory.CreateDirectory(Path.Combine(package, "About"));
        File.WriteAllText(Path.Combine(package, "About/About.json"),
            "{\"id\":\"" + id + "\",\"name\":\"" + id + "\",\"version\":\"1.0\"}");
        string dllDir = Directory.CreateDirectory(Path.Combine(package, "Assemblies")).FullName;
        string file = id + ".dll";
        var assembly = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("fixture." + id),
            AssemblyBuilderAccess.RunAndSave, dllDir);
        var type = assembly.DefineDynamicModule(file, file).DefineType("Plugin", TypeAttributes.Public, parent);
        if (attribute != null)
            type.SetCustomAttribute(attribute);
        type.CreateType();
        assembly.Save(file);
        return Path.Combine(dllDir, file);
    }

    private static int Refresh(string root, string api, string label, Dictionary<string, bool> expected, bool expectReceipt = false)
    {
        var discovery = new ModDiscoveryService(new Dictionary<string, string> { { "ModAPI", "2.0.0.0" } }, api);
        var watch = Stopwatch.StartNew();
        List<ModItem> mods = discovery.DiscoverMods(root);
        watch.Stop();
        Require(mods.Count == expected.Count, "refresh discovered every package");
        int failures = 0;
        foreach (ModItem mod in mods)
        {
            bool shouldPass = expected[mod.Id];
            if (mod.ApiCompatibility.RunsInLegacyMode != shouldPass || mod.RequiresSmm2Update == shouldPass ||
                (!shouldPass && (mod.ApiCompatibility.UnresolvedReference ?? "").IndexOf(MissingType, StringComparison.Ordinal) < 0) ||
                (expectReceipt && !shouldPass && !mod.ApiCompatibility.UnresolvedReference.EndsWith(" (fixture receipt)")))
            {
                Console.Error.WriteLine("FAIL {0} / {1}: {2}", label, mod.Id,
                    mod.ApiCompatibility.UnresolvedReference ?? mod.ApiCompatibility.Summary);
                failures++;
            }
        }
        Console.WriteLine("{0}: {1} packages, {2} ms, {3} classification failures.", label, mods.Count,
            watch.Elapsed.TotalMilliseconds.ToString("F2", CultureInfo.InvariantCulture), failures);
        return failures;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
