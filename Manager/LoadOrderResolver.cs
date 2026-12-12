using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;


namespace Manager
{
    // Lightweight types used by the Manager to avoid ModAPI dependency.
    public static class ModTypes
    {
        [Serializable]
        public class ModAboutInfo
        {
            public string id;
            public string name;
            public string version;
            public string description;
            public string entryType;
            public string[] authors;
            public string[] dependsOn;
            public string[] loadBefore;
            public string[] loadAfter;
            public string[] tags;
            public string website;
            public string requiredModApiVersion;
            public string modApiVersion;
            public string requiredShelteredApiVersion;
            public string shelteredApiVersion;
            public string nexusGameDomain;
            public int nexusModId;
        }

        public class ModInfo
        {
            public string Id;
            public string Name;
            public string RootPath;
            public ModAboutInfo About;
        }
    }

    /// <summary>
    /// Represents the result of a load order resolution, including the sorted collection and any validation errors.
    /// </summary>
    public class ResolutionResult
    {
        public readonly List<ModTypes.ModInfo> Mods;
        public readonly List<string> MissingHardDependencies;
        public readonly HashSet<string> CycledModIds;

        public ResolutionResult(List<ModTypes.ModInfo> mods, List<string> errors, HashSet<string> cycledModIds)
        {
            Mods = mods;
            MissingHardDependencies = errors;
            CycledModIds = cycledModIds;
        }
    }

    public class ProcessedLoadOrderData
    {
        public string[] Order;
        public Dictionary<string, LoadOrderResolver.ModStatusEntry> Mods;

