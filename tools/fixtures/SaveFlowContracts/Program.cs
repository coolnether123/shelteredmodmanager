using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using ModAPI.Core;
using ModAPI.Persistence;
using ShelteredAPI.Core;
using ShelteredAPI.Events;
using ShelteredAPI.Saves;
using ShelteredAPI.Saves.Backups;
using ShelteredAPI.Saves.Paging;
using ShelteredAPI.Saves.Runtime;
using Smm.Saves;

internal static class Program
{
    private const string ModId = "com.test.saveflow";
    private const string Scenario = "Standard";
    private const SaveManager.SaveType Transport = SaveManager.SaveType.Slot1;
    private static readonly Counter State = new Counter();
    private static readonly PlatformSaveOperationService Platform =
        new PlatformSaveOperationService(new PlatformSave_Base());

    private sealed class Counter
    {
        public int Day = 0;
    }

    private static int Main()
    {
        string root = Path.Combine(Path.GetTempPath(), "smm-save-flow-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            ModApiPaths.Root = root;
            UnityEngine.Application.persistentDataPath = Path.Combine(root, "vanilla");
            Directory.CreateDirectory(UnityEngine.Application.persistentDataPath);
            ModAPIRegistry.RegisterAPI(GameRuntimeApiIds.SaveRuntime, new ShelteredSaveRuntimeAdapter());
            ModAPIRegistry.RegisterAPI(GameRuntimeApiIds.GameLifecycle, new ShelteredGameLifecycleSource());
            SaveSystemImpl.GetForMod(ModId).RegisterModData("counter", State);
            SaveManager.instance = new SaveManager();

            int failures = 0;
            failures += Run("Each new save dispatches the callback once without a StartSave patch", DispatchSavePasses);
            failures += Run("First expanded-slot save preserves Slot 1 mod data", FirstExpandedSave);
            failures += Run("Restored XML and mod data come from the same save", RestoreMatchingBackup);
            failures += Run("An unavailable backup store does not block a save", SaveWithUnavailableBackupStore);
            failures += Run("Immediately load a restored deleted slot", LoadRestoredDeletedSlot);
            failures += Run("#7 Auto-load resolves the same family after slot organization", OrganizeAndAutoLoad);
            failures += Run("#11 CreateNext leaves reusable options unchanged", CreateNextLeavesOptionsUnchanged);
            failures += Run("#18 Scenario session cleanup leaves Standard and mirrored sessions intact", ScenarioCleanupIgnoresBuiltIns);
            failures += Run("#22 Editing returned entries cannot redirect a delete", SaveEntriesAreDetached);
            failures += Run("#23 Scenario transport reservations notify on acquisition and release", ScenarioReservationEvents);
            failures += Run("#14 Unsupported extraJson warns the calling mod once", ExtraJsonWarning);
            Console.WriteLine($"Save flow contracts: {11 - failures} passed, {failures} failed, 0 skipped.");
            return failures == 0 ? 0 : 1;
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    private static void DispatchSavePasses()
    {
        int calls = 0;
        Action<SaveData> count = _ => calls++;
        GameEvents.OnBeforeSave += count;
        try
        {
            var manager = new SaveManager();
            GameEvents.TryRaiseBeforeSave(manager);
            GameEvents.TryRaiseBeforeSave(manager);
            Require(calls == 1, $"The first save fired {calls} callbacks instead of one.");

            manager.m_data = new SaveData();
            GameEvents.TryRaiseBeforeSave(manager);
            GameEvents.TryRaiseBeforeSave(manager);
            Require(calls == 2, $"Two consecutive saves fired {calls} callbacks instead of two.");
        }
        finally
        {
            GameEvents.OnBeforeSave -= count;
            GameEvents.ResetSaveFlags();
        }
    }

    private static int Run(string name, Action test)
    {
        try
        {
            test();
            Console.WriteLine("PASS " + name);
            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("FAIL " + name + ". " + ex);
            return 1;
        }
    }

    private static void FirstExpandedSave()
    {
        string slotOneXml = DirectoryProvider.EntryPath(Scenario, 1, true);
        File.WriteAllBytes(slotOneXml, SaveXml(42));
        string slotOneData = ModDataPath(1);
        Directory.CreateDirectory(Path.GetDirectoryName(slotOneData));
        File.WriteAllText(slotOneData, """{"entries":[{"key":"counter","json":"{\"Day\":42}"}]}""");
        byte[] original = File.ReadAllBytes(slotOneData);

        var scope = new SlotPagingScope(Scenario, Transport, 4, null);
        Require(scope.FindByUIPosition(1, 1, 3, true) == null, "Slot 4 must start empty.");
        var entry = scope.Create(new SaveCreateOptions
        {
            name = "New Game",
            absoluteSlot = scope.GetAbsoluteSlot(1, 0, 3)
        });
        SaveRuntimeState.QueueSave(scope.GetTransportSaveType(0), scope.StorageScenarioId, entry.id);
        SaveManager.instance.SetCurrentSlot(scope.GetTransportSlotNumber(0));

        Require(Save(1), "First expanded-slot save was rejected.");
        Require(ReadDay(4) == 1, "Slot 4 XML did not receive the first save.");
        bool unchanged = original.SequenceEqual(File.ReadAllBytes(slotOneData));
        bool created = File.Exists(ModDataPath(4));
        Require(unchanged && created, $"Slot 1 mod data unchanged: {unchanged}; Slot 4 mod data created: {created}.");
        Require(ReadModDay(4) == 1, "Slot 4 mod data did not receive the first save.");
    }

    private static void RestoreMatchingBackup()
    {
        Require(Save(2), "Saving into established Slot 4 failed.");
        Require(!SaveBackupService.TryGetCustomTimelineKey(SaveRuntimeState.ActiveCustomSave, out _),
            "Ordinary saves created a backup lineage.");
        Require(SaveBackupService.BackupCustomEntryBeforeOverwrite(SaveRuntimeState.ActiveCustomSave),
            "The explicit recovery snapshot failed.");
        Require(Save(3), "Saving after an explicit snapshot failed.");
        Require(ReadDay(4) == 3 && ReadModDay(4) == 3, "Live Slot 4 should contain Day 3 in both files.");
        Require(SaveBackupService.TryGetCustomTimelineKey(SaveRuntimeState.ActiveCustomSave, out string key),
            "Slot 4 has no backup timeline.");
        var snapshots = SaveBackupService.ListSnapshots(key, SaveBackupSnapshotSortOrder.NewestFirst);
        Require(snapshots.Count == 1, $"Expected only the explicit snapshot, got {snapshots.Count}.");
        Require(SaveBackupService.RestoreSnapshot(snapshots[0], out string error), "Restore failed: " + error);
        Require(SaveBackupService.CountSnapshots(key) == 2, "Restore did not preserve the current slot.");
        int xmlDay = ReadDay(4);
        int modDay = ReadModDay(4);
        Require(xmlDay == 2 && modDay == 2, $"Expected Day 2 in both files; restored XML Day {xmlDay}, mod Day {modDay}.");
    }

    private static void SaveWithUnavailableBackupStore()
    {
        string backups = DirectoryProvider.SaveBackupsRoot;
        string displaced = backups + ".fixture-original";
        Directory.Move(backups, displaced);
        try
        {
            File.WriteAllText(backups, "Block backup directory creation.");
            Require(Save(4), "An unavailable backup store blocked the ordinary save.");
            Require(ReadDay(4) == 4 && ReadModDay(4) == 4,
                "The save callback and XML write must both reach Slot 4.");
        }
        finally
        {
            File.Delete(backups);
            Directory.Move(displaced, backups);
        }
    }

    private static bool Save(int day)
    {
        State.Day = day;
        SaveManager.instance.m_data = new SaveData();
        GameEvents.TryRaiseBeforeSave(SaveManager.instance);
        return Platform.Save(Transport, SaveXml(day));
    }

    private static void LoadRestoredDeletedSlot()
    {
        SaveRuntimeState.ClearActiveCustomSession();
        Require(ExpandedVanillaSaves.Overwrite("Standard_4", new SaveOverwriteOptions(), SaveXml(7, "SlotFour")) != null,
            "Could not seed Slot 4.");
        Require(ExpandedVanillaSaves.Overwrite("Standard_5", new SaveOverwriteOptions(), SaveXml(9, "SlotFive")) != null,
            "Could not seed Slot 5.");
        Require(SaveBackupService.BackupBeforeDelete(Scenario, 4, out string error), "BeforeDelete backup failed. " + error);
        Require(ExpandedVanillaSaves.DeleteBySlot(4), "Slot 4 deletion failed.");
        var visible = ExpandedVanillaSaves.List();
        Require(visible.Any(entry => entry.absoluteSlot == 5) && visible.All(entry => entry.absoluteSlot != 4),
            "Refreshing the page should show Slot 5 with Slot 4 empty.");
        Require(SaveBackupService.TryFindTimelineKey("CustomSlot", Scenario, 4, out string key),
            "Empty Slot 4 has no archive timeline.");
        var snapshot = SaveBackupService.ListSnapshots(key, SaveBackupSnapshotSortOrder.NewestFirst)[0];
        Require(SaveBackupService.RestoreSnapshot(snapshot, out error), "BeforeDelete restore failed. " + error);
        Require(File.Exists(DirectoryProvider.EntryPath(Scenario, 4, false)), "Restore did not return Slot 4 XML.");

        var load = new PlatformLoadOperationService(new PlatformSave_Base());
        SaveRuntimeState.QueueLoad(Transport, snapshot.ScenarioId, snapshot.SaveId);
        Require(load.Load(Transport), "The immediate load of restored Slot 4 failed.");
        Require(load.GetLoadedData(out byte[] bytes), "The loaded Slot 4 did not supply XML.");
        var data = XDocument.Parse(Encoding.UTF8.GetString(bytes)).Root;
        Require(snapshot.Entry?.absoluteSlot == 4 && snapshot.Entry.id == snapshot.SaveId
            && (string)data.Element("FamilyName") == "SlotFour" && (int)data.Element("DaysSurvived") == 7,
            "The restored entry and immediately loaded data must identify Slot 4's family.");
    }

    private static void OrganizeAndAutoLoad()
    {
        SaveRuntimeState.ClearActiveCustomSession();
        string originalSlot = DirectoryProvider.SlotRoot(Scenario, 4, false);
        if (Directory.Exists(originalSlot))
            Directory.Move(originalSlot, Path.Combine(ModApiPaths.Root, "previous-slot-four"));
        var desired = SaveXml(53, "Selected");
        var other = SaveXml(11, "Different");
        SeedStandardSlot(5, desired);
        SeedStandardSlot(6, other);
        string lineage = SaveBackupLineageStore.EnsureCustomLineageId(DirectoryProvider.SlotRoot(Scenario, 5, false));
        Require(lineage != null, "Could not seed the selected family lineage.");
        string identity = AutoLoadSaveIdentity.Compute(desired);
        ((SaveRegistryCore)ExpandedVanillaSaves.Instance).RunCondense();
        Require(SaveRegistryCore.TryResolveAutoLoadSlot(5, identity, out int slot, out string contentHash) &&
            slot == 4 && contentHash == identity,
            "Identity did not follow the requested family to Slot 4.");

        var load = new PlatformLoadOperationService(new PlatformSave_Base());
        SaveRuntimeState.QueueLoad(Transport, Scenario, "Standard_4", identity);
        Require(load.Load(Transport) && load.GetLoadedData(out byte[] bytes) && bytes.SequenceEqual(desired),
            "The platform did not load the exact selected save.");
        var progressed = SaveXml(54, "Selected");
        File.WriteAllBytes(DirectoryProvider.EntryPath(Scenario, 4, false), progressed);
        SaveRuntimeState.QueueLoad(Transport, Scenario, "Standard_4", identity);
        Require(!load.Load(Transport) && !load.GetLoadedData(out _), "A changed save was allowed through the queued load.");
        Require(!SaveRegistryCore.TryResolveAutoLoadSlot(5, identity, out _, out _), "A missing snapshot resolved to a different save.");
        Require(SaveRegistryCore.TryResolveAutoLoadSlot(5, AutoLoadSaveIdentity.FromLineage(lineage), out slot, out contentHash)
            && slot == 4 && contentHash == AutoLoadSaveIdentity.Compute(progressed),
            "Campaign identity should still resolve after progress changes the snapshot.");

        File.WriteAllBytes(DirectoryProvider.EntryPath(Scenario, 4, false), desired);
        File.WriteAllBytes(DirectoryProvider.EntryPath(Scenario, 5, false), desired);
        Require(!SaveRegistryCore.TryResolveAutoLoadSlot(5, identity, out _, out _), "Duplicate exact matches should be refused.");
    }

    private static void CreateNextLeavesOptionsUnchanged()
    {
        const string custom = "test.next";
        var options = new SaveCreateOptions { name = "First" };
        var first = ShelteredSaves.CreateNextScenario(custom, options);
        Require(ShelteredSaves.OverwriteScenario(custom, first.id, null, SaveXml(4)) != null, "Could not write the first save.");
        var second = ShelteredSaves.CreateNextScenario(custom, options);
        Require(options.absoluteSlot == 0 && options.name == "First" && first.absoluteSlot == 1 && second.absoluteSlot == 2,
            "CreateNext changed its input or reused the first slot.");
    }

    private static void ScenarioCleanupIgnoresBuiltIns()
    {
        var standard = new SaveEntry { id = "Standard_4", scenarioId = Scenario, absoluteSlot = 4 };
        SaveRuntimeState.SetActiveCustomSession(Transport, standard);
        Require(ShelteredSaves.GetActiveScenarioSave() == null, "Standard appeared as a custom scenario.");
        ShelteredSaves.ClearActiveScenarioSession();
        Require(SaveRuntimeState.ActiveCustomSave == standard, "Scenario cleanup removed Standard.");

        SaveRuntimeState.SetActiveMirroredVanillaSession(Transport, standard, new VanillaSaveRoute());
        ShelteredSaves.ClearActiveScenarioSession();
        Require(ShelteredSaves.GetActiveScenarioSave() == null &&
            SaveRuntimeState.TryGetActiveMirroredVanillaSessionFor(Transport, out _), "Scenario cleanup affected the mirror.");

        var custom = new SaveEntry { id = "test.active_1", scenarioId = "test.active" };
        SaveRuntimeState.SetActiveCustomSession(Transport, custom);
        Require(ShelteredSaves.GetActiveScenarioSave()?.id == custom.id, "Custom scenario was hidden.");
        ShelteredSaves.ClearActiveScenarioSession();
        Require(SaveRuntimeState.ActiveCustomSave == null, "Custom scenario was not cleared.");
    }

    private static void SaveEntriesAreDetached()
    {
        SeedStandardSlot(4, SaveXml(43, "Target"));
        SeedStandardSlot(5, SaveXml(17, "Neighbor"));
        var original = ShelteredSaves.GetStandardSlot(4);
        string expectedId = original.id;
        int expectedDay = original.saveInfo.daysSurvived;
        original.absoluteSlot = 5;
        original.saveInfo.daysSurvived = -1;
        ShelteredSaves.GetStandard(expectedId).name = "changed returned entry";
        ShelteredSaves.ListStandard().Single(entry => entry.id == expectedId).absoluteSlot = 5;
        var reread = ShelteredSaves.GetStandard(expectedId);
        Require(reread.absoluteSlot == 4 && reread.saveInfo.daysSurvived == expectedDay && reread.name != "changed returned entry",
            "Mutations escaped into the catalog.");
        Require(ShelteredSaves.DeleteStandard(expectedId) && !File.Exists(DirectoryProvider.EntryPath(Scenario, 4, false)) &&
            File.Exists(DirectoryProvider.EntryPath(Scenario, 5, false)), "Deletion touched a different slot.");
    }

    private static void SeedStandardSlot(int slot, byte[] xml)
    {
        string path = DirectoryProvider.EntryPath(Scenario, slot, true);
        File.WriteAllBytes(path, xml);
        ExpandedVanillaSaves.InvalidateCache();
    }

    private static void ScenarioReservationEvents()
    {
        var observed = new System.Collections.Generic.List<SlotReservation>();
        ReservationChangedEvent handler = (slot, reservation) => observed.Add(reservation);
        ShelteredAPI.Saves.Events.OnReservationChanged += handler;
        try
        {
            SaveRuntimeState.QueueSave(Transport, "test.reservation", "test.reservation_1");
            SaveRuntimeState.QueueSave(Transport, "test.reservation", "test.reservation_1");
            SaveRuntimeState.ClearPendingSave(Transport);
            SaveRuntimeState.QueueSave(Transport, Scenario, "Standard_4");
            Require(observed.Count == 2 && observed[0].physicalSlot == 1 &&
                observed[0].usage == SaveSlotUsage.CustomScenario && observed[0].scenarioId == "test.reservation" &&
                observed[1].usage == SaveSlotUsage.Standard && observed[1].scenarioId == null,
                "Expected one reservation acquisition and one release.");
        }
        finally
        {
            ShelteredAPI.Saves.Events.OnReservationChanged -= handler;
            SaveRuntimeState.ClearPendingSave(Transport);
        }
    }

    private static void ExtraJsonWarning()
    {
        const string custom = "test.extra";
        ShelteredSaves.CreateScenario(custom, new SaveCreateOptions { extraJson = "{}" });
        ShelteredSaves.CreateNextScenario(custom, new SaveCreateOptions { extraJson = "{}" });
        var warnings = MMLog.Logs.Where(line => line.Contains("unsupported-save-extra-json")).ToArray();
        Require(warnings.Length == 1 && warnings[0].Contains("RegisterModData") &&
            warnings[0].Contains(typeof(Program).Assembly.GetName().Name), "Expected one actionable warning naming the caller.");
    }

    private static byte[] SaveXml(int day, string family = "Fixture")
    {
        return Encoding.UTF8.GetBytes($"<SaveData><FamilyName>{family}</FamilyName><DaysSurvived>{day}</DaysSurvived></SaveData>");
    }

    private static string ModDataPath(int slot)
    {
        return Path.Combine(DirectoryProvider.SlotRoot(Scenario, slot, false), "mods", ModId, "data.json");
    }

    private static int ReadDay(int slot)
    {
        return (int)XDocument.Load(DirectoryProvider.EntryPath(Scenario, slot, false)).Root.Element("DaysSurvived");
    }

    private static int ReadModDay(int slot)
    {
        using var store = JsonDocument.Parse(File.ReadAllText(ModDataPath(slot)));
        using var data = JsonDocument.Parse(store.RootElement.GetProperty("entries")[0].GetProperty("json").GetString());
        return data.RootElement.GetProperty("Day").GetInt32();
    }

    private static void Require(bool condition, string failure)
    {
        if (!condition)
            throw new InvalidOperationException(failure);
    }
}
