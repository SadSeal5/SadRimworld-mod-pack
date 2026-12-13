using SadSeal.Common;
using HarmonyLib;
using RimWorld;
using Verse;

namespace SadSeal.MegaMod.Durability.Patches
{
    [HarmonyPatch(typeof(Pawn_ApparelTracker), "TakeWearoutDamageForDay")]
    public static class Patch_ApparelWearout
    {
        [HarmonyPrepare]
        public static bool Prepare() => PatchTargets.HasMethod(typeof(Pawn_ApparelTracker), "TakeWearoutDamageForDay");

        public static bool Prefix()
        {
            if (DurabilityModule.Instance?.IsEnabled != true) return true;

            if (DurabilityModule.ModSettings != null && DurabilityModule.ModSettings.removeApparelDurability)
            {
                return false;
            }
            return true;
        }
    }
}
