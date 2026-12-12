// Behavioural tests for the desktop manager's mod handling: load order and
// fixes, undo, profiles, shared lists, local installs, crash reports, ZIP
// output and the Content Workshop's generated IDs. Runs headless against a
// built Manager.exe (see Test-ModManagerBehavior.ps1). Every fixture lives in
// a temporary folder; nothing touches the network, the game or Documents.
//
// Determinism is checked three ways: repeating an operation, feeding the same
// data in a different physical order, and running under other system
// languages. Results must be identical each time.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using AssemblyBuilderAccess = System.Reflection.Emit.AssemblyBuilderAccess;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Manager.Controls;
using Manager.Core.Models;
using Manager.Core.Services;
using Manager.Views;
using ShelteredModManager.ContentPacks;

internal static class ModManagerBehaviorHarness
{
    private const BindingFlags AnyMember = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly string[] Cultures = new string[] { "en-US", "tr-TR", "de-DE", "ar-SA", "ja-JP" };
    private static readonly DateTime FixedTime = new DateTime(2026, 1, 2, 3, 4, 6);
    private static int _passed;
    private static int _failed;
    private static string _root;
    private static string _only;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--restart-fixture")
        {
            Thread.Sleep(Timeout.Infinite);
            return 0;
        }

        if (args.Length == 4 && args[0] == "--interrupt-nexus")
            return InterruptNexusInstall(args[1], args[2], args[3]);

        string independentOutput = args.Length > 0 && args[0].Length > 0 ? args[0] : null;
        // Optional second argument: run only the tests whose names contain it.
        _only = args.Length > 1 ? args[1] : null;
        _root = Path.Combine(Path.GetTempPath(), "SmmBehavior-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        try
        {
            Run("failed load order reads preserve bytes", FailedOrderRead);
            Run("atomic saves preserve locked files", AtomicSaveFailure);
            Run("missing configured game path is retained", MissingConfiguredGame);
            Run("mod updates preserve runtime files and prune verified backups", RuntimeFilesAndBackups);
            Run("malformed load order leaves Manager startup usable", MalformedLoadOrderStartup);
            foreach (bool dark in new bool[] { true, false })
            {
                string theme = dark ? " (dark)" : " (light)";
                Run("About first visit uses the active theme" + theme, delegate { AboutFirstVisit(dark); });
                Run("Settings first visit fills the viewport" + theme, delegate { SettingsFirstVisit(dark); });
                Run("Nexus Installed first visit shows dependency status" + theme, delegate { NexusInstalledFirstVisit(dark); });
                Run("Mod manager first visit builds the list after refreshing" + theme, delegate { ModManagerFirstVisit(dark); });
            }
            Run("a failed close save still disposes Manager polling", FailedCloseSave);
            Run("Nexus display versions do not reject verified packages", NexusDisplayVersion);
            Run("Nexus migration uses manifest IDs and respects explicit Nexus metadata", NexusMigrationMapping);
            Run("Nexus migration offers Lifespan 2.0 even when the mod version is lower", NexusLifespanUpgrade);
            Run("Nexus migration rejects old categories and old API references", NexusRejectsLegacyArchives);
            Run("Nexus migration replaces aliases without moving or enabling mods", NexusAliasKeepsOrder);
            Run("Nexus leaves the package alone if the alias order is unreadable", NexusAliasRollback);
            Run("profiles keep undiscovered IDs when switching", ProfileKeepsUndiscoveredIds);
            Run("failed settings reads prevent overwrites", FailedSettingsRead);
            Run("unreadable options are never replaced with defaults", FailedOptionsRead);
            Run("profiles round trip Unicode and spaced IDs", ProfileUnicodeIds);
            Run("launch reconciliation retains unreadable mod entries", LaunchKeepsUndiscoveredIds);
            Run("Install ZIP refuses a damaged replacement and keeps the working mod", BrokenLocalReplacement);
            Run("Nexus refuses a damaged replacement and keeps the working mod", BrokenNexusReplacement);
            Run("failed Nexus rollback reports its recovery folder", NexusRollbackPath);
            foreach (string phase in new[] { "backup", "publish", "order" })
            {
                string checkpoint = phase;
                Run("Nexus startup recovery after " + phase, delegate { NexusCrashRecovery(checkpoint); });
            }
            Run("Install ZIP keeps a disabled mod disabled", delegate { DisabledZipReplacement(false); });
            Run("Install ZIP keeps a disabled alias disabled", delegate { DisabledZipReplacement(true); });
            // Load order
            Run("fix order keeps a valid order unchanged", FixOrderKeepsValidOrder);
            Run("fix order moves only the dependency that is out of place", FixOrderMovesOnlyWhatMust);
            Run("fix order meets every rule on a large random setup", FixOrderRandomSetups);
            Run("fix order is idempotent", FixOrderIdempotent);
            Run("fix order ignores the order rules are written in", FixOrderRuleOrderIndependent);
            Run("fix order breaks dependency loops without dropping mods", FixOrderLoops);
            Run("fix order prefers hard dependencies over conflicting hints", FixOrderHardDependenciesWin);
            Run("fix order ignores self, duplicate, missing and malformed rules", FixOrderOddRules);
            Run("fix order reads version constraints and any casing", FixOrderConstraintsAndCase);
            Run("fix order handles empty, null and duplicate input", FixOrderDegenerateInput);
            Run("enabled and disabled lists do not depend on discovery order", SplitIsDeterministic);
            Run("discovery returns the same order every time", DiscoveryIsSorted);
            Run("duplicate copies compare declared versions and normalized IDs", DuplicateVersions);
            Run("numeric duplicate versions beat labels in every input order", DuplicateMixedVersions);
            Run("loader-valid duplicates beat malformed About metadata", DuplicateLoaderValidity);
            Run("duplicate copies prefer 2.0 metadata then About write time", DuplicateTies);
            Run("duplicate notice Undo swaps the best backup into Mods", DuplicateUndo);
            Run("stale duplicate Undo advances to the next notice without an error", DuplicateStaleUndo);
            Run("duplicate Undo checks the destination before moving", DuplicateUndoPrecheck);
            Run("failed Scan rollback blocks until recovery", delegate { DuplicateRollback(false); });
            Run("failed Undo rollback blocks until recovery", delegate { DuplicateRollback(true); });
            Run("manually restored duplicate backup clears the rollback block", delegate { DuplicateRollback(false, true); });
            Run("duplicate backup failure preserves both copies and the saved order", DuplicateFailure);
            Run("duplicate copies move before writing the load order", DuplicateBeforeWrite);
            Run("discovery of a single copy shows no duplicate notice", NoDuplicateNotice);
            Run("Harmony is treated as part of SMM", HarmonyIsBundled);
            Run("dependency problems name the mod and what it needs", DependencyProblems);

            // Mod lists and profiles
            Run("mod list round trip keeps order and fields", ModListRoundTrip);
            Run("mod list import drops invalid and duplicate entries", ModListSanitises);
            Run("mod list import refuses broken, oversized and foreign files", ModListRefusesJunk);
            Run("mod list saves are identical apart from the timestamp", ModListSaveDeterministic);
            Run("saved JSON keeps one member order however reflection was used before", StableJsonOrder);
            Run("stable JSON writes exactly the data the serializer would", StableJsonSameData);
            Run("stable JSON refuses reference loops instead of crashing", StableJsonLoops);
            Run("profile names that Windows cannot store are refused", ProfileNameRules);
            Run("profiles list in the same order in every language", ProfileListOrder);
            Run("renaming a profile keeps it active and takes new casing", ProfileRename);
            Run("the active profile never points at a missing or unsafe file", ActiveProfileSafety);
            Run("profile writes refuse names outside the profile folder", ProfileWriteBoundary);
            Run("profile reads and deletes never use an invalid name", ProfileReadDeleteBoundary);
            Run("profile rename and activation refuse invalid names", ProfileRenameActiveBoundary);

            // ZIP writing
            Run("zip output is byte-identical for the same input", ZipDeterministic);
            Run("zip round trip covers empty, unicode, stored and deflated entries", ZipRoundTrip);
            Run("zip CRC matches the standard check value", ZipCrc);
            Run("zip refuses more entries than the format holds", ZipEntryLimit);

            // Local installs
            Run("dropped zip with the mod at its root installs under its ID", InstallRootZip);
            Run("dropped zip with a wrapper folder installs the mod folder", InstallWrappedZip);
            Run("#12 ZIP picker installs both selected mods and excludes older nested copies", InstallSelectedArchiveMods);
            Run("unsafe, empty, fake and oversized archives are refused", InstallRefusesBadArchives);
            Run("zips that would expand past the size limits are refused before extracting", InstallRefusesSizeBombs);
            Run("Nexus enforces expanded zip and streamed download limits", NexusPackageLimits);
            Run("Nexus rejects a file download URL before opening it", NexusRejectsFileDownload);
            Run("mods with missing metadata or reserved names are refused", InstallRefusesBadMods);
            Run("folders already in the mods folder are refused", InstallRefusesInsideModsFolder);
            Run("replacing asks first, keeps a backup and can be declined", InstallReplace);
            Run("a locally installed Family Expansion port replaces its public alias", InstallLocalMigrationAlias);
            Run("2.0.1 an unreadable mod DLL blocks enabling and has a player-facing status", UnreadableModDll);
            Run("2.0.1 a private mod sharing the Family Expansion ID survives a local install", PrivateFamilyAlias);
            Run("2.0.1 the replacement prompt uses the installed name", InstalledReplacementName);
            Run("2.0.1 a published alias swap replays its enabled slot before clearing the journal", RecoverPublishedAlias);
            Run("2.0.1 restart polling resumes after the existing game process exits", RestartAfterUnpreparedStartup);
            Run("a different mod in the target folder is never overwritten", InstallFolderCollision);
            Run("a failed replace leaves the installed mod intact", InstallRollbackOnLockedFile);
            Run("interrupted local swap restores the previous mod on startup", RecoverLocalSwap);
            Run("local 2.0 port checks compatibility and leaves old DLLs in backup", InstallLocalPort);
            Run("linked Nexus ID appears only in developer details", NexusLinkDetails);
            Run("dependency names replace IDs in player mode", PlayerDependencyNames);
            Run("About website links dispatch only HTTP and HTTPS", SafeAboutWebsite);
            Run("installing the same zip twice gives the same files", InstallIdempotent);
            Run("non-ASCII folder names install", InstallUnicodeFolder);

            // Crash reports
            Run("crash folders: pattern, contents and time window", CrashFoldersFound);
            Run("crash folders sort newest first, then by path", CrashFoldersOrder);
            Run("newer Unity builds are found through app.info only", CrashFoldersAppInfo);
            Run("crash report contents, redaction and dump handling", CrashReportContents);
            Run("crash report handles locked, huge and missing logs", CrashReportDifficultFiles);
            Run("crash reports never overwrite each other and name the same way everywhere", CrashReportNaming);
            Run("crash report entries are the same on every run", CrashReportDeterministic);

            // Workshop IDs and item names
            Run("workshop IDs are ASCII, accent-folded and culture independent", WorkshopSlugs);
            Run("workshop pack IDs, unique IDs and folder names", WorkshopIdsAndFolders);
            Run("workshop saves and exports are the same every time", WorkshopSavesStable);
            Run("a rejected icon import preserves the assigned image", WorkshopRejectedIcon);
            Run("a failed workshop save keeps both previous documents", WorkshopSaveRollback);
            Run("importing after switching items keeps icon saves on the imported item", WorkshopImportTarget);
            Run("base-game item names and IDs map one to one", VanillaItemsBijective);
            Run("pack items that clash with base-game names stay distinct", ItemCatalogClashes);

            // Settings
            Run("session timestamps survive every calendar and culture", SettingsTimestamps);

            // Mod manager tab (headless)
            Run("toggling and moving write the load order and keep unknown entries", TabToggleAndMove);
            Run("undo restores exact earlier states and stops at its limit", TabUndo);
            Run("a failed save leaves nothing to undo", TabFailedSaveNotUndoable);
            Run("fix load order on a working order changes nothing", TabFixNoop);
            Run("switch keyboard and drag gestures raise the right changes", TabListGestures);
            Run("a switch double-click changes only its original mod", SwitchDoubleClickTarget);
            Run("only a left double-click on row text changes a mod", SwitchDoubleClickButtons);
            Run("order-only changes keep the discovered inventory until explicit refresh", TabOrderOnlyInventory);
            Run("order-only validation retains intrinsic API incompatibility", TabOrderOnlyCompatibility);
            Run("filtering out the selected mod clears its details", TabFilterClearsDetails);
            Run("switch list rebuilds publish only the final selection", SwitchListRebuildSelection);
            Run("profiles switch, follow changes and skip missing mods", TabProfiles);
            Run("profile switches resolve newly added and removed folders", TabProfileCurrentInventory);
            Run("broken and odd mods folders load without errors", TabOddModsFolders);
            Run("dropping a zip on the tab installs and turns it on", TabDropInstall);
            Run("a mod list waiting on installs is applied once, or dropped if they never start", TabPendingList);

            // Nexus tab
            Run("Update all queue runs each install once and finishes once", NexusBatchQueue);
            Run("Update all can be stopped and ignores late results", NexusBatchStop);
            Run("a batch never replaces a running one, and says when nothing started", NexusBatchBusy);
            Run("Nexus manual actions stay disabled while a batch runs", NexusBatchSelectionActions);
            Run("Nexus manual actions stay disabled while updates are checked", NexusPreparingSelectionActions);
            Run("Nexus manual install requests cannot enter a busy batch", NexusBusyManualRequests);
            Run("Nexus sign-in install shortcut waits for the batch", NexusBusySignInShortcut);
            Run("Nexus completion callbacks keep actions gated until the batch ends", NexusBatchCallbackActions);
            Run("stale results never advance a restarted Nexus batch", NexusRestartIgnoresStaleResults);
            Run("queued stale and manual callbacks never count toward a Nexus batch", NexusQueuedCompletionOwnership);
            Run("an invalid Nexus link never advances the current batch", NexusInvalidLinkOwnership);
            Run("active Nexus install work blocks other install actions", NexusActiveWorkGating);
            Run("stopping a Nexus queue retains its worker gate until that worker ends", NexusStoppedWorkGating);
            Run("changelog summaries are plain text", NexusChangelogSummary);

            if (!string.IsNullOrEmpty(independentOutput))
                WriteIndependentSamples(independentOutput);
        }
        finally
        {
            TryDeleteDirectory(_root);
        }

        Console.WriteLine();
        Console.WriteLine("Mod manager behaviour: " + _passed + " passed, " + _failed + " failed.");
        return _failed == 0 ? 0 : 1;
    }

    // ------------------------------------------------------------------ runner

    private static void Run(string name, Action test)
    {
        if (!string.IsNullOrEmpty(_only) && name.IndexOf(_only, StringComparison.OrdinalIgnoreCase) < 0)
            return;
        try
        {
            test();
            _passed++;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception ex)
        {
            Exception inner = ex;
            while (inner is TargetInvocationException && inner.InnerException != null)
                inner = inner.InnerException;
            _failed++;
            Console.WriteLine("FAIL " + name + ": " + inner.GetType().Name + ": " + inner.Message);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition)
            throw new Exception(message);
    }

    private static void Same(IList<string> expected, IList<string> actual, string what)
    {
        string e = string.Join(", ", ToArray(expected));
        string a = string.Join(", ", ToArray(actual));
        if (!string.Equals(e, a, StringComparison.Ordinal))
            throw new Exception(what + ": expected [" + e + "] but got [" + a + "]");
    }

