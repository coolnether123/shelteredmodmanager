using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using System.Xml;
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
            TestSettings();
            Console.WriteLine("PASS settings defaults, INI round trip, and game launch settings");
            TestSettingsTab();
            Console.WriteLine("PASS Settings tab visibility, layout, labels, tooltips, changes, and reset");
            TestSaveAndFog(api, scratch, fixtures);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("FAIL " + ex);
            return 1;
        }
    }

    private static void TestSettings()
    {
        var settings = new AppSettings();
        VerifyFlags(settings, true, false, false);
        var service = new SettingsService();
        string ini = (string)typeof(SettingsService).GetField("_iniPath", Instance).GetValue(service);
        var watcher = (FileSystemWatcher)typeof(SettingsService).GetField("_watcher", Instance).GetValue(service);
        if (watcher != null) watcher.Dispose();

        File.WriteAllText(ini, "DevMode=False\nFastLoadingFrameWait=5\n");
        VerifyFlags(service.Load(), true, false, false);
        settings.EnableVanillaPerfFixes = false;
        settings.SkipIntroLogos = true;
        settings.FastLoadingTransitions = true;
        service.Save(settings);
        VerifyFlags(service.Load(), false, true, true);
        Require(File.ReadAllText(ini).Contains("FastLoadingFrameWait=5"), "INI lost the existing frame override.");
        string gameIni = Path.Combine(Path.GetDirectoryName(ini), "game-launch.ini");
        MethodInfo writeLaunch = typeof(SettingsService).GetMethod("WriteGameLaunchSettings", Instance);
        writeLaunch.Invoke(service, new object[] { gameIni, settings });
        string[] launch = File.ReadAllLines(gameIni);
        foreach (string line in new[] { "EnableVanillaPerfFixes=False", "SkipIntroLogos=True", "FastLoadingTransitions=True", "FastLoadingFrameWait=5" })
            Require(launch.Contains(line), "Game launch settings lost " + line + ".");

        File.WriteAllText(gameIni, "FastLoadingFrameWait=7\n");
        writeLaunch.Invoke(service, new object[] { gameIni, new AppSettings() });
        launch = File.ReadAllLines(gameIni);
        foreach (string line in new[] { "EnableVanillaPerfFixes=True", "SkipIntroLogos=False", "FastLoadingTransitions=False", "FastLoadingFrameWait=7" })
            Require(launch.Contains(line), "Default launch settings lost " + line + ".");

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

    private static T ControlField<T>(SettingsTab tab, string name) where T : Control
    {
        return (T)typeof(SettingsTab).GetField(name, Instance).GetValue(tab);
    }

    private static void VerifyFlags(AppSettings settings, bool fixes, bool intro, bool fades)
    {
        Require(settings != null && settings.EnableVanillaPerfFixes == fixes &&
            settings.SkipIntroLogos == intro && settings.FastLoadingTransitions == fades, "Incorrect performance flags.");
    }

    private static void TestSaveAndFog(Assembly api, string scratch, string fixtures)
    {
        Type registry = api.GetType("ShelteredAPI.Saves.SaveRegistryCore", true);
        MethodInfo readSave = registry.GetMethod("ReadVanillaSaveInfoFromFile", Static);
        MethodInfo decrypt = registry.GetMethod("DecryptVanillaSave", Static, null, new[] { typeof(byte[]) }, null);
        Type reader = api.GetType("ShelteredAPI.Saves.SaveInfoXmlMetadataReader", true);
        MethodInfo stream = reader.GetMethod("TryReadStreaming", Static);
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

        object complete = VerifyEncryptedSave(readSave, decrypt, scratch, "complete",
            "<root>" + fullHeader + "<familyName>third</familyName></root>");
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
        VerifyStreaming(stream, infoType, "<root>" + fullHeader, true);
        VerifyStreaming(stream, infoType, ("<root>" + longHeader).Substring(0, 4096), false);
        VerifyStreaming(stream, infoType, "<!DOCTYPE root [<!ENTITY x 'unsafe'>]><root>" + fullHeader, false);
        Console.WriteLine("PASS streaming stops at the header, preserves 12 fields, and falls back on large or legacy headers");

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

    private static void VerifyStreaming(MethodInfo method, Type infoType, string xml, bool expected)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(xml);
        object[] args = { bytes, bytes.Length, Activator.CreateInstance(infoType), false, null };
        bool parsed = (bool)method.Invoke(null, args);
        Require((parsed && (bool)args[3]) == expected, "Unexpected streaming header result.");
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