        public ProcessedLoadOrderData()
        {
            Order = new string[0];
            Mods = new Dictionary<string, LoadOrderResolver.ModStatusEntry>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// Provides a detailed evaluation of a user-defined load order against dependency constraints.
    /// Identifies misordered mods (hard/soft violations) and reports missing dependencies or cycles.
    /// </summary>
    public class OrderEvaluation
    {
        public readonly List<string> EnabledOrder;               // normalized from user
        public readonly List<string> SortedIds;                  // dependency-resolved order
        public readonly HashSet<string> HardIssues;              // ids violating hard deps
        public readonly HashSet<string> SoftIssues;              // ids violating soft hints
        public readonly List<string> MissingHardDependencies;    // textual messages
        public readonly HashSet<string> CycledModIds;            // ids part of hard cycles

        public OrderEvaluation(
            List<string> enabledOrder,
            List<string> sortedIds,
            HashSet<string> hardIssues,
            HashSet<string> softIssues,
            List<string> missingHardDependencies,
            HashSet<string> cycled)
        {
            EnabledOrder = enabledOrder;
            SortedIds = sortedIds;
            HardIssues = hardIssues;
            SoftIssues = softIssues;
            MissingHardDependencies = missingHardDependencies;
            CycledModIds = cycled;
        }
    }

    /// <summary>
    /// Resolves mod load order by analyzing dependencies and priorities.
    /// Resolves load order with Kahn's topological-sort algorithm.
    /// </summary>
    public static class LoadOrderResolver
    {
        // (Coolnether123) Structure of the loadorder.json file.
        [Serializable]
        public class ModStatusEntry
        {
            public bool enabled = true;
            public bool locked = false;
            public string notes;
        }

        private static bool IsNullOrWhiteSpace(string s) { return s == null || s.Trim().Length == 0; }

        [Serializable]
        public class ModStatusEntryKV
        {
            public string id;
            public bool enabled = true;
            public bool locked = false;
            public string notes;
        }

        [Serializable]
        public class LoadOrderFile
        {
            public string[] order;
            public ModStatusEntryKV[] mods;
        }

        // (Coolnether123) A dependency graph edge.
        private struct Edge
        {
            public readonly string To;
            public readonly bool IsHard;
            public Edge(string to, bool isHard) { To = to; IsHard = isHard; }
        }

        // (Coolnether123) A dependency constraint with versioning.
        private class ModConstraint
        {
            public readonly string ID;
            public readonly Version Version;
            public readonly string Operator;

            public ModConstraint(string id, Version version = null, string op = null)
            {
                ID = id;
                Version = version;
                Operator = op;
            }

            /// <summary>
            /// Evaluates whether the provided version string satisfies the defined constraint.
            /// </summary>
            public bool IsSatisfiedBy(string versionString)
            {
                if (Version == null || string.IsNullOrEmpty(Operator)) return true; // No version constraint.
                if (string.IsNullOrEmpty(versionString)) return false; // Constraint needs a version, but mod has none.

                Version other;
                try { other = new Version(versionString); }
                catch { return false; } // Mod has an invalid version string.

                switch (Operator)
                {
                    case ">=": return other >= Version;
                    case "<=": return other <= Version;
                    case ">": return other > Version;
                    case "<": return other < Version;
                    case "==": return other == Version;
                    case "!=": return other != Version;
                    default: return true; // Fallback.
                }
            }
        }

        // (Coolnether123) Case-insensitive comparer for mod IDs.
        private static readonly StringComparer ModIdComparer = StringComparer.OrdinalIgnoreCase;

        /// <summary>
        /// Contains the intermediate adjacency list and in-degree counts during graph construction.
        /// </summary>
        private class GraphBuilderResult
        {
            public readonly Dictionary<string, HashSet<Edge>> Adj = new Dictionary<string, HashSet<Edge>>(ModIdComparer);
            public readonly Dictionary<string, int> Indeg = new Dictionary<string, int>(ModIdComparer);
            public readonly List<string> Errors = new List<string>();
        }

        /**
         * (Coolnether123) Main entry point for resolving mod load order.
         */
        public static ResolutionResult Resolve(List<ModTypes.ModInfo> discovered, IEnumerable<string> userOrder)
        {
            Dictionary<string, ModTypes.ModInfo> byId;
            List<string> ids;
            Dictionary<string, int> priority;
            InitializeModData(discovered, userOrder, out byId, out ids, out priority);

            var graphResult = BuildDependencyGraph(discovered, byId);

            var sortResult = PerformTopologicalSort(ids, graphResult.Adj, graphResult.Indeg, priority);

            var resultMods = new List<ModTypes.ModInfo>(sortResult.SortedIds.Count);
            foreach (var id in sortResult.SortedIds)
                if (byId.ContainsKey(id)) resultMods.Add(byId[id]);

            return new ResolutionResult(resultMods, graphResult.Errors, sortResult.CycledIds);
        }

        /**
         * (Coolnether123) Evaluates an existing user order for dependency issues.
         * Returns both the correctly sorted order and sets of misordered ids.
         */
        public static OrderEvaluation Evaluate(List<ModTypes.ModInfo> discovered, IEnumerable<string> userOrder)
        {
            if (discovered == null) discovered = new List<ModTypes.ModInfo>();
            if (userOrder == null) userOrder = new string[0];

            Dictionary<string, ModTypes.ModInfo> byId;
            List<string> ids;
            Dictionary<string, int> priority;
            InitializeModData(discovered, userOrder, out byId, out ids, out priority);

            var graphResult = BuildDependencyGraph(discovered, byId);
            var sortResult = PerformTopologicalSort(ids, graphResult.Adj, graphResult.Indeg, priority);

            // Build quick index map of current user order (normalized)
            var enabledOrder = new List<string>();
            var index = new Dictionary<string, int>(ModIdComparer);
            int pos = 0;
            foreach (var id in userOrder)
            {
                var nid = NormId(id);
                if (!byId.ContainsKey(nid)) continue; // ignore mods not discovered/enabled
                if (!index.ContainsKey(nid))
                {
                    index[nid] = pos++;
                    enabledOrder.Add(nid);
                }
            }

            var hardIssues = new HashSet<string>(ModIdComparer);
            var softIssues = new HashSet<string>(ModIdComparer);

            // Check ordering of edges: A -> B requires A before B. If B comes before A, flag B.
            foreach (var kv in graphResult.Adj)
            {
                var from = kv.Key;
                foreach (var e in kv.Value)
                {
                    var to = e.To;
                    int ifrom, ito;
                    if (!index.TryGetValue(from, out ifrom)) continue; // edge source not enabled
                    if (!index.TryGetValue(to, out ito)) continue;     // edge target not enabled
                    if (ito < ifrom)
                    {
                        if (e.IsHard) hardIssues.Add(to); else softIssues.Add(to);
                    }
                }
            }

            return new OrderEvaluation(
                enabledOrder,
                sortResult.SortedIds,
                hardIssues,
                softIssues,
                graphResult.Errors,
                sortResult.CycledIds
            );
        }

        /**
         * (Coolnether123) Extracts a unique ID for a given mod.
         */
        private static string GetModId(ModTypes.ModInfo m)
        {
            // (Coolnether123) ID fallback order: About.id -> ModEntry.Id -> Name -> RootPath.
            var id = (m.About != null && !string.IsNullOrEmpty(m.About.id)) ? m.About.id.Trim().ToLowerInvariant() : (m.Id ?? m.Name ?? m.RootPath);
            // (Coolnether123) Generate GUID if no ID exists.
            if (string.IsNullOrEmpty(id)) id = Guid.NewGuid().ToString("N");
            return id;
        }

        /// <summary>
        /// Initializes the mod data mapping and establishes initial priorities from the existing user order.
        /// </summary>
        private static void InitializeModData(List<ModTypes.ModInfo> discovered, IEnumerable<string> userOrder, out Dictionary<string, ModTypes.ModInfo> byId, out List<string> ids, out Dictionary<string, int> priority)
        {
            byId = new Dictionary<string, ModTypes.ModInfo>(ModIdComparer);
            ids = new List<string>();
            foreach (var m in discovered)
            {
                var id = GetModId(m);
                if (!byId.ContainsKey(id))
                {
                    byId[id] = m;
                    ids.Add(id);
                }
                else
                {
                    // Keep the first mod found for a duplicate ID.
                }
            }

            // (Coolnether123) Assign priority from user order.
            priority = new Dictionary<string, int>(ModIdComparer);
            int p = 0;
            foreach (var id in userOrder)
                if (!priority.ContainsKey(id)) priority[id] = p++;
            
            // (Coolnether123) Alphabetically sort remaining mods for stable priority.
            var remainingIds = new List<string>();
            foreach (var id in ids)
                if (!priority.ContainsKey(id)) remainingIds.Add(id);
            remainingIds.Sort(StringComparer.OrdinalIgnoreCase);

            // (Coolnether123) Assign priority to remaining mods.
            foreach (var id in remainingIds)
                if (!priority.ContainsKey(id)) priority[id] = p++;
        }

        /**
         * (Coolnether123) Constructs the dependency graph from all discovered mods.
         */
        private static GraphBuilderResult BuildDependencyGraph(List<ModTypes.ModInfo> discovered, Dictionary<string, ModTypes.ModInfo> byId)
        {
            var result = new GraphBuilderResult();
            var adj = result.Adj;
            var indeg = result.Indeg;
            var ids = byId.Keys;

            foreach (var id in ids)
            {
                adj[id] = new HashSet<Edge>();
                indeg[id] = 0;
            }

            // (Coolnether123) Helper to add a dependency edge.
            Action<string, string, bool> addEdge = (from, to, isHard) =>
            {
                if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to) || ModIdComparer.Equals(from, to)) return;
                if (!adj.ContainsKey(from) || !adj.ContainsKey(to)) return;

                if (adj[from].Add(new Edge(to, isHard))) indeg[to]++;
            };

            foreach (var m in discovered)
            {
                var mid = GetModId(m);
                if (string.IsNullOrEmpty(mid) || !adj.ContainsKey(mid)) continue;

                var man = m.About;
                if (man == null) continue;

                // (Coolnether123) Hard dependencies: 'dependsOn'.
                if (man.dependsOn != null)
                {
                    foreach (var dep in man.dependsOn)
                    {
                        var constraint = ParseConstraint(dep);
                        if (constraint == null) continue;



                        if (!byId.ContainsKey(constraint.ID))
                        {
                            result.Errors.Add($"Mod '{mid}' has a missing hard dependency: '{constraint.ID}'.");
                            continue;
                        }

                        var depMod = byId[constraint.ID];
                        if (constraint.IsSatisfiedBy(depMod.About?.version))
                        {
                            addEdge(constraint.ID, mid, true);
                        }
                        else
                        {
                            result.Errors.Add($"Mod '{mid}' requires dependency '{constraint.ID}' version {constraint.Operator}{constraint.Version}, but found version {depMod.About?.version ?? "none"}.");
                        }
                    }
                }
                // (Coolnether123) Soft dependencies: 'loadBefore'.
                if (man.loadBefore != null)
                {
                    foreach (var b in man.loadBefore)
                    {
                        var constraint = ParseConstraint(b);
                        if (constraint == null || !byId.ContainsKey(constraint.ID)) continue;
                        
                        var depMod = byId[constraint.ID];
                        if (constraint.IsSatisfiedBy(depMod.About?.version))
                        {
                            addEdge(mid, constraint.ID, false);
                        }
                    }
                }
                // (Coolnether123) Soft dependencies: 'loadAfter'.
                if (man.loadAfter != null)
                {
                    foreach (var a in man.loadAfter)
                    {
                        var constraint = ParseConstraint(a);
                        if (constraint == null || !byId.ContainsKey(constraint.ID)) continue;

                        var depMod = byId[constraint.ID];
                        if (constraint.IsSatisfiedBy(depMod.About?.version))
                        {
                            addEdge(constraint.ID, mid, false);
                        }
                    }
                }
            }
            return result;
        }

