using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;

// Minimal Unity & Sheltered game stubs so unmodified ShelteredAPI & ModAPI sources compile headlessly.
namespace UnityEngine
{
    public static class Application
    {
        public static string version => "1.9";
        public static string persistentDataPath { get; set; } = "";
        public static string dataPath { get; set; } = "";
    }
    public static class Debug
    {
        public static void Log(object msg) { }
        public static void LogWarning(object msg) { }
        public static void LogError(object msg) { }
    }
    public static class JsonUtility
    {
        public static T FromJson<T>(string json) => default(T);
        public static string ToJson(object obj, bool pretty = false) => "{}";
    }
    public class Object { }
    public class Component : Object { }
    public class MonoBehaviour : Component { }
    public class Texture2D : Object { }
}

namespace HarmonyLib
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true)]
    public class HarmonyPatch : Attribute
    {
        public HarmonyPatch() { }
        public HarmonyPatch(Type t, string m) { }
        public HarmonyPatch(Type t, string m, Type[] p) { }
    }
}

public interface ISaveable { }
public class SaveData { public bool isFinished; }
public class BaseCharacter
{
    public enum DamageType { None, Bleeding, Weapon }
    public int health = 100;
}
public class FamilyMember : BaseCharacter
{
    public bool isAway;
    public BaseCharacter person;
    public int GetId() => 1;
}
public class FamilyManager
{
    public static FamilyManager Instance { get; set; }
    public List<FamilyMember> GetAllFamilyMembers() => new List<FamilyMember>();
}
public class BreachMan
{
    public static BreachMan instance { get; set; }
    public bool inProgress;
}
public class Obj_Integrity { }
public class ItemDefinition_Combat
{
    public enum DamageTypeEnum { Undefined, None }
}
public class TimeTriggerBatch { }
public static class GameTimeTriggerHelper
{
    public static event Action<TimeTriggerBatch> OnSixHourTick;
    public static event Action<TimeTriggerBatch> OnStaggeredTick;
}
public class EncounterCharacter
{
    public enum BattleLocation { Shelter, Wasteland, None, field, shelterBreach }
    public FamilyMember partyMember;
    public BaseCharacter visitor;
    public bool isDead;
    public bool isKnockedOut;
    public EncounterCharacter lastDamageFrom;
    public EncounterCharacter lastDamagedBy;
    public ItemDefinition_Combat.DamageTypeEnum lastDamageType;
    public BattleLocation GetCurrentBattleLocation => BattleLocation.None;
}
public class EncounterManager { public List<EncounterCharacter> player_encounter_chars; public List<EncounterCharacter> npc_encounter_chars; }
public class ExplorationParty { }
public class ExplorationManager
{
    public static ExplorationManager Instance { get; set; }
    public event Action<int> onPartyReturned;
    public ExplorationParty GetParty(int id) => null;
    public void RaiseParty(int id) => onPartyReturned?.Invoke(id);
}
public class GameTime
{
    public static int Day { get; set; } = 1;
    public static event Action newDay;
    public static void RaiseDay() => newDay?.Invoke();
}
public class PlatformSave_Base
{
    public virtual bool PlatformLoad(SaveManager.SaveType type) => false;

    public virtual bool PlatformGetLoadedData(out byte[] data)
    {
        data = null;
        return false;
    }

    public Dictionary<SaveManager.SaveType, byte[]> SavedVanilla = new Dictionary<SaveManager.SaveType, byte[]>();
    public virtual bool PlatformSave(SaveManager.SaveType type, byte[] data)
    {
        SavedVanilla[type] = data;
        return true;
    }
}
public class SaveManager
{
    public enum SaveType { Invalid = 0, Slot1 = 1, Slot2 = 2, Slot3 = 3, SlotSurrounded = 4, SlotStasis = 5, GlobalData = 6 }
    public static SaveManager instance;
    public bool isSaving;
    public bool isLoading;
    public SaveData m_data = new SaveData();
    private SaveType m_slotInUse = SaveType.Invalid;
    private SaveType m_currentType = SaveType.Invalid;
    public List<ISaveable> m_toLoad = new List<ISaveable>();

    public void SetCurrentSlot(int slotNumber)
    {
        m_slotInUse = (SaveType)slotNumber;
        m_currentType = (SaveType)slotNumber;
    }
}

namespace ModAPI.Core
{
    public static class GameRuntimeApiIds
    {
        public const string SaveRuntime = "ModAPI.SaveRuntime";
        public const string GameLifecycle = "ModAPI.GameLifecycle";
    }

    public static class RuntimeCompat
    {
        public static bool IsNullOrWhiteSpace(string s) => string.IsNullOrWhiteSpace(s);
        public static string ModApiVersion => "2.0.0";
    }

    public interface ISaveSystem
    {
        string GetCurrentSlotPath();
        int ActiveSlotIndex { get; }
        void RegisterModData<T>(string key, T data, Action<T> migrationCallback = null) where T : class;
    }

    public static class ModApiPaths
    {
        public static string Root { get; set; }
        public static string ModsRoot => Path.Combine(Root, "mods");
        public static string SmmRoot => Root;
        public static string ConfigPath => Path.Combine(Root, "config.json");
        public static string ModApiRoot => Path.Combine(Root, "mods", "ModAPI");
        public static string UserRoot => Path.Combine(Root, "user");
        public static string LibsRoot => Path.Combine(Root, "libs");
    }

