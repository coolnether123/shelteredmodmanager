using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ModAPI.Core;
using ModAPI.Spine;

namespace ModAPI.Harmony
{
    /// <summary>
    /// Guarded Harmony patch helpers used by ModAPI and mods.
    /// Use these wrappers when patch application should respect debug, dangerous, and struct-return safety settings.
    /// </summary>
    public static class HarmonyUtil
    {
        /// <summary>
        /// Marks a Harmony patch class as debug-only.
        /// The patch is skipped unless debug patches are explicitly enabled.
        /// </summary>
        [AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
        public sealed class DebugPatchAttribute : Attribute
        {
            public string Key;
            public DebugPatchAttribute() { }
            public DebugPatchAttribute(string key) { Key = key; }
        }

        /// <summary>
        /// Marks a patch as intentionally high risk.
        /// Dangerous patches require explicit opt-in before <see cref="PatchAll(HarmonyLib.Harmony, Assembly, PatchOptions)"/> applies them.
        /// </summary>
        [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = false)]
        public sealed class DangerousAttribute : Attribute
        {
            public string Reason;
            public DangerousAttribute() { }
            public DangerousAttribute(string reason) { Reason = reason; }
        }

        /// <summary>
        /// Safety and ordering options used while applying Harmony patches.
        /// </summary>
        public sealed class PatchOptions
        {
            public bool AllowDebugPatches;
            public bool AllowDangerousPatches;
            public bool AllowStructReturns;
            internal bool AllowLegacyStackSizeGetter;
            public string[] Before;
            public string[] After;
            public int? Priority;
            public Action<object, string> OnResult;
        }

        private static readonly HashSet<string> SensitiveDeny = new HashSet<string>(StringComparer.Ordinal);

        public static void PatchAll(HarmonyLib.Harmony h, Assembly asm, PatchOptions options)
        {
            if (h == null || asm == null) return;
            if (options == null) options = new PatchOptions();

            foreach (var type in SafeTypes(asm))
            {
                PatchType(h, type, options);
            }
        }

        public static IList<MethodBase> PatchType(HarmonyLib.Harmony h, Type type, PatchOptions options)
        {
            if (h == null || type == null) return new MethodBase[0];
            if (options == null) options = new PatchOptions();

            try
            {
                if (!HasHarmonyPatchAttributes(type)) return new MethodBase[0];

                if (!options.AllowDebugPatches && HasDebugAttribute(type))
                {
                    options.OnResult?.Invoke((object)type, "skipped: DebugPatch not enabled");
                    return new MethodBase[0];
                }

                if (!options.AllowDangerousPatches && HasDangerousAttribute(type))
                {
                    options.OnResult?.Invoke((object)type, "skipped: Dangerous not enabled");
                    return new MethodBase[0];
                }

                var targets = GetPatchTargets(type);
                if (targets != null)
                {
                    foreach (var m in targets)
                    {
                        var key = TargetKey(m);
                        if (!options.AllowDangerousPatches && SensitiveDeny.Contains(key) && !HasDangerousAttribute(type))
                        {
                            options.OnResult?.Invoke((object)m, "skipped: sensitive target requires [Dangerous]");
                            return new MethodBase[0];
                        }
                        if (!options.AllowStructReturns && IsStructReturn(m) && !HasDangerousAttribute(type))
                        {
                            options.OnResult?.Invoke((object)m, "skipped: struct-return target not allowed");
                            return new MethodBase[0];
                        }
                    }
                }

                var proc = new PatchClassProcessor(h, type);
                var patched = proc.Patch();

                if (patched != null && patched.Count > 0)
                {
                    foreach (var m in patched)
                        options.OnResult?.Invoke((object)m, "patched");
                    return patched.Cast<MethodBase>().ToList();
                }

                options.OnResult?.Invoke((object)type, "no methods patched");
                return new MethodBase[0];
            }
            catch (Exception ex)
            {
                options.OnResult?.Invoke((object)type, "error: " + ex.Message);
                return new MethodBase[0];
            }
        }

