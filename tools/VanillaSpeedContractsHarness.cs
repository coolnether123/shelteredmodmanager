using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;
using HarmonyLib;
using Manager;
using Manager.Controls;
using Manager.Core.Models;
using Manager.Core.Services;
using Manager.Views;

internal static class VanillaSpeedContractsHarness
{
    private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            string managed = null;
            string fixtures = null;
            for (int i = 0; i < args.Length; i += 2)
            {
                if (args[i] == "--managed") managed = args[i + 1];
                else if (args[i] == "--fixtures") fixtures = args[i + 1];
                else throw new ArgumentException("Unknown harness argument.");
            }

            if (managed != null)
            {
                AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
                {
                    string path = Path.Combine(managed, new AssemblyName(e.Name).Name + ".dll");
                    return File.Exists(path) ? Assembly.LoadFrom(path) : null;
                };
            }

            string scratch = AppDomain.CurrentDomain.BaseDirectory;
            Assembly api = Assembly.LoadFrom(Path.Combine(scratch, "ShelteredAPI.dll"));
            TestSettings(scratch);
            Console.WriteLine("PASS settings defaults, boolean spellings, INI round trip, and launch write failure handling");
            TestSettingsTab();
            Console.WriteLine("PASS Settings tab visibility, layout, labels, tooltips, changes, and reset");
            TestRuntimePatches(api, managed != null);
            Console.WriteLine("PASS fast loading omits frame-wait clamp, EOS result check, and fog transpiler safety");
            TestSaveAndFog(api, scratch, fixtures, managed != null);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + ex);
            return 1;
        }
    }

    private static void TestSettings(string scratch)
    {
        var settings = new AppSettings();
        VerifyFlags(settings, true, false, false);
        var service = new SettingsService();
        string ini = (string)typeof(SettingsService).GetField("_iniPath", Instance).GetValue(service);
        var watcher = (FileSystemWatcher)typeof(SettingsService).GetField("_watcher", Instance).GetValue(service);
        if (watcher != null) watcher.Dispose();

        // Missing keys keep defaults (ON, OFF, OFF)
        File.WriteAllText(ini, "DevMode=False\n");
        VerifyFlags(service.Load(), true, false, false);

        // Manager parses the same manual boolean spellings as HarmonyBootstrap (on/off/1/0/yes/no)
        File.WriteAllText(ini, "EnableVanillaPerfFixes=off\nSkipIntroLogos=on\nFastLoadingTransitions=1\n");
        AppSettings parsedOffOn1 = service.Load();
        VerifyFlags(parsedOffOn1, false, true, true);
        service.Save(parsedOffOn1);
        VerifyFlags(service.Load(), false, true, true);

        File.WriteAllText(ini, "EnableVanillaPerfFixes=0\nSkipIntroLogos=no\nFastLoadingTransitions=off\n");
        VerifyFlags(service.Load(), false, false, false);

        File.WriteAllText(ini, "EnableVanillaPerfFixes=yes\nSkipIntroLogos=1\nFastLoadingTransitions=on\n");
        VerifyFlags(service.Load(), true, true, true);

        // Game launch settings write succeeds on writable target
        settings.EnableVanillaPerfFixes = false;
        settings.SkipIntroLogos = true;
        settings.FastLoadingTransitions = true;
        service.Save(settings);
        VerifyFlags(service.Load(), false, true, true);

        string fakeGameDir = Path.Combine(scratch, "fake-game");
        string fakeGameExe = Path.Combine(fakeGameDir, "Sheltered.exe");
        string gameIni = Path.Combine(Path.Combine(Path.Combine(fakeGameDir, "SMM"), "bin"), "mod_manager.ini");
        MethodInfo tryWriteLaunch = typeof(MainForm).GetMethod("TryWriteGameLaunchSettings", Static);
        Require(tryWriteLaunch != null, "MainForm.TryWriteGameLaunchSettings helper is missing.");
        object[] okArgs = { service, fakeGameExe, settings, null };
        Require((bool)tryWriteLaunch.Invoke(null, okArgs) && okArgs[3] == null, "Expected writable launch INI to succeed.");
        string[] launch = File.ReadAllLines(gameIni);
        foreach (string line in new[] { "EnableVanillaPerfFixes=False", "SkipIntroLogos=True", "FastLoadingTransitions=True" })
            Require(launch.Contains(line), "Game launch settings lost " + line + ".");

        // Standard-layout merge: when launch INI == Manager INI, existing Manager settings must survive
        string stdGameDir = Path.Combine(scratch, "std-game");
        string stdGameExe = Path.Combine(stdGameDir, "Sheltered.exe");
        string stdIni = Path.Combine(Path.Combine(Path.Combine(stdGameDir, "SMM"), "bin"), "mod_manager.ini");
        Directory.CreateDirectory(Path.GetDirectoryName(stdIni));
        File.WriteAllLines(stdIni, new[] { "WindowX=77", "UnknownSetting=keep=me", "GamePath=" + stdGameExe });
        typeof(SettingsService).GetField("_iniPath", Instance).SetValue(service, stdIni);
        object[] mergeArgs = { service, stdGameExe, settings, null };
        Require((bool)tryWriteLaunch.Invoke(null, mergeArgs) && mergeArgs[3] == null, "Standard-layout launch INI merge failed.");
        string[] merged = File.ReadAllLines(stdIni);
        foreach (string line in new[] { "WindowX=77", "UnknownSetting=keep=me", "EnableVanillaPerfFixes=False", "SkipIntroLogos=True", "FastLoadingTransitions=True" })
            Require(merged.Contains(line), "Standard-layout launch merge lost " + line + ".");
        typeof(SettingsService).GetField("_iniPath", Instance).SetValue(service, ini);

        // Launch INI write failure must report an error and stop launch instead of swallowing
        string blockedDir = Path.Combine(scratch, "blocked-game");
        string blockedExe = Path.Combine(blockedDir, "Sheltered.exe");
        string blockedBin = Path.Combine(Path.Combine(blockedDir, "SMM"), "bin");
        Directory.CreateDirectory(blockedBin);
        // Make mod_manager.ini a directory so atomic write/replace fails deterministically
        Directory.CreateDirectory(Path.Combine(blockedBin, "mod_manager.ini"));
        object[] failArgs = { service, blockedExe, new AppSettings(), null };
        bool wrote = (bool)tryWriteLaunch.Invoke(null, failArgs);
        Require(!wrote && !string.IsNullOrEmpty(failArgs[3] as string),
            "Locked/unwritable launch INI must fail with an error message rather than swallowing.");

        service.Save(new AppSettings());
        VerifyFlags(service.Load(), true, false, false);
    }

    private static void TestSettingsTab()
    {
        using (var tab = new SettingsTab())
        {
            var settings = new AppSettings();
            tab.Initialize(settings);
            typeof(SettingsTab).GetMethod("OnLoad", Instance).Invoke(tab, new object[] { EventArgs.Empty });

            CheckBox[] boxes =
            {
                ControlField<CheckBox>(tab, "_enableVanillaPerfFixesCheckBox"),
                ControlField<CheckBox>(tab, "_skipIntroLogosCheckBox"),
                ControlField<CheckBox>(tab, "_fastLoadingTransitionsCheckBox")
            };
            string[] labels =
            {
                "Optimize game loading and map performance",
                "Skip intro logos and legal screens",
                "Faster loading screen transitions"
            };
            var tooltip = (ToolTip)typeof(SettingsTab).GetField("_helpToolTip", Instance).GetValue(tab);
            var jargon = new Regex(@"\b(Harmony|XOR|XML|Texture2D|EOS|m_framesUntilLoad|XmlDocument|GC|Doorstop)\b", RegexOptions.IgnoreCase);
            Control performance = ControlField<Label>(tab, "_performanceLabel");
            Control nexus = ControlField<Label>(tab, "_nexusLabel");
            Control saves = ControlField<Label>(tab, "_savesLabel");
            Control content = ControlField<Panel>(tab, "_contentPanel");
            Require(performance.Text == "STARTUP & PERFORMANCE", "The section heading is missing.");
            var headings = (Label[])typeof(SettingsTab).GetMethod("SectionHeadings", Instance).Invoke(tab, null);
            Require(headings.Contains(performance), "The theme omits the performance heading.");

            foreach (bool dark in new[] { true, false })
            {
                ManagerTheme.Use(dark);
                tab.ApplyTheme(dark);
                foreach (int width in new[] { 980, 425 })
                {
                    tab.Size = new Size(width, 700);
                    Require(!settings.DevMode && performance.Visible, "Performance is gated behind Developer Mode.");
                    Require(saves.Bottom < performance.Top, "Performance is above or overlaps Saves.");
                    Control previous = performance;
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        CheckBox box = boxes[i];
                        string tip = tooltip.GetToolTip(box);
                        Require(box.Visible && box.Parent == content, "A performance setting is hidden or grouped under Developer Mode.");
                        Require(box.Text == labels[i] && tip.Length > 0 && !jargon.IsMatch(box.Text + " " + tip),
                            "A performance label or tooltip needs player wording.");
                        Require(box.Top >= previous.Bottom && box.Right <= width - SystemInformation.VerticalScrollBarWidth,
                            "A performance checkbox overlaps or clips at width " + width + ".");
                        previous = box;
                    }
                    Require(previous.Bottom < nexus.Top, "Performance overlaps Nexus.");
                }
            }

            Require(boxes[0].Checked && !boxes[1].Checked && !boxes[2].Checked, "Checkbox defaults differ.");
            boxes[0].Checked = false;
            boxes[1].Checked = true;
            boxes[2].Checked = true;
            VerifyFlags(settings, false, true, true);
            AppSettings reset = null;
            tab.SettingsChanged += delegate(AppSettings updated) { reset = updated; };
            typeof(SettingsTab).GetMethod("ResetSettings", Instance).Invoke(tab, null);
            VerifyFlags(reset, true, false, false);
            Require(boxes[0].Checked && !boxes[1].Checked && !boxes[2].Checked, "Reset did not update the checkboxes.");
            ((Timer)typeof(SettingsTab).GetField("_saveDebounceTimer", Instance).GetValue(tab)).Dispose();
            tooltip.Dispose();
        }
        ManagerTheme.Use(true);
    }

    private static void TestRuntimePatches(Assembly api, bool hasManaged)
    {
        // 1. Confirm m_framesUntilLoad clamp was removed
        Type perfSettings = api.GetType("ShelteredAPI.Harmony.VanillaPerfSettings", true);
        Require(perfSettings.GetProperty("FastLoadingFrameWait", Static) == null,
            "FastLoadingFrameWait must be removed.");
        Type fastLoading = api.GetType("ShelteredAPI.Harmony.VanillaFastLoadingPatches", true);
        Require(fastLoading.GetNestedType("SaveLoadFrameDelay", BindingFlags.NonPublic | BindingFlags.Public) == null,
            "SaveLoadFrameDelay (m_framesUntilLoad clamp) must be removed.");

        // 2. Confirm EOS clamp result helper checks Result.Success
        Type eosClamp = api.GetType("ShelteredAPI.Harmony.VanillaEosLogClamp", true);
        MethodInfo isSuccess = eosClamp.GetMethod("IsSuccessResult", Static);
        Require(isSuccess != null, "VanillaEosLogClamp.IsSuccessResult is missing.");
        Require((bool)isSuccess.Invoke(null, new object[] { "Success" }), "Success must be accepted.");
        Require(!(bool)isSuccess.Invoke(null, new object[] { "NotConfigured" }), "Failure result must not be treated as Success.");
        Require(!(bool)isSuccess.Invoke(null, new object[] { null }), "Null result must not be treated as Success.");

        // 3. Confirm fog SaveCapture transpiler patches canonical IL and backs off on prior mod helper calls
        if (hasManaged)
        {
            Type fogPatches = api.GetType("ShelteredAPI.Harmony.VanillaFogPerformancePatches", true);
            Type saveCapture = fogPatches.GetNestedType("SaveCapture", BindingFlags.NonPublic | BindingFlags.Public);
            MethodInfo rewrite = saveCapture.GetMethod("RewriteFogCapture", Static);
            Require(rewrite != null, "SaveCapture.RewriteFogCapture is missing.");

            Type expeditionMap = Type.GetType("ExpeditionMap, Assembly-CSharp", true);
            MethodInfo saveLoad = expeditionMap.GetMethod("SaveLoad", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            Require(saveLoad != null, "ExpeditionMap.SaveLoad not found.");

            var dm1 = new System.Reflection.Emit.DynamicMethod("FogCheckCanonical", typeof(void), Type.EmptyTypes, typeof(VanillaSpeedContractsHarness).Module);
            System.Reflection.Emit.ILGenerator il1 = dm1.GetILGenerator();
            List<CodeInstruction> original = PatchProcessor.GetOriginalInstructions(saveLoad, il1);
            object[] args1 = { original, il1, false };
            var rewritten = (List<CodeInstruction>)rewrite.Invoke(null, args1);
            Require((bool)args1[2], "Canonical ExpeditionMap.SaveLoad IL should be patched.");
            Require(rewritten.Any(i => i.operand is MethodInfo && ((MethodInfo)i.operand).Name == "EncodeCurrentFog"),
                "Patched IL should invoke EncodeCurrentFog.");

            // Inject a prior mod's helper call right before EncodeToPNG inside the capture block
            var modified = new List<CodeInstruction>(original.Select(i => new CodeInstruction(i.opcode, i.operand)));
            int encodeIdx = modified.FindIndex(i => i.operand is MethodInfo && ((MethodInfo)i.operand).Name == "EncodeToPNG");
            Require(encodeIdx > 0, "Could not locate EncodeToPNG in ExpeditionMap.SaveLoad.");
            MethodInfo helper = typeof(VanillaSpeedContractsHarness).GetMethod("ForeignModFogHelper", Static);
            modified.Insert(encodeIdx, new CodeInstruction(System.Reflection.Emit.OpCodes.Call, helper));

            var dm2 = new System.Reflection.Emit.DynamicMethod("FogCheckForeignHelper", typeof(void), Type.EmptyTypes, typeof(VanillaSpeedContractsHarness).Module);
            object[] args2 = { modified, dm2.GetILGenerator(), false };
            var fallback = (List<CodeInstruction>)rewrite.Invoke(null, args2);
            Require(!(bool)args2[2], "Fog transpiler MUST refuse to patch when a prior mod helper call is inside the block.");
            Require(fallback.Any(i => Equals(i.operand, helper)), "Fallback IL must preserve the prior mod helper call.");
            Require(!fallback.Any(i => i.operand is MethodInfo && ((MethodInfo)i.operand).Name == "EncodeCurrentFog"),
                "Fallback IL must not bypass the prior mod helper call.");
        }
    }

    private static void ForeignModFogHelper() { }

    private static T ControlField<T>(SettingsTab tab, string name) where T : Control
    {
        return (T)typeof(SettingsTab).GetField(name, Instance).GetValue(tab);
    }

    private static void VerifyFlags(AppSettings settings, bool fixes, bool intro, bool fades)
    {
        Require(settings != null && settings.EnableVanillaPerfFixes == fixes &&
            settings.SkipIntroLogos == intro && settings.FastLoadingTransitions == fades, "Incorrect performance flags.");
    }

    private static void TestSaveAndFog(Assembly api, string scratch, string fixtures, bool managedAvailable)
    {
        Type registry = api.GetType("ShelteredAPI.Saves.SaveRegistryCore", true);
        MethodInfo readSave = registry.GetMethod("ReadVanillaSaveInfoFromFile", Static);
        MethodInfo decrypt = registry.GetMethod("DecryptVanillaSave", Static, null, new[] { typeof(byte[]) }, null);
        Type reader = api.GetType("ShelteredAPI.Saves.SaveInfoXmlMetadataReader", true);
        MethodInfo tryReadValidated = reader.GetMethod("TryReadValidatedStreaming", Static);
        MethodInfo tryReadPreview = reader.GetMethod("TryReadHeaderPreview", Static);
        Type infoType = api.GetType("ShelteredAPI.Saves.SaveInfo", true);
        MethodInfo decoder = api.GetType("ShelteredAPI.Harmony.VanillaFogPerformancePatches", true)
            .GetMethod("TryDecodeHyphenHex", Static);

        const string fullHeader = "<SaveInfo><familyName>O&apos;Brien &amp; Co &lt;1&gt;</familyName>" +
            "<familyName>second</familyName><daysSurvived>53</daysSurvived><difficultySetting>2</difficultySetting>" +
            "<timestamp>2026-11-11</timestamp><mapSize>4</mapSize><fogSetting>true</fogSetting>" +
            "<rainDifficulty>2</rainDifficulty><resourcesDifficulty>3</resourcesDifficulty><breachDifficulty>2</breachDifficulty>" +
            "<factionDifficulty>4</factionDifficulty><moodDifficulty>3</moodDifficulty></SaveInfo>";
        string partial = "<SaveInfo><familyName>Legacy &amp; Co</familyName></SaveInfo>";
        string longHeader = fullHeader.Replace("<timestamp>", "<padding>" + new string('x', 5200) + "</padding><timestamp>");
        string bodyPad = "<Map><Data>" + new string('A', 6000) + "</Data></Map>";

        object complete = VerifyEncryptedSave(readSave, decrypt, scratch, "complete",
            "<root>" + fullHeader + bodyPad + "<familyName>third</familyName></root>");
        Require((string)ReadField(complete, "familyName") == "O'Brien & Co <1>" && (int)ReadField(complete, "daysSurvived") == 53,
            "Escaped or repeated header fields changed.");
        object optional = VerifyEncryptedSave(readSave, decrypt, scratch, "optional", "<root>" + partial + "</root>");
        Require(!(bool)ReadField(optional, "hasMapSizeMetadata") && (int)ReadField(optional, "rainDiff") == 1,
            "Missing optional fields lost their defaults.");
        object outside = VerifyEncryptedSave(readSave, decrypt, scratch, "outside", "<root>" + partial + "<mapSize>5</mapSize></root>");
        Require((bool)ReadField(outside, "hasMapSizeMetadata") && (int)ReadField(outside, "mapSize") == 5,
            "The legacy reader can find a missing field after SaveInfo.");
        VerifyEncryptedSave(readSave, decrypt, scratch, "large", "<root>" + longHeader + "</root>");
        VerifyEncryptedSave(readSave, decrypt, scratch, "outer-field", "<mapSize>" + fullHeader + "</mapSize>");

        // Short valid file where prefix IS the whole file (<= 4096 bytes)
        object shortValid = VerifyEncryptedSave(readSave, decrypt, scratch, "short-valid", "<root>" + fullHeader + "</root>");
        Require((string)ReadField(shortValid, "familyName") == "O'Brien & Co <1>", "Short valid file failed.");

        // Truncated INSIDE header -> unreadable & occupied (blank SaveInfo, matches DOM)
        object truncInside = VerifyEncryptedSave(readSave, decrypt, scratch, "trunc-inside",
            "<root><SaveInfo><familyName>CutInside</familyName><daysSurvived>9");
        Require((string)ReadField(truncInside, "familyName") == "" && (int)ReadField(truncInside, "daysSurvived") == 0,
            "Truncation inside header must remain unreadable and occupied.");

        // Truncated AFTER header (short file where prefix IS the whole file, missing </root>)
        object truncAfterShort = VerifyEncryptedSave(readSave, decrypt, scratch, "trunc-after-short",
            "<root>" + fullHeader);
        Require((string)ReadField(truncAfterShort, "familyName") == "" && (int)ReadField(truncAfterShort, "daysSurvived") == 0,
            "Short file truncated after SaveInfo must remain unreadable and occupied.");

        // Truncated AFTER header (large file > 4096 bytes cut halfway through body, missing </root>)
        object truncAfterLarge = VerifyEncryptedSave(readSave, decrypt, scratch, "trunc-after-large",
            "<root>" + fullHeader + "<Map><Tile>" + new string('Z', 6000));
        Require((string)ReadField(truncAfterLarge, "familyName") == "" && (int)ReadField(truncAfterLarge, "daysSurvived") == 0,
            "Large file truncated after SaveInfo must remain unreadable and occupied.");

        // Validated full-document reader MUST reject truncation after SaveInfo (never accept prefix-only)
        VerifyValidated(tryReadValidated, infoType, "<root>" + fullHeader, false);
        VerifyValidated(tryReadValidated, infoType, "<root>" + fullHeader + "<Map>" + new string('Z', 5000), false);
        VerifyValidated(tryReadValidated, infoType, "<root>" + fullHeader + "</root>", true);
        if (managedAvailable)
            VerifyTruncatedVanillaMirror(api, registry, scratch, fullHeader, shortValid, truncInside, truncAfterShort, truncAfterLarge);

        // Multibyte UTF-8 family name straddling byte offset 4096
        string prefixXml = "<root><SaveInfo><padding>";
        string midXml = "</padding><familyName>";
        string multiName = "\u00E9\u6F22\u5B57\uD83D\uDE80-Straddle";
        int padLen = 4095 - Encoding.UTF8.GetByteCount(prefixXml + midXml);
        string straddleXml = "<root><SaveInfo><padding>" + new string('p', padLen) + "</padding><familyName>" +
            multiName + "</familyName><daysSurvived>19</daysSurvived><difficultySetting>1</difficultySetting>" +
            "<timestamp>2026-11-11</timestamp><mapSize>2</mapSize><fogSetting>false</fogSetting>" +
            "<rainDifficulty>1</rainDifficulty><resourcesDifficulty>1</resourcesDifficulty><breachDifficulty>1</breachDifficulty>" +
            "<factionDifficulty>1</factionDifficulty><moodDifficulty>1</moodDifficulty></SaveInfo>" + bodyPad + "</root>";
        object straddle = VerifyEncryptedSave(readSave, decrypt, scratch, "multibyte-4096", straddleXml);
        Require((string)ReadField(straddle, "familyName") == multiName && (int)ReadField(straddle, "daysSurvived") == 19,
            "Multibyte UTF-8 name straddling byte 4096 was corrupted.");

        // Wrong encryption / corrupt bytes -> unreadable & occupied (matches DOM)
        string corruptFile = Path.Combine(scratch, "wrong-xor.dat");
        File.WriteAllBytes(corruptFile, Encoding.UTF8.GetBytes("not encrypted xml at all " + new string('x', 5000)));
        object corruptFast = ReadSave(readSave, corruptFile, true);
        object corruptDom = ReadSave(readSave, corruptFile, false);
        CompareFields(corruptFast, corruptDom, "wrong-xor");
        Require((string)ReadField(corruptFast, "familyName") == "" && (int)ReadField(corruptFast, "daysSurvived") == 0,
            "Wrong encryption must remain unreadable and occupied.");

        // Prefix preview helper directly
        VerifyPreview(tryReadPreview, infoType, "<root>" + fullHeader, true);
        VerifyPreview(tryReadPreview, infoType, ("<root>" + longHeader).Substring(0, 4096), false);
        VerifyPreview(tryReadPreview, infoType, "<!DOCTYPE root [<!ENTITY x 'unsafe'>]><root>" + fullHeader, false);
        Console.WriteLine("PASS save preview vs validation, truncation inside/after header, short file, multibyte 4096 straddle, and DTD rejection");

        var random = new byte[131 * 1024];
        new Random(2718).NextBytes(random);
        VerifyHex(decoder, BitConverter.ToString(random));
        foreach (string text in new[] { "00", "FF", "a5", "00-FF-a5", "ef-01", "", null, " ", " 00-FF ", "0F-GH", "FF-", "00--FF", "00FF" })
            VerifyHex(decoder, text);
        Console.WriteLine("PASS fog hex decode for 131 KiB and canonical, legacy, and malformed inputs");

        int saves = 0;
        int fogPayloads = 0;
        if (fixtures != null && Directory.Exists(fixtures))
        {
            foreach (string file in Directory.GetFiles(fixtures, "savedata_03.dat", SearchOption.AllDirectories))
            {
                CompareFields(ReadSave(readSave, file, true), ReadSave(readSave, file, false), "real fixture");
                saves++;
                byte[] xml = (byte[])decrypt.Invoke(null, new object[] { File.ReadAllBytes(file) });
                var document = new XmlDocument { XmlResolver = null };
                using (var input = new MemoryStream(xml))
                using (var xmlReader = new XmlTextReader(input) { ProhibitDtd = true, XmlResolver = null })
                    document.Load(xmlReader);

                foreach (XmlElement element in document.SelectNodes("//Map/Texture | //Map/BackUpTexture"))
                {
                    VerifyHex(decoder, element.InnerText);
                    fogPayloads++;
                }
            }
        }

        Console.WriteLine(saves == 0 ? "SKIP real saves: fixtures unavailable" : "PASS real save header parity for " + saves + " fixtures");
        Console.WriteLine(fogPayloads == 0 ? "SKIP real fog payloads: none in available saves" : "PASS fog parity for " + fogPayloads + " real payloads");
    }

    private static void VerifyTruncatedVanillaMirror(Assembly api, Type registry, string scratch, string header,
        object validInfo, params object[] invalidInfo)
    {
        string oldDirectory = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(scratch);
            Assembly modApi = Assembly.LoadFrom(Path.Combine(scratch, "ModAPI.dll"));
            Type bootstrap = modApi.GetType("ModAPI.Harmony.HarmonyBootstrap", true);
            // The executable harness has no Unity Application.dataPath.
            bootstrap.GetField("_managerSettings", Static).SetValue(null, new Dictionary<string, string>());
            bootstrap.GetField("_managerSettingsLoaded", Static).SetValue(null, true);
            Type comparisonType = api.GetType("ShelteredAPI.Saves.VanillaMirrorComparisonResult", true);
            object comparison = Activator.CreateInstance(comparisonType);
            comparisonType.GetField("SlotNumber").SetValue(comparison, 2);
            comparisonType.GetField("VanillaXmlBytes").SetValue(comparison,
                Encoding.UTF8.GetBytes("<root>" + header + "<Map>" + new string('Z', 5000)));
            Type paths = api.GetType("ShelteredAPI.Saves.DirectoryProvider", true);
            MethodInfo entryPath = paths.GetMethod("EntryPath", new[] { typeof(string), typeof(int), typeof(bool) });
            string mirror = (string)entryPath.Invoke(null, new object[] { "Standard", 2, false });
            Require(!File.Exists(mirror), "Truncated mirror regression requires an empty slot.");

            MethodInfo write = registry.GetMethod("WriteStandardVanillaMirrorFromVanilla", Static);
            object result = write.Invoke(null, new[] { comparison, (object)false, "contract-test" });
            Require(result == null && !File.Exists(mirror),
                "Truncated vanilla XML must never create a loadable Standard mirror.");

            FieldInfo unreadable = validInfo.GetType().GetField("XmlUnreadable", Instance);
            Require(unreadable != null && !(bool)unreadable.GetValue(validInfo), "A valid save must remain loadable.");
            foreach (object info in invalidInfo)
                Require((bool)unreadable.GetValue(info), "An occupied truncated save must be exposed as corrupt.");

            Directory.CreateDirectory(Path.GetDirectoryName(mirror));
            File.WriteAllText(mirror, "<root>" + header);
            object standard = Activator.CreateInstance(registry, new object[] { "Standard" });
            object staleEntry = registry.GetMethod("GetSaveBySlot").Invoke(standard, new object[] { 2 });
            Require(staleEntry != null && (bool)unreadable.GetValue(ReadField(staleEntry, "saveInfo")),
                "A legacy truncated Standard mirror must also be exposed as corrupt.");
            Console.WriteLine("PASS truncated native saves cannot create loadable mirrors and legacy corrupt mirrors stay occupied");
        }
        finally
        {
            Directory.SetCurrentDirectory(oldDirectory);
        }
    }

    private static object VerifyEncryptedSave(MethodInfo read, MethodInfo decrypt, string scratch, string label, string xml)
    {
        string file = Path.Combine(scratch, label + ".dat");
        byte[] encrypted = (byte[])decrypt.Invoke(null, new object[] { Encoding.UTF8.GetBytes(xml) });
        File.WriteAllBytes(file, encrypted);
        object fast = ReadSave(read, file, true);
        CompareFields(fast, ReadSave(read, file, false), label);
        return fast;
    }

    private static object ReadSave(MethodInfo read, string file, bool streaming)
    {
        return read.Invoke(null, new object[] { file, streaming });
    }

    private static object ReadField(object target, string name)
    {
        return target.GetType().GetField(name).GetValue(target);
    }

    private static void CompareFields(object streaming, object dom, string label)
    {
        FieldInfo[] fields = dom.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance);
        Require(fields.Length == 12, "The SaveInfo comparison must cover all 12 fields.");
        foreach (FieldInfo field in fields)
            Require(Equals(field.GetValue(streaming), field.GetValue(dom)), label + " differs in " + field.Name);
    }

    private static void VerifyValidated(MethodInfo method, Type infoType, string xml, bool expected)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);
        object[] args = { bytes, Activator.CreateInstance(infoType), null };
        bool ok = (bool)method.Invoke(null, args);
        Require(ok == expected, "Unexpected validated reader result for xml length " + bytes.Length + ".");
    }

    private static void VerifyPreview(MethodInfo method, Type infoType, string xml, bool expected)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);
        object[] args = { bytes, bytes.Length, Activator.CreateInstance(infoType), null, false, null };
        bool parsed = (bool)method.Invoke(null, args);
        Require((parsed && (bool)args[4]) == expected, "Unexpected preview header result.");
    }

    private static void VerifyHex(MethodInfo decoder, string text)
    {
        object[] args = { text, null };
        bool decoded = (bool)decoder.Invoke(null, args);
        byte[] vanilla = null;
        if (text != null)
        {
            try { vanilla = text.Split('-').Select(token => Convert.ToByte(token, 16)).ToArray(); }
            catch (ArgumentException) { }
            catch (FormatException) { }
            catch (OverflowException) { }
        }

        if (decoded)
            Require(vanilla != null && vanilla.SequenceEqual((byte[])args[1]), "The decoded bytes differ from vanilla.");
        else if (vanilla != null)
            Require(text.Split('-').Any(token => token.Length != 2), "A canonical payload unexpectedly fell back.");
        else
            Require(args[1] == null, "Malformed input returned a partial byte array.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
