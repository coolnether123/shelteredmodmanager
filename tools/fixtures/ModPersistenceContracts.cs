using System;
using System.Collections.Generic;
using System.IO;
using ModAPI.Core;
using ModAPI.Persistence;

namespace ModAPI.Core
{
    // Host seams for isolated persistence tests.
    public interface ISaveSystem
    {
        string GetCurrentSlotPath();
        int ActiveSlotIndex { get; }
        void RegisterModData<T>(string key, T data, Action<T> migrationCallback = null) where T : class;
    }
    internal static class MMLog
    {
        internal static void WriteDebug(string value) { }
        internal static void WriteInfo(string value) { }
        internal static void WriteWarning(string value) { }
        internal static void WriteError(string value) { }
        internal static void WarnOnce(string key, string value) { }
    }
    internal static class PluginRunner { internal static bool IsQuitting = false; }
    internal static class GameRuntimeApiIds
    {
        internal const string GameLifecycle = "lifecycle", SaveRuntime = "save";
    }
    internal static class ModAPIRegistry
    {
        internal static readonly Dictionary<string, object> Values = new Dictionary<string, object>();
        internal static bool IsAPIRegistered(string key) { return Values.ContainsKey(key); }
        internal static T GetAPI<T>(string key) { return (T)Values[key]; }
    }
}

