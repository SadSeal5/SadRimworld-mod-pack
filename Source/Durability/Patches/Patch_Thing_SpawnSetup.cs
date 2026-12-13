using HarmonyLib;
using Verse;

namespace SadSeal.MegaMod.Durability.Patches
{
    [HarmonyPatch(typeof(Thing), nameof(Thing.SpawnSetup))]
    public static class Patch_Thing_SpawnSetup
    {
        public static void Postfix(Thing __instance)
        {
            if (DurabilityModule.Instance?.IsEnabled != true) return;
            if (__instance?.def == null || !__instance.def.useHitPoints || __instance.Destroyed) return;

            // Only repair items this module protects. Broken gear stays broken when the toggle is off.
            if ((__instance.def.IsWeapon || __instance.def.IsApparel) && __instance.HitPoints <= 0 &&
                DurabilityApplier.IsProtected(__instance))
            {
                __instance.HitPoints = __instance.MaxHitPoints;
                return;
            }

            if (DurabilityModule.ModSettings?.restoreExistingOnLoad == true &&
                DurabilityApplier.IsProtected(__instance) &&
                __instance.HitPoints < __instance.MaxHitPoints)
            {
                __instance.HitPoints = __instance.MaxHitPoints;
            }
        }
    }
}
