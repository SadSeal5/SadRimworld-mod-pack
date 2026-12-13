using System;
using HarmonyLib;
using RimWorld;
using UnityEngine;

namespace SadSeal.MegaMod.Medical.Mood
{
    [HarmonyPatch(typeof(Thought_Memory), nameof(Thought_Memory.MoodOffset))]
    public static class Patch_OrganHarvestMood
    {
        // MoodOffset returns an int in vanilla. Harmony 3.0 checks __result's type, so this must be int.
        public static void Postfix(Thought_Memory __instance, ref int __result)
        {
            if (MedicalModule.Instance?.IsEnabled != true) return;
            if (__result >= 0f) return; // Only soften negative mood penalties

            var settings = MedicalModule.ModSettings;
            if (settings == null || !settings.SoftenHarvestMoodPenalty) return;

            if (__instance?.def == null) return;

            string name = __instance.def.defName;
            if (string.IsNullOrEmpty(name)) return;

            if (name.IndexOf("HarvestedOrgan", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("OrganHarvested", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("MyOrganHarvested", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                __result = settings.HarvestMoodPenaltyMultiplier <= 0f
                    ? 0
                    : Mathf.RoundToInt(__result * settings.HarvestMoodPenaltyMultiplier);
            }
        }
    }
}
