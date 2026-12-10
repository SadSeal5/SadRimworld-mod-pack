using HarmonyLib;
using RimWorld;

namespace SadSeal.MegaMod.Medical.Autopsy
{
    [HarmonyPatch(typeof(Bill_Production), nameof(Bill_Production.ShouldDoNow))]
    public static class Patch_Bill_Production_ShouldDoNow
    {
        public static void Postfix(Bill_Production __instance, ref bool __result)
        {
            if (!__result) return;

            var recipe = __instance?.recipe;
            if (recipe?.workerClass == null || !typeof(Recipe_Autopsy).IsAssignableFrom(recipe.workerClass))
            {
                return;
            }

            if (MedicalModule.Instance?.IsEnabled != true || MedicalModule.ModSettings?.EnableAutopsy != true)
            {
                __result = false;
                return;
            }

            if (recipe.defName == "SadMedical_AutopsyCorpseMechanoid" &&
                MedicalModule.ModSettings?.ExtractMechanoidParts != true)
            {
                __result = false;
            }
        }
    }
}
