using System.Collections.Generic;
using RimWorld;
using SadSeal.MegaMod.QoL.Patches.Work;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.QoL
{
    public static class QoLApplier
    {
        private static readonly Dictionary<ThingDef, float> originalTreeLifespans = new Dictionary<ThingDef, float>();
        private static bool originalLifespansCached;

        private struct FilthSnapshot
        {
            public bool RainWashes;
            public FloatRange DisappearsInDays;
        }

        private static readonly Dictionary<ThingDef, FilthSnapshot> originalFilthSettings = new Dictionary<ThingDef, FilthSnapshot>();
        private static bool originalFilthCached;

        private static readonly Dictionary<ThingDef, int> originalChunkStackLimits = new Dictionary<ThingDef, int>();
        private static bool originalChunkStackLimitsCached;
public static void ApplyAll()
        {
            if (QoLModule.Instance?.IsEnabled == false) return;
            var settings = QoLModule.ModSettings;
            if (settings == null) return;

            ApplyMetalFlammability(settings.metalDoesntBurn);
            ApplyPreciousMetals(settings.prettyPreciousMetals);
            ApplyChunkStackLimits(settings.stackableChunks, settings.chunkStackLimit);
            ApplySmoothPriorities(settings.smoothWallsBeforeFloors);
            ApplyTreeLifespan(settings.treesDontDie);
            ApplyQoLSettings();
        }

        public static void ApplyQoLSettings()
        {
            if (QoLModule.Instance?.IsEnabled != true) return;
            var settings = QoLModule.ModSettings;
            if (settings == null) return;

            if (!originalFilthCached)
            {
                foreach (ThingDef td in DefDatabase<ThingDef>.AllDefs)
                {
                    if (td.filth == null) continue;
                    originalFilthSettings[td] = new FilthSnapshot
                    {
                        RainWashes = td.filth.rainWashes,
                        DisappearsInDays = td.filth.disappearsInDays
                    };
                }
                originalFilthCached = true;
            }

            foreach (var kvp in originalFilthSettings)
            {
                ThingDef td = kvp.Key;
                if (td?.filth == null) continue;

                if (settings.filthVanishes)
                {
                    td.filth.rainWashes = true;
                    if (td.filth.disappearsInDays.TrueMax <= 0f || td.filth.disappearsInDays.TrueMax > 15f)
                    {
                        td.filth.disappearsInDays = new FloatRange(5f, 10f);
                    }
                }
                else
                {
                    td.filth.rainWashes = kvp.Value.RainWashes;
                    td.filth.disappearsInDays = kvp.Value.DisappearsInDays;
                }
            }
        }

        public static void ApplyMetalFlammability(bool noBurn)
        {
            if (QoLModule.Instance?.IsEnabled != true) return;
            ThingDef[] metals = { ThingDefOf.Steel, ThingDefOf.Plasteel };
            foreach (var def in metals)
            {
                if (def == null) continue;

                float defaultFlam = (def == ThingDefOf.Steel) ? 0.4f : 0f;
                def.SetStatBaseValue(StatDefOf.Flammability, noBurn ? 0f : defaultFlam);

                if (def.stuffProps?.statFactors != null)
                {
                    var factor = def.stuffProps.statFactors.Find(m => m.stat == StatDefOf.Flammability);
                    if (factor != null)
                    {
                        factor.value = noBurn ? 0f : defaultFlam;
                    }
                    else if (noBurn)
                    {
                        def.stuffProps.statFactors.Add(new StatModifier { stat = StatDefOf.Flammability, value = 0f });
                    }
                }
            }
        }

        public static void ApplyPreciousMetals(bool pretty)
        {
            if (QoLModule.Instance?.IsEnabled != true) return;
            if (ThingDefOf.Gold != null)
            {
                ThingDefOf.Gold.SetStatBaseValue(StatDefOf.Beauty, pretty ? 4f : 0f);
            }

            if (ThingDefOf.Silver != null)
            {
                ThingDefOf.Silver.SetStatBaseValue(StatDefOf.Beauty, pretty ? 2f : 0f);
            }
        }

        private static bool IsChunkDef(ThingDef def)
        {
            if (def == null || def.category != ThingCategory.Item) return false;
            if (def == ThingDefOf.ChunkSlagSteel) return true;
            if (def.thingCategories == null) return false;

            for (int i = 0; i < def.thingCategories.Count; i++)
            {
                for (ThingCategoryDef cat = def.thingCategories[i]; cat != null; cat = cat.parent)
                {
                    if (cat == ThingCategoryDefOf.Chunks || cat == ThingCategoryDefOf.StoneChunks)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static void ApplyChunkStackLimits(bool stackable, int limit)
        {
            if (QoLModule.Instance?.IsEnabled != true) return;

            if (!originalChunkStackLimitsCached)
            {
                foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
                {
                    if (IsChunkDef(def))
                    {
                        originalChunkStackLimits[def] = def.stackLimit;
                    }
                }
                originalChunkStackLimitsCached = true;
            }

            int clampedLimit = Mathf.Max(1, limit);
            foreach (var kvp in originalChunkStackLimits)
            {
                ThingDef def = kvp.Key;
                if (def == null) continue;
                def.stackLimit = stackable ? clampedLimit : kvp.Value;
            }
        }

        public static void ApplySmoothPriorities(bool smoothWallsFirst)
        {
            if (QoLModule.Instance?.IsEnabled != true) return;
            // Wall-before-floor ordering is enforced at runtime by Patch_SmoothWallsFirst;
            // mutating WorkGiverDef.priorityInType post-ResolveReferences neither re-sorts nor stays below ConstructFinishFrames.
            Patch_SmoothWallsFirst.ClearCache();
        }

        public static void ApplyTreeLifespan(bool treesDontDie)
        {
            if (QoLModule.Instance?.IsEnabled != true) return;
            if (!originalLifespansCached)
            {
                foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs)
                {
                    if (def.plant != null && def.plant.IsTree)
                    {
                        originalTreeLifespans[def] = def.plant.lifespanDaysPerGrowDays;
                    }
                }
                originalLifespansCached = true;
            }

            foreach (var kvp in originalTreeLifespans)
            {
                ThingDef def = kvp.Key;
                float orig = kvp.Value;
                if (def.plant != null)
                {
                    def.plant.lifespanDaysPerGrowDays = treesDontDie ? 0f : orig;
                }
            }
        }
    }
}
