using System;
using System.Reflection;
using HarmonyLib;
using ModAPI.Core;
using ModAPI.Harmony;
using UnityEngine;

namespace ShelteredAPI.Harmony
{
    [PatchPolicy(PatchDomain.UI, "VanillaStartupSkip",
        TargetBehavior = "Skip startup visuals once mod activation completes.",
        FailureMode = "The intro sequence continues at its normal pace.",
        RollbackStrategy = "Turn off SkipIntroLogos.",
        StartupTiming = PatchStartupTiming.BootCritical, IsOptional = true)]
    [HarmonyPatch(typeof(StartUp), "Update")]
    internal static class VanillaStartupSkipPatches
    {
        private static readonly FieldInfo StateField = AccessTools.Field(typeof(StartUp), "m_state");
        private static bool _skipLogged;

        private static void Prefix(StartUp __instance, UITexture ___m_texture_target,
            UILabel ___label_legal_text, UILabel ___label_beta_text, UILabel ___m_LabelAutoSaveText)
        {
            if (!VanillaPerfSettings.SkipIntroLogos || !PluginManager.IsStartupComplete || StateField == null)
                return;

            try
            {
                object state = StateField.GetValue(__instance);
                object menuShow = Enum.Parse(StateField.FieldType, "MenuShow");
                if (((IComparable)state).CompareTo(menuShow) >= 0)
                    return;

                // Both PC builds initialize in Start. Only bypass the known visual states.
                switch (state.ToString())
                {
                    case "LegalText":
                    case "LegalTextFadeOut":
                    case "BetaTextFadeIn":
                    case "BetaTextFadeOut":
                    case "BetaTextWait":
                    case "LogoSetUp":
                    case "LogoFadeIn":
                    case "LogoFadeInFinished":
                    case "LogoShow":
                    case "LogoVideo":
                    case "LogoShowFinished":
                    case "LogoFadeOut":
                    case "LogoFadeOutFinished":
                        break;
                    default:
                        return;
                }

                if (___m_texture_target != null)
                {
                    var movie = ___m_texture_target.mainTexture as MovieTexture;
                    if (movie != null && movie.isPlaying)
                        movie.Stop();
                }

                __instance.StopAllCoroutines();
                HideWidget(___m_texture_target);
                HideWidget(___label_legal_text);
                HideWidget(___label_beta_text);
                HideWidget(___m_LabelAutoSaveText);
                StateField.SetValue(__instance, menuShow);

                if (!_skipLogged)
                {
                    _skipLogged = true;
                    MMLog.WriteInfo("Skipped intro screens after mod startup.");
                }
            }
            catch (Exception ex)
            {
                MMLog.WarnOnce("VanillaStartupSkip", "Could not skip intro screens: " + ex.Message);
            }
        }

        private static void HideWidget(UIWidget widget)
        {
            if (widget != null)
                widget.alpha = 0f;
        }
    }
}
