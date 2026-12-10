using System;
using HarmonyLib;
using Verse;

namespace SadSeal.MegaMod.Combat.Patches
{
    [HarmonyPatch(typeof(ShotReport), nameof(ShotReport.HitFactorFromShooter), new Type[] { typeof(Thing), typeof(float), typeof(float?) })]
    public static class Patch_ShotReport_HitFactor
    {
        [HarmonyPrefix]
        public static bool Prefix(Thing caster, float distance, float? acc, ref float __result)
        {
            if (CombatModule.Instance?.IsEnabled != true) return true;

            var settings = CombatModule.ModSettings;
            if (settings == null || !settings.enableAccuracyOverhaul) return true;
            if (settings.accuracyMode == AccuracyFormulaMode.Vanilla) return true;
            if (!settings.affectTurrets && !(caster is Pawn)) return true;

            __result = AccuracyCalculator.CalculateShooterFactor(caster, distance, acc);
            return false;
        }
    }
}