        internal static IList<MethodBase> PatchKnownType(
            HarmonyLib.Harmony h,
            Type type,
            PatchOptions options,
            IList<MethodBase> knownTargets)
        {
            if (h == null || type == null) return new MethodBase[0];
            if (options == null) options = new PatchOptions();

            try
            {
                if (!options.AllowDebugPatches && HasDebugAttribute(type))
                {
                    options.OnResult?.Invoke((object)type, "skipped: DebugPatch not enabled");
                    return new MethodBase[0];
                }

                if (!options.AllowDangerousPatches && HasDangerousAttribute(type))
                {
                    options.OnResult?.Invoke((object)type, "skipped: Dangerous not enabled");
                    return new MethodBase[0];
                }

                if (knownTargets != null)
                    ValidateTargets(type, knownTargets, options);

                var proc = new PatchClassProcessor(h, type);
                var patched = proc.Patch();

                if (patched != null && patched.Count > 0)
                {
                    foreach (var m in patched)
                        options.OnResult?.Invoke((object)m, "patched");
                    return patched.Cast<MethodBase>().ToList();
                }

                options.OnResult?.Invoke((object)type, "no methods patched");
                return new MethodBase[0];
            }
            catch (Exception ex)
            {
                options.OnResult?.Invoke((object)type, "error: " + ex.Message);
                return new MethodBase[0];
            }
        }

        private static void ValidateTargets(Type patchType, IEnumerable<MethodBase> targets, PatchOptions options)
        {
            foreach (var m in targets)
            {
                var key = TargetKey(m);
                if (!options.AllowDangerousPatches && SensitiveDeny.Contains(key) && !HasDangerousAttribute(patchType))
                {
                    options.OnResult?.Invoke((object)m, "skipped: sensitive target requires [Dangerous]");
                    throw new InvalidOperationException("Sensitive target requires [Dangerous].");
                }
                if (!options.AllowStructReturns && IsStructReturn(m) && !HasDangerousAttribute(patchType)
                    && !AllowsLegacyStackSizeGetter(patchType, m, options))
                {
                    options.OnResult?.Invoke((object)m, "skipped: struct-return target not allowed");
                    throw new InvalidOperationException("Struct-return target not allowed.");
                }
            }
        }

        private static bool AllowsLegacyStackSizeGetter(Type patchType, MethodBase target, PatchOptions options)
        {
            // 1.2.2 missed this declarative target because Harmony stores the
            // target in HarmonyPatch.info. Its Int32 return needs no struct buffer.
            var getter = target as MethodInfo;
            return options.AllowLegacyStackSizeGetter && getter != null && getter.DeclaringType != null
                && !getter.IsStatic && getter.IsSpecialName && getter.ReturnType == typeof(int)
                && getter.Name == "get_StackSize" && getter.GetParameters().Length == 0
                && getter.DeclaringType.FullName == "ItemDefinition"
                && getter.DeclaringType.Assembly.GetName().Name == "Assembly-CSharp"
                && patchType.FullName == "BiggerStacks.StackSizePatch"
                && patchType.Assembly.GetName().Name == "BiggerStacks"
                && patchType.Assembly.GetReferencedAssemblies().Any(reference =>
                    reference.Name == "ModAPI" && reference.Version.Major == 1);
        }

