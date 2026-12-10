using HarmonyLib;
using RimWorld;

namespace SadSeal.MegaMod.Hauling.Patches
{
    [HarmonyPatch(typeof(Pawn_DraftController), nameof(Pawn_DraftController.Drafted), MethodType.Setter)]
    public static class Patch_Pawn_DraftController
    {
        public static void Postfix(Pawn_DraftController __instance, bool value)
        {
            if (HaulModule.Instance?.IsEnabled != true) return;

            if (value && __instance?.pawn != null && __instance.pawn.Drafted && (HaulModule.ModSettings?.DropOnDraft ?? true))
            {
                HauledCargoTracker.DropAllHauled(__instance.pawn);
            }
        }
    }
}
