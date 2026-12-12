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
            failures += Run("Failed backup stops the save before writing mod data", RejectFailedBackup);
            failures += Run("Immediately load a restored deleted slot", LoadRestoredDeletedSlot);
            Console.WriteLine($"Save flow contracts: {5 - failures} passed, {failures} failed, 0 skipped.");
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
            Console.WriteLine("FAIL " + name + ". " + ex.Message);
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
        Require(Save(2) && Save(3), "Saving into established Slot 4 failed.");
        Require(ReadDay(4) == 3 && ReadModDay(4) == 3, "Live Slot 4 should contain Day 3 in both files.");
        Require(SaveBackupService.TryGetCustomTimelineKey(SaveRuntimeState.ActiveCustomSave, out string key),
            "Slot 4 has no backup timeline.");
        var snapshots = SaveBackupService.ListSnapshots(key, SaveBackupSnapshotSortOrder.NewestFirst);
        Require(snapshots.Count == 2, $"Expected one backup per overwrite, got {snapshots.Count}.");
        Require(SaveBackupService.RestoreSnapshot(snapshots[0], out string error), "Restore failed: " + error);
        int xmlDay = ReadDay(4);
        int modDay = ReadModDay(4);
        Require(xmlDay == 2 && modDay == 2, $"Expected Day 2 in both files; restored XML Day {xmlDay}, mod Day {modDay}.");
    }

    private static void RejectFailedBackup()
    {
        string backups = DirectoryProvider.SaveBackupsRoot;
        string displaced = backups + ".fixture-original";
        Directory.Move(backups, displaced);
        try
        {
            File.WriteAllText(backups, "Block backup directory creation.");
            byte[] savedXml = File.ReadAllBytes(DirectoryProvider.EntryPath(Scenario, 4, false));
            byte[] savedModData = File.ReadAllBytes(ModDataPath(4));
            bool success = Save(4);
            bool xmlUnchanged = savedXml.SequenceEqual(File.ReadAllBytes(DirectoryProvider.EntryPath(Scenario, 4, false)));
            bool modUnchanged = savedModData.SequenceEqual(File.ReadAllBytes(ModDataPath(4)));
            Require(!success && xmlUnchanged && modUnchanged,
                $"Save succeeded: {success}; XML unchanged: {xmlUnchanged}; mod data unchanged: {modUnchanged}.");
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
