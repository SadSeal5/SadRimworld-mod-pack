using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SadSeal.MegaMod.Hauling
{
    public class StorageSlotSimulator
    {
        private class SimulatedCell
        {
            public IntVec3 Cell;
            public int MaxAllowed;
            public int ItemCount;
            public List<SimulatedStack> Stacks = new List<SimulatedStack>();
        }

        private class SimulatedStack
        {
            public Thing Representative;
            public int RemainingSpace;
        }

        private readonly List<SimulatedCell> cells = new List<SimulatedCell>();
        private readonly StorageSettings settings;

        public StorageSlotSimulator(SlotGroup slotGroup, Map map, Pawn pawn = null)
        {
            if (slotGroup == null || map == null) return;
            this.settings = slotGroup.Settings;

            List<IntVec3> cellList = slotGroup.CellsList;
            if (cellList == null) return;

            for (int i = 0; i < cellList.Count; i++)
            {
                IntVec3 c = cellList[i];
                if (!c.InBounds(map)) continue;
                if (map.reservationManager != null &&
                    map.reservationManager.IsReserved(c) &&
                    (pawn == null || !map.reservationManager.ReservedBy(c, pawn)))
                {
                    continue;
                }

                var simCell = new SimulatedCell
                {
                    Cell = c,
                    MaxAllowed = GridsUtility.GetMaxItemsAllowedInCell(c, map),
                    ItemCount = 0
                };

                List<Thing> thingList = c.GetThingList(map);
                for (int j = 0; j < thingList.Count; j++)
                {
                    Thing th = thingList[j];
                    if (th.def.category == ThingCategory.Item)
                    {
                        simCell.ItemCount++;
                        int spaceLeft = th.def.stackLimit - th.stackCount;
                        if (spaceLeft > 0)
                        {
                            simCell.Stacks.Add(new SimulatedStack
                            {
                                Representative = th,
                                RemainingSpace = spaceLeft
                            });
                        }
                    }
                }

                cells.Add(simCell);
            }
        }

        public bool HasAnyCapacityLeft()
        {
            for (int i = 0; i < cells.Count; i++)
            {
                if (cells[i].ItemCount < cells[i].MaxAllowed)
                {
                    return true;
                }

                for (int s = 0; s < cells[i].Stacks.Count; s++)
                {
                    if (cells[i].Stacks[s].RemainingSpace > 0)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        public bool TrySimulateAdd(Thing thing)
        {
            if (thing == null || thing.def == null) return false;
            if (settings != null && !settings.AllowedToAccept(thing)) return false;

            int needed = thing.stackCount;
            if (needed <= 0) return true;

            // Phase 1: plan merges into existing partial stacks without mutating
            // state. If the item does not fit, the simulation must stay unchanged.
            var mergePlan = new List<SimulatedStack>();
            var mergeAmounts = new List<int>();
            int mergeable = 0;

            for (int i = 0; i < cells.Count && mergeable < needed; i++)
            {
                var c = cells[i];
                for (int s = 0; s < c.Stacks.Count && mergeable < needed; s++)
                {
                    var st = c.Stacks[s];
                    if (st.Representative == null || !st.Representative.CanStackWith(thing) || st.RemainingSpace <= 0) continue;

                    int take = Mathf.Min(needed - mergeable, st.RemainingSpace);
                    if (take <= 0) continue;

                    mergePlan.Add(st);
                    mergeAmounts.Add(take);
                    mergeable += take;
                }
            }

            if (mergeable >= needed)
            {
                for (int i = 0; i < mergePlan.Count; i++)
                {
                    mergePlan[i].RemainingSpace -= mergeAmounts[i];
                }
                return true;
            }

            // Phase 2: check whether the remaining amount fits into empty slots.
            int remaining = needed - mergeable;
            int stackLimit = Mathf.Max(1, thing.def.stackLimit);
            int slotsNeeded = Mathf.CeilToInt((float)remaining / stackLimit);
            int slotsAvailable = 0;

            for (int i = 0; i < cells.Count; i++)
            {
                slotsAvailable += Math.Max(0, cells[i].MaxAllowed - cells[i].ItemCount);
            }

            if (slotsAvailable < slotsNeeded) return false;

            // Commit the planned merges only after the whole operation is known
            // to succeed.
            for (int i = 0; i < mergePlan.Count; i++)
            {
                mergePlan[i].RemainingSpace -= mergeAmounts[i];
            }

            int toPlace = remaining;
            for (int i = 0; i < cells.Count && toPlace > 0; i++)
            {
                var c = cells[i];
                while (c.ItemCount < c.MaxAllowed && toPlace > 0)
                {
                    c.ItemCount++;
                    int placed = Mathf.Min(toPlace, stackLimit);
                    toPlace -= placed;

                    int spaceLeftInNewStack = stackLimit - placed;
                    if (spaceLeftInNewStack > 0)
                    {
                        c.Stacks.Add(new SimulatedStack
                        {
                            Representative = thing,
                            RemainingSpace = spaceLeftInNewStack
                        });
                    }
                }
            }

            return true;
        }
    }

    public static class HaulHelper
    {
        public static bool Accepts(this ISlotGroupParent parent, Thing thing)
        {
            if (parent == null || thing == null) return false;
            var settings = parent.GetSlotGroup()?.Settings;
            return settings != null && settings.AllowedToAccept(thing);
        }

        public static int CountToPickUpWithinMassLimit(Pawn pawn, Thing thing, float massLimitPercent)
        {
            if (pawn == null || thing == null) return 0;

            int vanillaMax = MassUtility.CountToPickUpUntilOverEncumbered(pawn, thing);
            if (vanillaMax <= 0) return 0;

            float cap = MassUtility.Capacity(pawn) * Mathf.Clamp(massLimitPercent, 0.1f, 1.0f);
            float freeMass = cap - MassUtility.GearAndInventoryMass(pawn);
            if (freeMass <= 0f) return 0;

            float itemMass = thing.GetStatValue(StatDefOf.Mass);
            if (itemMass <= 0.0001f) return vanillaMax;

            return Mathf.Min(vanillaMax, Mathf.FloorToInt(freeMass / itemMass));
        }

        public static void FindNearbyHaulables(Pawn pawn, IntVec3 rootPos, Thing primaryThing, IntVec3 storeCell, List<Thing> outCandidates)
        {
            if (outCandidates == null) return;
            outCandidates.Clear();

            if (pawn == null || pawn.Map == null) return;

            var settings = HaulModule.ModSettings;
            int searchRadius = settings != null ? settings.SearchRadius : 12;
            int maxItems = settings != null ? settings.MaxItemsPerTrip : 8;
            float massLimitPercent = settings != null ? settings.MassLimitPercent : 0.95f;
            bool strictClustering = settings != null ? settings.StrictClustering : true;

            if (MassUtility.FreeSpace(pawn) <= 0.1f || maxItems <= 0)
            {
                return;
            }

            SlotGroup targetSlotGroup = storeCell.IsValid ? storeCell.GetSlotGroup(pawn.Map) : null;
            if (strictClustering && targetSlotGroup == null)
            {
                return;
            }
            StoragePriority targetPriority = targetSlotGroup != null ? targetSlotGroup.Settings.Priority : StoragePriority.Unstored;

            // Initialize destination capacity simulator
            StorageSlotSimulator sim = null;
            if (targetSlotGroup != null)
            {
                sim = new StorageSlotSimulator(targetSlotGroup, pawn.Map, pawn);

                // Reserve destination capacity for the primary carried item first!
                if (primaryThing != null)
                {
                    sim.TrySimulateAdd(primaryThing);
                }

                // Account for cargo already picked up during this trip
                List<Thing> alreadyHauled = HauledCargoTracker.GetHauledThings(pawn);
                for (int i = 0; i < alreadyHauled.Count; i++)
                {
                    if (alreadyHauled[i] != null)
                    {
                        sim.TrySimulateAdd(alreadyHauled[i]);
                    }
                }

                // If destination is completely full after primary and already-hauled items, do not collect extra items under strict clustering
                if (strictClustering && !sim.HasAnyCapacityLeft())
                {
                    return;
                }
            }

            // Safe search center: rootPos passed in, falling back to pawn position
            DesignationDef haulUrgentlyDef = DefDatabase<DesignationDef>.GetNamedSilentFail("SadHaul_HaulUrgently");
            IntVec3 searchCenter = rootPos.IsValid ? rootPos : pawn.Position;

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(searchCenter, pawn.Map, searchRadius, true))
            {
                if (outCandidates.Count >= maxItems || MassUtility.FreeSpace(pawn) <= 0.1f)
                {
                    break;
                }

                if (strictClustering && sim != null && !sim.HasAnyCapacityLeft())
                {
                    break;
                }

                if (thing == null || !thing.Spawned || thing.Destroyed || thing == primaryThing)
                {
                    continue;
                }

                if (thing.def == null || thing.def.category != ThingCategory.Item || !thing.def.EverHaulable)
                {
                    continue;
                }

                if (!thing.def.alwaysHaulable)
                {
                    DesignationManager designationManager = pawn.Map.designationManager;
                    bool designatedForHaul = designationManager != null &&
                        (designationManager.DesignationOn(thing, DesignationDefOf.Haul) != null ||
                         (haulUrgentlyDef != null && designationManager.DesignationOn(thing, haulUrgentlyDef) != null));
                    if (!designatedForHaul)
                    {
                        continue;
                    }
                }

                if (thing.IsForbidden(pawn) || thing.IsBurning())
                {
                    continue;
                }

                // Never loot from the destination cell
                if (thing.Position == storeCell)
                {
                    continue;
                }

                // Never loot from within the destination slot group itself
                if (targetSlotGroup != null && thing.GetSlotGroup() == targetSlotGroup)
                {
                    continue;
                }

                // Never loot from valid storage if the item is already stored with equal or higher priority (under strict clustering)
                StoragePriority currentPriority = StoragePriority.Unstored;
                bool inValidStorage = StoreUtility.IsInValidStorage(thing);
                if (inValidStorage && !StoreUtility.TryGetValidStoragePriority(thing, out currentPriority))
                {
                    continue;
                }

                if (strictClustering && inValidStorage && (int)currentPriority >= (int)targetPriority)
                {
                    continue;
                }

                if (CountToPickUpWithinMassLimit(pawn, thing, massLimitPercent) <= 0)
                {
                    continue;
                }

                if (!pawn.CanReserve(thing, 1, -1, null, false))
                {
                    continue;
                }

                if (!pawn.CanReach(thing, PathEndMode.ClosestTouch, Danger.Some))
                {
                    continue;
                }

                bool fitsTargetGroup = sim != null &&
                    (!inValidStorage || (int)currentPriority < (int)targetPriority) &&
                    sim.TrySimulateAdd(thing);

                if (strictClustering)
                {
                    if (!fitsTargetGroup)
                    {
                        continue;
                    }
                }
                else if (!fitsTargetGroup)
                {
                    if (!StoreUtility.TryFindBestBetterStoreCellFor(thing, pawn, pawn.Map, currentPriority, pawn.Faction, out _))
                    {
                        continue;
                    }
                }

                outCandidates.Add(thing);
            }
        }
    }
}