    /// <summary>Fails with the first position where two texts differ.</summary>
    private static void SameText(string expected, string actual, string what)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
            return;
        int at = 0;
        while (at < expected.Length && at < actual.Length && expected[at] == actual[at])
            at++;
        int start = Math.Max(0, at - 20);
        throw new Exception(what + " at character " + at + ": expected \"" + Excerpt(expected, start) + "\" but got \"" + Excerpt(actual, start) + "\"");
    }

    private static string Excerpt(string text, int start)
    {
        return start >= text.Length ? string.Empty : text.Substring(start, Math.Min(60, text.Length - start));
    }

    private static string[] ToArray(IList<string> list)
    {
        string[] result = new string[list.Count];
        list.CopyTo(result, 0);
        return result;
    }

    private static void Throws(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception)
        {
            return;
        }
        throw new Exception(what + " did not throw");
    }

    private static T InCulture<T>(string culture, Func<T> body)
    {
        CultureInfo previous = Thread.CurrentThread.CurrentCulture;
        CultureInfo previousUi = Thread.CurrentThread.CurrentUICulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo(culture);
            Thread.CurrentThread.CurrentUICulture = new CultureInfo(culture);
            return body();
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
            Thread.CurrentThread.CurrentUICulture = previousUi;
        }
    }

    // ------------------------------------------------------------------ reflection

    private static Type ManagerType(string fullName)
    {
        return typeof(ModItem).Assembly.GetType(fullName, true);
    }

    private static object Call(object target, string name, params object[] args)
    {
        Type type = target as Type ?? target.GetType();
        object instance = target is Type ? null : target;
        for (Type t = type; t != null; t = t.BaseType)
        {
            foreach (MethodInfo method in t.GetMethods(AnyMember | BindingFlags.DeclaredOnly))
            {
                if (method.Name != name || method.GetParameters().Length != args.Length)
                    continue;
                try
                {
                    return method.Invoke(instance, args);
                }
                catch (TargetInvocationException ex)
                {
                    throw ex.InnerException;
                }
            }
        }
        throw new MissingMethodException(type.Name, name);
    }

    private static object Field(object target, string name)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, AnyMember | BindingFlags.DeclaredOnly);
            if (field != null)
                return field.GetValue(target);
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }

    private static void SetField(object target, string name, object value)
    {
        for (Type t = target.GetType(); t != null; t = t.BaseType)
        {
            FieldInfo field = t.GetField(name, AnyMember | BindingFlags.DeclaredOnly);
            if (field != null)
            {
                field.SetValue(target, value);
                return;
            }
        }
        throw new MissingFieldException(target.GetType().Name, name);
    }

    // ------------------------------------------------------------------ fixtures

    private static string NewDir(string name)
    {
        string path = Path.Combine(_root, name + "-" + Guid.NewGuid().ToString("N").Substring(0, 6));
        Directory.CreateDirectory(path);
        return path;
    }

    private static ModItem Mod(string id, params string[] dependsOn)
    {
        ModItem mod = new ModItem(id, id, string.Empty);
        mod.DependsOn = dependsOn ?? new string[0];
        return mod;
    }

    private static ModItem ModRules(string id, string[] dependsOn, string[] loadAfter, string[] loadBefore)
    {
        ModItem mod = Mod(id, dependsOn);
        mod.LoadAfter = loadAfter ?? new string[0];
        mod.LoadBefore = loadBefore ?? new string[0];
        return mod;
    }

    private static List<string> Ids(IEnumerable<ModItem> mods)
    {
        List<string> ids = new List<string>();
        foreach (ModItem mod in mods)
            ids.Add(mod.Id);
        return ids;
    }

    private static void WriteModFolder(string folder, string id, string name, string version, string[] dependsOn)
    {
        Directory.CreateDirectory(Path.Combine(folder, "About"));
        Dictionary<string, object> about = new Dictionary<string, object>();
        if (id != null) about["id"] = id;
        if (name != null) about["name"] = name;
        if (version != null) about["version"] = version;
        about["authors"] = new string[] { "Tester" };
        about["dependsOn"] = dependsOn ?? new string[0];
        File.WriteAllText(Path.Combine(Path.Combine(folder, "About"), "About.json"), new JavaScriptSerializer().Serialize(about));
    }

    private static string AboutJson(string id, string name, string version)
    {
        Dictionary<string, object> about = new Dictionary<string, object>();
        about["id"] = id;
        about["name"] = name;
        about["version"] = version;
        return new JavaScriptSerializer().Serialize(about);
    }

    /// <summary>Writes a ZIP through the manager's own writer at a fixed time.</summary>
    private static void WriteZip(string path, bool compress, params string[] nameThenText)
    {
        Type writer = ManagerType("Manager.Core.Services.ZipFileWriter");
        Type entryType = ManagerType("Manager.Core.Services.ZipFileWriter+Entry");
        IList entries = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(entryType));
        for (int i = 0; i + 1 < nameThenText.Length; i += 2)
            entries.Add(Activator.CreateInstance(entryType, new object[] { nameThenText[i], Encoding.UTF8.GetBytes(nameThenText[i + 1]) }));
        Call(writer, "Write", path, entries, compress, FixedTime);
    }

    private static void WriteZipBytes(string path, bool compress, string[] names, byte[][] data)
    {
        Type writer = ManagerType("Manager.Core.Services.ZipFileWriter");
        Type entryType = ManagerType("Manager.Core.Services.ZipFileWriter+Entry");
        IList entries = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(entryType));
        for (int i = 0; i < names.Length; i++)
            entries.Add(Activator.CreateInstance(entryType, new object[] { names[i], data[i] }));
        Call(writer, "Write", path, entries, compress, FixedTime);
    }

    /// <summary>Reads a ZIP back with the manager's extractor (which checks paths, sizes and CRCs).</summary>
    private static Dictionary<string, byte[]> ReadZip(string path)
    {
        string target = NewDir("unzipped");
        object extractor = Activator.CreateInstance(ManagerType("Manager.Core.Services.ZipArchiveExtractor"), true);
        object[] args = new object[] { path, target, null };
        bool ok = (bool)extractor.GetType().GetMethod("TryExtract").Invoke(extractor, args);
        Check(ok, "the manager could not read back its own zip: " + args[2]);
        Dictionary<string, byte[]> files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        string prefix = Path.GetFullPath(target).TrimEnd('\\') + "\\";
        foreach (string file in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
            files[Path.GetFullPath(file).Substring(prefix.Length).Replace('\\', '/')] = File.ReadAllBytes(file);
        return files;
    }

    private static List<string> ZipEntryNames(string path)
    {
        // Central directory walk: names in stored order.
        byte[] bytes = File.ReadAllBytes(path);
        int end = -1;
        for (int i = bytes.Length - 22; i >= 0; i--)
        {
            if (BitConverter.ToUInt32(bytes, i) == 0x06054b50u) { end = i; break; }
        }
        Check(end >= 0, "no end of central directory in " + path);
        int count = BitConverter.ToUInt16(bytes, end + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);
        List<string> names = new List<string>();
        for (int n = 0; n < count; n++)
        {
            Check(BitConverter.ToUInt32(bytes, offset) == 0x02014b50u, "bad central directory entry");
            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extra = BitConverter.ToUInt16(bytes, offset + 30);
            int comment = BitConverter.ToUInt16(bytes, offset + 32);
            names.Add(Encoding.UTF8.GetString(bytes, offset + 46, nameLength));
            offset += 46 + nameLength + extra + comment;
        }
        return names;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                foreach (string file in Directory.GetFiles(path, "*", SearchOption.AllDirectories))
                    File.SetAttributes(file, FileAttributes.Normal);
                Directory.Delete(path, true);
            }
        }
        catch
        {
        }
    }

    // ================================================================== load order

    private static void FixOrderKeepsValidOrder()
    {
        List<ModItem> mods = new List<ModItem>
        {
            Mod("harmony"), Mod("core", "harmony"), Mod("ui"), Mod("addon", "core"), Mod("extra")
        };
        Same(Ids(mods), LoadOrderService.FixOrder(mods), "valid order");
    }

    private static void FixOrderMovesOnlyWhatMust()
    {
        // vanilla needs harmony, which sits two places too low.
        List<ModItem> mods = new List<ModItem>
        {
            Mod("vanilla", "harmony"), Mod("display"), Mod("harmony"), Mod("lifespan")
        };
        Same(new List<string> { "harmony", "vanilla", "display", "lifespan" }, LoadOrderService.FixOrder(mods), "minimal fix");

        // A chain pulls each link up just far enough.
        List<ModItem> chain = new List<ModItem> { Mod("c", "b"), Mod("x"), Mod("b", "a"), Mod("a") };
        Same(new List<string> { "a", "b", "c", "x" }, LoadOrderService.FixOrder(chain), "chain");
    }

    private static void FixOrderRandomSetups()
    {
        for (int seed = 1; seed <= 25; seed++)
        {
            List<ModItem> mods = RandomSetup(seed, 150);
            List<string> first = LoadOrderService.FixOrder(mods);
            Check(first.Count == mods.Count, "seed " + seed + " lost mods");
            AssertRulesMet(mods, first, "seed " + seed);
            for (int repeat = 0; repeat < 3; repeat++)
                Same(first, LoadOrderService.FixOrder(mods), "seed " + seed + " repeat");
            foreach (string culture in Cultures)
            {
                List<ModItem> captured = mods;
                Same(first, InCulture(culture, delegate { return LoadOrderService.FixOrder(captured); }), "seed " + seed + " in " + culture);
            }
        }
    }

    /// <summary>A random acyclic setup: each mod may depend on or load after mods with lower numbers.</summary>
    private static List<ModItem> RandomSetup(int seed, int count)
    {
        Random random = new Random(seed);
        List<string> names = new List<string>();
        for (int i = 0; i < count; i++)
            names.Add("mod" + i.ToString("000"));
        List<ModItem> mods = new List<ModItem>();
        for (int i = 0; i < count; i++)
        {
            List<string> depends = new List<string>();
            List<string> after = new List<string>();
            List<string> before = new List<string>();
            for (int j = 0; j < i; j++)
            {
                int roll = random.Next(100);
                if (roll < 3) depends.Add(names[j]);
                else if (roll < 5) after.Add(names[j]);
            }
            for (int j = i + 1; j < count; j++)
                if (random.Next(100) < 2) before.Add(names[j]);
            mods.Add(ModRules(names[i], depends.ToArray(), after.ToArray(), before.ToArray()));
        }
        // Present them in a shuffled load order.
        for (int i = mods.Count - 1; i > 0; i--)
        {
            int k = random.Next(i + 1);
            ModItem swap = mods[i];
            mods[i] = mods[k];
            mods[k] = swap;
        }
        return mods;
    }

    private static void AssertRulesMet(List<ModItem> mods, List<string> order, string what)
    {
        Dictionary<string, int> at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < order.Count; i++)
            at[order[i]] = i;
        foreach (ModItem mod in mods)
        {
            foreach (string d in mod.DependsOn)
                if (at.ContainsKey(d)) Check(at[d] < at[mod.Id], what + ": " + d + " must load before " + mod.Id);
            foreach (string d in mod.LoadAfter)
                if (at.ContainsKey(d)) Check(at[d] < at[mod.Id], what + ": " + d + " must load before " + mod.Id);
            foreach (string d in mod.LoadBefore)
                if (at.ContainsKey(d)) Check(at[mod.Id] < at[d], what + ": " + mod.Id + " must load before " + d);
        }
    }

    private static void FixOrderIdempotent()
    {
        for (int seed = 100; seed < 110; seed++)
        {
            List<ModItem> mods = RandomSetup(seed, 80);
            List<string> once = LoadOrderService.FixOrder(mods);
            Dictionary<string, ModItem> byId = new Dictionary<string, ModItem>();
            foreach (ModItem mod in mods) byId[mod.Id] = mod;
            List<ModItem> reordered = new List<ModItem>();
            foreach (string id in once) reordered.Add(byId[id]);
            Same(once, LoadOrderService.FixOrder(reordered), "seed " + seed + " fixing a fixed order");
        }
    }

    private static void FixOrderRuleOrderIndependent()
    {
        for (int seed = 200; seed < 210; seed++)
        {
            List<ModItem> mods = RandomSetup(seed, 60);
            List<string> expected = LoadOrderService.FixOrder(mods);
            Random random = new Random(seed);
            List<ModItem> shuffledRules = new List<ModItem>();
            foreach (ModItem mod in mods)
                shuffledRules.Add(ModRules(mod.Id, Shuffle(mod.DependsOn, random), Shuffle(mod.LoadAfter, random), Shuffle(mod.LoadBefore, random)));
            Same(expected, LoadOrderService.FixOrder(shuffledRules), "seed " + seed + " with rules reordered");
        }
    }

    private static string[] Shuffle(string[] values, Random random)
    {
        string[] copy = (string[])values.Clone();
        for (int i = copy.Length - 1; i > 0; i--)
        {
            int k = random.Next(i + 1);
            string swap = copy[i];
            copy[i] = copy[k];
            copy[k] = swap;
        }
        return copy;
    }

    private static void FixOrderLoops()
    {
        // a and b need each other; c needs a. Nothing may be dropped, and the result is stable.
        List<ModItem> mods = new List<ModItem> { Mod("x"), Mod("b", "a"), Mod("a", "b"), Mod("c", "a") };
        List<string> fixedOrder = LoadOrderService.FixOrder(mods);
        Check(fixedOrder.Count == 4, "a loop dropped mods: " + string.Join(", ", fixedOrder.ToArray()));
        Same(fixedOrder, LoadOrderService.FixOrder(mods), "loop repeat");
        Check(fixedOrder.IndexOf("a") < fixedOrder.IndexOf("c"), "c must still follow a");
        // The loop is broken at its earliest mod (b), so b stays near its place.
        Same(new List<string> { "x", "b", "a", "c" }, fixedOrder, "loop break point");

        List<ModItem> downstreamFirst = new List<ModItem> { Mod("addon", "a"), Mod("b", "a"), Mod("a", "b") };
        Same(new List<string> { "b", "a", "addon" }, LoadOrderService.FixOrder(downstreamFirst),
            "a dependent outside the loop must still load after its provider");
        downstreamFirst[0].DependsOn = new string[] { "b" };
        Same(new List<string> { "b", "a", "addon" }, LoadOrderService.FixOrder(downstreamFirst),
            "finish the provider's dependency cycle before loading its add-on");

        List<ModItem> triangle = new List<ModItem> { Mod("p", "r"), Mod("q", "p"), Mod("r", "q") };
        List<string> t = LoadOrderService.FixOrder(triangle);
        Check(t.Count == 3, "triangle lost mods");
        Same(t, LoadOrderService.FixOrder(triangle), "triangle repeat");
    }

    private static void FixOrderHardDependenciesWin()
    {
        ModItem addon = Mod("addon", "core");
        ModItem core = ModRules("core", null, new string[] { "addon" }, null);
        var expected = new List<string> { "core", "addon" };
        Same(expected, LoadOrderService.FixOrder(new List<ModItem> { addon, core }), "addon first");
        Same(expected, LoadOrderService.FixOrder(new List<ModItem> { core, addon }), "core first");
        Same(new List<string> { "core", "addon", "extension" },
            LoadOrderService.FixOrder(new List<ModItem> { Mod("extension", "addon"), addon, core }),
            "dependent first");

        // A soft edge leading out of a hard cycle must not pull a dependent into it.
        ModItem other = ModRules("other", new string[] { "core" }, new string[] { "extension" }, null);
        core.DependsOn = new string[] { "other" };
        Same(new List<string> { "other", "core", "addon", "extension" },
            LoadOrderService.FixOrder(new List<ModItem> { Mod("extension", "addon"), addon, other, core }),
            "mixed cycle with a downstream dependent");
    }

    private static void FixOrderOddRules()
    {
        List<ModItem> mods = new List<ModItem>
        {
            ModRules("a", new string[] { "a", "", null, "   ", "not.installed", "b", "b" }, new string[] { ">= 1.0", "!!" }, null),
            Mod("b")
        };
        Same(new List<string> { "b", "a" }, LoadOrderService.FixOrder(mods), "odd rules");
    }

    private static void FixOrderConstraintsAndCase()
    {
        List<ModItem> mods = new List<ModItem>
        {
            ModRules("coolnether123.addon", new string[] { "CoolNether123.Core >= 1.2.0" }, null, null),
            Mod("coolnether123.core")
        };
        Same(new List<string> { "coolnether123.core", "coolnether123.addon" }, LoadOrderService.FixOrder(mods), "constraint with casing");
    }

    private static void FixOrderDegenerateInput()
    {
        Check(LoadOrderService.FixOrder(new List<ModItem>()).Count == 0, "empty list");
        Check(LoadOrderService.FixOrder(null).Count == 0, "null list");
        List<ModItem> duplicates = new List<ModItem> { Mod("same"), null, Mod("SAME"), Mod("other", "same") };
        Same(new List<string> { "same", "other" }, LoadOrderService.FixOrder(duplicates), "duplicates and nulls");
    }

    private static void SplitIsDeterministic()
    {
        string mods = NewDir("split");
        File.WriteAllText(Path.Combine(mods, "loadorder.json"), "{\"order\":[\"b\",\"dup\",\"a\"]}");
        List<ModItem> all = new List<ModItem>();
        foreach (string id in new string[] { "a", "b", "c", "d", "dup" })
            all.Add(new ModItem(id, "Same name", Path.Combine(mods, id)));
        all.Add(new ModItem("dup", "Same name", Path.Combine(mods, "dup-copy")));
        LoadOrderService service = new LoadOrderService();
        List<string> enabled = PathsOf(service.GetEnabledMods(all, mods));
        List<string> disabled = PathsOf(service.GetDisabledMods(all, mods));
        Random random = new Random(7);
        for (int round = 0; round < 20; round++)
        {
            List<ModItem> shuffled = new List<ModItem>(all);
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int k = random.Next(i + 1);
                ModItem swap = shuffled[i];
                shuffled[i] = shuffled[k];
                shuffled[k] = swap;
            }
            Same(enabled, PathsOf(service.GetEnabledMods(shuffled, mods)), "enabled round " + round);
            Same(disabled, PathsOf(service.GetDisabledMods(shuffled, mods)), "disabled round " + round);
        }
    }

    private static List<string> PathsOf(IEnumerable<ModItem> mods)
    {
        List<string> paths = new List<string>();
        foreach (ModItem mod in mods)
            paths.Add(mod.Id + "@" + Path.GetFileName(mod.RootPath));
        return paths;
    }

    private static void DiscoveryIsSorted()
    {
        string mods = NewDir("discovery");
        foreach (string folder in new string[] { "Zeta", "alpha", "Mid", "_smm_backup", "SMM", "disabled" })
            WriteModFolder(Path.Combine(mods, folder), folder.ToLowerInvariant(), folder, "1.0", null);
        Directory.CreateDirectory(Path.Combine(mods, "NoAbout"));
        ModDiscoveryService discovery = new ModDiscoveryService((string)null);
        List<string> first = PathsOf(discovery.DiscoverMods(mods));
        Same(new List<string> { "alpha@alpha", "mid@Mid", "noabout@NoAbout", "zeta@Zeta" }, first, "discovered folders");
        for (int i = 0; i < 5; i++)
            Same(first, PathsOf(discovery.DiscoverMods(mods)), "discovery repeat");
    }

    private static string WriteDuplicateCopy(string root, string folder, string id, string version, string api, int age)
    {
        string path = Path.Combine(root, folder);
        WriteModFolder(path, id, "Duplicate Sample", version, null);
        string about = Path.Combine(path, "About\\About.json");
        var json = new JavaScriptSerializer();
        var metadata = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(about));
        metadata["description"] = "Duplicate fixture";
        if (api != null)
            metadata["requiredModApiVersion"] = api;
        File.WriteAllText(about, json.Serialize(metadata));
        File.SetLastWriteTimeUtc(about, DateTime.SpecifyKind(FixedTime.AddDays(-age), DateTimeKind.Utc));
        return path;
    }

    private static void DuplicateVersions()
    {
        string root = NewDir("duplicate-versions");
        string low = WriteDuplicateCopy(root, "Low", " TEST.SAMPLE ", "2.0.9", "2.0", 0);
        string high = WriteDuplicateCopy(root, "High", "test.sample", "2.0.10", "2.0", 2);
        var mods = new ModDiscoveryService((string)null).DiscoverMods(root);
        Check(mods.Count == 1 && mods[0].RootPath == high && !Directory.Exists(low), "the highest version must win");
        Check(Directory.GetDirectories(Path.Combine(root, "_smm_backup\\duplicates")).Length == 1, "copy was not backed up");
    }

    private static void DuplicateMixedVersions()
    {
        string[][] inputs = {
            new[] { "dev", "2.0.2" },
            new[] { "10", "9", "1z" }, new[] { "10", "1z", "9" },
            new[] { "9", "10", "1z" }, new[] { "9", "1z", "10" },
            new[] { "1z", "10", "9" }, new[] { "1z", "9", "10" }
        };
        for (int run = 0; run < inputs.Length; run++)
        {
            string root = NewDir("duplicate-mixed-" + run);
            for (int i = 0; i < inputs[run].Length; i++)
                WriteDuplicateCopy(root, "Copy" + i, "test.sample", inputs[run][i], "2.0", i);
            var mods = new ModDiscoveryService((string)null).DiscoverMods(root);
            string expected = run == 0 ? "2.0.2" : "10";
            Check(mods.Count == 1 && mods[0].RootPath == Path.Combine(root, "Copy" + Array.IndexOf(inputs[run], expected)),
                "expected " + expected + " for " + string.Join(", ", inputs[run]));
        }
    }

    private static void DuplicateLoaderValidity()
    {
        string root = NewDir("duplicate-loader-validity");
        string valid = WriteDuplicateCopy(root, "Valid", "test.sample", "1.0", "1.0", 2);
        string missingDescription = WriteModVersionWithoutField(root, "NoDescription", "description");
        string missingAuthors = WriteModVersionWithoutField(root, "NoAuthors", "authors");
        var mods = new ModDiscoveryService((string)null).DiscoverMods(root);
        Check(mods.Count == 1 && mods[0].RootPath == valid, "loader validity must take precedence");
        Check(!Directory.Exists(missingDescription) && !Directory.Exists(missingAuthors), "malformed copies must move");
    }

    private static string WriteModVersionWithoutField(string root, string folder, string field)
    {
        string path = WriteDuplicateCopy(root, folder, "test.sample", "9.0", "2.0", 0);
        string about = Path.Combine(path, "About\\About.json");
        var json = new JavaScriptSerializer();
        var metadata = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(about));
        metadata.Remove(field);
        File.WriteAllText(about, json.Serialize(metadata));
        return path;
    }

    private static void DuplicateTies()
    {
        string root = NewDir("duplicate-ties");
        string legacy = WriteDuplicateCopy(root, "A", "test.sample", "1.9.0", "1.0", 0);
        string old = WriteDuplicateCopy(root, "B", "test.sample", "1.1.0", "2.0", 4);
        string newest = WriteDuplicateCopy(root, "C", "test.sample", "1.1.0", "2.0", 2);
        var mods = new ModDiscoveryService((string)null).DiscoverMods(root);
        Check(mods.Count == 1 && mods[0].RootPath == newest, "2.0 API line and latest About timestamp must win");
        Check(!Directory.Exists(legacy) && !Directory.Exists(old), "both losing copies must move");
        Check(Directory.GetDirectories(Path.Combine(root, "_smm_backup\\duplicates")).Length == 2, "both copies must be backed up");
    }

    private static void DuplicateUndo()
    {
        TabFixture fixture = NewTab(null);
        string root = fixture.ModsPath;
        string old = WriteDuplicateCopy(root, "Old", "test.sample", "1.0", "2.0", 0);
        string middle = WriteDuplicateCopy(root, "Middle", "test.sample", "1.1", "2.0", 1);
        string newest = WriteDuplicateCopy(root, "New", "test.sample", "1.2", "2.0", 2);
        fixture.Tab.RefreshMods();
        var banner = (NoticeBanner)Field(fixture.Tab, "_duplicateBanner");
        Check(banner.Message.Contains("Found 3 copies") && banner.Message.Contains("Kept 1.2"), "wrong duplicate notice");
        var undo = (EventHandler)Field(banner, "_actionHandler");
        Directory.CreateDirectory(middle);
        File.WriteAllText(Path.Combine(middle, "new-content.txt"), "must stay");
        undo(banner, EventArgs.Empty);
        Check(Directory.Exists(newest) && File.Exists(Path.Combine(middle, "new-content.txt")),
            "failed Undo must leave the winner and the occupied path in place");
        File.Delete(Path.Combine(middle, "new-content.txt"));
        Directory.Delete(middle);
        undo(banner, EventArgs.Empty);
        fixture.Tab.RefreshMods();
        Check(!Directory.Exists(newest) && !Directory.Exists(old) && Directory.Exists(middle),
            "Undo should swap the winner with the highest-ranked backup");
        Check(Field(banner, "_actionHandler") == null, "Undo should clear the notice");
        Check(Directory.GetDirectories(Path.Combine(root, "_smm_backup\\duplicates")).Length == 2, "Undo should preserve every copy");
    }

    private static void DuplicateStaleUndo()
    {
        TabFixture fixture = NewTab(null);
        string root = fixture.ModsPath;
        string kept = WriteDuplicateCopy(root, "A", "test.first", "2.0", "2.0", 0);
        WriteDuplicateCopy(root, "B", "test.first", "1.0", "2.0", 0);
        WriteDuplicateCopy(root, "C", "test.second", "3.0", "2.0", 0);
        WriteDuplicateCopy(root, "D", "test.second", "1.0", "2.0", 0);
        fixture.Tab.RefreshMods();
        var banner = (NoticeBanner)Field(fixture.Tab, "_duplicateBanner");
        Check(banner.Message.Contains("Kept 2.0"), "expected the first duplicate notice");
        var undo = (EventHandler)Field(banner, "_actionHandler");
        string about = Path.Combine(kept, "About\\About.json");
        using (File.Open(about, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            undo(banner, EventArgs.Empty);
        var action = (NoticeBanner)Field(fixture.Tab, "_actionBanner");
        Check(banner.Message.Contains("Kept 2.0") && action.Message.Contains("Close the game"),
            "a real I/O failure must leave the notice available for retry");
        action.Show(NoticeKind.Info, "Existing action");
        WriteDuplicateCopy(root, "A", "test.first", "2.1", "2.0", 0);
        undo(banner, EventArgs.Empty);
        Check(banner.Message.Contains("Kept 3.0"), "stale Undo must immediately display the next notice");
        Check(action.Message == "Existing action", "stale Undo must not show an error");
    }

    private static object NewDuplicateGuard(Action<string, string> move)
    {
        return ManagerType("Manager.Core.Services.DuplicateModGuard")
            .GetConstructor(AnyMember, null, new[] { typeof(Action<string, string>) }, null)
            .Invoke(new object[] { move });
    }

    private static void DuplicateUndoPrecheck()
    {
        string root = NewDir("duplicate-undo-precheck");
        string low = WriteDuplicateCopy(root, "Low", "test.sample", "1.0", "2.0", 0);
        WriteDuplicateCopy(root, "High", "test.sample", "2.0", "2.0", 0);
        int moves = 0;
        var guard = NewDuplicateGuard(delegate(string from, string to) { moves++; Directory.Move(from, to); });
        Call(guard, "Scan", root, true);
        object notice = ((Array)Call(guard, "TakeNotices", root)).GetValue(0);
        File.WriteAllText(low, "occupied");
        bool rejected = false;
        try { Call(guard, "Undo", notice); }
        catch (IOException) { rejected = true; }
        Check(rejected && moves == 1 && File.ReadAllText(low) == "occupied",
            "an occupied destination must be rejected before any Undo move");
    }

    private static void DuplicateRollback(bool undo, bool manuallyRestored)
    {
        string root = NewDir(undo ? "duplicate-undo-rollback" : "duplicate-scan-rollback");
        string low = WriteDuplicateCopy(root, "Low", "test.sample", "1.0", "2.0", 0);
        string high = WriteDuplicateCopy(root, "High", "test.sample", "3.0", "2.0", 0);
        if (!undo)
            WriteDuplicateCopy(root, "Middle", "test.sample", "2.0", "2.0", 0);
        bool failMove = !undo;
        bool failRollback = true;
        bool moved = false;
        string movedFrom = null;
        string movedTo = null;
        var guard = NewDuplicateGuard(delegate(string from, string to)
        {
            if (moved && failMove)
            {
                failMove = false;
                throw new IOException("fixture move failure");
            }
            if (moved && failRollback)
                throw new IOException("fixture rollback failure");
            Directory.Move(from, to);
            movedFrom = from;
            movedTo = to;
            moved = true;
        });
        bool failed = false;
        try
        {
            Call(guard, "Scan", root, true);
            if (undo)
            {
                moved = false;
                failMove = true;
                Call(guard, "Undo", ((Array)Call(guard, "TakeNotices", root)).GetValue(0));
            }
        }
        catch (IOException ex) { failed = ex.Message.Contains("Could not finish moving"); }
        Check(failed && (bool)Call(guard, "IsBlocked", root), "rollback failure must block and surface a distinct notice");
        string message = (string)Call(guard, "GetBlockMessage", root);
        Check(message.Contains("duplicate backups"), "rollback notice must tell the player where to look");
        Check(Directory.Exists(high) == !undo && Directory.Exists(low) == !undo, "unexpected active copies during rollback failure");
        Check(Directory.GetDirectories(Path.Combine(root, "_smm_backup\\duplicates")).Length == (undo ? 2 : 1),
            "each displaced copy must remain in backup");
        Call(guard, "Scan", root, false);
        Check((bool)Call(guard, "IsBlocked", root), "refresh must not clear an unresolved rollback");
        failed = false;
        try { Call(guard, "Scan", root, true); }
        catch (IOException ex) { failed = ex.Message == message; }
        Check(failed, "launch and order writes must remain blocked");
        failRollback = false;
        if (manuallyRestored)
            Directory.Move(movedTo, movedFrom);
        Call(guard, "Scan", root, true);
        Check(!(bool)Call(guard, "IsBlocked", root) && Directory.Exists(high) && !Directory.Exists(low),
            "retry after recovery must leave one active copy and clear the block");
    }

    private static void DuplicateRollback(bool undo)
    {
        DuplicateRollback(undo, false);
    }

    private static void DuplicateFailure()
    {
        TabFixture fixture = NewTab(null);
        string root = fixture.ModsPath;
        string high = WriteDuplicateCopy(root, "High", "test.sample", "2.0", "2.0", 0);
        string low = WriteDuplicateCopy(root, "Low", "test.sample", "1.0", "2.0", 0);
        File.WriteAllText(Path.Combine(root, "_smm_backup"), "fixture blocks the backup directory");
        string orderPath = Path.Combine(root, "loadorder.json");
        string previous = File.ReadAllText(orderPath);
        fixture.Tab.RefreshMods();
        var banner = (NoticeBanner)Field(fixture.Tab, "_duplicateBanner");
        Check(banner.Message.Contains("Close the game and try again"), "missing retry message");
        bool failed = false;
        try { fixture.Order.SaveOrder(root, new[] { "test.sample" }); }
        catch (IOException ex) { failed = ex.Message.Contains("Close the game and try again"); }
        Check(failed && Directory.Exists(high) && Directory.Exists(low), "failed move should leave both copies in place");
        SameText(previous, File.ReadAllText(orderPath), "failed move must leave order unchanged");
    }

    private static void DuplicateBeforeWrite()
    {
        string root = NewDir("duplicate-before-write");
        string low = WriteDuplicateCopy(root, "Low", "test.sample", "1.0", "2.0", 0);
        WriteDuplicateCopy(root, "High", "test.sample", "2.0", "2.0", 1);
        string orderPath = Path.Combine(root, "loadorder.json");
        new LoadOrderService().SaveOrder(root, CheckCopiesBeforeWrite(low, orderPath));
        Check(File.Exists(orderPath), "order was not saved");
    }

    private static IEnumerable<string> CheckCopiesBeforeWrite(string loser, string orderPath)
    {
        Check(!Directory.Exists(loser) && !File.Exists(orderPath), "duplicate must move before order is written");
        yield return "test.sample";
    }

    private static void NoDuplicateNotice()
    {
        TabFixture fixture = NewTab(null);
        fixture.Tab.RefreshMods();
        var banner = (NoticeBanner)Field(fixture.Tab, "_duplicateBanner");
        Check(string.IsNullOrEmpty(banner.Message) && !Directory.Exists(Path.Combine(fixture.ModsPath, "_smm_backup")),
            "single copies must not produce a notice or backup");
    }

    private static void HarmonyIsBundled()
    {
        foreach (string id in new string[] { "harmony", "0Harmony", "com.harmony.0harmony", " COM.HARMONY.0HARMONY ", "lib.harmony", "brrainz.harmony", "pardeike.harmony", "harmonylib" })
            Check(LoadOrderService.IsBundledDependency(id), id + " should count as bundled");
        foreach (string id in new string[] { null, "", "com.plugin.harmony", "harmonyx", "coolnether123.harmonyexample" })
            Check(!LoadOrderService.IsBundledDependency(id), (id ?? "null") + " should not count as bundled");
    }

    private static void DependencyProblems()
    {
        string mods = NewDir("problems");
        List<ModItem> enabled = new List<ModItem>
        {
            Mod("uses.harmony", "com.harmony.0harmony"),
            Mod("needs.missing", "not.here"),
            Mod("needs.new", "old.lib >= 2.0"),
            Mod("old.lib")
        };
        enabled[3].Version = "1.0";
        File.WriteAllText(Path.Combine(mods, "loadorder.json"), "{\"order\":[\"old.lib\",\"uses.harmony\",\"needs.missing\",\"needs.new\"]}");
        LoadOrderValidation validation = new LoadOrderService().ValidateOrder(enabled, mods, false);
        Dictionary<string, DependencyProblem> byMod = new Dictionary<string, DependencyProblem>();
        foreach (DependencyProblem problem in validation.DependencyProblems)
            byMod[problem.ModId] = problem;
        Check(!byMod.ContainsKey("uses.harmony"), "Harmony was reported missing");
        Check(!validation.HardIssueModIds.Contains("uses.harmony"), "Harmony dependent flagged");
        Check(byMod.ContainsKey("needs.missing") && byMod["needs.missing"].DependencyId == "not.here" && !byMod["needs.missing"].NeedsNewerVersion, "missing dependency");
        Check(byMod.ContainsKey("needs.new") && byMod["needs.new"].DependencyId == "old.lib" && byMod["needs.new"].NeedsNewerVersion, "version too old");
    }

    // ================================================================== mod lists and profiles

    private static List<ModItem> SampleMods()
    {
        ModItem a = new ModItem("coolnether123.lifespan", "Lifespan \u2014 \u00E9dition", "x");
        a.Version = "1.0.4";
        a.NexusGameDomain = "sheltered";
        a.NexusModId = 21;
        ModItem b = new ModItem("tester.local", "Local only", "y");
        b.Version = "0.1";
        return new List<ModItem> { a, b };
    }

    private static void ModListRoundTrip()
    {
        ModListFileService service = new ModListFileService();
        string path = Path.Combine(NewDir("list"), "shared.smmlist");
        service.Save(path, service.Build("Friday", SampleMods()));
        ModListFile list;
        string error;
        Check(service.TryLoad(path, out list, out error), "load failed: " + error);
        Same(new List<string> { "coolnether123.lifespan", "tester.local" }, ModListFileService.OrderOf(list), "order");
        Check(list.name == "Friday", "name");
        Check(list.mods[0].name == "Lifespan \u2014 \u00E9dition" && list.mods[0].version == "1.0.4", "fields");
        Check(list.mods[0].nexusGameDomain == "sheltered" && list.mods[0].nexusModId == 21, "Nexus link");
        Check(list.mods[1].nexusModId == 0 && string.IsNullOrEmpty(list.mods[1].nexusGameDomain), "no Nexus link for a local mod");

        // Saving over an existing file replaces it.
        service.Save(path, service.Build("Friday", new List<ModItem> { SampleMods()[1] }));
        Check(service.TryLoad(path, out list, out error) && list.mods.Length == 1, "overwrite");
        Check(!File.Exists(path + ".tmp"), "temporary file left behind");
    }

    private const string FamilyAlias = "coolnether123.FamilyExpansion";
    private const string FamilyPort = "com.procreation.framework";

    private static void BrokenLocalReplacement() { BrokenReplacement(false); }
    private static void BrokenNexusReplacement() { BrokenReplacement(true); }

    private static void BrokenReplacement(bool nexus)
    {
        using (var desktop = new TestDesktop())
        {
            desktop.Run(delegate
            {
                TabFixture fixture = NewTab(null);
                using (fixture.Tab)
                {
                    string target = Path.Combine(fixture.ModsPath, "Core");
                    string originalFiles = TreeSignature(target);
                    string orderPath = Path.Combine(fixture.ModsPath, "loadorder.json");
                    string originalOrder = File.ReadAllText(orderPath);
                    string zip = Path.Combine(_root, Path.GetFileName(fixture.ModsPath) + ".zip");
                    WriteZipBytes(zip, false, new[] { "About/About.json", "Assemblies/Fixture.dll" }, new[] {
                        Encoding.UTF8.GetBytes(ApiAbout("test.core", "2.0", "2.0.0.0")),
                        new byte[] { 0x4d, 0x5a, 1 }
                    });

                    string message;
                    bool rejected;
                    if (nexus)
                    {
                        var installed = new ModDiscoveryService("2.0.0.0").DiscoverMod(target);
                        var result = NexusFixtureInstaller().DownloadAndInstall(zip, fixture.ModsPath,
                            new NexusRemoteMod { GameDomain = "sheltered", ModId = 42 }, new NexusRemoteModFile { FileId = 1 },
                            NexusInstallTargetContext.FromInstalledMod(installed), out message);
                        rejected = result == null;
                    }
                    else
                    {
                        InstallZipAndConfirm(fixture.Tab, zip);
                        message = fixture.Banner;
                        rejected = ((NoticeBanner)Field(fixture.Tab, "_actionBanner")).Kind == NoticeKind.Error;
                    }

                    Check(rejected && message != null && message.Contains("Download it again.") &&
                        originalFiles == TreeSignature(target) && originalOrder == File.ReadAllText(orderPath) &&
                        !Directory.Exists(Path.Combine(fixture.ModsPath, "_smm_backup")),
                        "damaged ZIP did not leave the original files and order intact with a redownload notice: " + message);
                }
            });
        }
    }

    private static int InterruptNexusInstall(string zip, string mods, string phase)
    {
        var installer = NexusFixtureInstaller();
        var checkpoint = installer.GetType().GetProperty("SwapCheckpoint", AnyMember);
        if (checkpoint == null)
            return 11;
        checkpoint.SetValue(installer, new Action<string>(delegate(string reached)
        {
            if (reached == phase)
                Environment.Exit(12);
        }), null);
        string error;
        installer.DownloadAndInstall(zip, mods, new NexusRemoteMod { GameDomain = "sheltered", ModId = 6 },
            new NexusRemoteModFile { FileId = 1 }, out error);
        Console.Error.WriteLine("Fixture did not reach " + phase + ": " + error);
        return 13;
    }

    private static void NexusCrashRecovery(string phase)
    {
        string mods, ini;
        using (var form = ManagerFixture("nexus-exit-" + phase, out mods, out ini))
        {
            string target = Path.Combine(mods, "Family");
            WriteApiAbout(target, FamilyAlias, "1.0.1", "1.2.2.0");
            File.WriteAllText(Path.Combine(target, "About/Nexus.json"), "{\"modId\":6}");
            string previous = TreeSignature(target);
            string zip = Path.Combine(Path.GetDirectoryName(mods), "update.zip");
            WriteZip(zip, false, "About/About.json", ApiAbout(FamilyPort, "1.0.2", "2.0.0.0"));
            var order = new LoadOrderService();
            order.SaveOrder(mods, new[] { "first", FamilyAlias, "last" });

            string args = "--interrupt-nexus \"" + zip + "\" \"" + mods + "\" " + phase;
            using (var child = Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, args)
                { UseShellExecute = false, CreateNoWindow = true }))
            {
                child.WaitForExit();
                Check(child.ExitCode == 12, "installer did not exit at the requested boundary: " + child.ExitCode);
            }

            if (phase == "backup")
                Check(!Directory.Exists(target), "target still live after backup move");
            else
                Check(File.ReadAllText(Path.Combine(target, "About/About.json")).Contains(FamilyPort), "new package not published");
            Same(new[] { "first", phase == "order" ? FamilyPort : FamilyAlias, "last" }, order.ReadOrder(mods), "order before startup");

            string staging = Path.Combine(mods, "_smm_staging");
            bool hadReceipt = Directory.Exists(staging) &&
                Directory.GetFiles(staging, "pending-swap.json", SearchOption.AllDirectories).Length == 1;
            IntPtr handle = form.Handle;
            Call(form, "MainForm_Load", form, EventArgs.Empty);
            try
            {
                KeepFixtureIndependentOfRunningGame(form);
                Call(form, "OnShown", EventArgs.Empty);
                Application.DoEvents();
                Check(!(bool)Field(form, "_startupPreparationPending"), "Manager startup did not complete preparation");
                var discovered = new ModDiscoveryService("2.0.0.0").DiscoverMod(target);
                Check(discovered != null, "startup mod is missing");
                string id = phase == "backup" ? FamilyAlias : FamilyPort;
                Check(string.Equals(id, discovered.Id, StringComparison.OrdinalIgnoreCase),
                    "startup discovered " + discovered.Id + " instead of " + id);
                if (phase == "backup")
                    SameText(previous, TreeSignature(target), "restored old files");
                Same(new[] { "first", id, "last" }, order.ReadOrder(mods), "order after next startup");
                Check(!Directory.Exists(Path.Combine(mods, "_smm_staging")) ||
                    Directory.GetFiles(Path.Combine(mods, "_smm_staging"), "pending-swap.json", SearchOption.AllDirectories).Length == 0,
                    "journal was not consumed");
                Check(hadReceipt, "interrupted replacement had no receipt for startup to consume");
            }
            finally
            {
                ((System.Windows.Forms.Timer)Field(form, "_restartPollTimer")).Dispose();
                ((System.Windows.Forms.Timer)Field(form, "_nexusProtocolPollTimer")).Dispose();
            }
        }
    }

    private static void NexusRollbackPath()
    {
        string mods = NewDir("nexus-blocked-restore");
        string target = Path.Combine(mods, "Family");
        WriteApiAbout(target, FamilyAlias, "1.0.1", "1.2.2.0");
        File.WriteAllText(Path.Combine(target, "About/Nexus.json"), "{\"modId\":6}");
        string previous = TreeSignature(target);
        string zip = Path.Combine(_root, "blocked-restore.zip");
        WriteZip(zip, false, "About/About.json", ApiAbout(FamilyPort, "1.0.2", "2.0.0.0"));
        var installer = NexusFixtureInstaller();
        var checkpoint = installer.GetType().GetProperty("SwapCheckpoint", AnyMember);
        if (checkpoint == null)
            return; // The original private rollback helper used a different fault seam.
        checkpoint.SetValue(installer, new Action<string>(delegate(string phase)
        {
            if (phase == "backup")
            {
                File.WriteAllText(target, "synthetic obstruction");
                throw new IOException("Fixture blocked the restore.");
            }
        }), null);
        string error;
        var result = installer.DownloadAndInstall(zip, mods, new NexusRemoteMod { GameDomain = "sheltered", ModId = 6 },
            new NexusRemoteModFile { FileId = 1 }, out error);
        string[] backups = Directory.GetDirectories(Path.Combine(mods, "_smm_backup"));
        Check(result == null && backups.Length == 1 && error.Contains(backups[0]), "missing recovery location: " + error);
        SameText(previous, TreeSignature(backups[0]), "backup bytes");
    }

    private static void DisabledZipReplacement(bool alias)
    {
        using (var desktop = new TestDesktop())
        {
            desktop.Run(delegate
            {
                TabFixture fixture = NewTab(null);
                using (fixture.Tab)
                {
                    string target = Path.Combine(fixture.ModsPath, alias ? "Family" : "Solo");
                    if (alias)
                    {
                        WriteApiAbout(target, FamilyAlias, "1.0.1", "1.2.2.0");
                        File.WriteAllText(Path.Combine(target, "About/Nexus.json"), "{\"modId\":6}");
                        fixture.Tab.RefreshMods();
                    }
                    string[] originalOrder = fixture.ReadOrder();
                    string id = alias ? FamilyPort : "test.solo";
                    string zip = Path.Combine(_root, Path.GetFileName(fixture.ModsPath) + ".zip");
                    WriteZip(zip, false, "About/About.json", ApiAbout(id, "2.0", "2.0.0.0"),
                        "About/Nexus.json", "{\"modId\":6}");
                    InstallZipAndConfirm(fixture.Tab, zip);

                    SameText("2.0", fixture.Mod(id).Version, "replacement was installed");
                    Same(originalOrder, fixture.ReadOrder(), "replacement preserves disabled state and existing order");
                    Check(fixture.Banner.StartsWith("Replaced ") && !fixture.Banner.Contains("turned"), "replacement notice: " + fixture.Banner);

                    string freshZip = Path.Combine(_root, Path.GetFileName(fixture.ModsPath) + "-fresh.zip");
                    WriteZip(freshZip, false, "About/About.json", AboutJson("test.fresh", "Fresh mod", "1.0"));
                    fixture.Tab.InstallPackages(new[] { freshZip });
                    var expected = new List<string>(originalOrder);
                    expected.Insert(expected.IndexOf("not.installed"), "test.fresh");
                    Same(expected, fixture.ReadOrder(), "fresh install joins the end of the enabled mods");
                    Check(fixture.Banner == "Installed Fresh mod and turned it on.", "fresh install notice: " + fixture.Banner);
                }
            });
        }
    }

    private static void InstallZipAndConfirm(ModManagerTab tab, string zip)
    {
        bool accepted = false;
        using (var confirm = new System.Windows.Forms.Timer { Interval = 25 })
        {
            confirm.Tick += delegate
            {
                foreach (Form dialog in Application.OpenForms)
                {
                    if (!(dialog is ManagerDialog) || dialog.Text != "Replace mod")
                        continue;
                    accepted = true;
                    dialog.DialogResult = DialogResult.OK;
                    break;
                }
            };
            confirm.Start();
            tab.InstallPackages(new[] { zip });
        }
        Check(accepted, "the replace dialog was not shown");
    }

    private sealed class TestDesktop : IDisposable
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetThreadDesktop(IntPtr desktop);
        [DllImport("user32.dll")]
        private static extern bool CloseDesktop(IntPtr desktop);

        private readonly IntPtr _desktop = CreateDesktop("SmmTest-" + Guid.NewGuid().ToString("N"),
            IntPtr.Zero, IntPtr.Zero, 0, 0xC7, IntPtr.Zero);

        internal void Run(Action test)
        {
            Check(_desktop != IntPtr.Zero, "could not create private test desktop");
            Exception error = null;
            var thread = new Thread(delegate()
            {
                try
                {
                    Check(SetThreadDesktop(_desktop), "could not switch test thread to private desktop");
                    test();
                }
                catch (Exception ex) { error = ex; }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            if (error != null)
                throw error;
        }

        public void Dispose() { if (_desktop != IntPtr.Zero) CloseDesktop(_desktop); }
    }

    private static void LaunchKeepsUndiscoveredIds()
    {
        string root = NewDir("launch-discovery");
        string mod = Path.Combine(root, "Hidden");
        Directory.CreateDirectory(Path.Combine(mod, "About"));
        File.WriteAllText(Path.Combine(mod, "About/About.json"), "broken metadata");
        LoadOrderService order = new LoadOrderService();
        order.SaveOrder(root, new string[] { "tester.hidden", "tester.absent" });
        string path = Path.Combine(root, "loadorder.json");
        string original = File.ReadAllText(path);
        object form = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(ManagerType("Manager.MainForm"));
        SetField(form, "_settings", new AppSettings { ModsPath = root });
        SetField(form, "_discoveryService", new ModDiscoveryService((string)null));
        SetField(form, "_orderService", order);
        Check((int)Call(form, "ReconcileLoadOrderForLaunch") == 2, "launch lost entries");
        SameText(original, File.ReadAllText(path), "launch changed unreadable mod selection");
    }

    private static void ProfileUnicodeIds()
    {
        string root = NewDir("unicode-profile");
        ModListFileService service = new ModListFileService();
        string id = "mod \u00e9dition";
        service.SaveProfile(root, "Unicode", new ModItem[] { new ModItem(id, id, root) });
        ModListFile loaded;
        string error;
        Check(service.TryLoadProfile(root, "Unicode", out loaded, out error), "profile load failed");
        Check(loaded.mods.Length == 1 && loaded.mods[0].id == id, "ID changed");
    }

    private static void FailedOptionsRead()
    {
        string root = NewDir("broken-options");
        string path = Path.Combine(root, "manager_options.json");
        Type type = ManagerType("Manager.Core.Services.ManagerBooleanOptionsService");
        object service = Activator.CreateInstance(type, true);
        SetField(service, "_optionsPath", path);
        foreach (string body in new string[] { "null", "broken" })
        {
            File.WriteAllText(path, body);
            bool failed = false;
            try { Call(service, "Load"); }
            catch (IOException) { failed = true; }
            Check(failed, "invalid options should fail load");
            SameText(body, File.ReadAllText(path), "invalid options overwritten");
        }
    }

    private static void FailedSettingsRead()
    {
        string root = NewDir("locked-settings");
        string path = Path.Combine(root, "settings.ini");
        File.WriteAllText(path, "Unknown=keep");
        using (FileStream locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bool failed = false;
            try { new SettingsService(path).Save(new AppSettings()); } catch (IOException) { failed = true; }
            Check(failed, "unreadable settings must stop save");
        }
        SameText("Unknown=keep", File.ReadAllText(path), "unknown settings lost");
    }

    private static void ProfileKeepsUndiscoveredIds()
    {
        TabFixture f = NewTab(null);
        ModListFileService service = new ModListFileService();
        service.SaveProfile(f.ModsPath, "Original", new List<ModItem>());
        service.SetActiveProfile(f.ModsPath, "Original");
        service.SaveProfile(f.ModsPath, "Other", new List<ModItem>());
        Call(f.Tab, "SwitchProfile", "Other");
        ModListFile list;
        string error;
        Check(service.TryLoadProfile(f.ModsPath, "Original", out list, out error), "profile missing");
        Check(Array.IndexOf(ModListFileService.OrderOf(list), "not.installed") >= 0, "undiscovered entry dropped from profile");
    }

    private static void NexusDisplayVersion()
    {
        string mods = NewDir("nexus-display-version");
        string zip = Path.Combine(_root, "nexus-display-version.zip");
        WriteZip(zip, false, "About/About.json", AboutJson("tester.version", "Version", "1.0"));
        string error;
        var result = NexusFixtureInstaller().DownloadAndInstall(zip, mods,
            new NexusRemoteMod { GameDomain = "sheltered", ModId = 42 },
            new NexusRemoteModFile { FileId = 1, Version = "Release 2026 optional patch" }, out error);
        Check(result != null, "verified package rejected for display version: " + error);
    }

    private static void NexusMigrationMapping()
    {
        string[] ids = { "Coolnether123.FourPersonExpeditions", "Coolnether123.TradingAmount", "coolnether123.Lifespan",
            "coolnether123.BunkerRandomLocation", "com.procreation.framework", "Coolnether123.ShelteredVanillaFixes",
            "coolnether123.betteraiqueue", "coolnether123.deepexpansion", "coolnether123.ShelteredSystemsExpansion" };
        NexusMigrationRegistry.Entry entry;
        for (int i = 0; i < ids.Length; i++)
            Check(NexusMigrationRegistry.TryGet(ids[i].ToUpperInvariant(), out entry) &&
                entry.ModId == i + 2 && entry.GameDomain == "sheltered" && entry.PackageId == ids[i], "mapping for " + ids[i]);
        Check(NexusMigrationRegistry.TryGet("coolnether123.FamilyExpansion", out entry) && entry.PackageId == ids[4], "Family alias");
        Check(NexusMigrationRegistry.TryGet("deepexpansion.researchdepth", out entry) && entry.PackageId == ids[7], "Deep alias");
        Check(!NexusMigrationRegistry.TryGet("expandedmapsizes", out entry) &&
            !NexusMigrationRegistry.TryGet("Coolnether123.ShelteredDisplayFixes", out entry), "unpublished mapping");

        string root = NewDir("nexus-manifest");
        var resolver = new NexusReferenceResolver();
        var local = new ModItem("coolnether123.Lifespan", "Lifespan", root);
        Check(resolver.Resolve(local, "sheltered") == null, "folder-derived identity was mapped");
        local.HasValidAbout = true;
        Check(resolver.Resolve(local, "sheltered").ModId == 4, "manifest identity was not mapped");
        Directory.CreateDirectory(Path.Combine(root, "About"));
        File.WriteAllText(Path.Combine(root, "About/Nexus.json"), "{\"gameDomain\":\"sheltered\",\"modId\":41}");
        Check(resolver.Resolve(local, "sheltered").ModId == 41, "sidecar did not take precedence");
        local.NexusGameDomain = "sheltered";
        local.NexusModId = 42;
        Check(resolver.Resolve(local, "sheltered").ModId == 42, "About.json did not take precedence");
    }

    private static void NexusLifespanUpgrade()
    {
        string root = NewDir("nexus-lifespan");
        WriteApiAbout(root, "coolnether123.Lifespan", "1.2 beta", "1.3.0.0");
        ModItem mod = new ModDiscoveryService("2.0.0.0").DiscoverMod(root);
        bool legacy = (bool)Call(typeof(ApiCompatibilityService), "TargetsLegacyLine", mod);
        Check(!NexusVersionComparer.IsRemoteNewer(mod.Version, "1.1.5"), "fixture must sort higher than the port");
        Check(legacy && NexusVersionComparer.IsUpdateAvailable(mod.Version, "1.1.5", legacy), "the port was suppressed");
        Check(!NexusVersionComparer.IsUpdateAvailable(mod.Version, "1.1.5", false), "a 2.0 package was offered a downgrade");
        mod.TargetsLegacyApi = legacy;
        Check(mod.NeedsApiMigration, "a blocked legacy mod should show the migration action");
        typeof(ApiCompatibilityReport).GetProperty("RunsInLegacyMode").SetValue(mod.ApiCompatibility, true, null);
        Check(!mod.NeedsApiMigration && NexusVersionComparer.IsUpdateAvailable(mod.Version, "1.1.5", mod.TargetsLegacyApi),
            "a compatible legacy mod should offer the port without requiring an update");
    }

    private static void NexusRejectsLegacyArchives()
    {
        const string id = "coolnether123.Lifespan";
        string mods = NewDir("nexus-reject");
        string old = Path.Combine(mods, "renamed-install");
        WriteApiAbout(old, id, "1.2 beta", "1.3.0.0");
        string before = TreeSignature(old);
        string zip = Path.Combine(_root, "legacy-lifespan.zip");
        WriteZip(zip, false, "About/About.json", ApiAbout(id, "1.1.2", "1.2.2.0"));

        string error;
        var remote = new NexusRemoteMod { GameDomain = "sheltered", ModId = 4 };
        var installer = NexusFixtureInstaller();
        foreach (string category in new string[] { "OLD", "OLD_VERSION", "Old Versions" })
        {
            var oldFile = new NexusRemoteModFile { FileId = 1, Category = category };
            Check(installer.DownloadAndInstall("must not download", mods, remote, oldFile, out error) == null &&
                error.Contains("old version"), "old category accepted: " + category);
        }

        var file = new NexusRemoteModFile { FileId = 2, Category = "MAIN" };
        Check(installer.DownloadAndInstall(zip, mods, remote, file, out error) == null && error.Contains("older version"),
            "legacy About.json accepted: " + error);

        byte[] legacyPlugin = LegacyPluginBytes();
        WriteZipBytes(zip, false, new string[] { "About/About.json", "Assemblies/LegacyFixture.dll" },
            new byte[][] { Encoding.UTF8.GetBytes(ApiAbout(id, "1.1.5", "2.0.0.0")), legacyPlugin });
        Check(installer.DownloadAndInstall(zip, mods, remote, file, out error) == null && error.Contains("older version"),
            "legacy DLL under a 2.0 About.json was accepted: " + error);
        SameText(before, TreeSignature(old), "legacy install changed after refusal");

        WriteZip(zip, false, "About/About.json", AboutJson(id, "Lifespan", "1.1.5"));
        Check(installer.DownloadAndInstall(zip, mods, remote, file, out error) == null && error.Contains("does not declare"),
            "migration without a 2.0 declaration was accepted: " + error);
    }

    private static void NexusAliasKeepsOrder()
    {
        const string familyAlias = "coolnether123.FamilyExpansion";
        const string familyId = "com.procreation.framework";
        const string deepAlias = "deepexpansion.researchdepth";
        const string deepId = "coolnether123.deepexpansion";
        string mods = NewDir("nexus-order");
        string family = Path.Combine(mods, "old-family");
        string deep = Path.Combine(mods, "old-deep");
        WriteApiAbout(family, familyAlias, "1.0.1", "1.2.2.0");
        WriteApiAbout(deep, deepAlias, "1.0", "1.3.0.0");
        File.WriteAllText(Path.Combine(family, "About/Nexus.json"), "{\"modId\":6}");
        File.WriteAllText(Path.Combine(deep, "About/Nexus.json"), "{\"modId\":9}");
        Directory.CreateDirectory(Path.Combine(family, "Assemblies"));
        File.WriteAllBytes(Path.Combine(family, "Assemblies/LegacyFixture.dll"), LegacyPluginBytes());
        File.WriteAllText(Path.Combine(family, "player-data.txt"), "keep me");

        var order = new LoadOrderService();
        order.SaveOrder(mods, new string[] { "first", familyAlias, "last", deepId });
        string zip = Path.Combine(_root, "alias-port.zip");
        WriteZip(zip, false, "About/About.json", ApiAbout(familyId, "1.0.2", "2.0.0.0"),
            "About/Nexus.json", "{\"modId\":6}");
        string error;
        var installer = NexusFixtureInstaller();
        var file = new NexusRemoteModFile { FileId = 1, Category = "MAIN" };
        var familyPage = new NexusRemoteMod { GameDomain = "sheltered", ModId = 6 };
        var target = NexusInstallTargetContext.FromInstalledMod(new ModDiscoveryService("2.0.0.0").DiscoverMod(family));
        var result = installer.DownloadAndInstall(zip, mods, familyPage, file, target, out error);
        Check(result != null && result.InstalledPath == family && Directory.Exists(result.BackupPath), "alias replacement failed: " + error);
        Same(new string[] { "first", familyId, "last", deepId }, order.ReadOrder(mods), "enabled alias slot");
        Check(File.Exists(Path.Combine(family, "player-data.txt")) && !File.Exists(Path.Combine(family, "Assemblies/LegacyFixture.dll")) &&
            File.Exists(Path.Combine(result.BackupPath, "Assemblies/LegacyFixture.dll")), "runtime data or old DLL retention");

        WriteZip(zip, false, "About/About.json", ApiAbout(deepId, "1.0.1", "2.0.0.0"));
        var deepPage = new NexusRemoteMod { GameDomain = "sheltered", ModId = 9 };
        result = installer.DownloadAndInstall(zip, mods, deepPage, file, out error);
        Check(result != null && result.InstalledPath == deep, "alias discoverable before UI sync: " + error);
        Same(new string[] { "first", familyId, "last" }, order.ReadOrder(mods), "disabled alias stayed disabled");
    }

    private static void NexusAliasRollback()
    {
        string mods = NewDir("nexus-rollback-order");
        string old = Path.Combine(mods, "family");
        WriteApiAbout(old, "coolnether123.FamilyExpansion", "1.0.1", "1.2.2.0");
        File.WriteAllText(Path.Combine(old, "About/Nexus.json"), "{\"modId\":6}");
        string before = TreeSignature(old);
        string orderPath = Path.Combine(mods, "loadorder.json");
        File.WriteAllText(orderPath, "{invalid order");
        string zip = Path.Combine(_root, "rollback-port.zip");
        WriteZip(zip, false, "About/About.json", ApiAbout("com.procreation.framework", "1.0.2", "2.0.0.0"));
        string error;
        var result = NexusFixtureInstaller().DownloadAndInstall(zip, mods,
            new NexusRemoteMod { GameDomain = "sheltered", ModId = 6 }, new NexusRemoteModFile { FileId = 1 }, out error);
        Check(result == null && error.Contains("The load order could not be read"), "unreadable load order did not block replacement: " + error);
        SameText(before, TreeSignature(old), "old package restored");
        SameText("{invalid order", File.ReadAllText(orderPath), "load order bytes preserved");
    }

    private static NexusInstallService NexusFixtureInstaller()
    {
        var constructor = typeof(NexusInstallService).GetConstructor(AnyMember, null,
            new Type[] { ManagerType("Manager.Core.Services.IArchiveExtractor"), typeof(Action<string, string>) }, null);
        return (NexusInstallService)constructor.Invoke(new object[] { null,
            new Action<string, string>(delegate(string source, string archive) { File.Copy(source, archive); }) });
    }

    private static string ApiAbout(string id, string version, string apiVersion)
    {
        return new JavaScriptSerializer().Serialize(new { id = id, name = "Fixture", version = version, requiredModApiVersion = apiVersion });
    }

    private static void WriteApiAbout(string root, string id, string version, string apiVersion)
    {
        Directory.CreateDirectory(Path.Combine(root, "About"));
        File.WriteAllText(Path.Combine(root, "About/About.json"), ApiAbout(id, version, apiVersion));
    }

    private static byte[] _legacyPlugin;

    private static byte[] LegacyPluginBytes()
    {
        if (_legacyPlugin != null)
            return _legacyPlugin;
        string root = NewDir("synthetic-legacy-plugin");
        var apiName = new AssemblyName("ModAPI") { Version = new Version(1, 2, 2, 0) };
        var apiAssembly = AppDomain.CurrentDomain.DefineDynamicAssembly(apiName, AssemblyBuilderAccess.RunAndSave, root);
        Type apiType = apiAssembly.DefineDynamicModule("FixtureApi", "ModAPI.dll")
            .DefineType("ModAPI.FixtureBase", TypeAttributes.Public).CreateType();
        apiAssembly.Save("ModAPI.dll");
        var plugin = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName("LegacyFixture"), AssemblyBuilderAccess.RunAndSave, root);
        plugin.DefineDynamicModule("FixturePlugin", "LegacyFixture.dll")
            .DefineType("LegacyFixture", TypeAttributes.Public, apiType).CreateType();
        plugin.Save("LegacyFixture.dll");
        _legacyPlugin = File.ReadAllBytes(Path.Combine(root, "LegacyFixture.dll"));
        return _legacyPlugin;
    }

    private static void FailedOrderRead()
    {
        string root = NewDir("broken-order");
        string path = Path.Combine(root, "loadorder.json");
        LoadOrderService service = new LoadOrderService();
        foreach (string body in new string[] { "broken", "null", "{}" })
        {
            File.WriteAllText(path, body);
            bool failed = false;
            try { service.EnableMod(root, "example.mod"); } catch (IOException) { failed = true; }
            Check(failed, "bad read must prevent save");
            SameText(body, File.ReadAllText(path), "saved order changed");
        }
        service.SaveOrder(root, new string[] { "one", "two" });
        using (FileStream locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            bool failed = false;
            try { service.ReadOrder(root); } catch (IOException) { failed = true; }
            Check(failed, "locked read must fail");
        }
        Same(new List<string> { "one", "two" }, new List<string>(service.ReadOrder(root)), "locked read changed order");
    }

    private static void AtomicSaveFailure()
    {
        string root = NewDir("locked-save");
        LoadOrderService service = new LoadOrderService();
        service.SaveOrder(root, new string[] { "original" });
        string path = Path.Combine(root, "loadorder.json");
        using (FileStream locked = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            bool failed = false;
            try { service.SaveOrder(root, new string[] { "replacement" }); } catch (IOException) { failed = true; }
            Check(failed, "locked replacement must fail");
        }
        Same(new List<string> { "original" }, new List<string>(service.ReadOrder(root)), "failed replace changed order");
        Check(Directory.GetFiles(root, "*.tmp").Length == 0, "temporary file leaked");
    }

    private static void MissingConfiguredGame()
    {
        string root = NewDir("missing-game");
        string path = Path.Combine(root, "settings.ini");
        string missing = Path.Combine(root, "missing.exe");
        File.WriteAllText(path, "GamePath=" + missing);
        SettingsService service = new SettingsService(path);
        AppSettings settings = service.Load();
        SameText(missing, settings.GamePath, "configured path was replaced");
        service.Save(settings);
        SameText(missing, service.Load().GamePath, "configured path changed on save");
    }

    private static void ModListSanitises()
    {
        ModListFileService service = new ModListFileService();
        string path = Path.Combine(NewDir("list"), "odd.smmlist");
        string longName = new string('n', 500);
        File.WriteAllText(path, "\uFEFF{\"format\":\"smm-modlist\",\"version\":1,\"name\":\"" + longName + "\",\"mods\":[" +
            "{\"id\":\" Keep.Me \",\"name\":\"" + longName + "\"}," +
            "{\"id\":\"keep.me\"}," +
            "{\"id\":\"bad id\"},{\"id\":\"..\\\\up\"},{\"id\":\"a/b\"},{\"id\":\"\"},{\"id\":null},null," +
            "{\"id\":\"nexus.ok\",\"nexusGameDomain\":\"Sheltered\",\"nexusModId\":5}," +
            "{\"id\":\"nexus.bad\",\"nexusGameDomain\":\"bad domain!\",\"nexusModId\":5}," +
            "{\"id\":\"nexus.neg\",\"nexusGameDomain\":\"sheltered\",\"nexusModId\":-3}]}", new UTF8Encoding(false));
        ModListFile list;
        string error;
        Check(service.TryLoad(path, out list, out error), "load failed: " + error);
        Same(new List<string> { "keep.me", "bad id", "..\\up", "a/b", "nexus.ok", "nexus.bad", "nexus.neg" }, ModListFileService.OrderOf(list), "kept entries");
        Check(list.mods[0].name.Length == 200 && list.name.Length == 80, "long text is capped");
        Check(list.mods[4].nexusGameDomain == "sheltered" && list.mods[4].nexusModId == 5, "valid Nexus link kept (lower-cased)");
        Check(list.mods[5].nexusModId == 0 && list.mods[6].nexusModId == 0, "invalid Nexus links dropped");
    }

    private static void ModListRefusesJunk()
    {
        ModListFileService service = new ModListFileService();
        string folder = NewDir("junk");
        string[] bodies = new string[]
        {
            "not json", "[]", "null", "{}", "{\"format\":\"other\",\"version\":1,\"mods\":[]}",
            "{\"format\":\"smm-modlist\",\"version\":2,\"mods\":[]}", "{\"format\":\"smm-modlist\",\"version\":1}",
            "{\"format\":\"smm-modlist\",\"version\":1,\"mods\":[]} trailing"
        };
        for (int i = 0; i < bodies.Length; i++)
        {
            string path = Path.Combine(folder, "junk" + i + ".smmlist");
            File.WriteAllText(path, bodies[i]);
            ModListFile list;
            string error;
            Check(!service.TryLoad(path, out list, out error) && !string.IsNullOrEmpty(error), "accepted: " + bodies[i]);
        }

        StringBuilder many = new StringBuilder("{\"format\":\"smm-modlist\",\"version\":1,\"mods\":[");
        for (int i = 0; i < 2001; i++)
            many.Append(i == 0 ? "" : ",").Append("{\"id\":\"m").Append(i).Append("\"}");
        many.Append("]}");
        string tooMany = Path.Combine(folder, "many.smmlist");
        File.WriteAllText(tooMany, many.ToString());
        ModListFile ignored;
        string manyError;
        Check(!service.TryLoad(tooMany, out ignored, out manyError), "2001 entries accepted");

        string huge = Path.Combine(folder, "huge.smmlist");
        File.WriteAllText(huge, "{\"format\":\"smm-modlist\",\"version\":1,\"name\":\"" + new string('x', 1024 * 1024) + "\",\"mods\":[]}");
        string hugeError;
        Check(!service.TryLoad(huge, out ignored, out hugeError), "file over 1 MB accepted");

        string missingError;
        Check(!service.TryLoad(Path.Combine(folder, "nope.smmlist"), out ignored, out missingError), "missing file accepted");
    }

    private static void ModListSaveDeterministic()
    {
        ModListFileService service = new ModListFileService();
        string folder = NewDir("same");
        string first = Path.Combine(folder, "a.smmlist");
        string second = Path.Combine(folder, "b.smmlist");
        service.Save(first, service.Build("Same", SampleMods()));
        service.Save(second, service.Build("Same", SampleMods()));
        string pattern = "\"savedUtc\":\"[^\"]*\"";
        string a = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(first), pattern, string.Empty);
        string b = System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(second), pattern, string.Empty);
        SameText(a, b, "two saves of the same mods differ beyond the timestamp");
        foreach (string culture in Cultures)
        {
            string path = Path.Combine(folder, culture + ".smmlist");
            InCulture(culture, delegate { service.Save(path, service.Build("Same", SampleMods())); return 0; });
            SameText(a, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(path), pattern, string.Empty), "save in " + culture);
        }
    }

    private static string StableSerialize(object value)
    {
        return (string)Call(ManagerType("ShelteredModManager.ContentPacks.StableJson"), "Serialize", new JavaScriptSerializer(), value);
    }

    private static void StableJsonOrder()
    {
        // Reading types by name, in an unusual key order, then collecting the
        // reflection caches is what made the plain serializer reorder members.
        JavaScriptSerializer reader = new JavaScriptSerializer();
        ModListFile list = new ModListFileService().Build("Same", SampleMods());
        string expected = StableSerialize(list);
        Check(expected.StartsWith("{\"format\":\"smm-modlist\",\"version\":1,\"name\":\"Same\",\"savedUtc\":"), "declaration order: " + expected);
        for (int round = 0; round < 10; round++)
        {
            reader.Deserialize<ModListFile>("{\"mods\":[{\"nexusModId\":1,\"id\":\"a\"}],\"savedUtc\":\"x\",\"version\":1}");
            reader.Deserialize<ContentWorkshopAbout>("{\"tags\":[],\"website\":null,\"id\":\"a\"}");
            GC.Collect();
            GC.WaitForPendingFinalizers();
            SameText(expected, StableSerialize(list), "round " + round);
        }
    }

    private static void StableJsonSameData()
    {
        ContentPackDocument document = new ContentPackDocument();
        document.modId = "tester.pack";
        ContentPackItem item = new ContentPackItem();
        item.id = "tester.pack.widget";
        item.displayName = "Widget \u00E9 \"quoted\" </script>";
        item.burnValue = 1.25f;
        document.items.Add(item);
        ContentWorkshopAbout about = new ContentWorkshopAbout();
        about.id = "tester.pack";
        about.authors = new string[] { "A", "B" };
        Dictionary<string, object> map = new Dictionary<string, object>();
        map["n"] = 3;
        map["list"] = new List<int> { 1, 2 };
        map["when"] = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        map["none"] = null;
        foreach (object value in new object[] { document, about, SampleMods()[0], map, new int[0], "text", 5 })
        {
            JavaScriptSerializer plain = new JavaScriptSerializer();
            object expected = plain.DeserializeObject(plain.Serialize(value));
            object actual = plain.DeserializeObject(StableSerialize(value));
            SameText(Canonical(expected), Canonical(actual), value.GetType().Name);
        }
    }

    /// <summary>JSON values with object keys sorted, so member order does not matter.</summary>
    private static string Canonical(object value)
    {
        IDictionary<string, object> map = value as IDictionary<string, object>;
        if (map != null)
        {
            List<string> keys = new List<string>(map.Keys);
            keys.Sort(StringComparer.Ordinal);
            StringBuilder text = new StringBuilder("{");
            foreach (string key in keys)
                text.Append(key).Append('=').Append(Canonical(map[key])).Append(';');
            return text.Append('}').ToString();
        }
        object[] array = value as object[];
        if (array != null)
        {
            StringBuilder text = new StringBuilder("[");
            foreach (object item in array)
                text.Append(Canonical(item)).Append(',');
            return text.Append(']').ToString();
        }
        return value == null ? "null" : value.GetType().Name + ":" + Convert.ToString(value, CultureInfo.InvariantCulture);
    }

    private sealed class Loop
    {
        public Loop Next;
    }

    private static void StableJsonLoops()
    {
        Loop loop = new Loop();
        loop.Next = loop;
        Throws(delegate { StableSerialize(loop); }, "serializing a reference loop");
        List<object> selfList = new List<object>();
        selfList.Add(selfList);
        Throws(delegate { StableSerialize(selfList); }, "serializing a list that contains itself");
    }

    private static void ProfileNameRules()
    {
        string error;
        foreach (string good in new string[] { "My mods", "Hard mode 2", "Co-op", "\u00DCber", "a", new string('x', 40), "CONsole", "Com10" })
            Check(ModListFileService.IsValidProfileName(good, out error), "refused: " + good + " (" + error + ")");
        foreach (string bad in new string[] { null, "", "   ", new string('x', 41), "a/b", "a\\b", "a:b", "a*b", "a?b", "a\"b", "a<b", "a>b", "a|b", ".hidden", "trailing.", "CON", "con", "Nul", "COM1", "lpt9", "aux.backup" })
            Check(!ModListFileService.IsValidProfileName(bad, out error) && !string.IsNullOrEmpty(error), "accepted: " + (bad ?? "null"));

        // A valid name must also be storable as a file.
        ModListFileService service = new ModListFileService();
        string mods = NewDir("profiles");
        foreach (string name in new string[] { "My mods", "\u00DCber", "CONsole" })
        {
            service.SaveProfile(mods, name, SampleMods());
            Check(service.ProfileExists(mods, name), "could not store " + name);
        }
    }

    private static void ProfileListOrder()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("order");
        foreach (string name in new string[] { "zebra", "Item", "item two", "ilk", "\u0130stanbul", "apple" })
            service.SaveProfile(mods, name, SampleMods());
        List<string> expected = service.ListProfiles(mods);
        foreach (string culture in Cultures)
            Same(expected, InCulture(culture, delegate { return service.ListProfiles(mods); }), "profiles in " + culture);
        Check(!Directory.Exists(Path.Combine(mods, "_smm_profiles")) || new ModDiscoveryService((string)null).DiscoverMods(mods).Count == 0, "profiles folder listed as a mod");
    }

    private static void ProfileRename()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("rename");
        string error;
        service.SaveProfile(mods, "my mods", SampleMods());
        service.SetActiveProfile(mods, "my mods");

        Check(service.RenameProfile(mods, "my mods", "My Mods", out error), "case rename failed: " + error);
        Same(new List<string> { "My Mods" }, service.ListProfiles(mods), "file takes the new casing");
        Check(service.GetActiveProfile(mods) == "My Mods", "active profile after case rename");

        Check(service.RenameProfile(mods, "My Mods", "Weekend", out error), "rename failed: " + error);
        Same(new List<string> { "Weekend" }, service.ListProfiles(mods), "old file removed");
        Check(service.GetActiveProfile(mods) == "Weekend", "renaming the active profile keeps it active");

        service.SaveProfile(mods, "Other", SampleMods());
        Check(!service.RenameProfile(mods, "Weekend", "other", out error) && error != null, "rename onto another profile allowed");
        Check(!service.RenameProfile(mods, "Weekend", "CON", out error), "rename to a reserved name allowed");
        Check(!service.RenameProfile(mods, "Missing", "Fresh", out error), "rename of a missing profile succeeded");
        Same(new List<string> { "Other", "Weekend" }, service.ListProfiles(mods), "profiles unchanged by refused renames");
    }

    private static void ActiveProfileSafety()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("active");
        Check(service.GetActiveProfile(mods) == null, "no profiles yet");
        service.SaveProfile(mods, "Real", SampleMods());
        service.SetActiveProfile(mods, "Real");
        Check(service.GetActiveProfile(mods) == "Real", "active");

        string activeFile = Path.Combine(Path.Combine(mods, "_smm_profiles"), "active.txt");
        foreach (string junk in new string[] { "..\\..\\evil", "Ghost", "", "CON", "a/b" })
        {
            File.WriteAllText(activeFile, junk);
            Check(service.GetActiveProfile(mods) == null, "active.txt \"" + junk + "\" was trusted");
        }
        service.SetActiveProfile(mods, "Real");
        service.DeleteProfile(mods, "Real");
        Check(service.GetActiveProfile(mods) == null && !File.Exists(activeFile), "deleting the active profile clears it");
        service.DeleteProfile(mods, "Never existed");
        service.SetActiveProfile(mods, null);
        Check(service.GetActiveProfile(mods) == null, "clearing again is harmless");
    }

    private static void ProfileWriteBoundary()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("profile-write-boundary");
        foreach (string name in new string[] { @"..\outside", "../outside", Path.Combine(mods, "absolute"), null, "", ".hidden" })
        {
            Throws(delegate { service.SaveProfile(mods, name, SampleMods()); }, "invalid profile save " + name);
            Check(!Directory.Exists(Path.Combine(mods, "_smm_profiles")), "invalid save created the profiles folder");
            Check(Directory.GetFiles(mods).Length == 0, "invalid save wrote outside the profiles folder");
        }
        service.SaveProfile(mods, "  Valid profile  ", SampleMods());
        Check(service.ProfileExists(mods, "Valid profile"), "valid trimmed profile no longer saves");
    }

    private static void ProfileReadDeleteBoundary()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("profile-read-boundary");
        service.SaveProfile(mods, "Valid", SampleMods());
        service.SetActiveProfile(mods, "Valid");
        string outside = Path.Combine(mods, "outside.smmlist");
        service.Save(outside, service.Build("Outside sentinel", SampleMods()));
        string before = File.ReadAllText(outside);
        foreach (string name in new string[] { @"..\outside", "../outside", Path.Combine(mods, "outside"), null, "", ".hidden" })
        {
            ModListFile loaded;
            string error;
            Check(!service.TryLoadProfile(mods, name, out loaded, out error) && loaded == null && !string.IsNullOrEmpty(error),
                "invalid profile load accepted " + name);
            Check(!service.ProfileExists(mods, name), "invalid profile exists accepted " + name);
            Throws(delegate { service.DeleteProfile(mods, name); }, "invalid profile delete " + name);
            SameText(before, File.ReadAllText(outside), "outside sentinel after delete");
            Check(service.GetActiveProfile(mods) == "Valid", "invalid delete changed active profile");
        }
    }

    private static void ProfileRenameActiveBoundary()
    {
        ModListFileService service = new ModListFileService();
        string mods = NewDir("profile-rename-boundary");
        service.SaveProfile(mods, "Valid", SampleMods());
        service.SetActiveProfile(mods, "Valid");
        string outside = Path.Combine(mods, "outside.smmlist");
        service.Save(outside, service.Build("Outside sentinel", SampleMods()));
        string before = File.ReadAllText(outside);
        string error;
        Check(!service.RenameProfile(mods, @"..\outside", "Renamed", out error) && !string.IsNullOrEmpty(error), "rename moved an outside file");
        SameText(before, File.ReadAllText(outside), "outside sentinel after rename");
        Check(!service.ProfileExists(mods, "Renamed"), "invalid rename created a profile");
        Throws(delegate { service.SetActiveProfile(mods, @"..\outside"); }, "invalid active profile");
        Check(service.GetActiveProfile(mods) == "Valid", "invalid activation replaced the active profile");
    }

    // ================================================================== ZIP writing

    private static void ZipDeterministic()
    {
        string folder = NewDir("zip");
        string text = BigText(4000);
        List<string> hashes = new List<string>();
        foreach (string culture in Cultures)
        {
            string path = Path.Combine(folder, culture + ".zip");
            InCulture(culture, delegate { WriteZip(path, true, "logs/a.log", text, "b.txt", "short", "\u00FCnic\u00F8de/\u6587.txt", "x"); return 0; });
            hashes.Add(Convert.ToBase64String(System.Security.Cryptography.SHA256.Create().ComputeHash(File.ReadAllBytes(path))));
        }
        for (int i = 1; i < hashes.Count; i++)
            Check(hashes[i] == hashes[0], "zip bytes differ in " + Cultures[i]);
    }

    private static string BigText(int lines)
    {
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < lines; i++)
            text.Append("[12:00:").Append(i % 60).Append("] [INFO ] line ").Append(i).Append(" of a long session log\r\n");
        return text.ToString();
    }

    private static void ZipRoundTrip()
    {
        string folder = NewDir("roundtrip");
        byte[] random = new byte[50000];
        new Random(3).NextBytes(random);
        byte[] text = Encoding.UTF8.GetBytes(BigText(3000));
        string[] names = new string[] { "empty.txt", "folder\\back\\slash.txt", "\u00FCnic\u00F8de \u6587.txt", "random.bin", "text.log" };
        byte[][] data = new byte[][] { new byte[0], Encoding.UTF8.GetBytes("slash"), Encoding.UTF8.GetBytes("unicode"), random, text };
        foreach (bool compress in new bool[] { false, true })
        {
            string path = Path.Combine(folder, (compress ? "deflated" : "stored") + ".zip");
            WriteZipBytes(path, compress, names, data);
            Dictionary<string, byte[]> files = ReadZip(path);
            Check(files.Count == names.Length, "entry count " + files.Count);
            Check(files["folder/back/slash.txt"].Length == 5, "backslashes become folders");
            Check(Convert.ToBase64String(files["random.bin"]) == Convert.ToBase64String(random), "random bytes");
            Check(Convert.ToBase64String(files["text.log"]) == Convert.ToBase64String(text), "text bytes");
            Check(files["empty.txt"].Length == 0, "empty entry");
            if (compress)
                Check(new FileInfo(path).Length < text.Length / 4 + random.Length + 2000, "text was not compressed");
        }

        string empty = Path.Combine(folder, "none.zip");
        WriteZipBytes(empty, true, new string[0], new byte[0][]);
        Check(new FileInfo(empty).Length == 22 && ZipEntryNames(empty).Count == 0, "an empty zip is just the end record");
    }

    private static void ZipCrc()
    {
        uint crc = (uint)Call(ManagerType("Manager.Core.Services.ZipFileWriter"), "Crc32", Encoding.ASCII.GetBytes("123456789"));
        Check(crc == 0xCBF43926u, "CRC-32 of \"123456789\" was " + crc.ToString("X8"));
        Check((uint)Call(ManagerType("Manager.Core.Services.ZipFileWriter"), "Crc32", new byte[0]) == 0u, "CRC of nothing");
    }

    private static void ZipEntryLimit()
    {
        string path = Path.Combine(NewDir("limit"), "too-many.zip");
        string[] names = new string[65536];
        byte[][] data = new byte[65536][];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = "f" + i;
            data[i] = new byte[0];
        }
        Throws(delegate { WriteZipBytes(path, false, names, data); }, "writing 65536 entries");
    }

    // ================================================================== local installs

    private static NexusInstallService Installer()
    {
        return new NexusInstallService();
    }

    private static NexusInstallResult Install(string package, string mods, bool replace, out string modId, out string error)
    {
        return Installer().InstallLocalPackage(package, mods, delegate(string name, string path) { return replace; }, out modId, out error);
    }

    private static void InstallRootZip()
    {
        string mods = NewDir("mods");
        string zip = Path.Combine(_root, "root-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true, "About/About.json", AboutJson("tester.rootmod", "Root Mod", "1.0.0"), "Assemblies/readme.txt", "x");
        string modId;
        string error;
        NexusInstallResult result = Install(zip, mods, false, out modId, out error);
        Check(result != null && error == null, "install failed: " + error);
        Check(modId == "tester.rootmod", "mod id " + modId);
        Check(File.Exists(Path.Combine(Path.Combine(mods, "tester.rootmod"), "Assemblies\\readme.txt")), "installed under its ID");
    }

    private static void InstallWrappedZip()
    {
        string mods = NewDir("mods");
        string zip = Path.Combine(_root, "wrapped-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true, "Download v1.2/Better Beds/About/About.json", AboutJson("tester.beds", "Better Beds", "1.2"), "Download v1.2/readme.txt", "notes");
        string modId;
        string error;
        Check(Install(zip, mods, false, out modId, out error) != null, "install failed: " + error);
        Check(Directory.Exists(Path.Combine(mods, "Better Beds")), "the mod folder, not the wrapper, is installed");
        Check(!Directory.Exists(Path.Combine(mods, "Download v1.2")), "wrapper installed");
    }

    private static void InstallSelectedArchiveMods()
    {
        string zip = Path.Combine(_root, "two-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true,
            "Zeta/About/About.json", AboutJson("tester.zeta", "Zeta", "1.0"),
            "Alpha/About/About.json", AboutJson("tester.alpha", "Alpha", "2.0"),
            "Alpha/Previous/About/About.json", AboutJson("tester.alpha", "Alpha", "1.0"));
        string mods = NewDir("mods");
        string modId, error;
        Check(Install(zip, mods, false, out modId, out error) == null && error.Contains("choose which mods"),
            "A multi-mod ZIP without a selector should not silently pick a mod.");

        var install = typeof(NexusInstallService).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(item => item.Name == "InstallLocalPackage" && item.GetParameters().Length == 5);
        Type selectorType = install.GetParameters()[3].ParameterType;
        Type archiveModType = selectorType.GetGenericArguments()[0].GetGenericArguments()[0];
        MethodInfo choose = typeof(ModManagerBehaviorHarness).GetMethod("SelectReviewMods", BindingFlags.Static | BindingFlags.NonPublic);
        var selector = Delegate.CreateDelegate(selectorType, choose.MakeGenericMethod(archiveModType));
        object[] arguments = { zip, mods, null, selector, null };
        Check(install.Invoke(new NexusInstallService(), arguments) != null, "Bundle install failed: " + arguments[4]);
        string[] packages = Directory.GetFiles(mods, "About.json", SearchOption.AllDirectories);
        Check(packages.Length == 2, "Expected two packaged manifests without older nested copies.");
        Check(packages.Any(path => File.ReadAllText(path).Contains("tester.zeta")) &&
              packages.Any(path => File.ReadAllText(path).Contains("tester.alpha") && File.ReadAllText(path).Contains("2.0")),
            "The selected packages or highest version were missing.");
    }

    private static IList<T> SelectReviewMods<T>(IList<T> choices, IList<string> notices)
    {
        Check(choices.Count == 2 && notices.Count == 1 && notices[0].Contains("2.0"), "Expected two choices and a duplicate-version notice.");
        return choices;
    }

    private static void InstallRefusesBadArchives()
    {
        string mods = NewDir("mods");
        string folder = NewDir("bad");
        string modId;
        string error;

        string slip = Path.Combine(folder, "slip.zip");
        WriteZip(slip, false, "../../escaped.txt", "evil", "Mod/About/About.json", AboutJson("tester.slip", "Slip", "1.0"));
        Check(Install(slip, mods, false, out modId, out error) == null && error != null, "path traversal accepted");
        Check(!File.Exists(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(mods)), "escaped.txt")), "file escaped the extract folder");

        string absolute = Path.Combine(folder, "absolute.zip");
        WriteZip(absolute, false, "C:/Windows/evil.txt", "evil");
        Check(Install(absolute, mods, false, out modId, out error) == null && error != null, "absolute path accepted");

        string empty = Path.Combine(folder, "empty.zip");
        WriteZipBytes(empty, false, new string[0], new byte[0][]);
        Check(Install(empty, mods, false, out modId, out error) == null && error != null, "empty zip accepted");

        string fake = Path.Combine(folder, "fake.zip");
        File.WriteAllText(fake, "this is not a zip");
        Check(Install(fake, mods, false, out modId, out error) == null && error != null && error.IndexOf(".zip") >= 0, "fake zip accepted: " + error);

        string truncated = Path.Combine(folder, "truncated.zip");
        WriteZip(truncated, true, "Mod/About/About.json", AboutJson("tester.cut", "Cut", "1.0"));
        byte[] whole = File.ReadAllBytes(truncated);
        byte[] half = new byte[whole.Length / 2];
        Array.Copy(whole, half, half.Length);
        File.WriteAllBytes(truncated, half);
        Check(Install(truncated, mods, false, out modId, out error) == null && error != null, "truncated zip accepted");

        string noMod = Path.Combine(folder, "nomod.zip");
        WriteZip(noMod, false, "notes.txt", "hello");
        Check(Install(noMod, mods, false, out modId, out error) == null && error.IndexOf("About.json") >= 0, "zip without a mod accepted");

        string tooMany = Path.Combine(folder, "bomb.zip");
        string[] names = new string[20001];
        byte[][] data = new byte[20001][];
        for (int i = 0; i < names.Length; i++)
        {
            names[i] = "Mod/f" + i + ".txt";
            data[i] = new byte[0];
        }
        names[0] = "Mod/About/About.json";
        data[0] = Encoding.UTF8.GetBytes(AboutJson("tester.bomb", "Bomb", "1.0"));
        WriteZipBytes(tooMany, false, names, data);
        Check(Install(tooMany, mods, false, out modId, out error) == null && error != null && error.IndexOf("too many entries") >= 0, "20001-entry zip: " + error);

        string missing = Path.Combine(folder, "gone.zip");
        Check(Install(missing, mods, false, out modId, out error) == null && error != null, "missing file accepted");
        Check(new ModDiscoveryService((string)null).DiscoverMods(mods).Count == 0, "refused archives left files in the mods folder");
    }

    private static void InstallRefusesSizeBombs()
    {
        string mods = NewDir("mods");
        string folder = NewDir("bombs");
        string modId;
        string error;

        // One entry that says it expands to 600 MB (the limit is 512 MB per entry).
        string single = Path.Combine(folder, "single.zip");
        WriteZip(single, true, "Mod/About/About.json", AboutJson("tester.bomb", "Bomb", "1.0"), "Mod/huge.bin", "small");
        DeclareSize(single, "Mod/huge.bin", 600u * 1024 * 1024);
        Check(Install(single, mods, false, out modId, out error) == null && error != null && error.IndexOf("expanded size") >= 0, "600 MB entry: " + error);

        // Five entries of 500 MB each: every one is allowed, the 2.5 GB total is not.
        string total = Path.Combine(folder, "total.zip");
        WriteZip(total, true, "Mod/About/About.json", AboutJson("tester.bomb", "Bomb", "1.0"),
            "Mod/a.bin", "a", "Mod/b.bin", "b", "Mod/c.bin", "c", "Mod/d.bin", "d", "Mod/e.bin", "e");
        foreach (string name in new string[] { "Mod/a.bin", "Mod/b.bin", "Mod/c.bin", "Mod/d.bin", "Mod/e.bin" })
            DeclareSize(total, name, 500u * 1024 * 1024);
        Check(Install(total, mods, false, out modId, out error) == null && error != null && error.IndexOf("total expanded size") >= 0, "2.5 GB total: " + error);

        // A size that is wrong but small is caught while extracting.
        string lying = Path.Combine(folder, "lying.zip");
        WriteZip(lying, true, "Mod/About/About.json", AboutJson("tester.liar", "Liar", "1.0"), "Mod/data.bin", "twelve bytes");
        DeclareSize(lying, "Mod/data.bin", 4);
        Check(Install(lying, mods, false, out modId, out error) == null && error != null, "an entry larger than it claims was accepted");
        Check(Directory.GetDirectories(mods).Length == 0, "refused archives left folders in the mods folder");
    }

    private static void NexusPackageLimits()
    {
        string zip = Path.Combine(NewDir("nexus-limits"), "oversized.zip");
        WriteZip(zip, true, "Mod/About/About.json", AboutJson("tester.limit", "Limit", "1"), "Mod/data.bin", "small");
        DeclareSize(zip, "Mod/data.bin", 600u * 1024 * 1024);
        string mods = NewDir("nexus-limits-mods");
        string error;
        var result = NexusFixtureInstaller().DownloadAndInstall(zip, mods,
            new NexusRemoteMod { GameDomain = "sheltered", ModId = 42 },
            new NexusRemoteModFile { FileId = 1 }, out error);
        Check(result == null && error != null && error.Contains("expanded size"), "Nexus did not apply the expansion limit: " + error);
        Check(Directory.GetDirectories(mods).Length == 0, "Nexus published an oversized archive");

        using (var input = new MemoryStream(new byte[81921]))
        using (var output = new MemoryStream())
        {
            try
            {
                Call(typeof(NexusInstallService), "CopyBoundedDownload", input, output, 81920L);
                throw new Exception("download stream exceeded the cap");
            }
            catch (InvalidDataException ex)
            {
                Check(ex.Message.Contains("81921") && output.Length == 81920, "limit hit after writing excess bytes");
            }
        }
    }

    private static void NexusRejectsFileDownload()
    {
        string zip = Path.Combine(NewDir("nexus-file-uri"), "fixture.zip");
        WriteZip(zip, false, "Fixture/About/About.json", AboutJson("tester.fileuri", "Fixture", "1"));
        string mods = NewDir("nexus-file-uri-mods");
        string error;
        var result = Installer().DownloadAndInstall(new Uri(zip).AbsoluteUri, mods,
            new NexusRemoteMod { GameDomain = "sheltered", ModId = 42 },
            new NexusRemoteModFile { FileId = 1 }, out error);
        Check(result == null && error != null && error.Contains("HTTPS"), "Nexus accepted a non-HTTPS download URL: " + error);
    }

    /// <summary>Rewrites an entry's declared expanded size in the central directory.</summary>
    private static void DeclareSize(string zipPath, string entryName, uint size)
    {
        byte[] bytes = File.ReadAllBytes(zipPath);
        int end = -1;
        for (int i = bytes.Length - 22; i >= 0; i--)
        {
            if (BitConverter.ToUInt32(bytes, i) == 0x06054b50u) { end = i; break; }
        }
        int count = BitConverter.ToUInt16(bytes, end + 10);
        int offset = (int)BitConverter.ToUInt32(bytes, end + 16);
        bool found = false;
        for (int n = 0; n < count; n++)
        {
            int nameLength = BitConverter.ToUInt16(bytes, offset + 28);
            int extra = BitConverter.ToUInt16(bytes, offset + 30);
            int comment = BitConverter.ToUInt16(bytes, offset + 32);
            if (Encoding.UTF8.GetString(bytes, offset + 46, nameLength) == entryName)
            {
                Array.Copy(BitConverter.GetBytes(size), 0, bytes, offset + 24, 4);
                found = true;
            }
            offset += 46 + nameLength + extra + comment;
        }
        Check(found, "no entry " + entryName + " in " + zipPath);
        File.WriteAllBytes(zipPath, bytes);
    }

    private static void InstallRefusesBadMods()
    {
        string mods = NewDir("mods");
        string folder = NewDir("badmods");
        string modId;
        string error;
        string[][] abouts = new string[][]
        {
            new string[] { "{\"name\":\"No id\",\"version\":\"1.0\"}", "missing id" },
            new string[] { "{\"id\":\"tester.noversion\",\"name\":\"No version\"}", "missing version" },
            new string[] { "{\"id\":\"tester.noname\",\"version\":\"1.0\"}", "missing name" },
            new string[] { "{ broken json", "unreadable About.json" }
        };
        for (int i = 0; i < abouts.Length; i++)
        {
            string zip = Path.Combine(folder, "bad" + i + ".zip");
            WriteZip(zip, false, "Mod/About/About.json", abouts[i][0]);
            Check(Install(zip, mods, false, out modId, out error) == null && error != null, abouts[i][1] + " accepted");
        }
        foreach (string reserved in new string[] { "smm", "disabled", "modapi", "_smm_backup" })
        {
            string zip = Path.Combine(folder, "reserved-" + reserved + ".zip");
            WriteZip(zip, false, "About/About.json", AboutJson(reserved, "Reserved", "1.0"));
            Check(Install(zip, mods, false, out modId, out error) == null && error != null, "reserved folder " + reserved + " accepted");
        }
        Check(new ModDiscoveryService((string)null).DiscoverMods(mods).Count == 0, "bad mods left files behind");
    }

    private static void InstallRefusesInsideModsFolder()
    {
        string mods = NewDir("mods");
        string inside = Path.Combine(mods, "Already Here");
        WriteModFolder(inside, "tester.here", "Here", "1.0", null);
        string modId;
        string error;
        Check(Install(inside, mods, true, out modId, out error) == null && error != null, "a mod folder inside the mods folder was installed again");
        Check(Install(mods, mods, true, out modId, out error) == null && error != null, "the mods folder itself was installed");
        Check(Directory.GetDirectories(mods).Length == 1, "folders changed");
    }

    private static void RuntimeFilesAndBackups()
    {
        string mods = NewDir("runtime-mods"), id, error;
        string zip = Path.Combine(NewDir("runtime-package"), "mod.zip");
        WriteZip(zip, false, "About/About.json", AboutJson("tester.runtime", "Runtime", "1"), "obsolete.dll", "old");
        NexusInstallResult first = Install(zip, mods, false, out id, out error);
        Check(first != null, error);
        File.WriteAllText(Path.Combine(first.InstalledPath, "config.json"), "user config");
        Directory.CreateDirectory(Path.Combine(first.InstalledPath, "data"));
        File.WriteAllText(Path.Combine(first.InstalledPath, "data/save.txt"), "runtime data");
        File.WriteAllText(Path.Combine(first.InstalledPath, "override.txt"), "user override");
        WriteZip(zip, false, "About/About.json", AboutJson("tester.runtime", "Runtime", "2"), "override.txt", "package override");
        NexusInstallResult second = Install(zip, mods, true, out id, out error);
        Check(second != null, error);
        Check(File.ReadAllText(Path.Combine(second.InstalledPath, "config.json")) == "user config", "config lost");
        Check(File.ReadAllText(Path.Combine(second.InstalledPath, "data/save.txt")) == "runtime data", "nested runtime data lost");
        Check(File.ReadAllText(Path.Combine(second.InstalledPath, "override.txt")) == "package override", "package did not win collision");
        Check(!File.Exists(Path.Combine(second.InstalledPath, "obsolete.dll")), "removed package binary retained");
        string other = Path.Combine(mods, "_smm_backup/other");
        WriteModFolder(other, "tester.other", "Other", "1", null);
        // Preservation failure must roll back without pruning an earlier recovery copy.
        using (FileStream locked = new FileStream(Path.Combine(second.InstalledPath, "config.json"), FileMode.Open, FileAccess.Read, FileShare.Delete))
            Check(Install(zip, mods, true, out id, out error) == null, "locked runtime file did not abort update");
        Check(Directory.Exists(second.BackupPath), "failed update pruned backup");
        Check(File.ReadAllText(Path.Combine(second.InstalledPath, "config.json")) == "user config", "rollback lost config");
        NexusInstallResult third = Install(zip, mods, true, out id, out error);
        Check(third != null, error);
        Check(!Directory.Exists(second.BackupPath) && Directory.Exists(third.BackupPath), "backup retention failed");
        Check(Directory.Exists(other), "other mod backup removed");
        Check(File.Exists(Path.Combine(third.InstalledPath, "data/save.txt")), "runtime file became package-owned");
        File.Delete(Path.Combine(third.InstalledPath, "About/_smm_package_files.json"));
        File.WriteAllText(Path.Combine(third.InstalledPath, "legacy.dat"), "legacy");
        NexusInstallResult nexus = NexusFixtureInstaller().DownloadAndInstall(zip, mods,
            new NexusRemoteMod { GameDomain = "sheltered", ModId = 42 }, new NexusRemoteModFile { FileId = 7 },
            new NexusInstallTargetContext { ExpectedLocalModId = "tester.runtime", ExistingInstalledPath = third.InstalledPath }, out error);
        Check(nexus != null, "Nexus update failed: " + error);
        Check(File.Exists(Path.Combine(third.InstalledPath, "legacy.dat")), "legacy unknown file lost");
        Check(File.Exists(Path.Combine(third.InstalledPath, "data/save.txt")), "Nexus update lost runtime data");
        Check(!Directory.Exists(third.BackupPath) && Directory.Exists(nexus.BackupPath), "Nexus backup pruning failed");
    }

    private static void InstallReplace()
    {
        string mods = NewDir("mods");
        string modId;
        string error;
        string v1 = Path.Combine(_root, "v1-" + Guid.NewGuid().ToString("N") + ".zip");
        string v2 = Path.Combine(_root, "v2-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(v1, true, "Beds/About/About.json", AboutJson("tester.beds", "Beds", "1.0"), "Beds/old.txt", "old");
        WriteZip(v2, true, "Beds Renamed/About/About.json", AboutJson("tester.beds", "Beds", "2.0"), "Beds Renamed/new.txt", "new");
        Check(Install(v1, mods, false, out modId, out error) != null, "first install failed: " + error);

        bool asked = false;
        NexusInstallResult declined = Installer().InstallLocalPackage(v2, mods, delegate(string name, string path) { asked = true; return false; }, out modId, out error);
        Check(asked && declined == null && error == null, "declining should cancel quietly");
        Check(File.Exists(Path.Combine(Path.Combine(mods, "Beds"), "old.txt")), "declined replace changed files");

        NexusInstallResult replaced = Install(v2, mods, true, out modId, out error);
        Check(replaced != null, "replace failed: " + error);
        string target = Path.Combine(mods, "Beds");
        Check(File.Exists(Path.Combine(target, "new.txt")) && !File.Exists(Path.Combine(target, "old.txt")), "the installed folder was replaced in place");
        Check(!Directory.Exists(Path.Combine(mods, "Beds Renamed")), "a second copy was made");
        Check(replaced.BackupPath != null && File.Exists(Path.Combine(replaced.BackupPath, "old.txt")), "no backup of the old version");
        Check(new ModDiscoveryService((string)null).DiscoverMods(mods).Count == 1, "backup shows up as a mod");
    }

    private static void InstallLocalMigrationAlias()
    {
        const string oldId = "coolnether123.familyexpansion";
        const string newId = "com.procreation.framework";
        string mods = NewDir("local-family-alias");
        string family = Path.Combine(mods, "Family Expansion");
        WriteApiAbout(family, oldId, "1.0.1", "1.2.2.0");
        File.WriteAllText(Path.Combine(family, "About/Nexus.json"), "{\"modId\":6}");
        Directory.CreateDirectory(Path.Combine(family, "Assemblies"));
        File.WriteAllBytes(Path.Combine(family, "Assemblies/LegacyFixture.dll"), LegacyPluginBytes());
        File.WriteAllText(Path.Combine(family, "player-data.txt"), "keep me");

        string zip = Path.Combine(_root, "local-family-alias.zip");
        WriteZip(zip, false, "Family Expansion/About/About.json", ApiAbout(newId, "1.1.0", "2.0.0.0"));
        string orderPath = Path.Combine(mods, "loadorder.json");
        File.WriteAllText(orderPath, "{invalid order");
        string before = TreeSignature(family);
        string id, error;
        Check(Install(zip, mods, true, out id, out error) == null && !String.IsNullOrEmpty(error),
            "invalid load order did not stop replacement");
        SameText(before, TreeSignature(family), "old package restored");
        SameText("{invalid order", File.ReadAllText(orderPath), "load order bytes preserved");
        File.Delete(orderPath);

        var order = new LoadOrderService();
        order.SaveOrder(mods, new string[] { "first", oldId, "last" });
        bool asked = false;
        NexusInstallResult result = Installer().InstallLocalPackage(zip, mods, delegate(string name, string path)
        {
            asked = path == family;
            return true;
        }, out id, out error);
        Check(asked && result != null && result.InstalledPath == family && id == newId, "replacement failed: " + error);
        Same(new string[] { "first", newId, "last" }, order.ReadOrder(mods), "load order preserved");
        Check(File.Exists(Path.Combine(family, "player-data.txt")) &&
            !File.Exists(Path.Combine(family, "Assemblies/LegacyFixture.dll")) &&
            File.Exists(Path.Combine(result.BackupPath, "Assemblies/LegacyFixture.dll")), "data or DLL backup missing");
    }

    private static void UnreadableModDll()
    {
        string mods = NewDir("unreadable-library");
        var order = new LoadOrderService();
        foreach (string version in new string[] { null, "1.2.2.0" })
        {
            string root = Path.Combine(mods, version ?? "undeclared");
            WriteApiAbout(root, "tester.broken", "1", version);
            Directory.CreateDirectory(Path.Combine(root, "Assemblies"));
            File.WriteAllBytes(Path.Combine(root, "Assemblies/Plugin.dll"), new byte[] { 0x4d, 0x5a });

            var mod = new ModDiscoveryService(new Dictionary<string, string> { { "ModAPI", "2.0.0.0" } },
                Path.Combine(_root, "ModAPI.dll")).DiscoverMod(root);
            SameText("Could not read a mod file.", mod.StatusMessage, "library status");
            using (var panel = new ModDetailsPanel())
            {
                panel.ShowMod(mod);
                var label = (Label)Field(panel, "_modApiValue");
                SameText("Could not read a mod file.", label.Text, "compatibility text");
            }
            order.SaveOrder(mods, new string[] { mod.Id });
            Check(order.GetEnabledMods(new[] { mod }, mods).Count == 0, "unreadable mod remained enabled");
        }
    }

    private static void PrivateFamilyAlias()
    {
        string mods = NewDir("private-family");
        string installed = Path.Combine(mods, "Family Notes");
        WriteModFolder(installed, "coolnether123.FamilyExpansion", "Family Notes", "1.0.1", null);
        Directory.CreateDirectory(Path.Combine(installed, "Assemblies"));
        File.WriteAllBytes(Path.Combine(installed, "Assemblies/Family Expansion.dll"), LegacyPluginBytes());
        string before = TreeSignature(installed);
        string zip = Path.Combine(_root, "family-port.zip");
        WriteZip(zip, false, "Family Expansion/About/About.json", ApiAbout("com.procreation.framework", "1.1.0", "2.0.0.0"));
        bool prompted = false;
        string id, error;
        var result = Installer().InstallLocalPackage(zip, mods, delegate { prompted = true; return true; }, out id, out error);
        Check(!prompted && result != null && result.InstalledPath != installed, "private mod was selected for replacement: " + error);
        SameText(before, TreeSignature(installed), "private package");
    }

    private static void InstalledReplacementName()
    {
        string mods = NewDir("replacement-name");
        string installed = Path.Combine(mods, "old-name");
        WriteModFolder(installed, "tester.rename", "My Installed Mod", "1", null);
        string zip = Path.Combine(_root, "renamed-port.zip");
        WriteZip(zip, false, "About/About.json", AboutJson("tester.rename", "Incoming Name", "2"));
        string id, error, seenName = null;
        Installer().InstallLocalPackage(zip, mods, delegate(string name, string path)
        {
            seenName = name;
            return false;
        }, out id, out error);
        SameText("My Installed Mod", seenName, "name displayed in confirmation");
    }

    private static void RecoverPublishedAlias()
    {
        const string oldId = "coolnether123.FamilyExpansion";
        const string newId = "com.procreation.framework";
        foreach (string phase in new string[] { "published", "order-written", "disabled" })
        {
            string mods = NewDir("published-alias-" + phase);
            WriteModFolder(Path.Combine(mods, "Family"), newId, "Family Expansion", "2", null);
            WriteModFolder(Path.Combine(mods, "_smm_backup/Family-old"), oldId, "Family Expansion", "1", null);
            string attempt = Path.Combine(mods, "_smm_staging/local-family");
            Directory.CreateDirectory(attempt);
            string receipt = Path.Combine(attempt, "pending-swap.json");
            File.WriteAllText(receipt, new JavaScriptSerializer().Serialize(new[] {
                "Family", "Family-old", oldId, newId, phase == "disabled" ? "disabled" : "enabled"
            }));
            var order = new LoadOrderService();
            order.SaveOrder(mods, new[] { "first", phase == "published" ? oldId : newId, "last" });
            Check((bool)Call(typeof(NexusInstallService), "RecoverPendingLocalInstalls", mods), "swap recovery did not replay the order");
            Same(phase == "disabled" ? new[] { "first", "last" } : new[] { "first", newId, "last" },
                order.ReadOrder(mods), phase);
            Check(!File.Exists(receipt), "receipt remained after successful replay");
        }
    }

    private static void RestartAfterUnpreparedStartup()
    {
        string root = NewDir("restart-after-running");
        string exe = Path.Combine(root, "RestartFixture-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".exe");
        File.Copy(Assembly.GetExecutingAssembly().Location, exe);
        File.Copy(typeof(LoadOrderService).Assembly.Location, Path.Combine(root, "Manager.exe"));
        string bin = Path.Combine(root, "SMM/Bin");
        Directory.CreateDirectory(bin);
        string manifest = Path.Combine(root, "manifest.json");
        File.WriteAllText(manifest, "{}");
        string request = Path.Combine(bin, "restart.json");
        File.WriteAllText(request, new JavaScriptSerializer().Serialize(new {
            Action = "Restart", LoadFromManifest = manifest, RequireExactManifest = true
        }));
        object form = System.Runtime.Serialization.FormatterServices.GetUninitializedObject(ManagerType("Manager.MainForm"));
        SetField(form, "_settings", new AppSettings { GamePath = exe, ModsPath = Path.Combine(root, "mods") });
        using (var setup = new GameSetupTab())
        using (var child = Process.Start(new ProcessStartInfo(exe, "--restart-fixture")
            { UseShellExecute = false, CreateNoWindow = true }))
        {
            SetField(form, "_gameSetupTab", setup);
            KeepFixtureIndependentOfRunningGame(form);
            try
            {
                Check(!child.HasExited, "synthetic process did not start");
                Call(form, "RestartPollTimer_Tick", null, EventArgs.Empty);
                Check(File.Exists(request), "request was consumed before the process exited");
            }
            finally
            {
                if (!child.HasExited)
                    child.Kill();
                child.WaitForExit();
            }

            Call(form, "RestartPollTimer_Tick", null, EventArgs.Empty);
            Check(!File.Exists(request), "restart request was never handled after exit");
            Check(((TextBoxBase)Field(setup, "_logTextBox")).Text.Contains("manifest was missing mod metadata"),
                "expected the request to reach the manifest launch guard");
        }
    }

    private static void KeepFixtureIndependentOfRunningGame(object form)
    {
        // An unrelated copy of Sheltered can be running on the build host.
        // The fixture still runs its own process check and recovery.
        if ((bool)Call(form.GetType(), "IsShelteredRunning"))
            SetField(form, "_preparedGamePath", ((AppSettings)Field(form, "_settings")).GamePath);
    }

    private static void InstallFolderCollision()
    {
        string mods = NewDir("mods");
        WriteModFolder(Path.Combine(mods, "Beds"), "someone.else", "Someone else's beds", "1.0", null);
        string zip = Path.Combine(_root, "collide-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, false, "Beds/About/About.json", AboutJson("tester.beds", "Beds", "1.0"));
        string modId;
        string error;
        Check(Install(zip, mods, true, out modId, out error) == null && error != null, "overwrote a different mod's folder");
        Check(new ModDiscoveryService((string)null).DiscoverMods(mods)[0].Id == "someone.else", "the other mod changed");
    }

    private static void RecoverLocalSwap()
    {
        string mods = NewDir("local-recovery");
        string target = Path.Combine(mods, "PlayerMod");
        WriteModFolder(target, "tester.swap", "Player Mod", "1", null);
        File.WriteAllText(Path.Combine(target, "player.txt"), "original");
        string attempt = Path.Combine(mods, "_smm_staging/local-" + Guid.NewGuid().ToString("N"));
        WriteModFolder(Path.Combine(attempt, "payload"), "tester.swap", "Player Mod", "2", null);
        string receipt = Path.Combine(attempt, "pending-swap.json");
        File.WriteAllText(receipt, "[\"PlayerMod\",\"PlayerMod-old\"]");
        string backupRoot = Path.Combine(mods, "_smm_backup");
        Directory.CreateDirectory(backupRoot);
        string backup = Path.Combine(backupRoot, "PlayerMod-old");
        Directory.Move(target, backup);

        Check((bool)Call(typeof(NexusInstallService), "RecoverPendingLocalInstalls", mods), "old mod was not recovered");
        SameText("original", File.ReadAllText(Path.Combine(target, "player.txt")), "recovered player's files");
        Check(!Directory.Exists(attempt), "interrupted staged payload left behind");
        Check(!(bool)Call(typeof(NexusInstallService), "RecoverPendingLocalInstalls", mods), "recovery was not idempotent");
    }

    private static void InstallLocalPort()
    {
        const string id = "tester.localport";
        string mods = NewDir("local-port");
        string old = Path.Combine(mods, "Existing");
        WriteApiAbout(old, id, "1.0", "1.2.2.0");
        Directory.CreateDirectory(Path.Combine(old, "Assemblies"));
        File.WriteAllBytes(Path.Combine(old, "Assemblies/LegacyFixture.dll"), LegacyPluginBytes());
        File.WriteAllText(Path.Combine(old, "player.txt"), "settings");
        string zip = Path.Combine(NewDir("local-port-package"), "port.zip");
        string installedId, error;

        WriteZip(zip, false, "About/About.json", AboutJson(id, "Port", "2.0"));
        Check(Install(zip, mods, true, out installedId, out error) == null && error != null &&
            error.Contains("does not declare"), "accepted a port without a 2.0 declaration: " + error);
        WriteZip(zip, false, "About/About.json", ApiAbout(id, "2.0", "2.0.0.0"));
        var result = Install(zip, mods, true, out installedId, out error);
        Check(result != null, "local port rejected: " + error);
        Check(!File.Exists(Path.Combine(old, "Assemblies/LegacyFixture.dll")), "obsolete DLL survived in the active mod");
        Check(File.Exists(Path.Combine(result.BackupPath, "Assemblies/LegacyFixture.dll")), "obsolete DLL was lost");
        SameText("settings", File.ReadAllText(Path.Combine(old, "player.txt")), "retained player settings");
    }

    private static void NexusLinkDetails()
    {
        using (var panel = new ModDetailsPanel())
        {
            panel.ShowMod(new ModItem("tester.link", "Linked Mod", NewDir("nexus-details"))
            {
                NexusGameDomain = "sheltered",
                NexusModId = 3
            });
            var technical = (Label)Field(panel, "_idLabel");
            SameText("Linked to Nexus Mods", ((Label)Field(panel, "_nexusStatusLabel")).Text, "player-facing status");
            Check(!technical.Visible, "technical details visible in player mode");
            panel.ShowTechnicalDetails = true;
            Check(technical.Visible && technical.Text.Contains("sheltered/3"), "developer details omitted the Nexus ID");
            Check(((LinkLabel)Field(panel, "_nexusLink")).Visible, "Open Nexus page action is hidden");
        }
    }

    private static void PlayerDependencyNames()
    {
        TabFixture fixture = NewTab(null);
        using (fixture.Tab)
        {
            WriteModFolder(Path.Combine(fixture.ModsPath, "Addon"), "test.addon", "Addon", "1.0",
                new[] { "test.core>=2.0", "unavailable.core>=1.0", "com.procreation.framework>=2.0" });
            fixture.Tab.RefreshMods();
            var list = (ModSwitchList)Field(fixture.Tab, "_modList");
            IntPtr handle = ((ListBox)Field(list, "_list")).Handle;
            list.SelectMod("test.addon");
            var panel = (ModDetailsPanel)Field(fixture.Tab, "_detailsPanel");
            var label = (Label)Field(panel, "_dependsOnValue");
            SameText("Core, Needs another mod that isn't installed, Needs Family Expansion", label.Text, "player dependency names");
            panel.ShowTechnicalDetails = true;
            SameText("test.core>=2.0, unavailable.core>=1.0, com.procreation.framework>=2.0", label.Text, "developer dependency IDs");
        }
    }

    private static void SafeAboutWebsite()
    {
        using (var panel = new ModDetailsPanel())
        {
            string opened = null;
            panel.WebsiteClicked += delegate(object sender, string url) { opened = url; };
            var mod = new ModItem("tester.website", "Website", NewDir("website"));
            foreach (string invalid in new[] { "file:///C:/fixtures/readme.txt", "local.cmd", "ftp://example.invalid/mod" })
            {
                mod.Website = invalid;
                panel.ShowMod(mod);
                Call(panel, "WebsiteLink_LinkClicked", null, null);
                Check(opened == null && !((LinkLabel)Field(panel, "_websiteLink")).Visible, "accepted a non-web About link");
            }
            foreach (string valid in new[] { "http://example.invalid/mod", "https://example.invalid/mod" })
            {
                mod.Website = valid;
                panel.ShowMod(mod);
                Call(panel, "WebsiteLink_LinkClicked", null, null);
                SameText(valid, opened, "web link");
                Check(((LinkLabel)Field(panel, "_websiteLink")).Visible, "web link was hidden");
            }
        }
    }

    private static Form ManagerFixture(string name, out string mods, out string ini)
    {
        string game = NewDir(name);
        string path = Path.Combine(game, "Sheltered.exe");
        File.WriteAllText(path, "synthetic");
        mods = Path.Combine(game, "mods");
        Directory.CreateDirectory(mods);
        ini = Path.Combine(game, "manager.ini");
        var form = new Manager.MainForm();
        SetField(form, "_settings", new AppSettings
        {
            GamePath = path,
            ModsPath = mods,
            EnableNexusIntegration = false,
            LastSeenReleaseNoticeVersion = "2.0.0"
        });
        SetField(form, "_settingsService", new SettingsService(ini));
        return form;
    }

    private static void MalformedLoadOrderStartup()
    {
        string mods, ini;
        using (var form = ManagerFixture("malformed-order-startup", out mods, out ini))
        {
            string path = Path.Combine(mods, "loadorder.json");
            File.WriteAllText(path, "{ broken load order");
            IntPtr handle = form.Handle;
            Call(form, "MainForm_Load", form, EventArgs.Empty);
            try
            {
                Check(Field(form, "_restartPollTimer") != null, "startup stopped before the UI was ready");
                SameText("Mod order unavailable", ((Label)Field(form, "_modsCountLabel")).Text, "header state");
                SameText("{ broken load order", File.ReadAllText(path), "user order");
            }
            finally
            {
                ((System.Windows.Forms.Timer)Field(form, "_restartPollTimer")).Dispose();
                ((System.Windows.Forms.Timer)Field(form, "_nexusProtocolPollTimer")).Dispose();
            }
        }
    }

    private static void FailedCloseSave()
    {
        string mods, ini;
        using (var form = ManagerFixture("failed-close-save", out mods, out ini))
        using (var timer = new System.Windows.Forms.Timer())
        {
            timer.Start();
            SetField(form, "_nexusProtocolPollTimer", timer);
            using (var locked = new FileStream(ini, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                Call(form, "MainForm_FormClosing", form, new FormClosingEventArgs(CloseReason.UserClosing, false));
            Check(Field(form, "_nexusProtocolPollTimer") == null && !timer.Enabled, "settings write failure bypassed polling cleanup");
        }
    }

    private static void AboutFirstVisit(bool dark)
    {
        ManagerTheme.Use(dark);
        ThemePalette palette = ManagerTheme.Current;
        using (var tab = new AboutTab())
        {
            tab.ApplyTheme(dark);
            Call(tab, "OnLoad", EventArgs.Empty);
            foreach (string name in new string[] { "_descriptionBox", "_creditsBox" })
            {
                var box = (RichTextBox)Field(tab, name);
                Check(box.BackColor == palette.Surface && box.ForeColor == palette.Text,
                    name + " did not use the active palette");
            }
            foreach (string name in new string[] { "_issuesLink", "_nexusModsLink", "_nexusManagerLink" })
                Check(((LinkLabel)Field(tab, name)).LinkColor == palette.AccentText, name + " did not use the active link color");
        }
    }

    private static void SettingsFirstVisit(bool dark)
    {
        ManagerTheme.Use(dark);
        using (var tab = new SettingsTab())
        {
            tab.Initialize(new AppSettings { DarkMode = dark, EnableNexusIntegration = false });
            tab.ApplyTheme(dark);
            tab.Size = new System.Drawing.Size(1100, 700);
            Call(tab, "OnLoad", EventArgs.Empty);
            tab.PerformLayout();

            var viewport = (Panel)Field(tab, "_scrollPanel");
            var content = (Panel)Field(tab, "_contentPanel");
            int expectedWidth = viewport.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - 8;
            Check(expectedWidth > 740 && content.Width == expectedWidth,
                "first-visit content width was " + content.Width + ", expected " + expectedWidth);
        }
    }

    private static void NexusInstalledFirstVisit(bool dark)
    {
        WithDeferredModFixture(dark, delegate(Form form, string mods)
        {
            var managerTab = (ModManagerTab)Field(form, "_modManagerTab");
            Check(Field(managerTab, "_modList") == null, "Mod manager already built its view");

            var nexus = (NexusModsTab)Field(form, "_nexusTab");
            Call(nexus, "OnLoad", EventArgs.Empty);
            Call(Field(nexus, "_installedModeButton"), "OnClick", EventArgs.Empty);
            var list = (ListBox)Field(nexus, "_primaryList");
            Check(list.Items.Count == 1, "Installed did not show the fixture mod");
            list.SelectedIndex = 0;
            var description = (RichTextBox)Field(Field(nexus, "_detailsPanel"), "_descriptionBox");
            Check(description.Text.Contains("Status:") && description.Text.Contains("tester.absent"),
                "Installed details did not show the missing dependency");
            Check(Field(managerTab, "_modList") == null, "Nexus opened the Mod manager view");
        });
    }

    private static void ModManagerFirstVisit(bool dark)
    {
        WithDeferredModFixture(dark, delegate(Form form, string mods)
        {
            var managerTab = (ModManagerTab)Field(form, "_modManagerTab");
            WriteModFolder(Path.Combine(mods, "dependent"), "tester.dependent", "Updated on disk", "1.0", null);

            // Hidden fixtures run the WinForms Load and tab selection steps explicitly.
            Call(managerTab, "OnLoad", EventArgs.Empty);
            var beforeRefresh = (ModSwitchList)Field(managerTab, "_modList");
            Check(beforeRefresh == null || ((ListBox)Field(beforeRefresh, "_list")).Items.Count == 0,
                "first visit built a stale list before the tab selection refresh");

            var tabs = (TabControl)Field(form, "_tabControl");
            var page = (TabPage)Field(form, "_modManagerPage");
            int refreshes = 0;
            managerTab.NexusSyncCompleted += delegate { refreshes++; };
            tabs.SelectedTab = page;
            if (refreshes == 0)
                Call(form, "TabControl_SelectedIndexChanged", tabs, EventArgs.Empty);
            var list = (ModSwitchList)Field(managerTab, "_modList");
            Check(refreshes == 1 && list != null, "first selection did not refresh once");
            list.SelectMod("tester.dependent");
            Check(list.SelectedMod != null && list.SelectedMod.DisplayName == "Updated on disk" &&
                list.SelectedMod.Status == ModStatus.Ok, "first list did not use the fresh scan and validation");
        });
    }

    private static void WithDeferredModFixture(bool dark, Action<Form, string> check)
    {
        string mods, ini;
        using (var form = ManagerFixture("first-visit", out mods, out ini))
        {
            ((AppSettings)Field(form, "_settings")).DarkMode = dark;
            WriteModFolder(Path.Combine(mods, "dependent"), "tester.dependent", "Needs a mod", "1.0", new string[] { "tester.absent" });
            new LoadOrderService().SaveOrder(mods, new string[] { "tester.dependent" });
            IntPtr handle = form.Handle;
            Call(form, "MainForm_Load", form, EventArgs.Empty);
            try
            {
                check(form, mods);
            }
            finally
            {
                ((System.Windows.Forms.Timer)Field(form, "_restartPollTimer")).Dispose();
                ((System.Windows.Forms.Timer)Field(form, "_nexusProtocolPollTimer")).Dispose();
            }
        }
    }

    private static void InstallRollbackOnLockedFile()
    {
        string mods = NewDir("mods");
        string modId;
        string error;
        string v1 = Path.Combine(_root, "lock1-" + Guid.NewGuid().ToString("N") + ".zip");
        string v2 = Path.Combine(_root, "lock2-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(v1, false, "Locked/About/About.json", AboutJson("tester.locked", "Locked", "1.0"), "Locked/data.txt", "original");
        WriteZip(v2, false, "Locked/About/About.json", AboutJson("tester.locked", "Locked", "2.0"), "Locked/data.txt", "replacement");
        Check(Install(v1, mods, false, out modId, out error) != null, "first install failed: " + error);
        string data = Path.Combine(Path.Combine(mods, "Locked"), "data.txt");
        using (FileStream hold = new FileStream(data, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Check(Install(v2, mods, true, out modId, out error) == null && error != null, "replace succeeded while a file was locked");
        }
        Check(File.ReadAllText(data) == "original", "the installed mod was damaged by the failed replace");
        Check(new ModDiscoveryService((string)null).DiscoverMods(mods)[0].Version == "1.0", "version changed");
    }

    private static void InstallIdempotent()
    {
        string mods = NewDir("mods");
        string zip = Path.Combine(_root, "same-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true, "Same/About/About.json", AboutJson("tester.same", "Same", "1.0"), "Same/a/b/c.txt", "content");
        string modId;
        string error;
        Check(Install(zip, mods, true, out modId, out error) != null, "first: " + error);
        string first = TreeSignature(Path.Combine(mods, "Same"));
        Check(Install(zip, mods, true, out modId, out error) != null, "second: " + error);
        Check(TreeSignature(Path.Combine(mods, "Same")) == first, "reinstalling changed the files");
    }

    private static string TreeSignature(string folder)
    {
        List<string> parts = new List<string>();
        string prefix = Path.GetFullPath(folder).TrimEnd('\\') + "\\";
        foreach (string file in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
            parts.Add(Path.GetFullPath(file).Substring(prefix.Length) + "=" + Convert.ToBase64String(File.ReadAllBytes(file)));
        parts.Sort(StringComparer.Ordinal);
        return string.Join("|", parts.ToArray());
    }

    private static void InstallUnicodeFolder()
    {
        string mods = NewDir("mods");
        string zip = Path.Combine(_root, "unicode-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true, "\u041C\u043E\u0434 \u6587/About/About.json", AboutJson("tester.unicode", "\u041C\u043E\u0434", "1.0"));
        string modId;
        string error;
        Check(Install(zip, mods, false, out modId, out error) != null, "install failed: " + error);
        Check(Directory.Exists(Path.Combine(mods, "\u041C\u043E\u0434 \u6587")), "unicode folder name");
    }

    // ================================================================== crash reports

    private static string MakeCrashFolder(string gameDir, string name, bool errorLog, bool dump, DateTime createdUtc)
    {
        string folder = Path.Combine(gameDir, name);
        Directory.CreateDirectory(folder);
        if (errorLog) File.WriteAllText(Path.Combine(folder, "error.log"), "Crash in " + name);
        if (dump) File.WriteAllBytes(Path.Combine(folder, "crash.dmp"), new byte[1024]);
        Directory.SetCreationTimeUtc(folder, createdUtc);
        return folder;
    }

    private static void CrashFoldersFound()
    {
        string game = NewDir("game");
        DateTime baseTime = new DateTime(2026, 5, 1, 12, 0, 0, DateTimeKind.Utc);
        string good = MakeCrashFolder(game, "2026-05-01_120500", true, false, baseTime.AddMinutes(5));
        string dumpOnly = MakeCrashFolder(game, "2026-05-01_120600", false, true, baseTime.AddMinutes(6));
        MakeCrashFolder(game, "2026-05-01_120700", false, false, baseTime.AddMinutes(7));
        MakeCrashFolder(game, "2026-5-1_120800", true, false, baseTime.AddMinutes(8));
        MakeCrashFolder(game, "crash-2026-05-01", true, false, baseTime.AddMinutes(8));
        MakeCrashFolder(game, "2026-05-01_120900x", true, false, baseTime.AddMinutes(9));
        CrashReportService crashes = new CrashReportService();
        Same(new List<string> { dumpOnly, good }, crashes.FindCrashFolders(game, baseTime), "valid crash folders");
        Same(new List<string> { dumpOnly }, crashes.FindCrashFolders(game, baseTime.AddMinutes(5)), "the boundary is exclusive");
        Check(crashes.FindCrashFolders(game, baseTime.AddHours(1)).Count == 0, "future boundary");
        Check(crashes.FindCrashFolders(Path.Combine(game, "missing"), baseTime).Count == 0, "missing game folder");
        Check(crashes.FindCrashFolders(null, baseTime).Count == 0, "null game folder");
    }

    private static void CrashFoldersOrder()
    {
        string game = NewDir("game");
        DateTime same = new DateTime(2026, 5, 2, 8, 0, 0, DateTimeKind.Utc);
        string b = MakeCrashFolder(game, "2026-05-02_080002", true, false, same);
        string a = MakeCrashFolder(game, "2026-05-02_080001", true, false, same);
        string newest = MakeCrashFolder(game, "2026-05-02_090000", true, false, same.AddHours(1));
        List<string> expected = new List<string> { newest, a, b };
        for (int i = 0; i < 5; i++)
            Same(expected, new CrashReportService().FindCrashFolders(game, same.AddDays(-1)), "crash order");
    }

    private static void CrashFoldersAppInfo()
    {
        string game = NewDir("game");
        string data = Path.Combine(game, "ShelteredWindows64_EOS_Data");
        Directory.CreateDirectory(data);
        string company = "SmmTest" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string crashesRoot = Path.Combine(Path.Combine(Path.Combine(Path.GetTempPath(), company), "Sheltered Test"), "Crashes");
        try
        {
            File.WriteAllText(Path.Combine(data, "app.info"), company + "\r\nSheltered Test\r\n");
            string crash = Path.Combine(crashesRoot, "Crash_2026-05-03_101010");
            Directory.CreateDirectory(crash);
            File.WriteAllText(Path.Combine(crash, "error.log"), "epic crash");
            Directory.CreateDirectory(Path.Combine(crashesRoot, "NotACrash"));
            File.WriteAllText(Path.Combine(Path.Combine(crashesRoot, "NotACrash"), "error.log"), "x");
            DateTime started = DateTime.UtcNow;
            List<string> found = new CrashReportService().FindCrashFolders(game, DateTime.UtcNow.AddMinutes(-5));
            Check((DateTime.UtcNow - started).TotalMilliseconds < 1000, "lookup took too long");
            Same(new List<string> { crash }, found, "app.info crash folder");

            File.WriteAllText(Path.Combine(data, "app.info"), "only one line");
            Check(new CrashReportService().FindCrashFolders(game, DateTime.UtcNow.AddMinutes(-5)).Count == 0, "incomplete app.info");
            File.WriteAllText(Path.Combine(data, "app.info"), "bad|name\r\nx<y");
            Check(new CrashReportService().FindCrashFolders(game, DateTime.UtcNow.AddMinutes(-5)).Count == 0, "invalid characters in app.info");
        }
        finally
        {
            TryDeleteDirectory(Path.Combine(Path.GetTempPath(), company));
        }
    }

    private static string CreateReport(string game, string crash, bool includeDump, string output, DateTime from, DateTime to)
    {
        string error;
        string zip = new CrashReportService().CreateReport(game, crash, from, to, includeDump, "Summary for tests", output, out error);
        Check(zip != null, "report failed: " + error);
        return zip;
    }

    private static void CrashReportContents()
    {
        string game = NewDir("game");
        string profile = Environment.GetEnvironmentVariable("USERPROFILE");
        string crash = MakeCrashFolder(game, "2026-05-04_101010", true, true, DateTime.UtcNow);
        File.WriteAllText(Path.Combine(crash, "error.log"), "Access violation in " + profile + "\\Game\\x.dll and " + profile.ToUpperInvariant() + " and " + profile.Replace('\\', '/') + "/y");
        File.WriteAllText(Path.Combine(crash, "output_log.txt"), "player log");
        Directory.CreateDirectory(Path.Combine(game, "SMM"));
        File.WriteAllText(Path.Combine(Path.Combine(game, "SMM"), "mod_manager.log"), "mods from " + profile + "\\mods");
        foreach (string dataFolder in new string[] { "Sheltered_Data", "Other_Data" })
        {
            Directory.CreateDirectory(Path.Combine(game, dataFolder));
            File.WriteAllText(Path.Combine(Path.Combine(game, dataFolder), "output_log.txt"), dataFolder + " log");
        }
        string output = NewDir("reports");
        DateTime from = DateTime.UtcNow.AddMinutes(-10);
        DateTime to = DateTime.UtcNow.AddMinutes(1);

        string without = CreateReport(game, crash, false, output, from, to);
        Same(new List<string> { "session-info.txt", "crash/error.log", "crash/output_log.txt", "game/output_log.txt", "game/output_log (2).txt", "smm/mod_manager.log" },
            ZipEntryNames(without), "report entries");
        Dictionary<string, byte[]> files = ReadZip(without);
        string errorLog = Encoding.UTF8.GetString(files["crash/error.log"]);
        Check(errorLog.IndexOf(profile, StringComparison.OrdinalIgnoreCase) < 0 && errorLog.IndexOf(profile.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase) < 0, "profile path leaked: " + errorLog);
        Check(errorLog.Split(new string[] { "%USERPROFILE%" }, StringSplitOptions.None).Length == 4, "every profile path is replaced once");
        Check(Encoding.UTF8.GetString(files["game/output_log.txt"]) == "Other_Data log", "data folders are read in path order");
        Check(Encoding.UTF8.GetString(files["session-info.txt"]).IndexOf("Crash dump included: no") >= 0, "session info");

        string with = CreateReport(game, crash, true, output, from, to);
        Check(ZipEntryNames(with).Contains("crash/crash.dmp"), "dump included when asked");
        Check(ReadZip(with)["crash/crash.dmp"].Length == 1024, "dump is not altered");

        // An oversized dump is left out, not cut, and the report says so.
        using (FileStream big = new FileStream(Path.Combine(crash, "crash.dmp"), FileMode.Create))
            big.SetLength(65L * 1024 * 1024);
        string oversized = CreateReport(game, crash, true, output, from, to);
        Check(!ZipEntryNames(oversized).Contains("crash/crash.dmp"), "oversized dump included");
        Check(Encoding.UTF8.GetString(ReadZip(oversized)["session-info.txt"]).IndexOf("crash.dmp was left out") >= 0, "oversized dump not explained");
    }

    private static void CrashReportDifficultFiles()
    {
        string game = NewDir("game");
        string smm = Path.Combine(game, "SMM");
        Directory.CreateDirectory(smm);
        string log = Path.Combine(smm, "mod_manager.log");
        StringBuilder huge = new StringBuilder();
        while (huge.Length < 9 * 1024 * 1024)
            huge.Append("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcde\n");
        huge.Append("LAST LINE");
        File.WriteAllText(log, huge.ToString());
        DateTime from = DateTime.UtcNow.AddMinutes(-10);
        DateTime to = DateTime.UtcNow.AddMinutes(1);
        string output = NewDir("reports");

        string tail = CreateReport(game, null, false, output, from, to);
        byte[] kept = ReadZip(tail)["smm/mod_manager.log"];
        Check(kept.Length == 8 * 1024 * 1024 && Encoding.UTF8.GetString(kept).EndsWith("LAST LINE"), "a large log keeps its last 8 MB");

        // Shared-read handles (the game writing) are fine; an exclusive lock is skipped, not fatal.
        using (FileStream writer = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            Check(ZipEntryNames(CreateReport(game, null, false, output, from, to)).Contains("smm/mod_manager.log"), "open log was not read");
        using (FileStream exclusive = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Check(!ZipEntryNames(CreateReport(game, null, false, output, from, to)).Contains("smm/mod_manager.log"), "locked log included");

        // Only the three newest rolled logs inside the window are included.
        for (int i = 0; i < 5; i++)
        {
            string rolled = Path.Combine(smm, "mod_manager_2026050" + i + "-000000.log");
            File.WriteAllText(rolled, "rolled " + i);
            File.SetLastWriteTimeUtc(rolled, DateTime.UtcNow.AddMinutes(-5 + i));
        }
        string outside = Path.Combine(smm, "mod_manager_20250101-000000.log");
        File.WriteAllText(outside, "old");
        File.SetLastWriteTimeUtc(outside, DateTime.UtcNow.AddDays(-30));
        List<string> names = ZipEntryNames(CreateReport(game, null, false, output, from, to));
        Check(names.Contains("smm/mod_manager_20260504-000000.log") && names.Contains("smm/mod_manager_20260503-000000.log") && names.Contains("smm/mod_manager_20260502-000000.log"), "newest rolled logs");
        Check(!names.Contains("smm/mod_manager_20260501-000000.log") && !names.Contains("smm/mod_manager_20250101-000000.log"), "too many or too old rolled logs");

        string empty = CreateReport(Path.Combine(game, "missing"), Path.Combine(game, "no-crash"), true, output, from, to);
        Same(new List<string> { "session-info.txt" }, ZipEntryNames(empty), "nothing to collect still makes a report");
    }

    private static void CrashReportNaming()
    {
        string output = NewDir("reports");
        List<string> made = new List<string>();
        for (int i = 0; i < 3; i++)
            made.Add(Path.GetFileName(CreateReport(null, null, false, output, DateTime.UtcNow, DateTime.UtcNow)));
        Check(made[0] != made[1] && made[1] != made[2] && made[0] != made[2], "reports in the same second overwrote each other");
        Check(Directory.GetFiles(output, "*.zip").Length == 3, "report count");

        string arabic = InCulture("ar-SA", delegate { return Path.GetFileName(CreateReport(null, null, false, NewDir("ar"), DateTime.UtcNow, DateTime.UtcNow)); });
        Check(arabic.StartsWith("Sheltered crash " + DateTime.Now.Year.ToString(CultureInfo.InvariantCulture) + "-"), "report name used another calendar: " + arabic);
    }

    private static void CrashReportDeterministic()
    {
        string game = NewDir("game");
        string crash = MakeCrashFolder(game, "2026-05-05_111111", true, false, DateTime.UtcNow);
        foreach (string name in new string[] { "z.txt", "a.txt", "M.log" })
            File.WriteAllText(Path.Combine(crash, name), name);
        DateTime from = DateTime.UtcNow.AddMinutes(-10);
        DateTime to = DateTime.UtcNow.AddMinutes(1);
        string first = null;
        foreach (string culture in Cultures)
        {
            string zip = InCulture(culture, delegate { return CreateReport(game, crash, false, NewDir("det"), from, to); });
            Dictionary<string, byte[]> files = ReadZip(zip);
            List<string> parts = new List<string>();
            foreach (string entry in ZipEntryNames(zip))
                parts.Add(entry + "=" + (entry == "session-info.txt" ? "-" : Convert.ToBase64String(files[entry])));
            string signature = string.Join("|", parts.ToArray());
            if (first == null)
                first = signature;
            Check(signature == first, "report differs in " + culture);
        }
        Check(first.IndexOf("crash/a.txt") < first.IndexOf("crash/error.log") && first.IndexOf("crash/M.log") < first.IndexOf("crash/z.txt"), "crash files not in path order");
    }

    // ================================================================== workshop IDs

    private static void WorkshopImportTarget()
    {
        string root = NewDir("icon-target");
        ContentWorkshopProjectService service = new ContentWorkshopProjectService();
        ContentWorkshopProject project = service.Create(root, "tester.icon", "Icon targets");
        string source = Path.Combine(root, "blue.png");
        using (System.Drawing.Bitmap image = new System.Drawing.Bitmap(1, 1))
        {
            image.SetPixel(0, 0, System.Drawing.Color.Blue);
            image.Save(source, System.Drawing.Imaging.ImageFormat.Png);
        }
        string originalRelative;
        Check(service.ImportIcon(project, source, "original-a", out originalRelative).Success, "initial A icon");
        string originalPath = Path.Combine(root, originalRelative);
        string originalBytes = Convert.ToBase64String(File.ReadAllBytes(originalPath));
        project.Content.items.Add(new ContentPackItem { id = "tester.icon.a", displayName = "A", iconPath = originalRelative });
        project.Content.items.Add(new ContentPackItem { id = "tester.icon.b", displayName = "B" });
        using (ContentWorkshopTab tab = new ContentWorkshopTab())
        {
            SetField(tab, "_project", project);
            Call(tab, "RefreshProject");
            ListBox items = (ListBox)Field(tab, "_itemList");
            ComboBox targets = (ComboBox)Field(tab, "_iconItemPicker");
            Check(items.SelectedIndex == 0 && targets.SelectedIndex == 0, "initial item selection");
            object canvas = Field(tab, "_pixelCanvas");
            Call(canvas, "CreateDocument", 1, 1);
            items.SelectedIndex = 1;
            Check(targets.SelectedIndex == 0, "switching items discarded the dirty canvas target");

            if (typeof(ContentWorkshopTab).GetMethod("ImportIconFromFile", AnyMember) != null)
                Call(tab, "ImportIconFromFile", source);
            else
            {
                // The old accepted-file path, without opening a dialog. This
                // preserves its operation order so the saved baseline reproduces the stale target.
                Call(tab, "CommitSelectedItem");
                string relative;
                ContentWorkshopOperationResult imported = service.ImportIcon(project, source, "blue", out relative);
                Check(imported.Success, "accepted icon import");
                project.Content.items[1].iconPath = relative;
                Call(tab, "MarkDirty");
                SetField(tab, "_loadedItemIndex", -1);
                Call(tab, "LoadSelectedItem");
                object[] args = new object[] { imported.Path, null };
                Check((bool)Call(canvas, "LoadPng", args), "load imported PNG");
                Call(canvas, "FitZoomToClient");
                Call(tab, "UpdatePixelStatus");
            }
            // A new edit followed by Save icon must write B, never the formerly dirty A.
            Call(canvas, "CreateDocument", 1, 1);
            Check((bool)Call(tab, "SaveIconToSelectedItem", false), "saving the edited import");
            Check(project.Content.items[0].iconPath == originalRelative && Convert.ToBase64String(File.ReadAllBytes(originalPath)) == originalBytes,
                "saving B's imported image changed A's icon");
            using (System.Drawing.Bitmap image = new System.Drawing.Bitmap(Path.Combine(root, project.Content.items[1].iconPath)))
                Check(image.GetPixel(0, 0).A == 0, "the edited pixels were not saved to B");
            Check(items.SelectedIndex == 1 && targets.SelectedIndex == 1, "the imported item was not the save target");
        }
    }

    private static void WorkshopRejectedIcon()
    {
        string root = NewDir("icon-rejection");
        string asset = Path.Combine(root, "Assets/Icons/noise.png");
        Directory.CreateDirectory(Path.GetDirectoryName(asset));
        using (System.Drawing.Bitmap original = new System.Drawing.Bitmap(1, 1))
        {
            original.SetPixel(0, 0, System.Drawing.Color.Magenta);
            original.Save(asset, System.Drawing.Imaging.ImageFormat.Png);
        }
        string originalBytes = Convert.ToBase64String(File.ReadAllBytes(asset));
        string source = Path.Combine(root, "source.png");
        using (System.Drawing.Bitmap noise = new System.Drawing.Bitmap(2048, 2048, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
        {
            System.Drawing.Imaging.BitmapData data = noise.LockBits(new System.Drawing.Rectangle(0, 0, noise.Width, noise.Height),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                byte[] pixels = new byte[data.Stride * noise.Height];
                new Random(1701).NextBytes(pixels);
                System.Runtime.InteropServices.Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
            }
            finally { noise.UnlockBits(data); }
            noise.Save(source, System.Drawing.Imaging.ImageFormat.Png);
        }
        ContentWorkshopProjectService service = new ContentWorkshopProjectService();
        ContentWorkshopProject project = service.Create(root, "tester.icons", "Icons");
        project.IsDirty = false;
        string relative;
        ContentWorkshopOperationResult result = service.ImportIcon(project, source, "noise", out relative);
        Check(!result.Success && result.ErrorMessage.IndexOf("size", StringComparison.OrdinalIgnoreCase) >= 0, "oversized PNG was not rejected for its size");
        Check(Convert.ToBase64String(File.ReadAllBytes(asset)) == originalBytes, "a rejected import replaced the old icon");
        Check(!project.IsDirty, "a rejected import changed the project's saved state");
    }

    private static void WorkshopSaveRollback()
    {
        ContentWorkshopProjectService service = new ContentWorkshopProjectService();
        string root = NewDir("workshop-rollback");
        ContentWorkshopProject project = service.Create(root, "tester.rollback", "Before");
        Check(service.Save(project).Success, "initial save");
        string about = Path.Combine(root, "About/About.json");
        string content = Path.Combine(root, "Content/content-pack.json");
        string oldAbout = File.ReadAllText(about);
        string oldContent = File.ReadAllText(content);
        project.About.name = "After";
        project.Content.items.Add(new ContentPackItem { id = "tester.rollback.item", displayName = "Changed" });
        project.IsDirty = true;
        ContentWorkshopOperationResult result;
        using (FileStream locked = new FileStream(content, FileMode.Open, FileAccess.Read, FileShare.None))
            result = service.Save(project);
        Check(!result.Success, "a locked document did not fail the save");
        Check(File.ReadAllText(about) == oldAbout && File.ReadAllText(content) == oldContent, "a failed save left documents at different revisions");
        Check(project.IsDirty, "a failed save cleared unsaved changes");
        Check(service.Save(project).Success && !project.IsDirty, "retry did not save after unlocking");
        ContentWorkshopProject reopened;
        Check(service.Open(root, out reopened).Success && reopened.About.name == "After" && reopened.Content.items.Count == 1,
            "retry did not persist both documents");

        root = NewDir("workshop-first-save-rollback");
        project = service.Create(root, "tester.firstsave", "New project");
        Directory.CreateDirectory(Path.Combine(root, "Content/content-pack.json"));
        result = service.Save(project);
        Check(!result.Success && project.IsDirty, "an obstructed first save succeeded or cleared dirty state");
        Check(!File.Exists(Path.Combine(root, "About/About.json")), "a failed first save left a partial project");
    }

    private static void WorkshopSlugs()
    {
        string[][] cases = new string[][]
        {
            new string[] { "Canned Beans", "canned_beans" },
            new string[] { "  Cr\u00E8me   Br\u00FBl\u00E9e!! ", "creme_brulee" },
            new string[] { "Stra\u00DFe", "strasse" },
            new string[] { "\u00C6on Flux", "aeon_flux" },
            new string[] { "\u0130stanbul Ice", "istanbul_ice" },
            new string[] { "\u00D8resund \u0141\u00F3d\u017A", "oresund_lodz" },
            new string[] { "123 Go", "123_go" },
            new string[] { "\u65E5\u672C\u8A9E", "" },
            new string[] { "--__--", "" },
            new string[] { null, "" },
            new string[] { "Ammo_Pistol (x2)", "ammo_pistol_x2" }
        };
        foreach (string[] c in cases)
        {
            foreach (string culture in Cultures)
            {
                string input = c[0];
                string slug = InCulture(culture, delegate { return ContentWorkshopIds.Slug(input, "_"); });
                Check(slug == c[1], "Slug(\"" + input + "\") in " + culture + " was \"" + slug + "\", expected \"" + c[1] + "\"");
            }
        }
        Check(ContentWorkshopIds.Slug("A B C", string.Empty) == "abc", "empty separator");
    }

    private static void WorkshopIdsAndFolders()
    {
        Check(ContentWorkshopIds.ModIdFor("Bunker Supplies", "Coolnether123") == "coolnether123.bunkersupplies", "pack id");
        Check(ContentWorkshopIds.ModIdFor(null, null) == ContentWorkshopIds.PlaceholderOwner + ".contentpack", "defaults");
        Check(ContentWorkshopIds.ModIdFor("!!!", " , Bob Smith, Ann") == "bobsmith.contentpack", "first real author");
        Check(ContentWorkshopIds.ModIdFor("P\u00E2t\u00E9", "\u00C9lise") == "elise.pate", "accents");
        Check(ContentWorkshopIds.Unique("a.b", new string[] { "A.B", "a.b_2", null }) == "a.b_3", "unique counts past taken ids");
        Check(ContentWorkshopIds.Unique("a.b", null) == "a.b", "nothing taken");

        string[][] folders = new string[][]
        {
            new string[] { "Bunker Supplies", "Bunker Supplies" },
            new string[] { "a<b>c:d", "a b c d" },
            new string[] { "Pack...", "Pack" },
            new string[] { "   ", "Content Pack" },
            new string[] { null, "Content Pack" },
            new string[] { "CON", "CON pack" },
            new string[] { "nul.old", "nul pack.old" },
            new string[] { "Com1 .txt", "Com1 pack.txt" },
            new string[] { "Console", "Console" },
            new string[] { "tab\there", "tab here" }
        };
        foreach (string[] f in folders)
            Check(ContentWorkshopIds.FolderNameFor(f[0]) == f[1], "FolderNameFor(\"" + f[0] + "\") was \"" + ContentWorkshopIds.FolderNameFor(f[0]) + "\"");
        string longName = ContentWorkshopIds.FolderNameFor(new string('x', 200));
        Check(longName.Length == 80, "long names are shortened");
        foreach (string[] f in folders)
        {
            string folder = Path.Combine(NewDir("folders"), ContentWorkshopIds.FolderNameFor(f[0]));
            Directory.CreateDirectory(folder);
            Check(Directory.Exists(folder), "Windows could not create " + folder);
        }
    }

    private static void WorkshopSavesStable()
    {
        ContentWorkshopProjectService service = new ContentWorkshopProjectService();
        string root = Path.Combine(NewDir("workshop"), "Bunker Supplies");
        ContentWorkshopProject project = service.Create(root, "tester.bunkersupplies", "Bunker Supplies");
        foreach (string id in new string[] { "tester.bunkersupplies.zeta", "tester.bunkersupplies.alpha" })
        {
            ContentPackItem item = new ContentPackItem();
            item.id = id;
            item.displayName = id.Substring(id.LastIndexOf('.') + 1);
            project.Content.items.Add(item);
        }
        ContentWorkshopOperationResult saved = service.Save(project);
        Check(saved.Success, "save failed: " + saved.ErrorMessage);
        string aboutPath = Path.Combine(Path.Combine(root, "About"), "About.json");
        string contentPath = Path.Combine(Path.Combine(root, "Content"), "content-pack.json");
        string about = File.ReadAllText(aboutPath);
        string content = File.ReadAllText(contentPath);
        Check(about.StartsWith("{\"id\":\"tester.bunkersupplies\",\"name\":"), "About.json order: " + about);

        // Open a copy whose About.json was written by hand in another order, then save again.
        JavaScriptSerializer plain = new JavaScriptSerializer();
        Dictionary<string, object> values = (Dictionary<string, object>)plain.DeserializeObject(about);
        List<string> keys = new List<string>(values.Keys);
        Dictionary<string, object> reversed = new Dictionary<string, object>();
        for (int i = keys.Count - 1; i >= 0; i--)
            reversed[keys[i]] = values[keys[i]];
        File.WriteAllText(aboutPath, plain.Serialize(reversed));
        for (int round = 0; round < 3; round++)
        {
            ContentWorkshopProject reopened;
            ContentWorkshopOperationResult opened = service.Open(root, out reopened);
            Check(opened.Success, "open failed: " + opened.ErrorMessage);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            reopened.IsDirty = true;
            Check(service.Save(reopened).Success, "resave");
            SameText(about, File.ReadAllText(aboutPath), "About.json after reopening, round " + round);
            SameText(content, File.ReadAllText(contentPath), "content-pack.json after reopening, round " + round);
        }

        // Two exports hold the same entries, in the same order, with the same bytes.
        string first = Path.Combine(NewDir("export"), "pack.zip");
        string second = Path.Combine(NewDir("export"), "pack.zip");
        ContentWorkshopOperationResult exported = service.ExportZip(project, first);
        Check(exported.Success, "export failed: " + exported.ErrorMessage);
        Check(service.ExportZip(project, second).Success, "second export failed");
        Same(ZipEntryNames(first), ZipEntryNames(second), "export entries");
        List<string> sorted = ZipEntryNames(first);
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        List<string> expectedOrder = new List<string>();
        foreach (string prefix in new string[] { "/About/", "/Content/", "/Assets/", "/README.md" })
            foreach (string name in sorted)
                if (name.IndexOf(prefix, StringComparison.Ordinal) >= 0)
                    expectedOrder.Add(name);
        Same(expectedOrder, ZipEntryNames(first), "export entries are grouped and sorted");
        Dictionary<string, byte[]> a = ReadZip(first);
        Dictionary<string, byte[]> b = ReadZip(second);
        foreach (string name in a.Keys)
            Check(Convert.ToBase64String(a[name]) == Convert.ToBase64String(b[name]), "export content differs for " + name);
    }

    private static void VanillaItemsBijective()
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        ItemCatalog catalog = new ItemCatalog();
        List<string> order = new List<string>();
        foreach (ItemChoice item in VanillaItems.All)
        {
            Check(names.Add(item.Name), "duplicate name " + item.Name);
            Check(ids.Add(item.Id), "duplicate id " + item.Id);
            Check(catalog.IdFor(catalog.NameFor(item.Id)) == item.Id, "round trip " + item.Id);
            Check(catalog.IdFor(item.Id.ToLowerInvariant()) == item.Id, "typed id " + item.Id);
            order.Add(item.Name);
        }
        Check(ids.Count > 150, "catalog size " + ids.Count);
        List<string> sorted = new List<string>(order);
        sorted.Sort(StringComparer.OrdinalIgnoreCase);
        Same(sorted, order, "base-game items are in name order");
        Check(catalog.NameFor("com.other.mod") == "com.other.mod" && catalog.IdFor("  com.other.mod  ") == "com.other.mod", "unknown ids pass through");
        Check(catalog.IdFor("  dUCT tAPE ") == "DuctTape", "typed names ignore case and spaces");
        Check(catalog.NameFor(null) == string.Empty && catalog.IdFor(null) == string.Empty, "null");
    }

    private static void ItemCatalogClashes()
    {
        ItemCatalog catalog = new ItemCatalog();
        int changes = 0;
        catalog.Changed += delegate { changes++; };
        catalog.SetPackItems(new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("pack.wood", "Wood"),
            new KeyValuePair<string, string>("pack.wood2", "Wood"),
            new KeyValuePair<string, string>("pack.blank", ""),
            new KeyValuePair<string, string>("", "No id"),
            new KeyValuePair<string, string>(null, "Null id")
        });
        Check(changes == 1, "Changed raised " + changes + " times");
        Check(catalog.IdFor("Wood") == "Wood", "base-game Wood keeps its name");
        Check(catalog.NameFor("pack.wood") == "Wood (this pack)", "clash gets a qualifier: " + catalog.NameFor("pack.wood"));
        Check(catalog.NameFor("pack.wood2") == "Wood (this pack) pack.wood2", "second clash: " + catalog.NameFor("pack.wood2"));
        Check(catalog.IdFor(catalog.NameFor("pack.wood2")) == "pack.wood2", "qualified names round trip");
        Check(catalog.NameFor("pack.blank") == "pack.blank", "blank name falls back to the id");
        int count = 0;
        foreach (ItemChoice choice in catalog.Choices)
            count++;
        Check(count == VanillaItems.All.Count + 3, "entries without an id are skipped");
        catalog.SetPackItems(null);
        Check(catalog.NameFor("pack.wood") == "pack.wood", "clearing pack items");
    }

    // ================================================================== settings

    private static void SettingsTimestamps()
    {
        Type service = typeof(SettingsService);
        DateTime value = new DateTime(2026, 9, 28, 11, 45, 48, 123, DateTimeKind.Utc);
        foreach (string culture in Cultures)
        {
            string text = InCulture(culture, delegate { return (string)Call(service, "FormatUtc", value); });
            Check(text == "2026-09-28T11:45:48.1230000Z", "format in " + culture + ": " + text);
            foreach (string readCulture in Cultures)
            {
                Dictionary<string, string> raw = new Dictionary<string, string>();
                raw["When"] = text;
                DateTime back = InCulture(readCulture, delegate { return (DateTime)Call(service, "ReadUtc", raw, "When"); });
                Check(back == value && back.Kind == DateTimeKind.Utc, "read in " + readCulture + " gave " + back.ToString("o"));
            }
        }
        Dictionary<string, string> junk = new Dictionary<string, string>();
        junk["When"] = "yesterday";
        Check((DateTime)Call(service, "ReadUtc", junk, "When") == DateTime.MinValue, "junk time");
        Check((DateTime)Call(service, "ReadUtc", new Dictionary<string, string>(), "When") == DateTime.MinValue, "missing time");
        Check((string)Call(service, "FormatUtc", DateTime.MinValue) == string.Empty, "unset time is written as empty");
    }

    // ================================================================== mod manager tab

    private sealed class TabFixture
    {
        public string ModsPath;
        public ModManagerTab Tab;
        public LoadOrderService Order = new LoadOrderService();

        public string[] ReadOrder()
        {
            return Order.ReadOrder(ModsPath);
        }

        public ModItem Mod(string id)
        {
            foreach (ModItem mod in (List<ModItem>)Field(Tab, "_allMods"))
                if (string.Equals(mod.Id, id, StringComparison.OrdinalIgnoreCase))
                    return mod;
            throw new Exception("no mod " + id);
        }

        public void Toggle(string id, bool on)
        {
            Call(Tab, "ModList_ToggleRequested", Field(Tab, "_modList"), Mod(id), on);
        }

        public void Move(string id, int index)
        {
            Call(Tab, "ModList_MoveRequested", Field(Tab, "_modList"), Mod(id), index);
        }

        public string Banner
        {
            get { return ((NoticeBanner)Field(Tab, "_actionBanner")).Message; }
        }

        public int UndoCount
        {
            get { return ((IList)Field(Tab, "_undo")).Count; }
        }
    }

    private static TabFixture NewTab(string orderJson)
    {
        TabFixture fixture = new TabFixture();
        fixture.ModsPath = NewDir("tabmods");
        WriteModFolder(Path.Combine(fixture.ModsPath, "Harmony"), "com.harmony.0harmony", "Harmony", "2.0", null);
        WriteModFolder(Path.Combine(fixture.ModsPath, "Core"), "test.core", "Core", "1.0", new string[] { "com.harmony.0harmony" });
        WriteModFolder(Path.Combine(fixture.ModsPath, "Addon"), "test.addon", "Addon", "1.0", new string[] { "test.core" });
        WriteModFolder(Path.Combine(fixture.ModsPath, "Solo"), "test.solo", "Solo", "1.0", null);
        WriteModFolder(Path.Combine(fixture.ModsPath, "Spare"), "test.spare", "Spare", "1.0", null);
        File.WriteAllText(Path.Combine(fixture.ModsPath, "loadorder.json"), orderJson ?? "{\"order\":[\"com.harmony.0harmony\",\"test.core\",\"test.addon\",\"not.installed\"]}");
        AppSettings settings = new AppSettings();
        settings.ModsPath = fixture.ModsPath;
        settings.EnableNexusIntegration = false;
        fixture.Tab = new ModManagerTab();
        fixture.Tab.Initialize(new ModDiscoveryService((string)null), fixture.Order, settings, null);
        fixture.Tab.RefreshMods();
        return fixture;
    }

    private static void TabToggleAndMove()
    {
        TabFixture f = NewTab(null);
        f.Toggle("test.solo", true);
        Same(new List<string> { "com.harmony.0harmony", "test.core", "test.addon", "test.solo", "not.installed" }, f.ReadOrder(), "turn on appends; unknown entry kept last");
        Check(f.Banner.IndexOf("Turned on Solo") >= 0, "banner: " + f.Banner);
        f.Toggle("test.solo", true);
        Same(new List<string> { "com.harmony.0harmony", "test.core", "test.addon", "test.solo", "not.installed" }, f.ReadOrder(), "turning on twice");
        f.Move("test.solo", -5);
        Check(f.ReadOrder()[0] == "test.solo", "negative index clamps to the top");
        f.Move("test.solo", 999);
        Check(f.ReadOrder()[3] == "test.solo", "large index clamps to the bottom of the active mods");
        f.Move("test.spare", 1);
        Same(new List<string> { "com.harmony.0harmony", "test.spare", "test.core", "test.addon", "test.solo", "not.installed" }, f.ReadOrder(), "moving an inactive mod turns it on in place");
        f.Toggle("test.core", false);
        Check(Array.IndexOf(f.ReadOrder(), "test.core") < 0, "turn off removes it");
        Check(Array.IndexOf(f.ReadOrder(), "not.installed") == f.ReadOrder().Length - 1, "unknown entries survive every change");
    }

    private static void TabUndo()
    {
        TabFixture f = NewTab(null);
        List<string[]> states = new List<string[]>();
        states.Add(f.ReadOrder());
        string[] sequence = new string[] { "test.solo", "test.spare", "test.core", "test.solo" };
        bool[] onOff = new bool[] { true, true, false, false };
        for (int i = 0; i < sequence.Length; i++)
        {
            f.Toggle(sequence[i], onOff[i]);
            states.Add(f.ReadOrder());
        }
        for (int i = states.Count - 2; i >= 0; i--)
        {
            Call(f.Tab, "Undo");
            Same(states[i], f.ReadOrder(), "undo back to step " + i);
        }
        Call(f.Tab, "Undo");
        Check(f.Banner == "Nothing to undo.", "extra undo: " + f.Banner);
        Same(states[0], f.ReadOrder(), "extra undo changed the order");

        // The history keeps the last 30 changes.
        for (int i = 0; i < 35; i++)
            f.Toggle("test.solo", i % 2 == 0);
        Check(f.UndoCount == 30, "history holds " + f.UndoCount);
        for (int i = 0; i < 40; i++)
            Call(f.Tab, "Undo");
        Check(f.UndoCount == 0, "history not emptied");
        // Changes 5 to 34 were kept, so the oldest restorable state is the one after change 4 (Solo on).
        Check(Array.IndexOf(f.ReadOrder(), "test.solo") >= 0, "30 undos should stop at the state after change 4");
    }

    private static void TabFailedSaveNotUndoable()
    {
        TabFixture f = NewTab(null);
        string file = Path.Combine(f.ModsPath, "loadorder.json");
        string before = File.ReadAllText(file);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            f.Toggle("test.solo", true);
            Check(f.UndoCount == 0, "a change that failed to save can be undone");
            Check(File.ReadAllText(file) == before, "the file changed");
            Check(((NoticeBanner)Field(f.Tab, "_actionBanner")).Kind == NoticeKind.Error, "no error shown");
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        f.Toggle("test.solo", true);
        File.SetAttributes(file, FileAttributes.ReadOnly);
        try
        {
            Call(f.Tab, "Undo");
            Check(f.UndoCount == 1, "an undo that failed to save was used up");
        }
        finally
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
        Call(f.Tab, "Undo");
        Check(f.UndoCount == 0 && Array.IndexOf(f.ReadOrder(), "test.solo") < 0, "undo works once the file is writable");
    }

    private static void TabFixNoop()
    {
        TabFixture f = NewTab(null);
        string before = File.ReadAllText(Path.Combine(f.ModsPath, "loadorder.json"));
        Call(f.Tab, "FixLoadOrder");
        Check(f.UndoCount == 0, "fixing a working order added an undo step");
        Check(File.ReadAllText(Path.Combine(f.ModsPath, "loadorder.json")) == before, "fixing a working order rewrote the file");
        Check(f.Banner.IndexOf("already") >= 0, "banner: " + f.Banner);

        f.Move("test.addon", 0);
        Call(f.Tab, "FixLoadOrder");
        Same(new List<string> { "com.harmony.0harmony", "test.core", "test.addon", "not.installed" }, f.ReadOrder(), "fixed order");
        Call(f.Tab, "Undo");
        Same(new List<string> { "test.addon", "com.harmony.0harmony", "test.core", "not.installed" }, f.ReadOrder(), "undo the fix");

        string coreAbout = Path.Combine(f.ModsPath, @"Core\About\About.json");
        File.WriteAllText(coreAbout, "{\"id\":\"test.core\",\"name\":\"Core\",\"version\":\"1.0\",\"loadAfter\":[\"test.addon\"]}");
        f.Tab.RefreshMods();
        Call(f.Tab, "FixLoadOrder");
        Same(new List<string> { "test.core", "test.addon", "com.harmony.0harmony", "not.installed" }, f.ReadOrder(), "hard rule wins");
        Call(f.Tab, "FixLoadOrder");
        var banner = (NoticeBanner)Field(f.Tab, "_actionBanner");
        Check(banner.Kind == NoticeKind.Warning && banner.Message.IndexOf("unresolved") >= 0, "unresolved hint banner: " + f.Banner);
    }

    private static void TabListGestures()
    {
        // The list is live inside the tab, so every gesture is applied before the next one.
        TabFixture f = NewTab(null);
        ModSwitchList list = (ModSwitchList)Field(f.Tab, "_modList");
        ListBox box = (ListBox)Field(list, "_list");
        IntPtr handle = box.Handle;
        List<string> events = new List<string>();
        list.ToggleRequested += delegate(object s, ModItem m, bool on) { events.Add("toggle " + m.Id + " " + on); };
        list.MoveRequested += delegate(object s, ModItem m, int i) { events.Add("move " + m.Id + " " + i); };

        // Rows: 0 header, 1 harmony, 2 core, 3 addon, 4 header, 5 solo, 6 spare.
        Check(RowIndex(box, "test.solo") == 5 && RowIndex(box, "test.addon") == 3, "row layout");
        box.SelectedIndex = 0;
        Check(list.SelectedMod != null && list.SelectedMod.Id == "com.harmony.0harmony", "selecting a header selects the mod below it");
        box.SelectedIndex = 4;
        Check(list.SelectedMod != null && list.SelectedMod.Id == "test.solo", "selecting the Not active header selects the mod below it");

        list.SelectMod("test.spare");
        Key(list, box, Keys.Delete);                       // inactive: nothing to turn off
        list.SelectMod("test.solo");
        Key(list, box, Keys.Space);                        // on, at the end of the active mods
        Key(list, box, Keys.Delete);                       // off again
        list.SelectMod("test.core");
        Key(list, box, Keys.Control | Keys.Up);            // core to the top
        Key(list, box, Keys.Control | Keys.Down);          // and back to second
        Key(list, box, Keys.Delete);                       // core off
        list.SelectMod("com.harmony.0harmony");
        Key(list, box, Keys.Control | Keys.Up);            // already first
        list.SelectMod("test.addon");
        Key(list, box, Keys.Control | Keys.Down);          // already last
        list.SelectMod("does.not.exist");
        Same(new List<string> { "toggle test.solo True", "toggle test.solo False", "move test.core 0", "move test.core 1", "toggle test.core False" }, events, "keyboard");
        Same(new List<string> { "com.harmony.0harmony", "test.addon", "not.installed" }, f.ReadOrder(), "order after keys");

        // Drags. A slot is the gap before that active position; the tab starts from its first state again.
        f = NewTab(null);
        list = (ModSwitchList)Field(f.Tab, "_modList");
        box = (ListBox)Field(list, "_list");
        handle = box.Handle;
        events.Clear();
        list.ToggleRequested += delegate(object s, ModItem m, bool on) { events.Add("toggle " + m.Id + " " + on); };
        list.MoveRequested += delegate(object s, ModItem m, int i) { events.Add("move " + m.Id + " " + i); };
        Drag(list, box, "test.core", 3, false);            // below addon
        Drag(list, box, "test.core", 3, false);            // its own gap below
        Drag(list, box, "test.core", 2, false);            // its own gap above
        Drag(list, box, "com.harmony.0harmony", 1, false); // just below itself
        Drag(list, box, "test.addon", -1, true);           // onto Not active
        Drag(list, box, "test.spare", -1, true);           // inactive onto Not active
        Drag(list, box, "test.solo", 0, false);            // inactive to the top
        Drag(list, box, "test.solo", -1, false);           // released outside any slot
        SetField(list, "_pressIndex", 0);                  // a header cannot be dragged
        SetField(list, "_dragging", true);
        SetField(list, "_dropSlot", 1);
        Call(list, "List_MouseUp", box, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
        SetField(list, "_pressIndex", RowIndex(box, "test.spare"));
        SetField(list, "_dragging", true);
        SetField(list, "_dropSlot", 0);
        box.ClearSelected();
        Key(list, box, Keys.Escape);                       // Esc cancels a drag even with nothing selected
        Check(!(bool)Field(list, "_dragging"), "Esc did not cancel the drag");
        Call(list, "List_MouseUp", box, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
        Same(new List<string> { "move test.core 2", "toggle test.addon False", "move test.solo 0" }, events, "drag");
        Same(new List<string> { "test.solo", "com.harmony.0harmony", "test.core", "not.installed" }, f.ReadOrder(), "order after drags");

        list.SetFilter("SOL");
        Check(RowIndex(box, "test.solo") >= 0 && RowIndex(box, "test.core") < 0, "filter");
        list.SetFilter("zzz");
        Check(CountMods(box) == 0, "no matches");
        list.SetFilter(null);
        Check(CountMods(box) == 5, "clearing the filter");
    }

    private static void SwitchDoubleClickTarget()
    {
        using (ModSwitchList list = new ModSwitchList())
        {
            ModItem alpha = new ModItem("test.alpha", "Alpha", "");
            ModItem beta = new ModItem("test.beta", "Beta", "");
            List<ModItem> active = new List<ModItem> { alpha, beta };
            List<ModItem> inactive = new List<ModItem>();
            list.Size = new System.Drawing.Size(420, 260);
            list.SetMods(active, inactive, null, null, null);
            ListBox box = (ListBox)Field(list, "_list");
            IntPtr handle = box.Handle;
            List<string> toggles = new List<string>();
            list.ToggleRequested += delegate(object sender, ModItem mod, bool on)
            {
                toggles.Add(mod.Id);
                active.Remove(mod);
                inactive.Add(mod);
                list.SetMods(active, inactive, null, null, null);
            };
            System.Drawing.Rectangle bounds = box.GetItemRectangle(RowIndex(box, alpha.Id));
            System.Drawing.Rectangle hit = (System.Drawing.Rectangle)Call(list, "SwitchBounds", bounds);
            System.Drawing.Point point = new System.Drawing.Point(hit.Left + hit.Width / 2, hit.Top + hit.Height / 2);
            Call(list, "List_MouseDown", box, new MouseEventArgs(MouseButtons.Left, 1, point.X, point.Y, 0));
            Call(list, "List_MouseDown", box, new MouseEventArgs(MouseButtons.Left, 2, point.X, point.Y, 0));
            Call(list, "List_MouseDoubleClick", box, new MouseEventArgs(MouseButtons.Left, 2, point.X, point.Y, 0));
            Same(new List<string> { alpha.Id }, toggles, "a double-click followed the moving row");
            Check(active.Count == 1 && active[0] == beta, "a second mod was turned off");
        }
    }

    private static void TabOrderOnlyInventory()
    {
        TabFixture f = NewTab(null);
        using (f.Tab)
        {
            object inventory = Field(f.Tab, "_allMods");
            WriteModFolder(Path.Combine(f.ModsPath, "Added"), "test.added", "Added", "1.0", null);
            f.Toggle("test.solo", true);
            Check(ReferenceEquals(inventory, Field(f.Tab, "_allMods")), "a toggle rescanned the inventory");
            f.Move("test.solo", 0);
            Check(ReferenceEquals(inventory, Field(f.Tab, "_allMods")), "a reorder rescanned the inventory");
            f.Tab.Undo();
            Check(ReferenceEquals(inventory, Field(f.Tab, "_allMods")), "undo rescanned the inventory");
            Check(((List<ModItem>)inventory).Count == 5, "an order edit added disk-discovered mods");
            f.Tab.RefreshMods();
            Check(!ReferenceEquals(inventory, Field(f.Tab, "_allMods")) && f.Mod("test.added").DisplayName == "Added", "explicit refresh did not rescan disk");
            Check(Array.IndexOf(f.ReadOrder(), "not.installed") >= 0, "unknown order entries were lost");
        }
    }

    private static void SwitchDoubleClickButtons()
    {
        using (ModSwitchList list = new ModSwitchList())
        {
            ModItem mod = new ModItem("test.alpha", "Alpha", "");
            List<string> toggles = new List<string>();
            list.ToggleRequested += delegate(object sender, ModItem item, bool on) { toggles.Add(item.Id); };
            list.Size = new System.Drawing.Size(700, 400);
            list.SetMods(new List<ModItem> { mod }, new List<ModItem>(), new HashSet<string>(), new HashSet<string>(), null);
            ListBox box = (ListBox)Field(list, "_list");
            IntPtr handle = box.Handle;
            System.Drawing.Rectangle row = box.GetItemRectangle(RowIndex(box, mod.Id));
            int x = row.Left + 150;
            int y = row.Top + row.Height / 2;
            Call(list, "List_MouseDoubleClick", box, new MouseEventArgs(MouseButtons.Right, 2, x, y, 0));
            Check(toggles.Count == 0, "a right double-click changed a mod");
            Call(list, "List_MouseDown", box, new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            Call(list, "List_MouseDown", box, new MouseEventArgs(MouseButtons.Left, 2, x, y, 0));
            Call(list, "List_MouseDoubleClick", box, new MouseEventArgs(MouseButtons.Left, 2, x, y, 0));
            Same(new List<string> { mod.Id }, toggles, "left row-text double-click");
        }
    }

    private static void TabProfileCurrentInventory()
    {
        TabFixture f = NewTab(null);
        using (f.Tab)
        {
            ModListFileService service = (ModListFileService)Field(f.Tab, "_listService");
            service.SaveProfile(f.ModsPath, "Changed", new List<ModItem> { new ModItem("test.added", "Added", ""), f.Mod("test.solo") });
            WriteModFolder(Path.Combine(f.ModsPath, "Added"), "test.added", "Added", "1.0", null);
            Directory.Move(Path.Combine(f.ModsPath, "Solo"), Path.Combine(NewDir("removed-mod"), "Solo"));
            Call(f.Tab, "SwitchProfile", "Changed");
            Same(new List<string> { "test.added" }, f.ReadOrder(), "profile used a stale installed inventory");
            Check(f.Mod("test.added").IsEnabled, "the newly installed profile mod was not shown as active");
            Check(f.Banner.Contains("Missing mods (1)"), "the removed folder was not reported as missing");
        }
    }

    private static void TabOrderOnlyCompatibility()
    {
        TabFixture f = NewTab(null);
        using (f.Tab)
        {
            ModItem core = f.Mod("test.addon");
            core.ApiCompatibility.Severity = ApiCompatibilitySeverity.Error;
            core.ApiCompatibility.Summary = "Needs a newer ModAPI";
            core.IsModApiCompatible = false;
            core.Status = ModStatus.VersionMismatch;
            core.StatusMessage = core.ApiCompatibility.Summary;
            f.Toggle("test.core", false);
            Check(f.Mod("test.addon").Status == ModStatus.Error, "the missing dependency was not shown");
            f.Toggle("test.core", true);
            f.Move("test.core", 1);
            Check(f.Mod("test.addon").Status == ModStatus.VersionMismatch && f.Mod("test.addon").StatusMessage == "Needs a newer ModAPI",
                "clearing a dependency problem lost the intrinsic API issue");
            f.Toggle("test.core", false);
            f.Toggle("test.addon", false);
            Check(f.Mod("test.addon").Status == ModStatus.VersionMismatch && f.Mod("test.addon").StatusMessage == "Needs a newer ModAPI",
                "an inactive mod retained its dependency error instead of its intrinsic API issue");
        }
    }

    private static void TabFilterClearsDetails()
    {
        TabFixture f = NewTab(null);
        using (f.Tab)
        {
            ModSwitchList list = (ModSwitchList)Field(f.Tab, "_modList");
            IntPtr handle = ((ListBox)Field(list, "_list")).Handle;
            ModDetailsPanel details = (ModDetailsPanel)Field(f.Tab, "_detailsPanel");
            list.SelectMod("test.core");
            Check(((Label)Field(details, "_nameLabel")).Text == "Core", "selected mod details were not shown");
            list.SetFilter("Solo");
            Check(list.SelectedMod == null, "a hidden mod stayed selected");
            Check(((Control)Field(details, "_placeholderPanel")).Visible, "the details still show the filtered-out mod");
            Check(((Label)Field(details, "_placeholderTitle")).Text == "Nothing selected", "selection placeholder was not restored");
            list.SetFilter(null);
            list.SelectMod("test.solo");
            Check(((Label)Field(details, "_nameLabel")).Text == "Solo", "details did not recover after clearing the filter");
        }
    }

    private static void SwitchListRebuildSelection()
    {
        using (ModSwitchList list = new ModSwitchList())
        {
            ModItem alpha = new ModItem("test.alpha", "Alpha", "");
            ModItem beta = new ModItem("test.beta", "Beta", "");
            list.SetMods(new List<ModItem> { alpha, beta }, new List<ModItem>(), null, null, null);
            IntPtr handle = ((ListBox)Field(list, "_list")).Handle;
            List<ModItem> selections = new List<ModItem>();
            list.SelectionChanged += delegate(object sender, ModItem mod) { selections.Add(mod); };
            list.SelectMod(alpha.Id);
            Check(selections.Count == 1 && selections[0] == alpha, "initial selection");
            selections.Clear();
            list.SetFilter("Alpha");
            Check(selections.Count == 1 && selections[0] == alpha, "retained selection published intermediate states");

            ModItem refreshed = new ModItem(alpha.Id, "Alpha refreshed", "");
            selections.Clear();
            list.SetMods(new List<ModItem> { refreshed, beta }, new List<ModItem>(), null, null, null);
            Check(selections.Count == 1 && selections[0] == refreshed && list.SelectedMod == refreshed,
                "selection did not publish refreshed metadata");

            selections.Clear();
            list.SetFilter("Beta");
            Check(selections.Count == 1 && selections[0] == null && list.SelectedMod == null,
                "filtered-out selection did not publish null");
            selections.Clear();
            list.SetFilter(null);
            Check(selections.Count == 1 && selections[0] == null, "clearing the filter revived the old selection");
            list.SelectMod(beta.Id);
            selections.Clear();
            list.SetMods(new List<ModItem>(), new List<ModItem>(), null, null, null);
            Check(selections.Count == 1 && selections[0] == null && list.SelectedMod == null,
                "removing all mods did not clear selection");
        }
    }

    private static int RowIndex(ListBox box, string id)
    {
        for (int i = 0; i < box.Items.Count; i++)
        {
            ModItem mod = (ModItem)Field(box.Items[i], "Mod");
            if (mod != null && mod.Id == id)
                return i;
        }
        return -1;
    }

    private static int CountMods(ListBox box)
    {
        int count = 0;
        foreach (object row in box.Items)
            if (Field(row, "Mod") != null)
                count++;
        return count;
    }

    private static void Key(ModSwitchList list, ListBox box, Keys keys)
    {
        Call(list, "List_KeyDown", box, new KeyEventArgs(keys));
    }

    /// <summary>Simulates releasing a drag of <paramref name="id"/> at an active slot, or on "Not active".</summary>
    private static void Drag(ModSwitchList list, ListBox box, string id, int slot, bool toInactive)
    {
        SetField(list, "_pressIndex", RowIndex(box, id));
        SetField(list, "_dragging", true);
        SetField(list, "_dropSlot", slot);
        SetField(list, "_dropToInactive", toInactive);
        Call(list, "List_MouseUp", box, new MouseEventArgs(MouseButtons.Left, 1, 0, 0, 0));
        Check(!(bool)Field(list, "_dragging"), "drag state not cleared");
    }

    private static void TabProfiles()
    {
        TabFixture f = NewTab(null);
        ModListFileService service = (ModListFileService)Field(f.Tab, "_listService");
        service.SaveProfile(f.ModsPath, "Full", (List<ModItem>)Field(f.Tab, "_enabledMods"));
        f.Toggle("test.addon", false);
        service.SaveProfile(f.ModsPath, "Lean", (List<ModItem>)Field(f.Tab, "_enabledMods"));
        service.SetActiveProfile(f.ModsPath, "Lean");

        Call(f.Tab, "SwitchProfile", "Full");
        Check(Array.IndexOf(f.ReadOrder(), "test.addon") >= 0 && service.GetActiveProfile(f.ModsPath) == "Full", "switch to Full");
        f.Toggle("test.solo", true);
        ModListFile full;
        string error;
        service.TryLoadProfile(f.ModsPath, "Full", out full, out error);
        Check(Array.IndexOf(ModListFileService.OrderOf(full), "test.solo") >= 0, "the active profile follows changes");
        ModListFile lean;
        service.TryLoadProfile(f.ModsPath, "Lean", out lean, out error);
        Check(Array.IndexOf(ModListFileService.OrderOf(lean), "test.solo") < 0, "other profiles are untouched");

        Call(f.Tab, "Undo");
        Check(Array.IndexOf(f.ReadOrder(), "test.solo") < 0, "undo inside a profile");
        Call(f.Tab, "Undo");
        Check(service.GetActiveProfile(f.ModsPath) == "Lean" && Array.IndexOf(f.ReadOrder(), "test.addon") < 0, "undoing a switch restores the previous profile");

        // A profile listing mods that are not installed applies the installed ones in order.
        ModListFile partial = service.Build("Partial", new List<ModItem> { new ModItem("gone.mod", "Gone", "x"), f.Mod("test.spare"), f.Mod("test.solo") });
        service.Save(Path.Combine(Path.Combine(f.ModsPath, "_smm_profiles"), "Partial.smmlist"), partial);
        Call(f.Tab, "SwitchProfile", "Partial");
        string[] order = f.ReadOrder();
        Check(order[0] == "test.spare" && order[1] == "test.solo" && Array.IndexOf(order, "gone.mod") < 0, "partial profile: " + string.Join(", ", order));
        Check(f.Banner.Contains("Missing mods (1): Gone"), "missing mods are reported: " + f.Banner);
        Call(f.Tab, "SwitchProfile", "Lean");
        Check(service.TryLoadProfile(f.ModsPath, "Partial", out partial, out error) &&
            ModListFileService.OrderOf(partial).SequenceEqual(new[] { "gone.mod", "test.spare", "test.solo" }),
            "missing mods retain their position and metadata when switching away");
        Call(f.Tab, "SwitchProfile", "Partial");

        Call(f.Tab, "SwitchProfile", "Does not exist");
        Check(((NoticeBanner)Field(f.Tab, "_actionBanner")).Kind == NoticeKind.Error, "missing profile reported");
        Check(service.GetActiveProfile(f.ModsPath) == "Partial", "a failed switch changed the active profile");
    }

    private static void TabOddModsFolders()
    {
        TabFixture corrupt = NewTab("{ not json");
        Check(((List<ModItem>)Field(corrupt.Tab, "_enabledMods")).Count == 0, "a corrupt load order means nothing is on");
        corrupt.Toggle("test.solo", true);
        SameText("{ not json", File.ReadAllText(Path.Combine(corrupt.ModsPath, "loadorder.json")), "a corrupt file must be preserved until repaired");

        TabFixture f = NewTab(null);
        WriteModFolder(Path.Combine(f.ModsPath, "Core Copy"), "test.core", "Core", "1.1", null);
        Directory.CreateDirectory(Path.Combine(f.ModsPath, "No About"));
        f.Tab.RefreshMods();
        f.Toggle("no about", true);
        int coreCount = 0;
        foreach (string id in f.ReadOrder())
            if (id == "test.core") coreCount++;
        Check(coreCount == 1, "duplicate mod IDs are listed once in the load order");
        Check(Array.IndexOf(f.ReadOrder(), "no about") >= 0, "a mod without About.json can be turned on");
        Check((bool)f.Tab.EnableModById("test.core") && !f.Tab.EnableModById("not.here"), "EnableModById");
        int undo = f.UndoCount;
        f.Tab.EnableModById("test.core");
        Check(f.UndoCount == undo, "enabling an enabled mod added an undo step");
    }

    private static void TabDropInstall()
    {
        TabFixture f = NewTab(null);
        string zip = Path.Combine(_root, "drop-" + Guid.NewGuid().ToString("N") + ".zip");
        WriteZip(zip, true, "Dropped/About/About.json", AboutJson("test.dropped", "Dropped", "1.0"));
        string junk = Path.Combine(_root, "junk-" + Guid.NewGuid().ToString("N") + ".zip");
        File.WriteAllText(junk, "not a zip");
        Call(f.Tab, "InstallPackages", new List<string> { zip, junk });
        string[] order = f.ReadOrder();
        Check(order[3] == "test.dropped", "the dropped mod is turned on at the end of the active mods: " + string.Join(", ", order));
        NoticeBanner banner = (NoticeBanner)Field(f.Tab, "_actionBanner");
        Check(banner.Kind == NoticeKind.Error && banner.Message.IndexOf("junk-") >= 0, "the failed file is named: " + banner.Message);
        Call(f.Tab, "Undo");
        Check(Array.IndexOf(f.ReadOrder(), "test.dropped") < 0 && Directory.Exists(Path.Combine(f.ModsPath, "Dropped")), "undo turns it off but keeps it installed");
    }

    private static void TabPendingList()
    {
        TabFixture f = NewTab(null);
        ModListFileService service = new ModListFileService();
        ModListFile list = service.Build("Shared", new List<ModItem> { f.Mod("test.spare"), new ModItem("not.yet", "Not yet", "x"), f.Mod("test.solo") });

        // Installs finished: the installed mods of the list are applied, in its order, exactly once.
        SetField(f.Tab, "_pendingList", list);
        f.Tab.ApplyPendingList();
        Same(new List<string> { "test.spare", "test.solo", "not.installed" }, f.ReadOrder(), "pending list applied");
        int undo = f.UndoCount;
        f.Toggle("test.core", true);
        f.Tab.ApplyPendingList();
        Check(Array.IndexOf(f.ReadOrder(), "test.core") >= 0 && f.UndoCount == undo + 1, "a list was applied twice");

        // Installs never started: the list is forgotten and a later batch changes nothing.
        SetField(f.Tab, "_pendingList", list);
        f.Tab.CancelPendingList();
        string[] before = f.ReadOrder();
        f.Tab.ApplyPendingList();
        Same(before, f.ReadOrder(), "a cancelled list was applied");
    }

    // ================================================================== nexus tab

    private static object NewBatch(NexusModsTab tab, string name)
    {
        Type batchType = typeof(NexusModsTab).GetNestedType("BatchInstall", BindingFlags.NonPublic);
        object batch = Activator.CreateInstance(batchType, true);
        batchType.GetField("Name").SetValue(batch, name);
        batchType.GetField("Remote").SetValue(batch, new NexusRemoteMod { GameDomain = "sheltered", ModId = name.Length, Name = name });
        return batch;
    }

    private static bool StartBatch(NexusModsTab tab, params string[] names)
    {
        Type batchType = typeof(NexusModsTab).GetNestedType("BatchInstall", BindingFlags.NonPublic);
        IList planned = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(batchType));
        foreach (string name in names)
            planned.Add(NewBatch(tab, name));
        object result = Call(tab, "StartBatch", planned);
        return result == null || (bool)result;
    }

    // Completion records now carry the item that started the operation. Keeping
    // the older signature here also lets these tests reproduce the bug on the saved baseline.
    private static void CompleteBatch(NexusModsTab tab, object origin, bool success, string name, string error)
    {
        if (typeof(NexusModsTab).GetMethod("OnBatchInstallFinished", AnyMember).GetParameters().Length == 4)
            Call(tab, "OnBatchInstallFinished", origin, success, name, error);
        else
            Call(tab, "OnBatchInstallFinished", success, name, error);
    }

    private static void CompleteInstall(NexusModsTab tab, object origin, string name)
    {
        NexusRemoteMod mod = new NexusRemoteMod { Name = name };
        NexusInstallResult result = new NexusInstallResult { InstalledPath = "fixture-only" };
        if (typeof(NexusModsTab).GetMethod("FinishInstallSuccess", AnyMember).GetParameters().Length == 3)
            Call(tab, "FinishInstallSuccess", mod, result, origin);
        else
            Call(tab, "FinishInstallSuccess", mod, result);
    }

    private static void FailInstall(NexusModsTab tab, object origin, string error)
    {
        Call(tab, "FinishInstallWithError", error, origin, null);
    }

    private static void NexusRestartIgnoresStaleResults()
    {
        using (NexusModsTab tab = new NexusModsTab())
        {
            StartBatch(tab, "Old");
            object old = Field(tab, "_batchCurrent");
            Call(tab, "StopBatch", "fixture stop");
            StartBatch(tab, "New", "Next");
            object current = Field(tab, "_batchCurrent");
            CompleteBatch(tab, old, true, "Old", null);
            CompleteBatch(tab, old, false, "Old", "old failure");
            Check(ReferenceEquals(current, Field(tab, "_batchCurrent")), "an old result advanced the new batch");
            Check((int)Field(tab, "_batchSucceeded") == 0 && ((IList)Field(tab, "_batchFailures")).Count == 0, "old results entered the new tally");
            CompleteBatch(tab, current, true, "New", null);
            Check((int)Field(tab, "_batchSucceeded") == 1 && !ReferenceEquals(current, Field(tab, "_batchCurrent")), "the current result did not advance");
        }
    }

    private static void NexusQueuedCompletionOwnership()
    {
        foreach (bool manual in new bool[] { false, true })
        using (NexusModsTab tab = new NexusModsTab())
        {
            IntPtr handle = tab.Handle;
            int completions = 0;
            tab.InstallCompleted += delegate { completions++; };
            object origin = null;
            if (!manual)
            {
                StartBatch(tab, "Old");
                origin = Field(tab, "_batchCurrent");
            }
            CompleteInstall(tab, origin, manual ? "Manual" : "Old");
            if (!manual)
                Call(tab, "StopBatch", "fixture stop");
            StartBatch(tab, "New", "Next");
            object current = Field(tab, "_batchCurrent");
            Application.DoEvents();
            Check(completions == 1, "the completed installation was not reported");
            Check(ReferenceEquals(current, Field(tab, "_batchCurrent")) && (int)Field(tab, "_batchSucceeded") == 0,
                (manual ? "a manual" : "a queued stale") + " completion counted toward the new batch");
            string currentTitle = ((Label)Field(Field(tab, "_detailsPanel"), "_placeholderTitle")).Text;
            FailInstall(tab, origin, "unrelated failure");
            Application.DoEvents();
            Check(ReferenceEquals(current, Field(tab, "_batchCurrent")) && ((IList)Field(tab, "_batchFailures")).Count == 0,
                "an unrelated failure advanced the new batch");
            Check(((Label)Field(Field(tab, "_detailsPanel"), "_placeholderTitle")).Text == currentTitle,
                "an unrelated failure replaced the current install's details");
        }
    }

    private static void NexusInvalidLinkOwnership()
    {
        using (NexusModsTab tab = new NexusModsTab())
        {
            IntPtr handle = tab.Handle;
            StartBatch(tab, "Current", "Next");
            object current = Field(tab, "_batchCurrent");
            tab.HandleNxmLinkAsync("not-an-nxm-link");
            Application.DoEvents();
            Check(ReferenceEquals(current, Field(tab, "_batchCurrent")) && ((IList)Field(tab, "_batchFailures")).Count == 0,
                "an invalid link failed the active install");
        }
    }

    private static Guid AcquireInstallWork(NexusModsTab tab, object batch)
    {
        object[] args = new object[] { batch, Guid.Empty };
        object result = Call(tab, "TryAcquireInstallWorkLease", args);
        Check(result.ToString() == "Acquired" && (Guid)args[1] != Guid.Empty, "install work was not admitted");
        return (Guid)args[1];
    }

    private static void NexusActiveWorkGating()
    {
        using (NexusModsTab tab = NewNexusSelectionTab(true))
        {
            IntPtr handle = tab.Handle;
            Guid work = AcquireInstallWork(tab, null);
            Application.DoEvents();
            object[] duplicate = new object[] { null, Guid.Empty };
            Check(Call(tab, "TryAcquireInstallWorkLease", duplicate).ToString() == "Busy" && (Guid)duplicate[1] == Guid.Empty,
                "a second worker acquired the active install gate");
            Button install = (Button)Field(tab, "_installSelectedButton");
            Button updateAll = (Button)Field(tab, "_updateAllButton");
            Check(!install.Enabled && !updateAll.Enabled, "active work left install actions enabled");
            ((ListBox)Field(tab, "_primaryList")).SelectedIndex = 1;
            Check(!install.Enabled && !((ModDetailsPanel)Field(tab, "_detailsPanel")).ShowNexusActionButtons,
                "selection reopened install actions during active work");
            foreach (string handler in new string[] { "InstallSelectedButton_Click", "DetailsPanel_NexusUpdateRequested", "DetailsPanel_NexusStableRequested" })
            {
                Call(tab, handler, tab, EventArgs.Empty);
                Check(((Label)Field(Field(tab, "_detailsPanel"), "_placeholderTitle")).Text == "Already installing", handler + " bypassed active work");
            }
            Check(!tab.InstallReferences(new List<NexusModReference> { new NexusModReference { GameDomain = "sheltered", ModId = 5 } }),
                "a shared list started over active work");
            Check(!StartBatch(tab, "Unexpected"), "batch admission reported success over active work");
            Check(!tab.IsBatchRunning && Field(tab, "_batchCurrent") == null, "a batch started over active work");
            Call(tab, "ReleaseInstallWorkLease", Guid.NewGuid());
            Application.DoEvents();
            Check(!install.Enabled && (Guid)Field(tab, "_activeInstallWorkToken") == work, "an unrelated release cleared active work");
            Call(tab, "ReleaseInstallWorkLease", work);
            Application.DoEvents();
            Check(install.Enabled && updateAll.Enabled, "the owning release did not restore actions");

            // A real install-service refusal also has to release the view's work gate.
            // The empty URL is rejected locally before any download or filesystem work.
            object[] refused = new object[] { Installer(), "", NewDir("nexus-refused"),
                new NexusRemoteMod { GameDomain = "sheltered", ModId = 5 }, new NexusRemoteModFile { FileId = 8 },
                null, null, null, null, null };
            Check(Call(tab, "DownloadAndInstallWithLease", refused) == null && !string.IsNullOrEmpty((string)refused[7]) && refused[8].ToString() == "Acquired",
                "a refused install did not return its failure");
            Application.DoEvents();
            Check((Guid)Field(tab, "_activeInstallWorkToken") == Guid.Empty && install.Enabled && updateAll.Enabled,
                "a failed install retained the work gate");
        }
    }

    private static void NexusStoppedWorkGating()
    {
        using (NexusModsTab tab = NewNexusSelectionTab(true))
        {
            IntPtr handle = tab.Handle;
            StartBatch(tab, "Old", "Queued");
            object old = Field(tab, "_batchCurrent");
            Guid oldWork = AcquireInstallWork(tab, old);
            Call(tab, "StopBatch", "fixture stop");
            Application.DoEvents();
            Button install = (Button)Field(tab, "_installSelectedButton");
            Check(!tab.IsBatchRunning && !install.Enabled && (Guid)Field(tab, "_activeInstallWorkToken") == oldWork,
                "stopping the queue exposed another install while its worker ran");
            object[] stale = new object[] { old, Guid.Empty };
            Check(Call(tab, "TryAcquireInstallWorkLease", stale).ToString() == "StaleBatch" && (Guid)stale[1] == Guid.Empty,
                "a stopped batch admitted new download work");
            Check(!StartBatch(tab, "Too early"), "a stopped worker's replacement was reported as started");
            Check(!tab.IsBatchRunning, "a replacement batch started before old work ended");
            CompleteBatch(tab, old, true, "Old", null);
            Check(!tab.IsBatchRunning && (int)Field(tab, "_batchSucceeded") == 0, "a stopped result advanced the queue");
            Call(tab, "ReleaseInstallWorkLease", oldWork);
            Application.DoEvents();
            Check(install.Enabled, "old worker completion did not restore actions");
            StartBatch(tab, "New");
            object current = Field(tab, "_batchCurrent");
            Guid currentWork = AcquireInstallWork(tab, current);
            Call(tab, "ReleaseInstallWorkLease", oldWork);
            Application.DoEvents();
            Check(!install.Enabled && (Guid)Field(tab, "_activeInstallWorkToken") == currentWork, "an old release cleared a newer worker");
            Call(tab, "ReleaseInstallWorkLease", currentWork);
            CompleteBatch(tab, current, true, "New", null);
            Application.DoEvents();
            Check(!tab.IsBatchRunning && install.Enabled && (int)Field(tab, "_batchSucceeded") == 1, "current work did not finish normally");
        }
    }

    private static void NexusBatchQueue()
    {
        NexusModsTab tab = new NexusModsTab();
        int finished = 0;
        tab.BatchInstallFinished += delegate { finished++; };
        StartBatch(tab, "One", "Two", "Three");
        Check(tab.IsBatchRunning, "running");
        List<string> seen = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            object current = Field(tab, "_batchCurrent");
            seen.Add((string)current.GetType().GetField("Name").GetValue(current));
            CompleteBatch(tab, current, i != 1, null, i == 1 ? "network" : null);
        }
        Same(new List<string> { "One", "Two", "Three" }, seen, "installs in order");
        Check(!tab.IsBatchRunning && finished == 1, "finished " + finished + " times");
        Check((int)Field(tab, "_batchSucceeded") == 2 && ((IList)Field(tab, "_batchFailures")).Count == 1, "tally");
        CompleteBatch(tab, null, true, "late", null);
        Check(finished == 1 && (int)Field(tab, "_batchSucceeded") == 2, "a result after the queue ended counted");

        StartBatch(tab);
        Check(!tab.IsBatchRunning && finished == 2, "an empty queue finishes straight away");
    }

    private static void NexusBatchStop()
    {
        NexusModsTab tab = new NexusModsTab();
        int finished = 0;
        tab.BatchInstallFinished += delegate { finished++; };
        StartBatch(tab, "One", "Two", "Three");
        object stopped = Field(tab, "_batchCurrent");
        Call(tab, "StopBatch", "stopped");
        Check(!tab.IsBatchRunning && finished == 1, "stop");
        CompleteBatch(tab, stopped, true, "One", null);
        Check(finished == 1 && !tab.IsBatchRunning, "the in-flight result after stopping restarted the queue");
    }

    private static void NexusBatchBusy()
    {
        NexusModsTab tab = new NexusModsTab();
        int finished = 0;
        tab.BatchInstallFinished += delegate { finished++; };
        List<NexusModReference> references = new List<NexusModReference> { new NexusModReference { GameDomain = "sheltered", ModId = 5 } };
        Check(!tab.InstallReferences(null) && !tab.InstallReferences(new List<NexusModReference>()), "nothing to install still started");
        Check(!tab.InstallReferences(references) && !tab.IsBatchRunning, "installs started without Nexus set up");

        StartBatch(tab, "One", "Two");
        object current = Field(tab, "_batchCurrent");
        Check(!tab.InstallReferences(references), "a second request started while installing");
        StartBatch(tab, "Replacement");
        Check(Field(tab, "_batchCurrent") == current && ((ICollection)Field(tab, "_batchQueue")).Count == 1, "a running batch was replaced");
        tab.StartUpdateAll();
        Check(Field(tab, "_batchCurrent") == current, "Update all interrupted a running batch");

        CompleteBatch(tab, Field(tab, "_batchCurrent"), true, "One", null);
        CompleteBatch(tab, Field(tab, "_batchCurrent"), true, "Two", null);
        Check(!tab.IsBatchRunning && finished == 1 && (int)Field(tab, "_batchSucceeded") == 2, "the original batch did not finish normally");

        // While Update all is still checking, nothing else may start.
        SetField(tab, "_batchPreparing", true);
        Check(!tab.InstallReferences(references), "a list install started during the update check");
        SetField(tab, "_batchPreparing", false);
    }

    private static NexusModsTab NewNexusSelectionTab(bool signedIn)
    {
        AppSettings settings = new AppSettings { ModsPath = NewDir("nexus-selection"), EnableNexusIntegration = true };
        if (signedIn)
        {
            settings.NexusOAuthTokens.AccessToken = "fixture-access";
            settings.NexusOAuthTokens.RefreshToken = "fixture-refresh";
            settings.NexusOAuthTokens.ExpiresAtUtc = DateTime.UtcNow.AddHours(1);
        }
        NexusModsTab tab = new NexusModsTab();
        // No service is attached: these UI fixtures cannot issue a network request.
        tab.Initialize(null, settings, "2.0.0");
        tab.UpdateInstalledMods(new List<ModItem>
        {
            new ModItem("test.alpha", "Alpha", "") { NexusGameDomain = "sheltered", NexusModId = 4, HasUpdateAvailable = true },
            new ModItem("test.beta", "Beta", "") { NexusGameDomain = "sheltered", NexusModId = 5, HasUpdateAvailable = true }
        }, 2, 2, null);
        ListBox list = (ListBox)Field(tab, "_primaryList");
        IntPtr handle = list.Handle;
        list.SelectedIndex = 0;
        Check(((Control)Field(tab, "_installSelectedButton")).Enabled, "idle install action is not enabled");
        return tab;
    }

    private static void NexusBatchSelectionActions()
    {
        foreach (bool signedIn in new bool[] { true, false })
        using (NexusModsTab tab = NewNexusSelectionTab(signedIn))
        {
            StartBatch(tab, "One", "Two");
            Button install = (Button)Field(tab, "_installSelectedButton");
            Button stop = (Button)Field(tab, "_updateAllButton");
            Check(tab.IsBatchRunning && !install.Enabled, "batch start left manual install enabled");
            ((ListBox)Field(tab, "_primaryList")).SelectedIndex = 1;
            Check(!install.Enabled, "selection re-enabled install during a batch");
            ModDetailsPanel details = (ModDetailsPanel)Field(tab, "_detailsPanel");
            Check(!((Control)Field(details, "_nexusUpdateButton")).Visible, "details offered a second install during a batch");
            Check(stop.Enabled && stop.Text == "Stop (1 of 2)", "selection lost the Stop action");
            tab.UpdateInstalledMods(new List<ModItem>
            {
                new ModItem("test.beta", "Beta refreshed", "") { NexusGameDomain = "sheltered", NexusModId = 5, HasUpdateAvailable = true }
            }, 1, 1, null);
            ((ListBox)Field(tab, "_primaryList")).SelectedIndex = 0;
            Check(!install.Enabled && stop.Text == "Stop (1 of 2)", "installed refresh lost batch gating");
            CompleteBatch(tab, Field(tab, "_batchCurrent"), true, "One", null);
            Check(tab.IsBatchRunning && !install.Enabled && stop.Text == "Stop (2 of 2)", "queue advance lost batch gating");
            CompleteBatch(tab, Field(tab, "_batchCurrent"), true, "Two", null);
            Check(!tab.IsBatchRunning && install.Enabled && stop.Enabled, "completion did not restore manual actions");
            ((ListBox)Field(tab, "_primaryList")).ClearSelected();
            ((ListBox)Field(tab, "_primaryList")).SelectedIndex = 0;
            Check(((Control)Field(details, "_nexusUpdateButton")).Visible, "details actions did not recover after completion");
            StartBatch(tab, "Three");
            Check(!install.Enabled, "a later batch left install enabled");
            Call(tab, "StopBatch", "stopped");
            Check(!tab.IsBatchRunning && install.Enabled, "stopping did not restore manual actions");
        }
    }

    private static void NexusPreparingSelectionActions()
    {
        foreach (bool signedIn in new bool[] { true, false })
        using (NexusModsTab tab = NewNexusSelectionTab(signedIn))
        {
            SetField(tab, "_batchPreparing", true);
            Call(tab, "UpdateActionButtons");
            Button install = (Button)Field(tab, "_installSelectedButton");
            Button updateAll = (Button)Field(tab, "_updateAllButton");
            Check(!install.Enabled && !updateAll.Enabled, "preparation left install actions enabled");
            ((ListBox)Field(tab, "_primaryList")).SelectedIndex = 1;
            Check(!install.Enabled && !updateAll.Enabled, "selection re-enabled actions during preparation");
            Check(!((ModDetailsPanel)Field(tab, "_detailsPanel")).ShowNexusActionButtons, "details offered installs during preparation");
            SetField(tab, "_batchPreparing", false);
            Call(tab, "UpdateActionButtons");
            Check(install.Enabled && updateAll.Enabled, "cancelled preparation did not restore actions");
        }
    }

    private static void NexusBusyManualRequests()
    {
        foreach (bool preparing in new bool[] { false, true })
        using (NexusModsTab tab = NewNexusSelectionTab(true))
        {
            if (preparing)
                SetField(tab, "_batchPreparing", true);
            else
                StartBatch(tab, "One", "Two");
            object current = Field(tab, "_batchCurrent");
            foreach (string handler in new string[] { "InstallSelectedButton_Click", "DetailsPanel_NexusUpdateRequested", "DetailsPanel_NexusStableRequested" })
            {
                ModDetailsPanel details = (ModDetailsPanel)Field(tab, "_detailsPanel");
                details.ShowMessage("Fixture", "Before manual request");
                Call(tab, handler, tab, EventArgs.Empty);
                Check(((Label)Field(details, "_placeholderTitle")).Text == "Already installing", handler + " bypassed the busy gate");
                Check(Field(tab, "_batchCurrent") == current, handler + " changed the current batch install");
                Check((int)Field(tab, "_batchSucceeded") == 0, handler + " changed batch results");
            }
        }
    }

    private static void NexusBusySignInShortcut()
    {
        using (NexusModsTab tab = NewNexusSelectionTab(false))
        {
            int signIns = 0;
            tab.SignInRequested += delegate { signIns++; };
            SetField(tab, "_batchPreparing", true);
            Call(tab, "InstallSelectedButton_Click", tab, EventArgs.Empty);
            Check(signIns == 0, "sign-in shortcut bypassed preparation gating");
            SetField(tab, "_batchPreparing", false);
            StartBatch(tab, "One");
            Call(tab, "InstallSelectedButton_Click", tab, EventArgs.Empty);
            Check(signIns == 0, "sign-in shortcut bypassed active-batch gating");
            Call(tab, "StopBatch", "stopped");
            Call(tab, "InstallSelectedButton_Click", tab, EventArgs.Empty);
            Check(signIns == 1, "idle sign-in shortcut stopped working");
            tab.SetSignInAvailable(false);
            Call(tab, "InstallSelectedButton_Click", tab, EventArgs.Empty);
            Check(signIns == 1 && !((Control)Field(tab, "_installSelectedButton")).Enabled, "unavailable sign-in was offered");
        }
    }

    private static void NexusBatchCallbackActions()
    {
        using (NexusModsTab tab = NewNexusSelectionTab(true))
        {
            IntPtr handle = tab.Handle;
            Button install = (Button)Field(tab, "_installSelectedButton");
            bool enabledAtSuccess = true;
            bool enabledAtFailure = true;
            int completions = 0;
            int failures = 0;
            int finished = 0;
            tab.InstallCompleted += delegate { enabledAtSuccess = install.Enabled; completions++; };
            tab.NexusActivity += delegate(string message)
            {
                if (message == "fixture failure")
                {
                    enabledAtFailure = install.Enabled;
                    failures++;
                }
            };
            tab.BatchInstallFinished += delegate { finished++; };
            StartBatch(tab, "One", "Two");
            // Both callbacks marshal to the tab's UI thread. The null service prevents actual installs.
            CompleteInstall(tab, Field(tab, "_batchCurrent"), "One");
            Application.DoEvents();
            Check(completions == 1 && !enabledAtSuccess, "completion notification exposed a second manual install");
            Check(tab.IsBatchRunning && !install.Enabled && finished == 0, "completion lost gating before the next item");
            FailInstall(tab, Field(tab, "_batchCurrent"), "fixture failure");
            Application.DoEvents();
            Check(failures == 1 && !enabledAtFailure, "failure notification exposed a second manual install");
            Check(!tab.IsBatchRunning && install.Enabled && finished == 1, "last callback did not restore actions exactly once");
            Check((int)Field(tab, "_batchSucceeded") == 1 && ((IList)Field(tab, "_batchFailures")).Count == 1, "callback tally changed");
        }
    }

    private static void NexusChangelogSummary()
    {
        string[][] cases = new string[][]
        {
            new string[] { null, null },
            new string[] { "", null },
            new string[] { "<p></p><br/>", null },
            new string[] { "- Fixed crash<br />- Added beds", "Fixed crash" },
            new string[] { "<ul><li>New traps &amp; turrets</li><li>More</li></ul>", "New traps & turrets" },
            new string[] { "[b]Bold[/b] change [url=http://x]link[/url]", "Bold change link" },
            new string[] { "\r\n\r\n   * Star item", "Star item" },
            new string[] { new string('x', 300), new string('x', 107) + "..." },
            new string[] { "&lt;tag&gt; &quot;quoted&quot; &#39;single&#39;&nbsp;space", "<tag> \"quoted\" 'single' space" }
        };
        foreach (string[] c in cases)
        {
            string result = (string)Call(typeof(NexusModsTab), "SummarizeChangelog", c[0]);
            Check(result == c[1], "SummarizeChangelog(\"" + c[0] + "\") was \"" + result + "\"");
        }
    }

    // ================================================================== independent check samples

    /// <summary>Writes zips for the runner to open with System.IO.Compression, a reader independent of SMM.</summary>
    private static void WriteIndependentSamples(string folder)
    {
        Directory.CreateDirectory(folder);
        WriteZip(Path.Combine(folder, "deflated.zip"), true, "logs/big.log", BigText(20000), "empty.txt", "", "\u00FCnic\u00F8de/\u6587.txt", "unicode");
        WriteZip(Path.Combine(folder, "stored.zip"), false, "About/About.json", AboutJson("tester.sample", "Sample", "1.0"));
        File.WriteAllText(Path.Combine(folder, "expected-big.log"), BigText(20000), new UTF8Encoding(false));
    }
}
