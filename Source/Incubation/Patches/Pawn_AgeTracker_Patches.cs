using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.Incubation.Patches
{
    [HarmonyPatch(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.Notify_TickedInGrowthVat))]
    public static class Pawn_AgeTracker_Notify_TickedInGrowthVat_Patch
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive;

        [HarmonyPrefix]
        public static bool Prefix(Pawn_AgeTracker __instance, ref int ticks, Pawn ___pawn, out bool __state)
        {
            __state = false;
            if (IncubationModule.Instance?.IsEnabled != true) return true;

            var settings = IncubationModule.Settings;
            if (settings == null) return true;

            var vat = ___pawn?.ParentHolder as Building_GrowthVat;

            if (vat != null)
            {
                if (vat.IsInStasis(settings))
                {
                    __state = true;
                    return false;
                }

                if (ticks > 0)
                {
                    float mult = settings.childSpeedMultiplier;
                    ticks = Mathf.RoundToInt(ticks * mult);
                    if (ticks < 1 && mult > 0f)
                    {
                        ticks = 1;
                    }
                }
                ticks = Mathf.Max(0, ticks);
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(Pawn_AgeTracker __instance, int ticks, Pawn ___pawn, bool __state)
        {
            if (__state || IncubationModule.Instance?.IsEnabled != true) return;

            var settings = IncubationModule.Settings;
            var vat = ___pawn?.ParentHolder as Building_GrowthVat;
            if (settings == null || vat == null || ticks <= 0) return;

            // Preserve growth tier progression: accrue points smoothly
            if (settings.preserveGrowthTier && __instance.canGainGrowthPoints)
            {
                float age = __instance.AgeBiologicalYearsFloat;
                if (age >= 3f && age < 13f)
                {
                    float cycleYears = age < 7f ? 4f : 3f;
                    float cycleTicks = cycleYears * 3600000f; // 60 days * 60,000 ticks/day
                    float maxPoints = GrowthUtility.GrowthTiers != null && GrowthUtility.GrowthTiers.Length > 0
                        ? GrowthUtility.GrowthTiers[GrowthUtility.GrowthTiers.Length - 1].pointsRequirement
                        : 162f;
                    float pointsToAdd = (ticks / cycleTicks) * maxPoints;
                    __instance.growthPoints = Mathf.Min(__instance.growthPoints + pointsToAdd, maxPoints);
                }
            }
        }
    }

    [HarmonyPatch(typeof(Pawn_AgeTracker), nameof(Pawn_AgeTracker.TryChildGrowthMoment))]
    public static class Pawn_AgeTracker_TryChildGrowthMoment_Patch
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive;

        [HarmonyPrefix]
        public static void Prefix(Pawn_AgeTracker __instance, Pawn ___pawn, int birthdayAge)
        {
            if (IncubationModule.Instance?.IsEnabled == true && IncubationModule.Settings?.preserveGrowthTier == true)
            {
                // Only apply if pawn is currently in a growth vat and this is a growth birthday
                if (___pawn?.ParentHolder is Building_GrowthVat && GrowthUtility.IsGrowthBirthday(birthdayAge))
                {
                    float maxPoints = GrowthUtility.GrowthTiers != null && GrowthUtility.GrowthTiers.Length > 0
                        ? GrowthUtility.GrowthTiers[GrowthUtility.GrowthTiers.Length - 1].pointsRequirement
                        : 162f;
                    if (__instance.growthPoints < maxPoints)
                    {
                        __instance.growthPoints = maxPoints;
                    }
                }
            }
        }
    }
}