        /**
         * (Coolnether123) Parses a dependency string like "id >= 1.2.3" into a ModConstraint.
         */
        private static ModConstraint ParseConstraint(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return null;

            raw = raw.Trim();
            if (raw.Length == 0) return null;

            int i = 0;
            int len = raw.Length;
            int idStart = 0;
            while (i < len && IsConstraintIdChar(raw[i]))
                i++;
            if (i == idStart)
                return new ModConstraint(NormId(raw));

            string id = NormId(raw.Substring(idStart, i - idStart));
            while (i < len && char.IsWhiteSpace(raw[i]))
                i++;

            string op = string.Empty;
            if (i < len)
            {
                char c = raw[i];
                if (c == '>' || c == '<')
                {
                    if (i + 1 < len && raw[i + 1] == '=')
                    {
                        op = raw.Substring(i, 2);
                        i += 2;
                    }
                    else
                    {
                        op = raw.Substring(i, 1);
                        i += 1;
                    }
                }
                else if ((c == '=' || c == '!') && i + 1 < len && raw[i + 1] == '=')
                {
                    op = raw.Substring(i, 2);
                    i += 2;
                }
            }

            while (i < len && char.IsWhiteSpace(raw[i]))
                i++;

            int verStart = i;
            while (i < len && ((raw[i] >= '0' && raw[i] <= '9') || raw[i] == '.'))
                i++;
            string versionStr = i > verStart ? raw.Substring(verStart, i - verStart) : string.Empty;

            while (i < len && char.IsWhiteSpace(raw[i]))
                i++;

            if (i != len)
                return new ModConstraint(NormId(raw));

            Version version = null;
            if (!string.IsNullOrEmpty(versionStr))
            {
                try
                {
                    version = new Version(versionStr);
                }
                catch (Exception)
                {
                }
            }

            // Treat incomplete or unparsable version expressions as ID-only constraints.
            if ((!string.IsNullOrEmpty(op) && version == null) || (string.IsNullOrEmpty(op) && version != null))
                return new ModConstraint(id);

            return new ModConstraint(id, version, op);
        }

