using SadSeal.Common;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SadSeal.MegaMod.QoL.Patches.Pawn
{
    public class WhereIsMyWeaponGameComponent : GameComponent
    {
        public static WhereIsMyWeaponGameComponent Instance { get; private set; }

        private Dictionary<Verse.Pawn, ThingWithComps> droppedWeapons = new Dictionary<Verse.Pawn, ThingWithComps>();

        public Dictionary<Verse.Pawn, ThingWithComps> DroppedWeapons => droppedWeapons;

        public WhereIsMyWeaponGameComponent(Game game)
        {
            Instance = this;
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            Instance = this;
        }

        public static void ResetInstance()
        {
            Instance = null;
        }

        public static WhereIsMyWeaponGameComponent GetInstance()
        {
            return Instance ?? Current.Game?.GetComponent<WhereIsMyWeaponGameComponent>();
        }

        public override void GameComponentTick()
        {
            base.GameComponentTick();
            if (Find.TickManager.TicksGame % 250 != 0) return;
            if (droppedWeapons == null || droppedWeapons.Count == 0) return;
            if (QoLModule.Instance?.IsEnabled != true || QoLModule.ModSettings?.whereIsMyWeapon != true) return;

            List<Verse.Pawn> toRemove = null;

            foreach (var kvp in droppedWeapons)
            {
                Verse.Pawn pawn = kvp.Key;
                ThingWithComps weapon = kvp.Value;

                if (pawn == null || pawn.Dead || pawn.Destroyed || !pawn.IsColonist)
                {
                    if (toRemove == null) toRemove = new List<Verse.Pawn>();
                    toRemove.Add(pawn);
                    continue;
                }

                if (!pawn.Spawned)
                {
                    continue;
                }

                // If already equipped primary or cannot manipulate, discard
                if (pawn.equipment?.Primary != null || pawn.health?.capacities == null || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
                {
                    if (toRemove == null) toRemove = new List<Verse.Pawn>();
                    toRemove.Add(pawn);
                    continue;
                }

                // If downed, drafted, sleeping in bed, mental, or bleeding heavily, wait
                if (pawn.Downed || pawn.Drafted || pawn.InBed() || pawn.InMentalState || (pawn.health?.hediffSet?.BleedRateTotal ?? 0f) > 0.10f)
                {
                    continue;
                }

                // If weapon is invalid, destroyed or on different map
                if (weapon == null || weapon.Destroyed || !weapon.Spawned || weapon.Map != pawn.Map)
                {
                    if (toRemove == null) toRemove = new List<Verse.Pawn>();
                    toRemove.Add(pawn);
                    continue;
                }

                // Eligible to retrieve weapon!
                if (pawn.CanReach(weapon, PathEndMode.ClosestTouch, Danger.Some) && pawn.CanReserve(weapon))
                {
                    if (weapon.IsForbidden(pawn))
                    {
                        weapon.SetForbidden(false, false);
                    }

                    Job job = JobMaker.MakeJob(JobDefOf.Equip, weapon);
                    pawn.jobs?.jobQueue?.EnqueueFirst(job);
                    if (toRemove == null) toRemove = new List<Verse.Pawn>();
                    toRemove.Add(pawn);
                }
            }

            if (toRemove != null)
            {
                for (int i = 0; i < toRemove.Count; i++)
                {
                    droppedWeapons.Remove(toRemove[i]);
                }
            }
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref droppedWeapons, "droppedWeapons", LookMode.Reference, LookMode.Reference);

            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (droppedWeapons == null)
                {
                    droppedWeapons = new Dictionary<Verse.Pawn, ThingWithComps>();
                }
                else
                {
                    var keysToRemove = new List<Verse.Pawn>();
                    foreach (var kvp in droppedWeapons)
                    {
                        if (kvp.Key == null || kvp.Value == null || kvp.Value.Destroyed)
                        {
                            keysToRemove.Add(kvp.Key);
                        }
                    }
                    for (int i = 0; i < keysToRemove.Count; i++)
                    {
                        droppedWeapons.Remove(keysToRemove[i]);
                    }
                }
            }
        }
    }

    public static class Patch_WhereIsMyWeapon
    {
        private static readonly AccessTools.FieldRef<Pawn_HealthTracker, Verse.Pawn> HealthTrackerPawnRef =
            AccessTools.FieldRefAccess<Pawn_HealthTracker, Verse.Pawn>("pawn");

        [HarmonyPatch(typeof(Pawn_HealthTracker), "MakeDowned")]
        public static class Patch_MakeDowned
        {
            [HarmonyPrepare]
            public static bool Prepare() => PatchTargets.HasMethod(typeof(Pawn_HealthTracker), "MakeDowned");

            public static void Prefix(Pawn_HealthTracker __instance)
            {
                if (QoLModule.Instance?.IsEnabled != true) return;
                if (QoLModule.ModSettings?.whereIsMyWeapon != true) return;

                Verse.Pawn pawn = __instance != null ? HealthTrackerPawnRef(__instance) : null;
                if (pawn != null && pawn.IsColonist && pawn.equipment?.Primary != null)
                {
                    var comp = WhereIsMyWeaponGameComponent.GetInstance();
                    if (comp != null)
                    {
                        comp.DroppedWeapons[pawn] = pawn.equipment.Primary;
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Pawn_HealthTracker), "MakeUndowned")]
        public static class Patch_MakeUndowned
        {
            [HarmonyPrepare]
            public static bool Prepare() => PatchTargets.HasMethod(typeof(Pawn_HealthTracker), "MakeUndowned");

            public static void Postfix(Pawn_HealthTracker __instance)
            {
                if (QoLModule.Instance?.IsEnabled != true) return;
                if (QoLModule.ModSettings?.whereIsMyWeapon != true) return;

                Verse.Pawn pawn = __instance != null ? HealthTrackerPawnRef(__instance) : null;
                if (pawn == null || !pawn.IsColonist || !pawn.Spawned || pawn.Dead || pawn.Destroyed) return;

                var comp = WhereIsMyWeaponGameComponent.GetInstance();
                if (comp == null) return;

                if (pawn.health?.capacities == null || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
                {
                    comp.DroppedWeapons.Remove(pawn);
                    return;
                }

                if (comp.DroppedWeapons.TryGetValue(pawn, out ThingWithComps weapon))
                {
                    if (pawn.InMentalState || pawn.Drafted || pawn.InBed() || (pawn.health?.hediffSet?.BleedRateTotal ?? 0f) > 0.10f)
                    {
                        return;
                    }

                    if (weapon == null || weapon.Destroyed || !weapon.Spawned || weapon.Map != pawn.Map || pawn.equipment?.Primary != null)
                    {
                        comp.DroppedWeapons.Remove(pawn);
                        return;
                    }

                    if (pawn.CanReach(weapon, PathEndMode.ClosestTouch, Danger.Some) && pawn.CanReserve(weapon))
                    {
                        if (weapon.IsForbidden(pawn))
                        {
                            weapon.SetForbidden(false, false);
                        }

                        comp.DroppedWeapons.Remove(pawn);
                        Job job = JobMaker.MakeJob(JobDefOf.Equip, weapon);
                        pawn.jobs?.jobQueue?.EnqueueFirst(job);
                    }
                }
            }
        }
    }
}