public static class ModPersistenceContracts
{
    private static int _checks;
    private static void Check(bool result, string name)
    {
        if (!result) throw new Exception(name);
        _checks++;
    }
    public static void Run(string root)
    {
        Host host = new Host(root);
        ModAPIRegistry.Values[GameRuntimeApiIds.GameLifecycle] = host;
        ModAPIRegistry.Values[GameRuntimeApiIds.SaveRuntime] = host;
        SaveSystemImpl first = SaveSystemImpl.GetForMod("test.mod");
        SaveSystemImpl second = SaveSystemImpl.GetForMod("test.mod");
        Check(object.ReferenceEquals(first, second), "plugins share the mod registry");
        Data a = new Data(), b = new Data();
        first.RegisterModData("a", a);
        second.RegisterModData("b", b);
        a.Value = 11; b.Value = 22;
        host.Save();
        string file = Path.Combine(root, "mods/test.mod/data.json");
        string saved = File.ReadAllText(file);
        Check(saved.Contains("\"a\"") && saved.Contains("\"b\""), "both plugins save their entries");
        SaveSystemImpl.GetForMod("test.mod");
        host.Save();
        Check(File.ReadAllText(file) == saved, "empty plugin does not erase entries");
        a.Value = 99; b.Value = 99;
        host.Load();
        Check(a.Value == 11 && b.Value == 22, "load restores both plugins");
        Check(a.Restores == 1 && b.Restores == 1, "callbacks run once across load phases");
        a.Value = 77; b.Value = 88;
        host.Load();
        Check(a.Value == 11 && b.Value == 22 && a.Restores == 2, "same save reload restores state and callbacks");
        a.FailPrepare = true;
        host.Save();
        Check(File.ReadAllText(file) == saved, "preparation failure preserves previous file");
        a.FailPrepare = false; a.FailLegacy = true;
        host.Save();
        Check(File.ReadAllText(file) == saved, "legacy preparation failure preserves previous file");
        a.FailLegacy = false;
        int[] array = new int[] { 3, 4 };
        first.RegisterModData("array", array);
        host.Save(); array[0] = 90;
        host.Load();
        Check(array[0] == 3 && array[1] == 4, "root array restores in place");
        bool rejected = false;
        try { PersistenceFieldGraphSerializer.DeserializeOverwrite("[1]", array); }
        catch (FormatException) { rejected = true; }
        Check(rejected && array[0] == 3, "array length mismatch fails without mutation");
        Check(!object.ReferenceEquals(first, SaveSystemImpl.GetForMod("other.mod")), "different mods retain separate registries");
        Data other = new Data { Value = 7 };
        SaveSystemImpl.GetForMod("other.mod").RegisterModData("other", other);
        a.Value = 11; b.Value = 22;
        host.Save();
        string shelterA = File.ReadAllText(file);
        a.Value = 81; b.Value = 82; array[0] = 83; other.Value = 84;
        SaveSystemImpl.PrecalculateShutdownData();
        int restoresBeforeNewGame = a.Restores;
        int migrations = 0;
        first.RegisterModData("migration", new Data(), delegate(Data data) { migrations++; });
        bool callbackSawDefaults = false;
        host.NewGame += delegate { callbackSawDefaults = a.Value == 0 && b.Value == 0 && other.Value == 7; a.Value = 5; };
        host.UseSlot(Path.Combine(root, "shelter-b"));
        host.StartNewGame();
        Check(callbackSawDefaults && a.Value == 5, "New Game resets every mod before callbacks initialize data");
        Check(array[0] == 3 && array[1] == 4, "New Game resets registered arrays in place");
        Check(a.Restores == restoresBeforeNewGame && migrations == 0, "New Game does not invoke load callbacks or migrations");
        Check(object.ReferenceEquals(first, SaveSystemImpl.GetForMod("test.mod")), "New Game preserves registry and registered object references");
        PluginRunner.IsQuitting = true;
        host.Save();
        PluginRunner.IsQuitting = false;
        a.Value = 90; b.Value = 91; other.Value = 92;
        host.Load();
        Check(a.Value == 5 && b.Value == 0 && other.Value == 7, "first save of New Game contains defaults and callback state, not the shutdown cache");
        Check(File.ReadAllText(file) == shelterA, "New Game leaves the previous shelter file intact");
        host.UseSlot(root);
        host.Load();
        Check(a.Value == 11 && b.Value == 22 && other.Value == 7, "loading the previous shelter still restores its state");
        SaveSystemImpl.ResetForNewGame();
        host.CompleteLoad();
        Check(a.Value == 11 && b.Value == 22, "New Game clears the prepared-load key for the same save context");

        var guarded = new GuardedData();
        SaveSystemImpl.GetForMod("guarded.mod").RegisterModData("age", guarded);
        string guardedFile = Path.Combine(root, "mods/guarded.mod/data.json");
        host.Save();
        Check(!File.Exists(guardedFile), "deferred snapshot creates no file");
        guarded.Age = 832;
        host.Save();
        string populated = File.ReadAllText(guardedFile);
        Check(populated.Contains("832"), "ready snapshot writes the age");
        guarded.Age = 0;
        host.Save();
        Check(File.ReadAllText(guardedFile) == populated, "deferred snapshot preserves the populated file");
        SaveSystemImpl.PrecalculateShutdownData();
        PluginRunner.IsQuitting = true;
        host.Save();
        PluginRunner.IsQuitting = false;
        Check(File.ReadAllText(guardedFile) == populated, "shutdown cannot replace the populated file with a deferred snapshot");
        var empty = SaveSystemImpl.GetForMod("empty.mod");
        string emptyFile = Path.Combine(root, "mods/empty.mod/data.json");
        string oldFile = Path.Combine(root, "mods/empty-old.mod/data.json");
        Directory.CreateDirectory(Path.GetDirectoryName(oldFile));
        File.WriteAllText(oldFile, saved);
        SaveSystemImpl.GetForMod("empty-old.mod");
        host.Save();
        bool skipEmpty = !File.Exists(emptyFile) && File.ReadAllText(oldFile) == saved;
        int oldCallback = 0;
        empty.RegisterModData("new-key", new Data(), delegate(Data data) { oldCallback++; });
        empty.RegisterModData("new-key", new Data());
        host.Load();
        bool clearedCallback = oldCallback == 0;
        Console.WriteLine((skipEmpty ? "PASS" : "FAIL") + " #8 empty registries create no file or overwrite old data.");
        Console.WriteLine((clearedCallback ? "PASS" : "FAIL") + " #25 re-registration clears the old migration.");
        if (!skipEmpty || !clearedCallback)
            throw new Exception("Persistence review regressions failed.");
        _checks += 2;
        using (var startup = first.BeginRegistration())
        {
            first.RegisterModData("a", new Data { Value = 999 });
            first.RegisterModData("failed", new Data { Value = 999 });
        }
        using (var startup = second.BeginRegistration())
        {
            second.RegisterModData("sibling", new Data { Value = 321 });
            startup.Commit();
        }
        File.WriteAllText(file, "{\"entries\":[{\"key\":\"failed\",\"json\":\"{\\\"Value\\\":123}\"}]}");
        a.Value = 456;
        host.Save();
        string afterFailure = File.ReadAllText(file);
        Check(afterFailure.Contains("123") && afterFailure.Contains("321") && afterFailure.Contains("456") &&
            !afterFailure.Contains("999"), "failed startup keeps its old data and leaves successful siblings registered");
        var store = new ModPersistenceStore("broken.mod");
        string broken = store.GetCurrentFilePath(root);
        Directory.CreateDirectory(Path.GetDirectoryName(broken));
        File.WriteAllText(broken, "{incomplete");
        string update = store.Serialize(new Dictionary<string, object> { { "data", new Data() } }, null);
        bool reportedIoFailure = false;
        try { store.Write(root, update, true); }
        catch (IOException error) { reportedIoFailure = error.Message.Contains("Could not preserve older data"); }
        catch (Exception error) { Console.WriteLine("Wrong persistence error type: " + error.GetType().FullName); }
        Check(reportedIoFailure && File.ReadAllText(broken) == "{incomplete",
            "corrupt prior data reports a game-runtime-compatible I/O error without overwriting the file");
        Console.WriteLine("Persistence contracts: " + _checks + " passed, 0 failed.");
    }

