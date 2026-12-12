using System;
using System.Collections.Generic;
using System.IO;
using Manager.Core.Models;

namespace Manager.Core.Services
{
    /// <summary>
    /// Delegate for order changed events
    /// </summary>
    public delegate void OrderChangedHandler(string[] order);

    /// <summary>
    /// Manages mod load order - reading, writing, and validating order.
    /// Single responsibility: Load order management only.
    /// </summary>
    public class LoadOrderService
    {
        private const string ORDER_FILENAME = "loadorder.json";

        /// <summary>
        /// Event raised when load order changes
        /// </summary>
        public event OrderChangedHandler OrderChanged;

        /// <summary>
        /// Read the current load order from file
        /// </summary>
        public string[] ReadOrder(string modsPath)
        {
            try
            {
                string orderPath = Path.Combine(modsPath, ORDER_FILENAME);
                if (!File.Exists(orderPath))
                    return new string[0];

                string json = File.ReadAllText(orderPath);
                var root = SimpleJsonParser.ParseObject(json);
                string[] order = SimpleJsonParser.GetStringArray(root, "order");

                if (order != null)
                    return order;
                throw new InvalidDataException("The load order has no order array.");
            }
            catch (Exception ex)
            {
                throw new IOException("The load order could not be read. The saved order was preserved.", ex);
            }
        }

        /// <summary>
        /// Save the load order to file
        /// </summary>
        public void SaveOrder(string modsPath, IEnumerable<string> modIds)
        {
            try
            {
                string orderPath = Path.Combine(modsPath, ORDER_FILENAME);
                
                DuplicateModGuard.Shared.Scan(modsPath, true);
                var orderList = new List<string>(modIds);
                string[] orderArray = orderList.ToArray();
                string json = SimpleJsonParser.SerializeStringArrayObject("order", orderArray);
                
                AtomicFile.WriteAllText(orderPath, json);
                
                if (OrderChanged != null)
                    OrderChanged(orderArray);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error saving load order: " + ex.Message);
                throw;
            }
        }

        internal void ReplaceModId(string modsPath, string oldId, string newId, bool replayEnabled = false)
        {
            string[] current = ReadOrder(modsPath);
            var updated = new List<string>(current.Length);
            bool replaced = false;
            foreach (string id in current)
            {
                if (string.Equals(id, oldId, StringComparison.OrdinalIgnoreCase))
                {
                    if (!replaced)
                        updated.Add(newId);
                    replaced = true;
                }
                else if (!string.Equals(id, newId, StringComparison.OrdinalIgnoreCase))
                {
                    updated.Add(id);
                }
            }
            // The old ID's presence is the enabled flag. Drop stale copies of
            // the replacement ID so they cannot enable a disabled mod.
            if (replaced || (!replayEnabled && updated.Count != current.Length))
                SaveOrder(modsPath, updated);
        }

        /// <summary>
        /// Get enabled mods (those in load order) from all discovered mods
        /// </summary>
        public List<ModItem> GetEnabledMods(IEnumerable<ModItem> allMods, string modsPath)
        {
            return GetEnabledMods(allMods, ReadOrder(modsPath));
        }

        internal List<ModItem> GetEnabledMods(IEnumerable<ModItem> allMods, string[] order)
        {
            var orderSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in order)
                orderSet.Add(id);
            
            var enabled = new List<ModItem>();
            foreach (var m in allMods)
            {
                if (orderSet.Contains(m.Id) && !m.RequiresSmm2Update)
                    enabled.Add(m);
            }
            
            // Sort by order position
            var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < order.Length; i++)
            {
                orderIndex[order[i]] = i;
            }

            enabled.Sort(delegate(ModItem a, ModItem b)
            {
                int posA = orderIndex.ContainsKey(a.Id) ? orderIndex[a.Id] : int.MaxValue;
                int posB = orderIndex.ContainsKey(b.Id) ? orderIndex[b.Id] : int.MaxValue;
                int cmp = posA.CompareTo(posB);
                if (cmp != 0) return cmp;
                return CompareByNameThenIdentity(a, b);
            });

            foreach (var mod in enabled)
                mod.IsEnabled = true;

