using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using ModAPI.Harmony;
using UnityEngine;

namespace ShelteredAPI.Harmony
{
    [PatchPolicy(PatchDomain.SaveFlow, "VanillaFastLoadingTransitions",
        TargetBehavior = "Shorten loading fades and post-scene waits while running the normal completion handlers.",
        FailureMode = "Transitions retain their normal timing.",
        RollbackStrategy = "Turn off FastLoadingTransitions.",
        StartupTiming = PatchStartupTiming.SaveFlowCritical, IsOptional = true)]
    internal static class VanillaFastLoadingPatches
    {
        [HarmonyPatch]
        internal static class LoadingScreenFades
        {
            private const float FastFadeSeconds = 0.05f;
            private static readonly Type[] FadeParameters = { typeof(float), typeof(bool) };

            private static IEnumerable<MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(LoadingScreen), "ShowLoadingScreen");
                yield return AccessTools.Method(typeof(LoadingScreen), "HideLoadingScreen");
                yield return AccessTools.Method(typeof(LoadingScreen), "OnFadeComplete");
            }

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                if (!VanillaPerfSettings.FastLoadingTransitions)
                    return instructions;

                var code = new List<CodeInstruction>(instructions);
                MethodInfo startFade = AccessTools.Method(typeof(ScreenFade), "StartFade", FadeParameters);
                MethodInfo clearFade = AccessTools.Method(typeof(ScreenFade), "ClearFade", FadeParameters);
                MethodInfo startLoadingFade = AccessTools.Method(typeof(LoadingScreenFades), "StartLoadingFade");
                MethodInfo clearLoadingFade = AccessTools.Method(typeof(LoadingScreenFades), "ClearLoadingFade");

                foreach (CodeInstruction instruction in code)
                {
                    if (instruction.Calls(startFade))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = startLoadingFade;
                    }
                    else if (instruction.Calls(clearFade))
                    {
                        instruction.opcode = OpCodes.Call;
                        instruction.operand = clearLoadingFade;
                    }
                }

                return code;
            }

            private static void StartLoadingFade(ScreenFade fade, float seconds, bool instant)
            {
                fade.StartFade(VanillaPerfSettings.FastLoadingTransitions ? Math.Min(seconds, FastFadeSeconds) : seconds, instant);
            }

            private static void ClearLoadingFade(ScreenFade fade, float seconds, bool instant)
            {
                fade.ClearFade(VanillaPerfSettings.FastLoadingTransitions ? Math.Min(seconds, FastFadeSeconds) : seconds, instant);
            }
        }

        [HarmonyPatch(typeof(LoadingLevel), "Awake")]
        internal static class LoadingLevelDelay
        {
            private static void Postfix(ref float ___m_loadTime)
            {
                if (VanillaPerfSettings.FastLoadingTransitions && ___m_loadTime > 0f)
                    ___m_loadTime = Math.Max(Time.realtimeSinceStartup, float.Epsilon);
            }
        }

        [HarmonyPatch(typeof(SaveManager), "Update_Transitioning")]
        internal static class SaveLoadFrameDelay
        {
            private static void Prefix(ref int ___m_framesUntilLoad)
            {
                if (VanillaPerfSettings.FastLoadingTransitions && ___m_framesUntilLoad > 0)
                    ___m_framesUntilLoad = Math.Min(___m_framesUntilLoad, VanillaPerfSettings.FastLoadingFrameWait);
            }
        }
    }
}
