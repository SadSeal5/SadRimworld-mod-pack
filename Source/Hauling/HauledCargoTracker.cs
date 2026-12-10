using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SadSeal.MegaMod.Hauling
{
    public static class HauledCargoTracker
    {
        private static readonly Dictionary<int, HashSet<int>> trackedCargo = new Dictionary<int, HashSet<int>>();
        private static readonly object syncLock = new object();

        public static void Register(Pawn pawn, Thing thing)
        {
            if (pawn == null || thing == null) return;

            lock (syncLock)
            {
                if (!trackedCargo.TryGetValue(pawn.thingIDNumber, out var set))
                {
                    set = new HashSet<int>();
                    trackedCargo[pawn.thingIDNumber] = set;
                }
                set.Add(thing.thingIDNumber);
            }
        }

        public static void Unregister(Pawn pawn, Thing thing)
        {
            if (pawn == null || thing == null) return;

            lock (syncLock)
            {
                if (trackedCargo.TryGetValue(pawn.thingIDNumber, out var set))
                {
                    set.Remove(thing.thingIDNumber);
                    if (set.Count == 0)
                    {
                        trackedCargo.Remove(pawn.thingIDNumber);
                    }
                }
            }
        }

        public static bool IsHauled(Pawn pawn, Thing thing)
        {
            if (pawn == null || thing == null) return false;

            lock (syncLock)
            {
                if (trackedCargo.TryGetValue(pawn.thingIDNumber, out var set))
                {
                    return set.Contains(thing.thingIDNumber);
                }
                return false;
            }
        }

        public static List<Thing> GetHauledThings(Pawn pawn)
        {
            var results = new List<Thing>();
            if (pawn?.inventory?.innerContainer == null) return results;

            lock (syncLock)
            {
                if (trackedCargo.TryGetValue(pawn.thingIDNumber, out var set) && set.Count > 0)
                {
                    var container = pawn.inventory.innerContainer;
                    for (int i = 0; i < container.Count; i++)
                    {
                        Thing item = container[i];
                        if (item != null && set.Contains(item.thingIDNumber))
                        {
                            results.Add(item);
                        }
                    }
                }
            }

            return results;
        }

        public static void Clear(Pawn pawn)
        {
            if (pawn == null) return;

            lock (syncLock)
            {
                trackedCargo.Remove(pawn.thingIDNumber);
            }
        }

        public static void ClearAll()
        {
            lock (syncLock)
            {
                trackedCargo.Clear();
            }
        }

        public static void DropAllHauled(Pawn pawn, bool forbidden = false)
        {
            if (pawn == null) return;

            Map map = pawn.MapHeld ?? pawn.Map;
            IntVec3 dropPos = pawn.PositionHeld.IsValid ? pawn.PositionHeld : pawn.Position;

            if (map == null || !dropPos.IsValid)
            {
                if (pawn.Destroyed || pawn.Dead)
                {
                    Clear(pawn);
                }
                else
                {
                    PruneMissingItems(pawn);
                }
                return;
            }

            PruneMissingItems(pawn);

            List<Thing> toDrop = GetHauledThings(pawn);
            if (toDrop.Count == 0)
            {
                Clear(pawn);
                return;
            }

            for (int i = 0; i < toDrop.Count; i++)
            {
                Thing item = toDrop[i];
                if (item == null || item.Destroyed || pawn.inventory?.innerContainer == null || !pawn.inventory.innerContainer.Contains(item))
                {
                    Unregister(pawn, item);
                }
                else if (pawn.inventory.innerContainer.TryDrop(item, dropPos, map, ThingPlaceMode.Near, out Thing dropped))
                {
                    if (dropped != null)
                    {
                        dropped.SetForbidden(forbidden, false);
                    }
                    Unregister(pawn, item);
                }
            }
        }

        private static void PruneMissingItems(Pawn pawn)
        {
            if (pawn == null) return;

            lock (syncLock)
            {
                if (!trackedCargo.TryGetValue(pawn.thingIDNumber, out var set) || set.Count == 0)
                {
                    trackedCargo.Remove(pawn.thingIDNumber);
                    return;
                }

                var container = pawn.inventory?.innerContainer;
                if (container == null || container.Count == 0)
                {
                    trackedCargo.Remove(pawn.thingIDNumber);
                    return;
                }

                var validIds = new HashSet<int>();
                for (int i = 0; i < container.Count; i++)
                {
                    Thing item = container[i];
                    if (item != null && !item.Destroyed)
                    {
                        validIds.Add(item.thingIDNumber);
                    }
                }

                set.RemoveWhere(id => !validIds.Contains(id));
                if (set.Count == 0)
                {
                    trackedCargo.Remove(pawn.thingIDNumber);
                }
            }
        }
    }
}
