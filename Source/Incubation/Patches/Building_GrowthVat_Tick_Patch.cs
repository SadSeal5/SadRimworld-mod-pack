using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.Incubation.Patches
{
    [HarmonyPatch(typeof(Building_GrowthVat), "Tick")]
    public static class Building_GrowthVat_Tick_Patch
    {
        private const int EmbryoGestationTotalTicks = 540000;

        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive && PatchTargets.HasMethod(typeof(Building_GrowthVat), "Tick");

        private static readonly AccessTools.FieldRef<Building_Enterable, int> StartTickRef =
            AccessTools.FieldRefAccess<Building_Enterable, int>("startTick");

        private static readonly MethodInfo FinishMethod =
            AccessTools.Method(typeof(Building_GrowthVat), "Finish");

        private static bool finishMissingReported;

        private static readonly Dictionary<int, float> embryoAccumulators = new Dictionary<int, float>();
        private static readonly Dictionary<int, float> enteredAges = new Dictionary<int, float>();
        private static readonly Dictionary<int, int> embryoOverflowTicks = new Dictionary<int, int>();

        internal static bool TryGetOverflowTicks(int thingIDNumber, out int overflow) =>
            embryoOverflowTicks.TryGetValue(thingIDNumber, out overflow);

        public static void CleanupVat(int thingIDNumber)
        {
            embryoAccumulators.Remove(thingIDNumber);
            enteredAges.Remove(thingIDNumber);
            embryoOverflowTicks.Remove(thingIDNumber);
        }

        public static void ClearAllAccumulators()
        {
            embryoAccumulators.Clear();
            enteredAges.Clear();
            embryoOverflowTicks.Clear();
        }

        [HarmonyPrefix]
        public static bool Prefix(Building_GrowthVat __instance)
        {
            if (IncubationModule.Instance?.IsEnabled != true || __instance == null) return true;

            int id = __instance.thingIDNumber;
            if (__instance.SelectedPawn == null || __instance.innerContainer == null || !__instance.innerContainer.Contains(__instance.SelectedPawn))
            {
                enteredAges.Remove(id);
                return true;
            }

            var settings = IncubationModule.Settings;
            if (settings != null && settings.autoEjectEnabled)
            {
                Pawn pawn = __instance.SelectedPawn;
                if (pawn.ageTracker != null)
                {
                    float currentAge = pawn.ageTracker.AgeBiologicalYearsFloat;
                    if (!enteredAges.TryGetValue(id, out float enteredAge))
                    {
                        enteredAge = currentAge;
                        enteredAges[id] = enteredAge;
                    }

                    int targetAge = settings.targetEjectAge;
                    if (enteredAge < targetAge && currentAge >= targetAge)
                    {
                        enteredAges.Remove(id);
                        __instance.EjectContents();
                        Messages.Message("SadSeal_Incubation_AutoEjectedTargetAge".Translate(pawn.Named("PAWN"), targetAge.Named("TARGETAGE")), pawn, MessageTypeDefOf.PositiveEvent);
                        return false;
                    }
                }
            }

            return true;
        }

        [HarmonyPostfix]
        public static void Postfix(Building_GrowthVat __instance)
        {
            if (IncubationModule.Instance?.IsEnabled != true || __instance == null) return;

            var settings = IncubationModule.Settings;
            if (settings == null) return;

            // Power consumption adjustment
            if (__instance.IsHashIntervalTick(250))
            {
                CompPowerTrader power = __instance.TryGetComp<CompPowerTrader>();
                if (power != null)
                {
                    float mult = settings.powerUsageMultiplier;
                    CompPower powerComp = __instance.PowerComp;
                    float baseDraw = powerComp != null
                        ? (__instance.Working ? (0f - powerComp.Props.PowerConsumption) : (0f - powerComp.Props.idlePowerDraw))
                        : 0f;
                    power.PowerOutput = baseDraw * mult;
                }
            }

            // Embryo gestation speed & safe stasis
            int id = __instance.thingIDNumber;
            if (__instance.selectedEmbryo != null && __instance.innerContainer != null && __instance.innerContainer.Contains(__instance.selectedEmbryo))
            {
                if (!__instance.Working || StartTickRef(__instance) < 0) return;

                if (__instance.IsInStasis(settings))
                {
                    StartTickRef(__instance)++;
                    return;
                }

                float mult = settings.embryoSpeedMultiplier;
                if (Math.Abs(mult - 1.0f) > 0.001f)
                {
                    float extra = mult - 1.0f;
                    if (!embryoAccumulators.TryGetValue(id, out float acc))
                    {
                        acc = 0f;
                    }
                    acc += extra;
                    int ticksToShift = (int)acc;
                    if (ticksToShift != 0)
                    {
                        ApplyEmbryoTickShift(__instance, id, ticksToShift);
                        acc -= ticksToShift;
                    }
                    embryoAccumulators[id] = acc;
                }

                if (embryoOverflowTicks.TryGetValue(id, out int overflow) && overflow > 0
                    && Find.TickManager != null
                    && (Find.TickManager.TicksGame - StartTickRef(__instance)) + overflow >= EmbryoGestationTotalTicks)
                {
                    embryoOverflowTicks.Remove(id);
                    embryoAccumulators.Remove(id);
                    if (FinishMethod == null)
                    {
                        // Without Finish the embryo cannot end early. Report it once instead of failing silently.
                        if (!finishMissingReported)
                        {
                            finishMissingReported = true;
                            Log.Error("[SadSeal.Incubation] Building_GrowthVat.Finish not found; embryo gestation cannot be completed early on this game version.");
                        }
                        return;
                    }
                    try
                    {
                        FinishMethod.Invoke(__instance, null);
                    }
                    catch (Exception ex)
                    {
                        Log.Error($"[SadSeal.Incubation] Failed to finish embryo gestation in growth vat: {ex}");
                    }
                }
            }
            else
            {
                embryoAccumulators.Remove(id);
                embryoOverflowTicks.Remove(id);
            }
        }

        private static void ApplyEmbryoTickShift(Building_GrowthVat vat, int id, int ticksToShift)
        {
            if (ticksToShift > 0)
            {
                int currentStartTick = StartTickRef(vat);
                int targetStartTick = currentStartTick - ticksToShift;
                if (targetStartTick >= 1)
                {
                    StartTickRef(vat) = targetStartTick;
                }
                else
                {
                    // Keep startTick >= 1 so Building_Enterable.Working stays true on young colonies; bank excess into embryoOverflowTicks.
                    int appliedShift = currentStartTick - 1;
                    int overflowDelta = ticksToShift - appliedShift;
                    StartTickRef(vat) = 1;
                    embryoOverflowTicks.TryGetValue(id, out int existingOverflow);
                    embryoOverflowTicks[id] = existingOverflow + overflowDelta;
                }
            }
            else if (ticksToShift < 0)
            {
                int remainingShift = ticksToShift;
                if (embryoOverflowTicks.TryGetValue(id, out int existingOverflow) && existingOverflow > 0)
                {
                    int consumed = Math.Min(existingOverflow, -remainingShift);
                    int updatedOverflow = existingOverflow - consumed;
                    if (updatedOverflow > 0)
                    {
                        embryoOverflowTicks[id] = updatedOverflow;
                    }
                    else
                    {
                        embryoOverflowTicks.Remove(id);
                    }
                    remainingShift += consumed;
                }

                if (remainingShift < 0)
                {
                    int maxTick = Find.TickManager?.TicksGame ?? int.MaxValue;
                    int targetStartTick = Math.Max(1, StartTickRef(vat) - remainingShift);
                    if (maxTick >= 1)
                    {
                        targetStartTick = Math.Min(maxTick, targetStartTick);
                    }
                    StartTickRef(vat) = targetStartTick;
                }
            }
        }
        internal static void SetOverflowTicks(int vatId, int overflow)
        {
            if (overflow > 0)
            {
                embryoOverflowTicks[vatId] = overflow;
            }
            else
            {
                embryoOverflowTicks.Remove(vatId);
            }
        }
    }

    [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.ExposeData))]
    public static class Building_GrowthVat_ExposeData_Patch
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive;

        [HarmonyPostfix]
        public static void Postfix(Building_GrowthVat __instance)
        {
            if (__instance == null) return;
            Building_GrowthVat_Tick_Patch.TryGetOverflowTicks(__instance.thingIDNumber, out int overflow);
            Scribe_Values.Look(ref overflow, "sadSealEmbryoOverflowTicks", 0);
            if (Scribe.mode == LoadSaveMode.LoadingVars || Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                Building_GrowthVat_Tick_Patch.SetOverflowTicks(__instance.thingIDNumber, overflow);
            }
        }
    }

    [HarmonyPatch]
    public static class Building_GrowthVat_EmbryoGestationTicksRemaining_Patch
    {
        private static MethodBase ResolveTargetMethod()
        {
            MethodInfo method = AccessTools.PropertyGetter(typeof(Building_GrowthVat), "EmbryoGestationTicksRemaining")
                ?? AccessTools.PropertyGetter(typeof(Building_GrowthVat), "GestationTicksRemaining");
            return method != null && method.ReturnType == typeof(int) ? method : null;
        }

        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive && ResolveTargetMethod() != null;

        [HarmonyTargetMethod]
        public static MethodBase TargetMethod() => ResolveTargetMethod();

        [HarmonyPostfix]
        public static void Postfix(Building_GrowthVat __instance, ref int __result)
        {
            if (IncubationModule.Instance?.IsEnabled != true || __instance == null) return;
            if (__instance.selectedEmbryo == null || __instance.innerContainer == null || !__instance.innerContainer.Contains(__instance.selectedEmbryo)) return;
            if (Building_GrowthVat_Tick_Patch.TryGetOverflowTicks(__instance.thingIDNumber, out int overflow) && overflow > 0)
            {
                __result = Mathf.Max(0, __result - overflow);
            }
        }
    }

    [HarmonyPatch(typeof(Building_GrowthVat), nameof(Building_GrowthVat.DeSpawn))]
    public static class Building_GrowthVat_DeSpawn_Patch
    {
        [HarmonyPrepare]
        public static bool Prepare() => ModsConfig.BiotechActive;

        [HarmonyPostfix]
        public static void Postfix(Building_GrowthVat __instance)
        {
            if (__instance != null)
            {
                Building_GrowthVat_Tick_Patch.CleanupVat(__instance.thingIDNumber);
            }
        }
    }
}
