using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SadSeal.MegaMod.QoL.Patches.Work
{
    [HarmonyPatch(typeof(WorkGiver_ConstructSmoothFloor), nameof(WorkGiver_ConstructSmoothFloor.JobOnCell))]
    public static class Patch_SmoothWallsFirst
    {
        private const int CacheTtlTicks = 30;

        private readonly struct MapPawnKey : IEquatable<MapPawnKey>
        {
            public readonly int MapId;
            public readonly int PawnId;

            public MapPawnKey(int mapId, int pawnId)
            {
                MapId = mapId;
                PawnId = pawnId;
            }

            public bool Equals(MapPawnKey other) => MapId == other.MapId && PawnId == other.PawnId;
            public override bool Equals(object obj) => obj is MapPawnKey other && Equals(other);

            public override int GetHashCode()
            {
                unchecked
                {
                    return (MapId * 397) ^ PawnId;
                }
            }
        }

        private readonly struct SmoothWallCacheEntry
        {
            public readonly int CachedTick;
            public readonly bool ShouldBlock;

            public SmoothWallCacheEntry(int cachedTick, bool shouldBlock)
            {
                CachedTick = cachedTick;
                ShouldBlock = shouldBlock;
            }
        }

        private static readonly Dictionary<MapPawnKey, SmoothWallCacheEntry> reachableWallCache = new Dictionary<MapPawnKey, SmoothWallCacheEntry>();

        public static void ClearCache()
        {
            reachableWallCache.Clear();
        }

        public static bool ShouldBlockFloorSmoothing(Verse.Pawn pawn)
        {
            if (QoLModule.Instance?.IsEnabled != true) return false;
            if (QoLModule.ModSettings?.smoothWallsBeforeFloors != true) return false;

            Map map = pawn?.Map;
            if (map?.designationManager == null) return false;

            if (!map.designationManager.AnySpawnedDesignationOfDef(DesignationDefOf.SmoothWall))
            {
                return false;
            }

            TickManager tickManager = Find.TickManager;
            int currentTick = tickManager != null ? tickManager.TicksGame : -1;
            MapPawnKey key = new MapPawnKey(map.uniqueID, pawn.thingIDNumber);

            if (tickManager != null &&
                reachableWallCache.TryGetValue(key, out SmoothWallCacheEntry cached) &&
                currentTick >= cached.CachedTick &&
                currentTick - cached.CachedTick < CacheTtlTicks)
            {
                return cached.ShouldBlock;
            }

            bool hasReachableWall = false;
            Area allowedArea = pawn.playerSettings?.AreaRestrictionInPawnCurrentMap;
            Danger maxDanger = pawn.NormalMaxDanger();

            foreach (Designation des in map.designationManager.SpawnedDesignationsOfDef(DesignationDefOf.SmoothWall))
            {
                if (des == null) continue;
                IntVec3 wallCell = des.target.Cell;
                if (!wallCell.InBounds(map)) continue;
                if (allowedArea != null && !allowedArea[wallCell]) continue;
                if (!pawn.CanReserve(wallCell)) continue;
                if (pawn.CanReach(wallCell, PathEndMode.Touch, maxDanger))
                {
                    hasReachableWall = true;
                    break;
                }
            }

            if (tickManager != null)
            {
                if (reachableWallCache.Count >= 512)
                {
                    reachableWallCache.Clear();
                }
                reachableWallCache[key] = new SmoothWallCacheEntry(currentTick, hasReachableWall);
            }

            return hasReachableWall;
        }

        public static bool Prefix(Verse.Pawn pawn, IntVec3 c, bool forced, ref Job __result)
        {
            if (forced) return true;
            if (ShouldBlockFloorSmoothing(pawn))
            {
                __result = null;
                return false;
            }

            return true;
        }
    }

    [HarmonyPatch]
    public static class Patch_SmoothWallsFirst_HasJobOnCell
    {
        public static bool Prepare()
        {
            return TargetMethod() != null;
        }

        public static MethodBase TargetMethod()
        {
            return AccessTools.DeclaredMethod(typeof(WorkGiver_ConstructSmoothFloor), nameof(WorkGiver_ConstructSmoothFloor.HasJobOnCell))
                ?? AccessTools.Method(typeof(WorkGiver_ConstructSmoothFloor), nameof(WorkGiver_ConstructSmoothFloor.HasJobOnCell));
        }

        public static bool Prefix(WorkGiver_Scanner __instance, Verse.Pawn pawn, bool forced, ref bool __result)
        {
            if (!(__instance is WorkGiver_ConstructSmoothFloor)) return true;
            if (forced) return true;

            if (Patch_SmoothWallsFirst.ShouldBlockFloorSmoothing(pawn))
            {
                __result = false;
                return false;
            }

            return true;
        }
    }
}