    private sealed class GuardedData : IModPersistenceWriteGuard
    {
        public int Age;
        public bool CanWrite { get { return Age > 0; } }
    }
    private sealed class Data : IModPersistenceLifecycle, IModPersistenceLogic
    {
        public int Value;
        [NonSerialized] public int Restores;
        [NonSerialized] public bool FailPrepare, FailLegacy;
        public void PrepareForSave(IModSaveContext context)
        {
            if (FailPrepare) { Value = 0; throw new Exception("prepare failure"); }
        }
        public void OnSaving(IModSaveContext context)
        {
            if (FailLegacy) { Value = 0; throw new Exception("legacy failure"); }
        }
        public void OnLoaded(IModSaveContext context) { }
        public void RestoreAfterLoad(IModSaveContext context) { Restores++; }
        public bool ValidateAfterLoad(IModSaveContext context, out string message) { message = null; return true; }
    }
    private sealed class Host : IGameLifecycleSource, ISaveRuntimeAdapter
    {
        private string _root;
        internal Host(string root) { _root = root; }
        public event Action<object> BeforeSave, BeforeLoadSceneContents, AfterLoad;
        public event Action SessionStarted { add { } remove { } }
        public event Action NewGame;
        internal void UseSlot(string root) { _root = root; }
        internal void StartNewGame() { SaveSystemImpl.ResetForNewGame(); if (NewGame != null) NewGame(); }
        internal void CompleteLoad() { AfterLoad(null); }
        internal void Save() { BeforeSave(null); }
        internal void Load() { BeforeLoadSceneContents(null); AfterLoad(null); AfterLoad(null); }
        public string GetCurrentSlotPath() { return _root; }
        public int ActiveSlotIndex { get { return 1; } }
        public IModSaveContext GetCurrentSaveContext() { return new ModSaveContext(_root, 1, "standard", "same-save", null); }
        public void EnsureRuntimeReady() { }
        public void ResetRuntimeState() { }
        public string GetQuitHeartbeatDetail() { return "test"; }
    }
}