        private static bool IsConstraintIdChar(char c)
        {
            return (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';
        }

        // Holds the result of a topological sort.
        private class SortResult
        {
            public readonly List<string> SortedIds;
            public readonly HashSet<string> CycledIds;
            public SortResult(List<string> sorted, HashSet<string> cycled) { SortedIds = sorted; CycledIds = cycled; }
        }

        /**
         * (Coolnether123) Performs a topological sort on the dependency graph.
         */
        private static SortResult PerformTopologicalSort(List<string> ids, Dictionary<string, HashSet<Edge>> adj, Dictionary<string, int> indeg, Dictionary<string, int> priority)
        {
            // (Coolnether123) Priority queue for nodes with no incoming dependencies.
            var heap = new List<string>();
            var priorityComparer = new PriorityComparer(priority, ModIdComparer);
            foreach (var kv in indeg)
                if (kv.Value == 0) heap.Add(kv.Key);
            heap.Sort(priorityComparer);

            var resultIds = new List<string>();
            var idx = 0;
            while (heap.Count > 0)
            {
                var u = heap[0];
                heap.RemoveAt(0);
                resultIds.Add(u);
                HashSet<Edge> edges = adj[u];
                if (edges.Count > 0)
                {
                    List<Edge> ordered = new List<Edge>(edges);
                    if (ordered.Count > 1)
                        ordered.Sort(delegate(Edge a, Edge b) { return ModIdComparer.Compare(a.To, b.To); });
                    for (int ei = 0; ei < ordered.Count; ei++)
                    {
                        Edge edge = ordered[ei];
                        indeg[edge.To]--;
                        if (indeg[edge.To] == 0)
                        {
                            // (Coolnether123) Insert into sorted heap.
                            int pos = heap.BinarySearch(edge.To, priorityComparer);
                            if (pos < 0) pos = ~pos;
                            heap.Insert(pos, edge.To);
                        }
                    }
                }
                idx++;
                // Safety break against infinite loops.
                if (idx > 10000) break; 
            }

            var cycled = new HashSet<string>(ModIdComparer);
            // Cycle detected: attempt to resolve.
            if (resultIds.Count < ids.Count)
            {
                var remainingNodes = new HashSet<string>(ModIdComparer);
                foreach (var id in ids) if (!resultIds.Contains(id)) remainingNodes.Add(id);

                // Cycle resolution: break soft dependencies first.
                var tempIndeg = new Dictionary<string, int>(ModIdComparer);
                foreach (var id in remainingNodes) tempIndeg[id] = 0;

                foreach (var u in remainingNodes)
                {
                    foreach (var edge in adj[u])
                    {
                        if (edge.IsHard && remainingNodes.Contains(edge.To))
                        {
                            tempIndeg[edge.To]++;
                        }
                    }
                }

                var tempHeap = new List<string>();
                foreach (var kv in tempIndeg) if (kv.Value == 0) tempHeap.Add(kv.Key);
                tempHeap.Sort(priorityComparer);

                var resolvedFromCycle = new List<string>();
                while (tempHeap.Count > 0)
                {
                    var u = tempHeap[0];
                    tempHeap.RemoveAt(0);
                    resolvedFromCycle.Add(u);
                    foreach (var edge in adj[u])
                    {
                        if (edge.IsHard && remainingNodes.Contains(edge.To))
                        {
                            tempIndeg[edge.To]--;
                            if (tempIndeg[edge.To] == 0)
                            {
                                int pos = tempHeap.BinarySearch(edge.To, priorityComparer);
                                if (pos < 0) pos = ~pos;
                                tempHeap.Insert(pos, edge.To);
                            }
                        }
                    }
                }
                resultIds.AddRange(resolvedFromCycle);

                // Unresolvable hard cycle: add remaining nodes by priority.
                if (resolvedFromCycle.Count < remainingNodes.Count)
                {
                    foreach (var id in remainingNodes)
                    {
                        if (!resolvedFromCycle.Contains(id)) cycled.Add(id);
                    }
                    var trulyUnresolvable = new List<string>(cycled);
                    trulyUnresolvable.Sort(priorityComparer);
                    resultIds.AddRange(trulyUnresolvable);
                }
            }

            return new SortResult(resultIds, cycled);
        }

        /**
         * (Coolnether123) Reads the user-defined load order from 'loadorder.json'.
         */
        public static ProcessedLoadOrderData ReadLoadOrderFile(string modsRoot)
        {
            var processedData = new ProcessedLoadOrderData();
            var lof = new LoadOrderFile { order = new string[0], mods = new ModStatusEntryKV[0] };
            try
            {
                var path = Path.Combine(modsRoot, "loadorder.json");
                if (!File.Exists(path)) return processedData;

                var text = File.ReadAllText(path);
                lof = JsonUtility.FromJson<LoadOrderFile>(text) ?? lof;

                processedData.Order = (lof.order ?? new string[0])
                    .Select(s => IsNullOrWhiteSpace(s) ? null : s.Trim().ToLowerInvariant())
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToArray();

                if (lof.mods != null)
                {
                    foreach (var kvp in lof.mods)
                    {
                        if (!IsNullOrWhiteSpace(kvp.id) && kvp != null)
                        {
                            processedData.Mods[NormId(kvp.id)] = new ModStatusEntry { enabled = kvp.enabled, locked = kvp.locked, notes = kvp.notes };
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return processedData;
        }

        private static string NormId(string s) => (s ?? "").Trim().ToLowerInvariant();
    }

    /**
     * (Coolnether123) Sorts strings based on a priority dictionary.
     */
    internal class PriorityComparer : IComparer<string>
    {
        private readonly Dictionary<string, int> _prio;
        private readonly StringComparer _comparer;

        public PriorityComparer(Dictionary<string, int> prio, StringComparer comparer)
        {
            _prio = prio;
            _comparer = comparer;
        }

        public int Compare(string x, string y)
        {
            int px = _prio.ContainsKey(x) ? _prio[x] : int.MaxValue;
            int py = _prio.ContainsKey(y) ? _prio[y] : int.MaxValue;
            int c = px.CompareTo(py);
            if (c != 0) return c;
            // Tie-break with alphabetical sort.
            return _comparer.Compare(x, y);
        }
    }
}