    public class ModAbout
    {
        public string id;
        public string name;
        public string version;
        public string author;
        public string[] authors;
        public string missingModWarning;
        public string requiredModApiVersion;
        public string modApiVersion;
        public string requiredShelteredApiVersion;
        public string shelteredApiVersion;
    }

    public class ModEntry
    {
        public string Id;
        public string Name;
        public string Version;
        public bool IsEnabled = true;
        public ModAbout About = new ModAbout();
    }

    public static class ModRegistry
    {
        public static bool TryGetModByAssembly(Assembly asm, out ModEntry entry) { entry = null; return false; }
        public static IEnumerable<ModEntry> GetLoadedMods() { yield break; }
        public static List<ModEntry> GetAllMods() => new List<ModEntry>();
    }

    public static class ModAPIRegistry
    {
        private static readonly Dictionary<string, object> _apis = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public static void RegisterAPI(string id, object api) => _apis[id] = api;
        public static bool IsAPIRegistered(string id) => _apis.ContainsKey(id);
        public static T GetAPI<T>(string id) where T : class => _apis.TryGetValue(id, out var v) ? v as T : null;
    }

    public static class MMLog
    {
        public static List<string> Logs = new List<string>();
        public static void Write(string m) => Logs.Add("[INFO] " + m);
        public static void WriteInfo(string m) => Logs.Add("[INFO] " + m);
        public static void WriteDebug(string m) => Logs.Add("[DBG] " + m);
        public static void WriteWarning(string m) => Logs.Add("[WARN] " + m);
        public static void WriteError(string m) => Logs.Add("[ERR] " + m);
        public static void WriteException(Exception ex, string ctx) => Logs.Add("[EXC] " + ctx + ": " + ex);
        private static readonly HashSet<string> Warnings = new HashSet<string>();
        public static void WarnOnce(string k, string m)
        {
            if (Warnings.Add(k)) Logs.Add("[WARNONCE] " + k + ": " + m);
        }
        public static void Flush() { }
    }

    public static class ModRuntime
    {
        public static bool IsQuitting { get; set; }
        public static void MarkSaveExit(string stage, string detail) { }
        public static List<ModEntry> GetSuccessfullyLoadedModsSnapshot() => new List<ModEntry>();
    }

    public static class PluginRunner
    {
        public static bool IsQuitting { get; set; }
    }
}

namespace ModAPI.Harmony
{
    public enum PatchDomain { Save, Core, Gameplay, Events, Lifecycle, SaveSystem }
    public enum PatchStartupTiming { Early, Default, Late, BeforeMainMenu, Core, GameplayDeferred }
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
    public class PatchPolicyAttribute : Attribute
    {
        public PatchPolicyAttribute(PatchDomain domain, string reason) { }
        public PatchStartupTiming StartupTiming { get; set; }
        public bool AllowWithoutSave { get; set; }
        public string Owner { get; set; }
        public string Rationale { get; set; }
        public string TargetBehavior { get; set; }
        public string FailureMode { get; set; }
        public string RollbackStrategy { get; set; }
        public string FeatureId { get; set; }
    }

    public static class HarmonyBootstrap
    {
        public static string RetentionSetting { get; set; } = "10";
        public static string ReadManagerString(string key, string fallback) => key == "SaveBackupRetention" ? RetentionSetting : fallback;
        public static int ReadManagerInt(string key, int fallback) => fallback;
        public static bool ReadManagerBool(string key, bool fallback) => fallback;
    }
}

namespace ShelteredAPI.Queues
{
    public class PlayerQueueSnapshot { public bool IsAvailable; public int Count; public int Capacity; }
    public static class ShelteredQueues
    {
        public static PlayerQueueSnapshot GetPlayerQueue(int id) => null;
    }
}

namespace ShelteredAPI.Scenarios.Application.Selection
{
    public interface IScenarioSaveLibrary
    {
        bool ClearQueuedNewGameSave(SaveManager.SaveType saveType);
        bool ClearQueuedNewGameSaveIfMatches(SaveManager.SaveType saveType, string scenarioId, string saveId);
        bool ClearQueuedLoad(SaveManager.SaveType saveType);
        bool ClearQueuedLoadIfMatches(SaveManager.SaveType saveType, string scenarioId, string saveId);
    }
}

namespace ShelteredAPI.Scenarios.Composition
{
    public static class ScenarioRuntimeCompositionRoot
    {
        public static T Resolve<T>() => default(T);
    }
}

namespace ShelteredAPI.Saves
{
    public class ScenarioDefinition
    {
        public string id;
        public string version = "1.0";
    }
    public static class ScenarioRegistry
    {
        public static ScenarioDefinition GetScenario(string id) => new ScenarioDefinition { id = id, version = "1.0" };
    }
}

namespace ShelteredAPI.Saves.Runtime
{
    internal static class SaveManager_Injection_Patch
    {
        internal static void Inject(SaveManager mgr) { }
    }
    internal static class SaveRuntimeStatus
    {
        internal static bool IsQuitSaveCompleted { get; private set; }
        internal static void ResetQuitSaveCompleted() => IsQuitSaveCompleted = false;
        internal static void MarkQuitSaveCompleted() => IsQuitSaveCompleted = true;
    }
}
