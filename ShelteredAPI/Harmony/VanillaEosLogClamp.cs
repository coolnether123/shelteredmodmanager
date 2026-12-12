using System;
using System.Reflection;
using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;

namespace ShelteredAPI.Harmony
{
    [PatchPolicy(PatchDomain.Bootstrap, "VanillaEosLogClamp",
        TargetBehavior = "Reduce background Epic log volume while keeping SDK errors.",
        FailureMode = "Epic retains its normal log verbosity.",
        RollbackStrategy = "Turn off EnableVanillaPerfFixes or set DebugLogScope to All.",
        StartupTiming = PatchStartupTiming.BootCritical, IsOptional = true)]
    [HarmonyPatch]
    internal static class VanillaEosLogClamp
    {
        private static bool Prepare()
        {
            return TargetMethod() != null;
        }

        private static MethodBase TargetMethod()
        {
            Type manager = AccessTools.TypeByName("EOSManager");
            return manager == null ? null : AccessTools.Method(manager, "Awake");
        }

        private static void Postfix()
        {
            TryClampIfPresent();
        }

        internal static void TryClampIfPresent()
        {
            if (!VanillaPerfSettings.EnableVanillaPerfFixes || AccessTools.TypeByName("EOSManager") == null ||
                string.Equals(HarmonyBootstrap.ReadManagerString("DebugLogScope", "Mod"), "All", StringComparison.OrdinalIgnoreCase))
                return;

            try
            {
                Type logging = AccessTools.TypeByName("Epic.OnlineServices.Logging.LoggingInterface");
                Type category = AccessTools.TypeByName("Epic.OnlineServices.Logging.LogCategory");
                Type level = AccessTools.TypeByName("Epic.OnlineServices.Logging.LogLevel");
                if (logging == null || category == null || level == null)
                    return;

                MethodInfo setLevel = AccessTools.Method(logging, "SetLogLevel", new[] { category, level });
                if (setLevel != null)
                    setLevel.Invoke(null, new[] { Enum.Parse(category, "AllCategories"), Enum.Parse(level, "Error") });
            }
            catch (Exception ex)
            {
                MMLog.WarnOnce("VanillaEosLogClamp", "Could not reduce Epic log verbosity: " + ex.Message);
            }
        }
    }
}
