using System;
using ModAPI.Harmony;

namespace ShelteredAPI.Harmony
{
    internal static class VanillaPerfSettings
    {
        internal static bool EnableVanillaPerfFixes
        {
            get { return HarmonyBootstrap.ReadManagerBool("EnableVanillaPerfFixes", true); }
        }

        internal static bool SkipIntroLogos
        {
            get { return HarmonyBootstrap.ReadManagerBool("SkipIntroLogos", false); }
        }

        internal static bool FastLoadingTransitions
        {
            get { return HarmonyBootstrap.ReadManagerBool("FastLoadingTransitions", false); }
        }

        internal static int FastLoadingFrameWait
        {
            get { return Math.Max(1, Math.Min(20, HarmonyBootstrap.ReadManagerInt("FastLoadingFrameWait", 2))); }
        }
    }
}
