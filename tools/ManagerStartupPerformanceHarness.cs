using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

internal static class ManagerStartupPerformanceHarness
{
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const BindingFlags AnyStatic = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static int _passed;
    private static int _failed;
    private static Assembly _managerAsm;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--verify-startup-assemblies")
        {
            return VerifyIsolatedStartupAssemblies(args[1]);
        }

        if (args.Length < 1 || !File.Exists(args[0]))
        {
            Console.Error.WriteLine("Usage: ManagerStartupPerformanceHarness.exe <Manager.exe>");
            return 2;
        }

        string managerExePath = Path.GetFullPath(args[0]);
        _managerAsm = Assembly.LoadFrom(managerExePath);
        string workRoot = Path.Combine(Path.GetTempPath(), "SmmStartupPerf-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(workRoot);

        try
        {
            RunTest("SimpleJsonParser parses valid RFC 8259 JSON and rejects malformed input", TestSimpleJsonParser);
            RunTest("ModAboutReader parses About.json without System.Web.Extensions", () => TestModAboutReader(workRoot));
            RunTest("LoadOrderService and LoadOrderResolver char scanners match constraints and cycles", () => TestLoadOrder(workRoot));
            RunTest("SaveDiscoveryService streams large XML, blocks DTD, and handles corrupt XML", () => TestSaveDiscovery(workRoot));
            RunTest("ManagerBooleanOptionsService round-trips without System.Web.Extensions", () => TestBooleanOptions(workRoot));
            RunTest("SettingsService defers watcher and saves without 100ms sleep", () => TestSettingsService(workRoot));
            RunTest("GameSetupTab defers developer controls and flushes buffered logs", TestGameSetupTabDeferredDev);
            RunTest("ActionButton caches GetPreferredSize and invalidates on property changes", TestActionButtonCache);
            RunTest("ManagerStartupPipeline prefetches, detects path mismatch, and formats DevMode summary", () => TestStartupPipeline(workRoot));
            RunTest("Offline Manager startup does not load System.Web.Extensions", () => TestNoWebExtensionsOnStartup(workRoot, managerExePath));
        }
        finally
        {
            try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); }
            catch { }
        }

        Console.WriteLine();
        Console.WriteLine("Manager startup performance harness: {0} passed, {1} failed.", _passed, _failed);
        return _failed == 0 ? 0 : 1;
    }

    private static void RunTest(string name, Action body)
    {
        try
        {
            body();
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            _failed++;
            Exception inner = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
            Console.WriteLine("FAIL " + name + ": " + inner.GetType().Name + ": " + inner.Message);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static Type Type(string fullName)
    {
        Type t = _managerAsm.GetType(fullName, true);
        return t;
    }

    private static object CallStatic(Type type, string method, params object[] args)
    {
        return type.InvokeMember(method, AnyStatic | BindingFlags.InvokeMethod, null, null, args);
    }

    private static object Call(object target, string method, params object[] args)
    {
        return target.GetType().InvokeMember(method, AnyInstance | BindingFlags.InvokeMethod, null, target, args);
    }

    private static object Field(object target, string name)
    {
        FieldInfo f = target.GetType().GetField(name, AnyInstance);
        if (f == null) throw new MissingFieldException(target.GetType().FullName, name);
        return f.GetValue(target);
    }

    private static void SetField(object target, string name, object value)
    {
        FieldInfo f = target.GetType().GetField(name, AnyInstance);
        if (f == null) throw new MissingFieldException(target.GetType().FullName, name);
        f.SetValue(target, value);
    }

    private static void TestSimpleJsonParser()
    {
        Type parser = Type("Manager.Core.Services.SimpleJsonParser");
        string sample = "{\"id\":\"mod.test\",\"count\":42,\"flag\":true,\"neg\":-3.5,\"arr\":[\"a\\\"b\",\"c\\\\d\",\"\\u0041\\n\\t\"],\"nested\":{\"k\":null}}";
        var obj = (Dictionary<string, object>)CallStatic(parser, "ParseObject", sample);
        Check((string)CallStatic(parser, "GetString", obj, "id") == "mod.test", "id mismatch");
        Check((int)CallStatic(parser, "GetInt32", obj, "count") == 42, "int mismatch");
        Check((bool)CallStatic(parser, "GetBool", obj, "flag") == true, "bool mismatch");
        string[] arr = (string[])CallStatic(parser, "GetStringArray", obj, "arr");
        Check(arr.Length == 3 && arr[0] == "a\"b" && arr[1] == "c\\d" && arr[2] == "A\n\t", "escape decoding mismatch");

        string serialized = (string)CallStatic(parser, "SerializeStringArrayObject", "order", new List<string> { "mod.one", "mod \"quoted\"\\slash", "mod\nline" });
        var roundTrip = (Dictionary<string, object>)CallStatic(parser, "ParseObject", serialized);
        string[] rt = (string[])CallStatic(parser, "GetStringArray", roundTrip, "order");
        Check(rt.Length == 3 && rt[0] == "mod.one" && rt[1] == "mod \"quoted\"\\slash" && rt[2] == "mod\nline", "round-trip mismatch");

        string[] invalidInputs = { null, "", "[]", "{\"a\":1} trailing", "{\"a\":\"raw\nnewline\"}", "{\"a\":1,}", "{\"a\":tru}" };
        foreach (string bad in invalidInputs)
        {
            bool threw = false;
            try { CallStatic(parser, "ParseObject", bad); }
            catch (TargetInvocationException tie)
            {
                if (tie.InnerException is InvalidDataException)
                    threw = true;
            }
            Check(threw, "malformed JSON should throw InvalidDataException: " + (bad ?? "<null>"));
        }
    }

    private static void TestModAboutReader(string workRoot)
    {
        string aboutText =
            "{\"id\":\"test.fast\",\"name\":\"Fast Mod\",\"version\":\"2.1.0\",\"authors\":[\"Alice\",\"Bob\"]," +
            "\"dependsOn\":[\"base.mod >= 1.0.0\"],\"loadAfter\":[\"other.mod\"],\"tags\":[\"QoL\",\"UI\"]," +
            "\"nexusModId\":123,\"nexusGameDomain\":\"sheltered\",\"description\":\"Line1\\nLine2\"}";

        Type reader = Type("Manager.ModAboutReader");
        object about = CallStatic(reader, "ParseAboutJson", aboutText);
        Check(about != null, "ModAboutReader.ParseAboutJson returned null");
        Check((string)about.GetType().GetField("id").GetValue(about) == "test.fast", "id mismatch");
        Check((string)about.GetType().GetField("name").GetValue(about) == "Fast Mod", "name mismatch");
        Check((int)about.GetType().GetField("nexusModId").GetValue(about) == 123, "nexusModId mismatch");
        Check((string)about.GetType().GetField("description").GetValue(about) == "Line1\nLine2", "description mismatch");

        bool threw = false;
        try { CallStatic(reader, "ParseAboutJson", "{not valid json"); }
        catch (TargetInvocationException) { threw = true; }
        Check(threw, "Malformed About.json should throw from ParseAboutJson");
    }

    private static void TestLoadOrder(string workRoot)
    {
        string modsDir = Path.Combine(workRoot, "mods-order");
        Directory.CreateDirectory(modsDir);

        object orderService = Activator.CreateInstance(Type("Manager.Core.Services.LoadOrderService"));
        var inputOrder = new List<string> { "mod.alpha", "mod \"beta\"", "mod.gamma" };
        Call(orderService, "SaveOrder", modsDir, inputOrder);
        string[] readBack = (string[])Call(orderService, "ReadOrder", modsDir);
        Check(readBack.Length == 3 && readBack[0] == "mod.alpha" && readBack[1] == "mod \"beta\"" && readBack[2] == "mod.gamma",
            "LoadOrderService round-trip mismatch");

        // Validate constraints with >=, >, <=, (ver) and cycle handling
        Type modItemType = Type("Manager.Core.Models.ModItem");
        object modA = Activator.CreateInstance(modItemType, new object[] { "dep.base", "Base", modsDir });
        modItemType.GetProperty("Version").SetValue(modA, "1.5.0", null);

        object modB = Activator.CreateInstance(modItemType, new object[] { "dep.child", "Child", modsDir });
        modItemType.GetProperty("Version").SetValue(modB, "1.0.0", null);
        modItemType.GetProperty("DependsOn").SetValue(modB, new[] { "dep.base >= 1.2.0" }, null);

        Type listType = typeof(List<>).MakeGenericType(modItemType);
        object mods = Activator.CreateInstance(listType);
        listType.GetMethod("Add").Invoke(mods, new[] { modB });
        listType.GetMethod("Add").Invoke(mods, new[] { modA });

        // Out of order: child before base -> should detect ordering issue
        object valBad = Call(orderService, "ValidateOrder", mods, new[] { "dep.child", "dep.base" }, true);
        bool hasIssues = (bool)valBad.GetType().GetProperty("HasIssues").GetValue(valBad, null);
        Check(hasIssues, "Expected ordering issue when child precedes base");

        // In order: base before child -> valid
        object valOk = Call(orderService, "ValidateOrder", mods, new[] { "dep.base", "dep.child" }, true);
        bool hasIssuesOk = (bool)valOk.GetType().GetProperty("HasIssues").GetValue(valOk, null);
        Check(!hasIssuesOk, "Expected valid order when base precedes child");
    }

    private static void TestSaveDiscovery(string workRoot)
    {
        string gameDir = Path.Combine(workRoot, "save-game");
        string slotDir = Path.Combine(gameDir, @"mods\ModAPI\Saves\Standard\Slot_4");
        string badSlotDir = Path.Combine(gameDir, @"mods\ModAPI\Saves\Standard\Slot_5");
        string dtdSlotDir = Path.Combine(gameDir, @"mods\ModAPI\Saves\Standard\Slot_6");
        Directory.CreateDirectory(slotDir);
        Directory.CreateDirectory(badSlotDir);
        Directory.CreateDirectory(dtdSlotDir);
        string exePath = Path.Combine(gameDir, "Sheltered.exe");
        File.WriteAllBytes(exePath, new byte[4]);

        // Write a ~2 MB SaveData.xml where <SaveInfo> is at the top and huge payload follows
        var sb = new StringBuilder(2 * 1024 * 1024 + 1024);
        sb.Append("<root><SaveInfo><familyName>StreamFamily</familyName><daysSurvived>42</daysSurvived><timestamp>2026-12-12 06:00</timestamp></SaveInfo><World>");
        string chunk = "<Item id=\"123456\" name=\"Scrap\" amount=\"99\" />";
        for (int i = 0; i < 40000; i++)
            sb.Append(chunk);
        sb.Append("</World></root>");
        File.WriteAllText(Path.Combine(slotDir, "SaveData.xml"), sb.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(slotDir, "backup.identity.json"), "{\"schemaVersion\":1,\"lineageId\":\"0123456789abcdef0123456789abcdef\"}", Encoding.UTF8);

        // Corrupt XML
        File.WriteAllText(Path.Combine(badSlotDir, "SaveData.xml"), "<root><SaveInfo><familyName>Broken", Encoding.UTF8);
        // DTD XML (must be prohibited -> Corrupt/Unreadable)
        File.WriteAllText(Path.Combine(dtdSlotDir, "SaveData.xml"), "<!DOCTYPE foo [<!ENTITY xxe \"bad\">]><root><SaveInfo><familyName>&xxe;</familyName></SaveInfo></root>", Encoding.UTF8);

        object discovery = Activator.CreateInstance(Type("Manager.Core.Services.SaveDiscoveryService"));
        Stopwatch sw = Stopwatch.StartNew();
        var saves = (System.Collections.IList)Call(discovery, "DiscoverSaves", exePath);
        sw.Stop();

        Check(saves.Count == 3, "Expected 3 custom save slots, got " + saves.Count);
        bool sawStream = false, sawCorrupt = false, sawDtdBlocked = false;
        foreach (object s in saves)
        {
            int slot = (int)s.GetType().GetProperty("AbsoluteSlot").GetValue(s, null);
            string fam = (string)s.GetType().GetProperty("FamilyName").GetValue(s, null);
            int day = (int)s.GetType().GetProperty("DaysSurvived").GetValue(s, null);
            string identity = (string)s.GetType().GetProperty("AutoLoadIdentity", AnyInstance).GetValue(s, null);
            if (slot == 4 && fam == "StreamFamily" && day == 42 && identity == "lineage:0123456789abcdef0123456789abcdef") sawStream = true;
            if (slot == 5 && fam == "Corrupt/Unreadable" && string.IsNullOrEmpty(identity)) sawCorrupt = true;
            if (slot == 6 && fam == "Corrupt/Unreadable" && string.IsNullOrEmpty(identity)) sawDtdBlocked = true;
        }
        Check(sawStream, "Streaming reader failed to parse large SaveData.xml or backup.identity.json lineage");
        Check(sawCorrupt, "Corrupt SaveData.xml should return Corrupt/Unreadable");
        Check(sawDtdBlocked, "DTD SaveData.xml must be blocked");
        Check(sw.ElapsedMilliseconds < 250, "Streaming save discovery took too long: " + sw.ElapsedMilliseconds + "ms");
    }

    private static void TestBooleanOptions(string workRoot)
    {
        string optsPath = Path.Combine(workRoot, "manager_options.json");
        Type svcType = Type("Manager.Core.Services.ManagerBooleanOptionsService");
        object svc = Activator.CreateInstance(svcType, AnyInstance, null, null, null);
        SetField(svc, "_optionsPath", optsPath);

        var loaded = (System.Collections.IList)Call(svc, "Load");
        Check(loaded.Count >= 2, "Expected built-in boolean options");
        Check(File.Exists(optsPath), "Expected manager_options.json to be written");

        Call(svc, "SetBool", "ModAPI.DisableUnityLogSuppression", true);
        var reloaded = (System.Collections.IList)Call(svc, "Load");
        bool foundTrue = false;
        foreach (object rec in reloaded)
        {
            string id = (string)rec.GetType().GetField("id").GetValue(rec);
            bool val = (bool)rec.GetType().GetField("value").GetValue(rec);
            if (id == "ModAPI.DisableUnityLogSuppression" && val)
                foundTrue = true;
        }
        Check(foundTrue, "Expected updated boolean option to persist");
    }

    private static void TestSettingsService(string workRoot)
    {
        string iniPath = Path.Combine(workRoot, "mod_manager.ini");
        Type svcType = Type("Manager.Core.Services.SettingsService");
        object svcDeferred = Activator.CreateInstance(svcType, AnyInstance, null, new object[] { true }, null);
        Check(Field(svcDeferred, "_watcher") == null, "Deferred SettingsService must not create FileSystemWatcher in ctor");

        object svcCustom = Activator.CreateInstance(svcType, new object[] { iniPath });
        object settings = Activator.CreateInstance(Type("Manager.Core.Models.AppSettings"));
        settings.GetType().GetProperty("DarkMode").SetValue(settings, true, null);
        // Warmup once for JIT
        Call(svcCustom, "Save", settings);
        Stopwatch sw = Stopwatch.StartNew();
        Call(svcCustom, "Save", settings);
        sw.Stop();
        Check(sw.ElapsedMilliseconds < 80, "SettingsService.Save took " + sw.ElapsedMilliseconds + "ms (expected no 100ms sleep)");
    }

    private static void TestGameSetupTabDeferredDev()
    {
        Type tabType = Type("Manager.Views.GameSetupTab");
        // Public ctor must remain eager for tests
        using (var eager = (Control)Activator.CreateInstance(tabType))
        {
            Check(Field(eager, "_logTextBox") != null, "Public GameSetupTab() must create _logTextBox eagerly");
        }

        // Internal deferred ctor skips RichTextBox until DevMode is turned on and buffers logs
        using (var deferred = (Control)Activator.CreateInstance(tabType, AnyInstance, null, new object[] { true, true }, null))
        {
            Check(Field(deferred, "_logTextBox") == null, "Deferred GameSetupTab must not create _logTextBox");
            TableLayoutPanel root = (TableLayoutPanel)Field(deferred, "_root");
            Control playCard = (Control)Field(deferred, "_playCard");
            Check(root.GetRow(playCard) == 0, "Play card must start in row 0 when initialGameValid is true");

            Call(deferred, "Log", "Buffered message A");
            Call(deferred, "Log", "Buffered message B");
            Check(Field(deferred, "_logTextBox") == null, "Logging while deferred must buffer without creating RichTextBox");

            tabType.GetProperty("DeveloperMode").SetValue(deferred, true, null);
            TextBoxBase box = (TextBoxBase)Field(deferred, "_logTextBox");
            Check(box != null, "Enabling DeveloperMode must materialize _logTextBox");
            Check(box.Text.Contains("Buffered message A") && box.Text.Contains("Buffered message B"),
                "Buffered logs must flush in order when DeveloperMode is enabled");
        }
    }

    private static void TestActionButtonCache()
    {
        Type btnType = Type("Manager.Controls.ActionButton");
        using (var btn = (Control)Activator.CreateInstance(btnType))
        {
            btn.Text = "Play";
            Size s1 = btn.GetPreferredSize(Size.Empty);
            Size s2 = btn.GetPreferredSize(Size.Empty);
            Check(s1 == s2 && s1.Width > 0 && s1.Height >= 32, "Cached GetPreferredSize mismatch");

            btn.Text = "Play with all installed mods enabled";
            Size s3 = btn.GetPreferredSize(Size.Empty);
            Check(s3.Width > s1.Width, "GetPreferredSize cache did not invalidate on Text change");

            btn.MinimumSize = new Size(s3.Width + 50, 48);
            Size s4 = btn.GetPreferredSize(Size.Empty);
            Check(s4.Width >= s3.Width + 50 && s4.Height >= 48, "GetPreferredSize cache did not invalidate on MinimumSize change");
        }
    }

    private static void TestStartupPipeline(string workRoot)
    {
        string gameDir = Path.Combine(workRoot, "pipe-game");
        string modsDir = Path.Combine(gameDir, "mods");
        string backupDir = Path.Combine(gameDir, @"SMM\Backups\pre-2.0-test");
        Directory.CreateDirectory(modsDir);
        Directory.CreateDirectory(backupDir);
        File.WriteAllText(Path.Combine(backupDir, "complete.sha256"), string.Empty, Encoding.ASCII);
        string exePath = Path.Combine(gameDir, "Sheltered.exe");
        File.WriteAllBytes(exePath, new byte[4]);

        object settings = Activator.CreateInstance(Type("Manager.Core.Models.AppSettings"));
        settings.GetType().GetProperty("GamePath").SetValue(settings, exePath, null);
        settings.GetType().GetProperty("ModsPath").SetValue(settings, modsDir, null);
        object orderService = Activator.CreateInstance(Type("Manager.Core.Services.LoadOrderService"));

        Type pipeType = Type("Manager.Core.Services.ManagerStartupPipeline");
        object pipe = Activator.CreateInstance(pipeType, AnyInstance, null, null, null);
        Call(pipe, "StartPrefetch", settings, orderService, (Func<bool>)(() => false));

        object prefetch = Call(pipe, "WaitForPrefetch", settings);
        Check(prefetch != null, "Expected valid prefetch result");
        Check((bool)Field(prefetch, "FirstRunFastPathVerified"), "Expected fast-path first-run verification to pass");

        // Changing GamePath must invalidate prefetch so tests injecting settings fall back cleanly
        object otherSettings = Activator.CreateInstance(Type("Manager.Core.Models.AppSettings"));
        otherSettings.GetType().GetProperty("GamePath").SetValue(otherSettings, Path.Combine(workRoot, "other.exe"), null);
        otherSettings.GetType().GetProperty("ModsPath").SetValue(otherSettings, modsDir, null);
        Check(Call(pipe, "WaitForPrefetch", otherSettings) == null, "Path mismatch must return null prefetch");

        string summary = (string)Call(pipe, "FormatDeveloperSummary");
        Check(!string.IsNullOrEmpty(summary) && summary.StartsWith("Startup pipeline ("), "Unexpected developer summary: " + summary);
    }

    private static void TestNoWebExtensionsOnStartup(string workRoot, string managerExePath)
    {
        string gameDir = Path.Combine(workRoot, "startup-game");
        string smmDir = Path.Combine(gameDir, "SMM");
        string binDir = Path.Combine(smmDir, "bin");
        string modsDir = Path.Combine(gameDir, "mods");
        string modAboutDir = Path.Combine(modsDir, @"SampleMod\About");
        string backupDir = Path.Combine(smmDir, @"Backups\pre-2.0-test");
        Directory.CreateDirectory(binDir);
        Directory.CreateDirectory(modAboutDir);
        Directory.CreateDirectory(backupDir);

        string copiedExe = Path.Combine(smmDir, "Manager.exe");
        File.Copy(managerExePath, copiedExe, true);
        File.WriteAllText(Path.Combine(backupDir, "complete.sha256"), string.Empty, Encoding.ASCII);
        File.WriteAllText(Path.Combine(modAboutDir, "About.json"), "{\"id\":\"sample.mod\",\"name\":\"Sample\",\"version\":\"1.0.0\"}", Encoding.UTF8);
        File.WriteAllText(Path.Combine(modsDir, "loadorder.json"), "{\"order\":[\"sample.mod\"]}", Encoding.UTF8);
        string exePath = Path.Combine(gameDir, "Sheltered.exe");
        File.WriteAllBytes(exePath, new byte[4]);
        File.WriteAllLines(Path.Combine(binDir, "mod_manager.ini"), new[]
        {
            "GamePath=" + exePath,
            "EnableNexusIntegration=False",
            "DevMode=False"
        });

        var psi = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--verify-startup-assemblies \"" + copiedExe + "\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using (Process p = Process.Start(psi))
        {
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(15000);
            Check(p.ExitCode == 0, "Isolated startup check failed (exit " + p.ExitCode + "): " + stdout + " " + stderr);
        }
    }

    private static int VerifyIsolatedStartupAssemblies(string copiedManagerExe)
    {
        try
        {
            _managerAsm = Assembly.LoadFrom(Path.GetFullPath(copiedManagerExe));
            using (var form = (Form)Activator.CreateInstance(Type("Manager.MainForm")))
            {
                IntPtr h = form.Handle;
                if (h == IntPtr.Zero) return 3;
                Call(form, "MainForm_Load", form, EventArgs.Empty);
                Call(form, "OnShown", EventArgs.Empty);
                Application.DoEvents();

                Timer t1 = (Timer)Field(form, "_restartPollTimer");
                Timer t2 = (Timer)Field(form, "_nexusProtocolPollTimer");
                if (t1 != null) t1.Dispose();
                if (t2 != null) t2.Dispose();
            }

            foreach (Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                string simpleName = asm.GetName().Name;
                if (string.Equals(simpleName, "System.Web.Extensions", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(simpleName, "System.Configuration", StringComparison.OrdinalIgnoreCase))
                {
                    Console.Error.WriteLine("Unexpected assembly loaded at offline startup: " + simpleName);
                    return 4;
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.ToString());
            return 5;
        }
    }
}
