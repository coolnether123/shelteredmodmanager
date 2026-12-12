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
    }
}
