using System;
using System.Collections;
using System.IO;
using System.Reflection;
using ModAPI.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class LegacySlotSeed : IModPlugin
{
    private string copy;
    private string mode;
    private string receipt;
    private string witness;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private string step = "startup";

    public void Initialize(IPluginContext context) { }

    public void Start(IPluginContext context)
    {
        mode = Environment.GetEnvironmentVariable("SMM_LIVEGATE_LEGACY_MODE");
        if (mode != "seed-a" && mode != "seed-b" && mode != "read-a" && mode != "read-stock-a" && mode != "read-b" && mode != "skip-a") return;
        copy = Path.GetFullPath(context.GameRoot).TrimEnd('\\');
        receipt = Path.Combine(copy, @"SMM\livegate-legacy-save.txt");
        witness = Path.Combine(copy, @"SMM\livegate-legacy-state.txt");
        if (!String.Equals(copy, @"A:\Dev\Worktrees\sheltered-livecopy", StringComparison.OrdinalIgnoreCase) &&
            !String.Equals(copy, @"A:\Dev\Worktrees\sheltered-livecopy-epic", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The live gate fixture requires the disposable game root.");
        if (mode.StartsWith("seed-"))
        {
            string company = copy.EndsWith("-epic", StringComparison.OrdinalIgnoreCase) ? "Team1E Digital Limited" : "Team1X";
            if (Application.companyName != company || Application.productName != "Sheltered")
                throw new InvalidOperationException("Unity reports an unexpected PlayerPrefs identity.");
            // The batch player need not save display preferences. Witness the game's
            // actual PlayerPrefs namespace through Unity, before any registry inspection.
            PlayerPrefs.SetInt("SmmLiveGateProbe", System.Diagnostics.Process.GetCurrentProcess().Id);
            PlayerPrefs.Save();
        }
        Application.runInBackground = true;
        context.StartCoroutine(ReportResult(CreateVanillaSave()));
    }

    private IEnumerator ReportResult(IEnumerator routine)
    {
        while (true)
        {
            bool next;
            try { next = routine.MoveNext(); }
            catch (Exception error)
            {
                File.WriteAllText(receipt, "failure: " + step + ": " + error);
                Application.Quit();
                yield break;
            }
            if (!next) break;
            yield return routine.Current;
        }
        string result = mode == "skip-a" ? "checked skipped legacy assembly in MenuScene"
            : (mode.StartsWith("seed-") ? "saved native Standard Slot 3 in ShelterScene" : "read native Standard Slot 3 in ShelterScene");
        File.WriteAllText(receipt, result);
        Application.Quit();
    }

    private IEnumerator CreateVanillaSave()
    {
        float deadline = Time.realtimeSinceStartup + 155f;
        step = "main menu ready";
        MainMenu menu;
        while (SceneManager.GetActiveScene().name != "MenuScene" ||
            (menu = UnityEngine.Object.FindObjectOfType<MainMenu>()) == null || !Ready(menu))
        {
            CheckDeadline(deadline);
            yield return null;
        }
        GameObject prompt = GameObject.Find("UI Root/ModAPI_CondensePromptDialog/CondensePromptDialog/NoBtn");
        if (mode == "skip-a")
        {
            if (FindType("Lifespan.LifespanPlugin") != null)
                throw new InvalidOperationException("The 1.2.2 Lifespan plugin was loaded.");
            File.WriteAllText(witness, "Lifespan legacy assembly absent.");
            yield break;
        }
        if (prompt != null) EventDelegate.Execute(prompt.GetComponent<UIButton>().onClick);
        menu.OnPlayButtonPressed();

        step = "survival selection";
        GameModeSelectionPanel modes;
        while ((modes = UnityEngine.Object.FindObjectOfType<GameModeSelectionPanel>()) == null || !Ready(modes))
        {
            CheckDeadline(deadline);
            yield return null;
        }
        modes.OnSurvivalModeChosen();

        step = "vanilla slot selection";
        SlotSelectionPanel slots;
        while ((slots = UnityEngine.Object.FindObjectOfType<SlotSelectionPanel>()) == null || !Ready(slots))
        {
            CheckDeadline(deadline);
            yield return null;
        }
        SaveSlotButton slot = Array.Find(slots.GetComponentsInChildren<SaveSlotButton>(), button => button.slotNumber == 2);
        if (slot == null) throw new InvalidOperationException("Standard Slot 3 is absent.");
        slot.OnSelect(true);
        slots.OnSlotChosen();

        if (mode.StartsWith("seed-"))
        {
            step = "new-game customization";
            CustomisationPanel customization;
            while ((customization = UnityEngine.Object.FindObjectOfType<CustomisationPanel>()) == null)
            {
                CheckDeadline(deadline);
                yield return null;
            }
            FieldInfo index = typeof(CustomisationPanel).GetField("m_currentPageIndex", Fields);
            for (int i = 0; i < 10; i++)
            {
                int before = (int)index.GetValue(customization);
                customization.OnNextPage();
                int after = (int)index.GetValue(customization);
                if (before != after) continue;
                if (after < 4) throw new InvalidOperationException("Customization stopped at page " + after + ".");
                break;
            }
            customization.OnMessageBoxClosed(0);

        }
        else
        {
            step = "continue to the existing native save";
            bool selectedLoad = false;
            while (SceneManager.GetActiveScene().name != "ShelterScene")
            {
                CheckDeadline(deadline);
                Type detailsType = FindType("ShelteredAPI.Saves.Paging.SaveDetailsWindow");
                var details = detailsType == null ? null : UnityEngine.Object.FindObjectOfType(detailsType) as Component;
                if (details != null && !selectedLoad)
                {
                    UIButton button = Array.Find(details.GetComponentsInChildren<UIButton>(), item => item.gameObject.name == "LoadBtn");
                    var listener = button == null ? null : button.GetComponent<UIEventListener>();
                    if (button != null && button.isEnabled && listener != null && listener.onClick != null)
                    {
                        selectedLoad = true;
                        step = "ShelterScene after activating LoadBtn";
                        listener.onClick(button.gameObject);
                    }
                    else
                    {
                        var status = details.transform.Find("Status");
                        var label = status == null ? null : status.GetComponent<UILabel>();
                        step = "legacy slot verification: " + (label == null ? "no status" : label.text)
                            + ", button=" + (button != null) + ", enabled=" + (button != null && button.isEnabled)
                            + ", callback=" + (listener != null && listener.onClick != null);
                    }
                }
                yield return null;
            }
        }

        step = "fully loaded ShelterScene";
        while (SceneManager.GetActiveScene().name != "ShelterScene" || SaveManager.instance == null || SaveManager.instance.isLoading ||
            FamilyManager.Instance == null || FamilyManager.Instance.GetAllFamilyMembers().Count < 4)
        {
            CheckDeadline(deadline);
            yield return null;
        }
        step = "witness packaged mod state";
        // SaveManager can finish its vanilla load before mod state consumers finish their first update.
        if (mode.StartsWith("read-") || mode == "seed-b")
        {
            float readyAfter = Time.realtimeSinceStartup + (mode == "seed-b" ? 5f : 1f);
            while (Time.realtimeSinceStartup < readyAfter) yield return null;
        }
        while (!WriteWitness())
        {
            CheckDeadline(deadline);
            yield return null;
        }
        if (mode.StartsWith("read-")) yield break;
        while (SaveManager.instance.isSaving)
        {
            CheckDeadline(deadline);
            yield return null;
        }
        step = "native save completion";
        string native = Path.Combine(copy, @"saves\savedata_03.dat");
        for (int pass = 0; pass < 2; pass++)
        {
            if (!SaveManager.instance.SaveToCurrentSlot(false)) throw new InvalidOperationException("SaveManager refused the save.");
            yield return null;
            while (!File.Exists(native) || new FileInfo(native).Length == 0 || SaveManager.instance.isSaving)
            {
                CheckDeadline(deadline);
                yield return null;
            }
            if (mode == "seed-a")
            {
                RecordEmbeddedAges(true, @"SMM\livegate-age-pass-" + (pass + 1) + ".json");
                if (pass == 0) File.Copy(native, Path.Combine(copy, @"SMM\livegate-first-native.dat"), false);
            }
            if (mode == "seed-b" && pass == 0)
            {
                string sidecar = Path.Combine(copy, @"mods\ModAPI\Saves\Standard\Slot_3\mods\com.procreation.framework\data.json");
                if (File.Exists(sidecar))
                    File.Copy(sidecar, Path.Combine(copy, @"SMM\livegate-first-family-data.json"), false);
            }
        }
    }

    private void RecordEmbeddedAges(bool stock, string filename)
    {
        Type proxy = FindType(stock ? "ModAPI.Util.ModSaveDataProxy" : "ShelteredAPI.Persistence.ModSaveDataProxy");
        Type data = FindType("Lifespan.AgeDataSerializable");
        MethodInfo load = proxy == null ? null : proxy.GetMethod("TryLoad", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
        object[] arguments = new object[] { "coolnether123.lifespan", "LifeSpan.AgeData", null };
        if (load == null || data == null) throw new InvalidOperationException("The packaged age persistence API or data type is missing.");
        bool found = (bool)load.MakeGenericMethod(data).Invoke(null, arguments);
        FieldInfo cache = proxy.GetField("DataByMod", BindingFlags.Static | BindingFlags.NonPublic);
        if (cache == null) throw new InvalidOperationException("Could not inspect the packaged age payload.");
        IDictionary all = (IDictionary)cache.GetValue(null);
        IDictionary mod = all["coolnether123.lifespan"] as IDictionary;
        string raw = mod == null ? null : mod["LifeSpan.AgeData"] as string;
        string path = Path.Combine(copy, filename);
        File.WriteAllText(path, raw ?? "null");
        IList ages = !found || arguments[2] == null ? null : data.GetField("ages").GetValue(arguments[2]) as IList;
        File.WriteAllText(path + ".txt", "keyPresent=" + (raw != null) + ", decoded=" + found +
            ", decodedAgeRows=" + (ages == null ? "missing" : ages.Count.ToString()));
    }

    private bool WriteWitness()
    {
        var members = FamilyManager.Instance.GetAllFamilyMembers();
        var lines = new System.Collections.Generic.List<string>();
        if (mode.EndsWith("-a"))
        {
            object plugin = FindInstance("Lifespan.LifespanPlugin");
            if (plugin == null) return false;
            object api = plugin.GetType().GetProperty("Api").GetValue(plugin, null);
            if (api == null) return false;
            MethodInfo getAge = api.GetType().GetMethod("GetCharacterAgeWeeks", new Type[] { typeof(FamilyMember) });
            var children = members.FindAll(member => member.isChild);
            if (mode.StartsWith("read-"))
            {
                // A child can become an adult during the original save. Follow the seeded IDs across reload.
                string ids = Environment.GetEnvironmentVariable("SMM_LIVEGATE_AGE_MEMBER_IDS");
                if (string.IsNullOrEmpty(ids)) throw new InvalidOperationException("The seeded family member IDs are missing.");
                children.Clear();
                foreach (string value in ids.Split(','))
                {
                    int id = int.Parse(value, System.Globalization.CultureInfo.InvariantCulture);
                    FamilyMember saved = members.Find(member => member.GetId() == id);
                    if (saved == null) throw new InvalidOperationException("Seeded family member " + id + " is missing on reload.");
                    children.Add(saved);
                }
            }
            if (children.Count < 2) return false;
            var before = children.ConvertAll(member => (int)getAge.Invoke(api, new object[] { member }));
            if (mode == "read-a" || mode == "read-stock-a")
            {
                RecordEmbeddedAges(mode == "read-stock-a", @"SMM\livegate-embedded-age.json");
            }
            if (mode == "seed-a" && before.Exists(age => age <= 0)) return false;
            if (mode == "seed-a")
            {
                FieldInfo newWeek = typeof(GameTime).GetField("newWeek", BindingFlags.NonPublic | BindingFlags.Static);
                var tick = (Delegate)newWeek.GetValue(null);
                if (tick == null) return false;
                // In v1.0 the first skill callback can precede the milestone setup in a fresh game.
                // Initialize milestones through the shipped method before exercising the weekly event.
                object milestones = plugin.GetType().GetField("_milestoneManager", Fields).GetValue(plugin);
                MethodInfo process = milestones.GetType().GetMethod("ProcessMilestones");
                foreach (FamilyMember member in members)
                    process.Invoke(milestones, new object[] { member, getAge.Invoke(api, new object[] { member }) });
                tick.DynamicInvoke();
            }
            for (int i = 0; i < children.Count; i++)
            {
                FamilyMember member = children[i];
                int weeks = (int)getAge.Invoke(api, new object[] { member });
                if (mode == "seed-a" && weeks <= before[i])
                    throw new InvalidOperationException("The packaged Lifespan handler did not age child " + member.GetId());
                lines.Add("age|" + member.GetId() + "|" + weeks + "|" + before[i]);
            }
        }
        else
        {
            object pregnancy = FindInstance("ProcreationFramework.Managers.PregnancyManager");
            object bunker = FindInstance("BunkerRandomLocation.API.BunkerAPI");
            if (pregnancy == null || bunker == null) return false;
            var adults = members.FindAll(member => !member.isChild);
            FamilyMember mother = adults.Find(member => !member.isMale);
            FamilyMember father = adults.Find(member => member.isMale);
            if (mother == null || father == null) return false;
            // PersistentData is the save callback's snapshot. Use the same live bunker
            // service for the initial position and the read after replacement.
            MethodInfo getPrimary = bunker.GetType().GetMethod("GetPrimaryBunker");
            object primary = getPrimary.Invoke(bunker, null);
            if (primary == null) return false;
            FieldInfo positionField = primary.GetType().GetField("Position", Fields);
            var position = (Vector2)positionField.GetValue(primary);
            if (mode == "seed-b")
            {
                // Distinguish a restored coordinate from the default generated for this world.
                Vector2 requested = position == new Vector2(12f, 8f) ? new Vector2(17f, -6f) : new Vector2(12f, 8f);
                int id = (int)primary.GetType().GetField("Id", Fields).GetValue(primary);
                bunker.GetType().GetMethod("SetBunkerPosition").Invoke(bunker, new object[] { id, requested });
                primary = getPrimary.Invoke(bunker, null);
                position = (Vector2)positionField.GetValue(primary);
                if (position != requested) throw new InvalidOperationException("The bunker did not move to its witness position.");
            }
            if (position.sqrMagnitude < 0.0001f)
                throw new InvalidOperationException("The primary bunker is absent or centered in " + mode + ".");
            Type manager = pregnancy.GetType();
            if (mode == "seed-b" && !(bool)manager.GetMethod("StartPregnancy").Invoke(pregnancy, new object[] { mother, father, 0.8f }))
                throw new InvalidOperationException("Family Expansion declined the test pregnancy.");
            bool active = (bool)manager.GetMethod("IsPregnant").Invoke(pregnancy, new object[] { mother.GetId() });
            if (mode == "seed-b" && !active) throw new InvalidOperationException("Family Expansion reports no active pregnancy.");
            lines.Add("pregnancy|" + mother.GetId() + "|" + father.GetId() + "|" + (active ?
                manager.GetMethod("GetDayOfPregnancy").Invoke(pregnancy, new object[] { mother.GetId() }).ToString() : "missing"));
            lines.Add("bunker|" + position.x.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "|" + position.y.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
        }
        File.WriteAllLines(witness, lines.ToArray());
        return true;
    }

    private static Type FindType(string name)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type match = assembly.GetType(name, false);
            if (match != null) return match;
        }
        return null;
    }

    private static object FindInstance(string typeName)
    {
        Type type = FindType(typeName);
        if (type == null) return null;
        return type.GetProperty("Instance", BindingFlags.Public | BindingFlags.Static).GetValue(null, null);
    }

    private static bool Ready(Behaviour panel)
    {
        return panel.isActiveAndEnabled && (bool)panel.GetType().GetField("m_inputEnabled", Fields).GetValue(panel);
    }

    private void CheckDeadline(float deadline)
    {
        if (Time.realtimeSinceStartup >= deadline) throw new TimeoutException(step);
    }
}