            return enabled;
        }

        /// <summary>
        /// Get disabled mods (those NOT in load order)
        /// </summary>
        public List<ModItem> GetDisabledMods(IEnumerable<ModItem> allMods, string modsPath)
        {
            return GetDisabledMods(allMods, ReadOrder(modsPath));
        }

        internal List<ModItem> GetDisabledMods(IEnumerable<ModItem> allMods, string[] order)
        {
            var orderSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var id in order)
                orderSet.Add(id);
            
            var disabled = new List<ModItem>();
            foreach (var m in allMods)
            {
                if (!orderSet.Contains(m.Id) || m.RequiresSmm2Update)
                {
                    m.IsEnabled = false;
                    disabled.Add(m);
                }
            }

            disabled.Sort(CompareByNameThenIdentity);

            return disabled;
        }

        public static List<string> KeepLegacySlots(
            IEnumerable<ModItem> installed, IList<string> previous, IEnumerable<string> requested)
        {
            var legacyIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ModItem mod in installed)
                if (mod.RequiresSmm2Update)
                    legacyIds.Add(mod.Id);

            var order = new List<string>();
            var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in requested)
                if (!string.IsNullOrEmpty(id) && !legacyIds.Contains(id) && listed.Add(id))
                    order.Add(id);

            // Retain previously enabled legacy entries for same-ID replacements.
            for (int i = 0; i < previous.Count; i++)
                if (legacyIds.Contains(previous[i]) && listed.Add(previous[i]))
                    order.Insert(Math.Min(i, order.Count), previous[i]);

            return order;
        }

        /// <summary>
        /// Name order with ID and folder as tie-breaks. List.Sort is not stable, so
        /// without them two mods with the same name could swap between runs.
        /// </summary>
        private static int CompareByNameThenIdentity(ModItem a, ModItem b)
        {
            int cmp = string.Compare(a.DisplayName, b.DisplayName, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
            cmp = string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
            return string.Compare(a.RootPath, b.RootPath, StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Enable a mod by adding it to the load order
        /// </summary>
        public void EnableMod(string modsPath, string modId)
        {
            var order = new List<string>(ReadOrder(modsPath));
            
            bool found = false;
            foreach (var id in order)
            {
                if (string.Equals(id, modId, StringComparison.OrdinalIgnoreCase))
                {
                    found = true;
                    break;
                }
            }
            
            if (!found)
            {
                order.Add(modId);
                SaveOrder(modsPath, order);
            }
        }

        /// <summary>
        /// Disable a mod by removing it from the load order
        /// </summary>
        public void DisableMod(string modsPath, string modId)
        {
            var order = new List<string>(ReadOrder(modsPath));
            
            for (int i = order.Count - 1; i >= 0; i--)
            {
                if (string.Equals(order[i], modId, StringComparison.OrdinalIgnoreCase))
                {
                    order.RemoveAt(i);
                }
            }
            
            SaveOrder(modsPath, order);
        }

        /// <summary>
        /// Move a mod up in the load order
        /// </summary>
        public void MoveUp(string modsPath, string modId)
        {
            var order = new List<string>(ReadOrder(modsPath));
            
            int index = -1;
            for (int i = 0; i < order.Count; i++)
            {
                if (string.Equals(order[i], modId, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            
            if (index > 0)
            {
                var temp = order[index - 1];
                order[index - 1] = order[index];
                order[index] = temp;
                SaveOrder(modsPath, order);
            }
        }

        /// <summary>
        /// Move a mod down in the load order
        /// </summary>
        public void MoveDown(string modsPath, string modId)
        {
            var order = new List<string>(ReadOrder(modsPath));
            
            int index = -1;
            for (int i = 0; i < order.Count; i++)
            {
                if (string.Equals(order[i], modId, StringComparison.OrdinalIgnoreCase))
                {
                    index = i;
                    break;
                }
            }
            
            if (index >= 0 && index < order.Count - 1)
            {
                var temp = order[index + 1];
                order[index + 1] = order[index];
                order[index] = temp;
                SaveOrder(modsPath, order);
            }
        }

        /// <summary>
        /// Validate load order and return issues
        /// </summary>
        public LoadOrderValidation ValidateOrder(IEnumerable<ModItem> enabledMods, string modsPath, bool skipHarmony)
        {
            return ValidateOrder(enabledMods, ReadOrder(modsPath), skipHarmony);
        }

        internal LoadOrderValidation ValidateOrder(IEnumerable<ModItem> enabledMods, string[] order, bool skipHarmony)
        {
            var validation = new LoadOrderValidation();
            
            try
            {
                var modInfos = new List<ModTypes.ModInfo>();
                foreach (var m in enabledMods)
                {
                    var info = new ModTypes.ModInfo();
                    info.Id = m.Id;
                    info.Name = m.DisplayName;
                    info.RootPath = m.RootPath;
                    
                    var about = new ModTypes.ModAboutInfo();
                    about.id = m.Id;
                    about.name = m.DisplayName;
                    about.version = m.Version;
                    about.dependsOn = m.DependsOn;
                    about.loadAfter = m.LoadAfter;
                    about.loadBefore = m.LoadBefore;
                    info.About = about;
                    
                    modInfos.Add(info);
                }

                var evalResult = LoadOrderResolver.Evaluate(modInfos, order);
                
                if (evalResult.HardIssues != null)
                {
                    foreach (var id in evalResult.HardIssues)
                        validation.HardIssueModIds.Add(id);
                }
                
                if (evalResult.SoftIssues != null)
                {
                    foreach (var id in evalResult.SoftIssues)
                        validation.SoftIssueModIds.Add(id);
                }

                // Process missing dependencies
                if (evalResult.MissingHardDependencies != null)
                {
                    foreach (var errorMsg in evalResult.MissingHardDependencies)
                    {
                        string dependencyId = ExtractDependencyId(errorMsg);
                        if (IsBundledDependency(dependencyId))
                            continue;
                        if (skipHarmony && errorMsg.ToLowerInvariant().Contains("harmony"))
                            continue;

                        string modId = ExtractLeadingQuotedModId(errorMsg);
                        if (modId != null)
                        {
                            validation.HardIssueModIds.Add(modId);
                            validation.MissingDependencies.Add(errorMsg);
                            var problem = new DependencyProblem();
                            problem.ModId = modId;
                            problem.DependencyId = dependencyId;
                            problem.NeedsNewerVersion = errorMsg.IndexOf(" requires dependency ", StringComparison.Ordinal) >= 0;
                            validation.DependencyProblems.Add(problem);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("Error validating order: " + ex.Message);
            }

            return validation;
        }

        /// <summary>
        /// Returns the active mods (given in their current load order) in an
        /// order that gives hard dependencies priority and uses hints that do
        /// not introduce a cycle, keeping the current order wherever possible.
        /// A mod that others need takes the earliest position of the mods that
        /// need it, so a fix moves the dependency up instead of pushing
        /// unrelated mods around. A dependency loop is broken at its earliest
        /// mod. The result depends only on the input order and the rules, so
        /// the same setup always gives the same order, and fixing a fixed
        /// order changes nothing.
        /// </summary>
        public static List<string> FixOrder(IList<ModItem> active)
        {
            List<string> ids = new List<string>();
            Dictionary<string, int> position = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ModItem mod in active ?? new ModItem[0])
            {
                if (mod == null || string.IsNullOrEmpty(mod.Id) || position.ContainsKey(mod.Id))
                    continue;
                position[mod.Id] = ids.Count;
                ids.Add(mod.Id);
            }

            // before[a] holds every mod that must load after a.
            Dictionary<string, List<string>> before = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, int> waiting = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var hints = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in ids)
            {
                before[id] = new List<string>();
                waiting[id] = 0;
                hints[id] = new List<string>();
            }
            foreach (ModItem mod in active ?? new ModItem[0])
            {
                if (mod == null || string.IsNullOrEmpty(mod.Id))
                    continue;
                foreach (string rule in mod.DependsOn ?? new string[0])
                    AddOrderRule(before, RuleId(rule), mod.Id);
                foreach (string rule in mod.LoadAfter ?? new string[0])
                    AddOrderRule(hints, RuleId(rule), mod.Id);
                foreach (string rule in mod.LoadBefore ?? new string[0])
                    AddOrderRule(hints, mod.Id, RuleId(rule));
            }

            var placed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var hintSources = new List<string>(ids);
            // Resolve conflicting hints consistently across fixes and rule declaration order.
            hintSources.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string id in hintSources)
            {
                hints[id].Sort(StringComparer.OrdinalIgnoreCase);
                foreach (string later in hints[id])
                    if (!Reachable(later, before, placed).Contains(id))
                        AddOrderRule(before, id, later);
            }
            foreach (List<string> dependents in before.Values)
                foreach (string later in dependents)
                    waiting[later]++;

            // A mod inherits the earliest position of anything that must load after it.
            Dictionary<string, int> rank = new Dictionary<string, int>(position, StringComparer.OrdinalIgnoreCase);
            for (int pass = 0; pass < ids.Count; pass++)
            {
                bool changed = false;
                foreach (string id in ids)
                {
                    foreach (string later in before[id])
                    {
                        if (rank[later] < rank[id])
                        {
                            rank[id] = rank[later];
                            changed = true;
                        }
                    }
                }
                if (!changed)
                    break;
            }

            Comparison<string> earliest = delegate(string a, string b)
            {
                int byRank = rank[a].CompareTo(rank[b]);
                return byRank != 0 ? byRank : position[a].CompareTo(position[b]);
            };
            List<string> result = new List<string>(ids.Count);
            List<string> ready = new List<string>();
            foreach (string id in ids)
                if (waiting[id] == 0)
                    ready.Add(id);
            HashSet<string> cycle = null;
            while (result.Count < ids.Count)
            {
                if (ready.Count == 0 && cycle == null)
                    cycle = FindSourceCycle(ids, before, placed, earliest);

                ready.Sort(earliest);
                int index = cycle == null ? 0 : ready.FindIndex(cycle.Contains);
                string next;
                if (index >= 0 && index < ready.Count)
                {
                    next = ready[index];
                    ready.RemoveAt(index);
                }
                else
                {
                    // All remaining members of this cycle are waiting on each other.
                    next = null;
                    foreach (string id in cycle)
                        if (next == null || earliest(id, next) < 0) next = id;
                }
                if (cycle != null && cycle.Remove(next) && cycle.Count == 0) cycle = null;
                result.Add(next);
                placed.Add(next);
                foreach (string later in before[next])
                {
                    if (placed.Contains(later))
                        continue;
                    waiting[later]--;
                    if (waiting[later] == 0)
                        ready.Add(later);
                }
            }
            return result;
        }

        private static HashSet<string> FindSourceCycle(List<string> ids, Dictionary<string, List<string>> before,
            HashSet<string> placed, Comparison<string> earliest)
        {
            var after = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            var candidates = ids.FindAll(delegate(string id) { return !placed.Contains(id); });
            foreach (string id in candidates) after[id] = new List<string>();
            foreach (string id in candidates)
                foreach (string later in before[id])
                    if (!placed.Contains(later)) after[later].Add(id);

            candidates.Sort(earliest);
            foreach (string id in candidates)
            {
                // A source cycle has no outstanding prerequisites outside itself.
                var upstream = Reachable(id, after, placed);
                if (upstream.IsSubsetOf(Reachable(id, before, placed)))
                    return upstream;
            }
            throw new InvalidOperationException("Blocked load order has no source cycle.");
        }

        private static HashSet<string> Reachable(string id, Dictionary<string, List<string>> edges, HashSet<string> placed)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pending = new Stack<string>();
            visited.Add(id);
            pending.Push(id);
            while (pending.Count > 0)
                foreach (string next in edges[pending.Pop()])
                    if (!placed.Contains(next) && visited.Add(next)) pending.Push(next);
            return visited;
        }

        private static void AddOrderRule(Dictionary<string, List<string>> before, string first, string second)
        {
            if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second) ||
                string.Equals(first, second, StringComparison.OrdinalIgnoreCase) ||
                !before.ContainsKey(first) || !before.ContainsKey(second))
                return;
            foreach (string existing in before[first])
                if (string.Equals(existing, second, StringComparison.OrdinalIgnoreCase))
                    return;
            before[first].Add(second);
        }

        /// <summary>The mod ID at the start of a rule such as "coolnether123.lifespan >= 1.2".</summary>
        internal static string RuleId(string rule)
        {
            if (string.IsNullOrEmpty(rule))
                return null;
            int i = 0;
            while (i < rule.Length && char.IsWhiteSpace(rule[i]))
                i++;
            int start = i;
            while (i < rule.Length && IsModIdChar(rule[i]))
                i++;
            return i > start ? rule.Substring(start, i - start).ToLowerInvariant() : null;
        }

        private static bool IsModIdChar(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
        }

        private static string ExtractLeadingQuotedModId(string message)
        {
            if (string.IsNullOrEmpty(message) || !message.StartsWith("Mod '", StringComparison.Ordinal))
                return null;
            int end = message.IndexOf('\'', 5);
            return end >= 5 ? message.Substring(5, end - 5) : null;
        }

        // SMM ships Harmony (SMM\bin\0Harmony.dll) and shares it with every mod,
        // so a declared dependency on the Harmony library is always satisfied.
        private static readonly HashSet<string> BundledDependencyIds = new HashSet<string>(
            new string[]
            {
                "harmony", "0harmony", "harmonylib", "lib.harmony", "com.harmony",
                "com.harmony.0harmony", "brrainz.harmony", "pardeike.harmony"
            },
            StringComparer.OrdinalIgnoreCase);

        /// <summary>True for dependencies SMM always provides, such as the Harmony library.</summary>
        public static bool IsBundledDependency(string dependencyId)
        {
            return !string.IsNullOrEmpty(dependencyId) && BundledDependencyIds.Contains(dependencyId.Trim());
        }

        private static string ExtractDependencyId(string message)
        {
            if (string.IsNullOrEmpty(message))
                return string.Empty;

            const string missingPrefix = "missing hard dependency: '";
            int start = message.IndexOf(missingPrefix, StringComparison.Ordinal);
            if (start >= 0)
            {
                start += missingPrefix.Length;
            }
            else
            {
                const string requiresPrefix = "requires dependency '";
                start = message.IndexOf(requiresPrefix, StringComparison.Ordinal);
                if (start < 0)
                    return string.Empty;
                start += requiresPrefix.Length;
            }

            int end = message.IndexOf('\'', start);
            return end > start ? message.Substring(start, end - start) : string.Empty;
        }

        // Internal JSON model
        private class LoadOrderData
        {
            public string[] order { get; set; }
        }
    }

    /// <summary>
    /// One mod's unmet dependency: missing, turned off, or too old.
    /// </summary>
    public class DependencyProblem
    {
        public string ModId { get; set; }
        public string DependencyId { get; set; }
        public bool NeedsNewerVersion { get; set; }
    }

    /// <summary>
    /// Results of load order validation
    /// </summary>
    public class LoadOrderValidation
    {
        private HashSet<string> _hardIssueModIds;
        private HashSet<string> _softIssueModIds;
        private List<string> _missingDependencies;

        public LoadOrderValidation()
        {
            _hardIssueModIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _softIssueModIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            _missingDependencies = new List<string>();
        }

        public HashSet<string> HardIssueModIds 
        { 
            get { return _hardIssueModIds; } 
            set { _hardIssueModIds = value; } 
        }
        
        public HashSet<string> SoftIssueModIds 
        { 
            get { return _softIssueModIds; } 
            set { _softIssueModIds = value; } 
        }
        
        public List<string> MissingDependencies
        {
            get { return _missingDependencies; }
            set { _missingDependencies = value; }
        }

        private readonly List<DependencyProblem> _dependencyProblems = new List<DependencyProblem>();

        /// <summary>Each unmet dependency, for offering a fix.</summary>
        public List<DependencyProblem> DependencyProblems
        {
            get { return _dependencyProblems; }
        }

        public bool HasIssues 
        { 
            get { return _hardIssueModIds.Count > 0 || _softIssueModIds.Count > 0; }
        }
    }
}
