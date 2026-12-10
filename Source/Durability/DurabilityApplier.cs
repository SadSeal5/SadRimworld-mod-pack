using System.Collections.Generic;
using RimWorld;
using Verse;

namespace SadSeal.MegaMod.Durability
{
    public static class DurabilityApplier
    {
        public static bool IsProtected(Thing thing)
        {
            if (DurabilityModule.Instance?.IsEnabled != true) return false;
            var settings = DurabilityModule.ModSettings;
            if (settings == null || thing?.def == null || !thing.def.useHitPoints) return false;

            return (thing.def.IsApparel && settings.removeApparelDurability)
                || (thing.def.IsWeapon && settings.removeWeaponDurability);
        }

        public static void RestoreAllDamagedItemsInWorld()
        {
            if (Current.ProgramState != ProgramState.Playing)
            {
                return;
            }

            DurabilitySettings settings = DurabilityModule.ModSettings;
            if (settings == null)
            {
                return;
            }

            int restoredCount = 0;
            HashSet<Thing> processed = new HashSet<Thing>();
            HashSet<IThingHolder> visitedHolders = new HashSet<IThingHolder>();

            if (Find.Maps != null)
            {
                foreach (Map map in Find.Maps)
                {
                    if (map.listerThings?.AllThings != null)
                    {
                        var allThings = map.listerThings.AllThings;
                        for (int i = 0; i < allThings.Count; i++)
                        {
                            RestoreThingOrContainer(allThings[i], settings, processed, visitedHolders, ref restoredCount);
                        }
                    }

                    if (map.mapPawns?.AllPawns != null)
                    {
                        var pawns = map.mapPawns.AllPawns;
                        for (int i = 0; i < pawns.Count; i++)
                        {
                            RestoreThingOrContainer(pawns[i], settings, processed, visitedHolders, ref restoredCount);
                        }
                    }
                }
            }

            if (Find.WorldPawns?.AllPawnsAlive != null)
            {
                var worldPawns = Find.WorldPawns.AllPawnsAlive;
                for (int i = 0; i < worldPawns.Count; i++)
                {
                    RestoreThingOrContainer(worldPawns[i], settings, processed, visitedHolders, ref restoredCount);
                }
            }

            Messages.Message("MegaMod_RestoredGearCount".Translate(restoredCount), MessageTypeDefOf.PositiveEvent, false);
        }

        private static void RestoreThingOrContainer(
            Thing t,
            DurabilitySettings settings,
            HashSet<Thing> processed,
            HashSet<IThingHolder> visitedHolders,
            ref int restoredCount)
        {
            if (t == null || t.Destroyed || !processed.Add(t)) return;

            if (t.def != null && t.def.useHitPoints)
            {
                bool matchesSetting = (t.def.IsWeapon && settings.removeWeaponDurability)
                    || (t.def.IsApparel && settings.removeApparelDurability);
                if (matchesSetting && t.HitPoints < t.MaxHitPoints)
                {
                    t.HitPoints = t.MaxHitPoints;
                    restoredCount++;
                }
            }

            if (t is Pawn pawn)
            {
                RestorePawnGear(pawn, settings, processed, visitedHolders, ref restoredCount);
            }
            else if (t is Corpse corpse && corpse.InnerPawn != null)
            {
                RestoreThingOrContainer(corpse.InnerPawn, settings, processed, visitedHolders, ref restoredCount);
            }

            if (t is IThingHolder holder)
            {
                RestoreHolder(holder, settings, processed, visitedHolders, ref restoredCount);
            }

            if (t is ThingWithComps twc && twc.AllComps != null)
            {
                var comps = twc.AllComps;
                for (int i = 0; i < comps.Count; i++)
                {
                    if (comps[i] is IThingHolder compHolder)
                    {
                        RestoreHolder(compHolder, settings, processed, visitedHolders, ref restoredCount);
                    }
                }
            }
        }

        private static void RestorePawnGear(
            Pawn pawn,
            DurabilitySettings settings,
            HashSet<Thing> processed,
            HashSet<IThingHolder> visitedHolders,
            ref int restoredCount)
        {
            if (pawn == null) return;

            if (pawn.apparel?.WornApparel != null)
            {
                var worn = pawn.apparel.WornApparel;
                for (int a = 0; a < worn.Count; a++)
                {
                    RestoreThingOrContainer(worn[a], settings, processed, visitedHolders, ref restoredCount);
                }
            }

            if (pawn.equipment?.AllEquipmentListForReading != null)
            {
                var eq = pawn.equipment.AllEquipmentListForReading;
                for (int e = 0; e < eq.Count; e++)
                {
                    RestoreThingOrContainer(eq[e], settings, processed, visitedHolders, ref restoredCount);
                }
            }

            if (pawn.inventory?.innerContainer != null)
            {
                var inv = pawn.inventory.innerContainer;
                for (int v = 0; v < inv.Count; v++)
                {
                    RestoreThingOrContainer(inv[v], settings, processed, visitedHolders, ref restoredCount);
                }
            }

            if (pawn.carryTracker?.CarriedThing != null)
            {
                RestoreThingOrContainer(pawn.carryTracker.CarriedThing, settings, processed, visitedHolders, ref restoredCount);
            }
        }

        private static void RestoreHolder(
            IThingHolder holder,
            DurabilitySettings settings,
            HashSet<Thing> processed,
            HashSet<IThingHolder> visitedHolders,
            ref int restoredCount)
        {
            if (holder == null || !visitedHolders.Add(holder)) return;

            ThingOwner directlyHeld = holder.GetDirectlyHeldThings();
            if (directlyHeld != null)
            {
                for (int i = 0; i < directlyHeld.Count; i++)
                {
                    RestoreThingOrContainer(directlyHeld[i], settings, processed, visitedHolders, ref restoredCount);
                }
            }

            List<IThingHolder> childHolders = new List<IThingHolder>();
            holder.GetChildHolders(childHolders);
            for (int i = 0; i < childHolders.Count; i++)
            {
                IThingHolder child = childHolders[i];
                if (child is Thing childThing)
                {
                    RestoreThingOrContainer(childThing, settings, processed, visitedHolders, ref restoredCount);
                }
                else
                {
                    RestoreHolder(child, settings, processed, visitedHolders, ref restoredCount);
                }
            }
        }
    }
}