        public static void PatchAll(HarmonyLib.Harmony h, Assembly asm, IPluginContext ctx)
        {
            var opts = new PatchOptions();
            try
            {
                if (ctx != null && ctx.Settings != null)
                {
                    opts.AllowDebugPatches = ctx.Settings.GetBool("enableDebugPatches", false);
                    opts.AllowDangerousPatches = ctx.Settings.GetBool("dangerousPatches", false);
                    opts.AllowStructReturns = ctx.Settings.GetBool("allowStructReturns", false);
                }
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.PatchAll.Settings", "Error reading settings: " + ex.Message); }
            opts.OnResult = (mb, reason) =>
            {
                try
                {
                    // DynamicMethod can have null DeclaringType; guard to avoid noisy warnings.
                    var method = mb as MethodBase;
                    var declaring = method != null ? (method.DeclaringType != null ? method.DeclaringType.FullName : "<dynamic>") : null;
                    var who = method != null ? declaring + "." + method.Name : (mb != null ? mb.ToString() : "<null>");
                    ctx?.Log?.Info("Patch: " + who + " -> " + reason);
                }
                catch (Exception ex)
                {
                    // Suppress warning noise; log once to debug channel only.
                    MMLog.WriteDebug("HarmonyUtil.OnResult logging skipped: " + ex.Message);
                }
            };
            PatchAll(h, asm, opts);
        }

        public static bool IsStructReturn(MethodBase m)
        {
            var mi = m as MethodInfo;
            if (mi == null) return false;
            try { return mi.ReturnType != null && mi.ReturnType.IsValueType && mi.ReturnType != typeof(void); }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.IsStructReturn", "Error checking for struct return: " + ex.Message); return false; }
        }

        private static string TargetKey(MethodBase mb)
        {
            try { return mb.DeclaringType.FullName + "." + mb.Name; }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.TargetKey", "Error getting target key: " + ex.Message); return "<unknown>"; }
        }

        public static IEnumerable<Type> SafeTypes(Assembly asm)
        {
            try { return asm.GetTypes(); }
            catch (ReflectionTypeLoadException rtle) { return rtle.Types.Where(t => t != null); }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.SafeTypes", "Error getting types from assembly: " + ex.Message); return Enumerable.Empty<Type>(); }
        }

        public static bool HasHarmonyPatchAttributes(Type t)
        {
            try
            {
                if (t == null)
                    return false;

                if (CustomAttributeData.GetCustomAttributes(t).Any(a => HasHarmonyAttributeName(GetAttributeTypeName(a))))
                    return true;

                var methods = t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                return methods.Any(m => CustomAttributeData.GetCustomAttributes(m).Any(a => HasHarmonyAttributeName(GetAttributeTypeName(a))));
            }
            catch (Exception ex)
            {
                if (!(ex is ReflectionTypeLoadException) && !(ex is TypeLoadException) && !(ex is FileNotFoundException))
                    MMLog.WarnOnce("HarmonyUtil.HasHarmonyPatchAttributes", "Error checking for Harmony attributes: " + ex.Message);
                return false;
            }
        }

        private static bool HasHarmonyAttributeName(string fullName)
        {
            return !string.IsNullOrEmpty(fullName) && fullName.StartsWith("HarmonyLib.Harmony", StringComparison.Ordinal);
        }

        private static string GetAttributeTypeName(CustomAttributeData attribute)
        {
            try
            {
                if (attribute == null)
                    return null;

                // .NET 3.5 does not expose CustomAttributeData.AttributeType.
                // Constructor.DeclaringType is the compatible path for this target.
                if (attribute.Constructor != null && attribute.Constructor.DeclaringType != null)
                    return attribute.Constructor.DeclaringType.FullName;
            }
            catch
            {
            }

            return null;
        }

        public static bool HasDebugAttribute(Type t)
        {
            return HasAttribute<DebugPatchAttribute>(t);
        }

        public static bool HasDangerousAttribute(Type t)
        {
            return HasAttribute<DangerousAttribute>(t);
        }

        private static bool HasAttribute<T>(Type t) where T : Attribute
        {
            try { return t.GetCustomAttributes(typeof(T), false).FirstOrDefault() != null; }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.HasAttribute", "Error checking for attribute: " + ex.Message); return false; }
        }

        public static IEnumerable<MethodBase> GetPatchTargets(Type patchClass)
        {
            try
            {
                var tm = patchClass.GetMethod("TargetMethods", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (tm != null)
                {
                    var e = tm.Invoke(null, null) as System.Collections.IEnumerable;
                    if (e != null)
                    {
                        var list = new List<MethodBase>();
                        foreach (var it in e) { var mb = it as MethodBase; if (mb != null) list.Add(mb); }
                        if (list.Count > 0) return list;
                    }
                }
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.TryGetTargets.TargetMethods", "Error invoking TargetMethods: " + ex.Message); }

            try
            {
                var tm = patchClass.GetMethod("TargetMethod", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, Type.EmptyTypes, null);
                if (tm != null)
                {
                    var mb = tm.Invoke(null, null) as MethodBase;
                    if (mb != null) return new[] { mb };
                }
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.TryGetTargets.TargetMethod", "Error invoking TargetMethod: " + ex.Message); }

            try
            {
                var list = new List<MethodBase>();
                Type targetType = null;
                string methodName = null;
                foreach (HarmonyPatch attribute in patchClass.GetCustomAttributes(typeof(HarmonyPatch), true))
                {
                    if (attribute.info.declaringType != null) targetType = attribute.info.declaringType;
                    if (!string.IsNullOrEmpty(attribute.info.methodName)) methodName = attribute.info.methodName;
                }
                if (targetType != null && !string.IsNullOrEmpty(methodName))
                {
                    foreach (var mb in targetType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
                        if (mb.Name == methodName) list.Add(mb);
                }
                if (list.Count > 0) return list;
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.TryGetTargets.Attributes", "Error reading HarmonyPatch attributes: " + ex.Message); }

            return null;
        }

        public static bool IsLoaded<TManager>() where TManager : UnityEngine.Object
        {
            try
            {
                var mgr = GetSingletonInstance(typeof(TManager)) as UnityEngine.Object;
                return mgr != null;
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.IsLoaded", "Error checking if Unity singleton is loaded: " + ex.Message); return false; }
        }

        public static void PatchWhenLoaded<TManager>(HarmonyLib.Harmony h, Action applyPatches) where TManager : UnityEngine.Object
        {
            if (h == null || applyPatches == null) return;
            if (IsLoaded<TManager>()) { SafeInvoke(applyPatches); return; }
            LoadGateRunner.Ensure().Enqueue(() => IsLoaded<TManager>(), applyPatches);
        }

        public static void WaitUntilLoaded<TManager>(Action action) where TManager : UnityEngine.Object
        {
            if (action == null) return;
            if (IsLoaded<TManager>()) { SafeInvoke(action); return; }
            LoadGateRunner.Ensure().Enqueue(() => IsLoaded<TManager>(), action);
        }

        private static object GetSingletonInstance(Type t)
        {
            try
            {
                var p = t.GetProperty("Instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (p != null) return p.GetValue(null, null);
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.GetSingletonInstance.Instance", "Error getting singleton instance (Instance): " + ex.Message); }
            try
            {
                var p = t.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                if (p != null) return p.GetValue(null, null);
            }
            catch (Exception ex) { MMLog.WarnOnce("HarmonyUtil.GetSingletonInstance.instance", "Error getting singleton instance (instance): " + ex.Message); }
            return null;
        }

        private static void SafeInvoke(Action a) { try { a(); } catch (Exception ex) { MMLog.Write("PatchWhenLoaded action failed: " + ex.Message); } }

        private class LoadGateRunner : MonoBehaviour
        {
            private static LoadGateRunner _inst;
            private readonly Queue<Item> _queue = new Queue<Item>();

            public static LoadGateRunner Ensure()
            {
                if (_inst != null) return _inst;
                var go = new GameObject("ModAPI_LoadGateRunner");
                DontDestroyOnLoad(go);
                _inst = go.AddComponent<LoadGateRunner>();
                return _inst;
            }

            public void Enqueue(Func<bool> condition, Action action)
            {
                _queue.Enqueue(new Item { Condition = condition, Action = action, Deadline = Time.realtimeSinceStartup + 60f });
            }

            private void Update()
            {
                int count = _queue.Count;
                if (count <= 0) return;
                var it = _queue.Peek();
                bool ready = false;
                try { ready = it.Condition(); }
                catch (Exception ex) { MMLog.WarnOnce("LoadGateRunner.Update", "Condition check failed: " + ex.Message); ready = false; }
                if (ready)
                {
                    _queue.Dequeue();
                    SafeInvoke(it.Action);
                }
                else if (Time.realtimeSinceStartup > it.Deadline)
                {
                    _queue.Dequeue();
                    MMLog.WriteWarning("LoadGateRunner: condition timed out; deferred action was not run.");
                }
            }

            private struct Item
            {
                public Func<bool> Condition;
                public Action Action;
                public float Deadline;
            }
        }
    }
}
