using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.AllowTool.SelectSimilar
{
    public class Designator_SelectSimilar : Designator_Cells
    {
        public static bool SelectEntireMap = false;

        public Designator_SelectSimilar()
        {
            defaultLabel = "MegaMod_Designator_SelectSimilar".Translate();
            defaultDesc = "MegaMod_Designator_SelectSimilar_Desc".Translate();
            icon = ContentFinder<Texture2D>.Get("UI/Commands/SelectSimilar", false) ?? ContentFinder<Texture2D>.Get("UI/Designators/SelectSimilar", false) ?? BaseContent.WhiteTex;
            useMouseIcon = true;
            soundSucceeded = SoundDefOf.Click;
        }

        public override AcceptanceReport CanDesignateCell(IntVec3 loc)
        {
            if (Map == null || !loc.InBounds(Map) || loc.Fogged(Map)) return false;

            List<Thing> thingList = loc.GetThingList(Map);
            for (int i = 0; i < thingList.Count; i++)
            {
                if (CanDesignateThing(thingList[i]).Accepted)
                {
                    return true;
                }
            }

            return false;
        }

        public override AcceptanceReport CanDesignateThing(Thing t)
        {
            if (t == null || !t.Spawned || t.Map != Map || t.Position.Fogged(Map) || !t.def.selectable) return false;
            return true;
        }

        public override void DesignateSingleCell(IntVec3 loc)
        {
            if (Map == null || !loc.InBounds(Map) || loc.Fogged(Map)) return;

            List<Thing> thingList = loc.GetThingList(Map);
            for (int i = 0; i < thingList.Count; i++)
            {
                Thing t = thingList[i];
                if (CanDesignateThing(t).Accepted)
                {
                    DesignateThing(t);
                    break;
                }
            }
        }

        public override void DesignateThing(Thing t)
        {
            if (t == null) return;
            SelectAllSimilar(t, SelectEntireMap);
        }

        public override IEnumerable<FloatMenuOption> RightClickFloatMenuOptions
        {
            get
            {
                yield return new FloatMenuOption("MegaMod_SelectSimilar_Screen".Translate(), () => SelectEntireMap = false);
                yield return new FloatMenuOption("MegaMod_SelectSimilar_Map".Translate(), () => SelectEntireMap = true);
            }
        }

        public static void SelectAllSimilar(Thing target, bool entireMap)
        {
            if (target == null || target.Map == null || !target.Spawned || target.Destroyed) return;
            if (!target.def.selectable || target.Position.Fogged(target.Map)) return;
            if (Find.Selector == null) return;

            Map map = target.Map;
            if (!entireMap && Find.CameraDriver == null) return;
            CellRect viewRect = entireMap ? default : Find.CameraDriver.CurrentViewRect;
            List<Thing> allThings = map.listerThings.AllThings;
            int count = 0;

            if (!Find.Selector.IsSelected(target) && Find.Selector.NumSelected < 200)
            {
                Find.Selector.Select(target, playSound: false, forceDesignatorDeselect: false);
                if (Find.Selector.IsSelected(target))
                {
                    count++;
                }
            }

            for (int i = 0; i < allThings.Count; i++)
            {
                if (Find.Selector.NumSelected >= 200) break;

                Thing th = allThings[i];
                if (th == null || !th.Spawned || th.Destroyed) continue;
                if (th.def == null || !th.def.selectable) continue;

                if (!entireMap && !viewRect.Contains(th.Position)) continue;

                if (th.Position.Fogged(map)) continue;

                if (th.def == target.def && th.Stuff == target.Stuff)
                {
                    if (Find.Selector.IsSelected(th)) continue;

                    Find.Selector.Select(th, playSound: false, forceDesignatorDeselect: false);
                    if (Find.Selector.IsSelected(th))
                    {
                        count++;
                    }
                }
            }

            Messages.Message("MegaMod_SelectedSimilarCount".Translate(count, target.LabelNoCount), MessageTypeDefOf.PositiveEvent, false);
        }
    }
}
