using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.Quarry
{
    public class RecipeWorker_Quarry : RecipeWorker
    {
        private static List<ThingDef> cachedStoneChunks;

        public override void Notify_IterationCompleted(Pawn billDoer, List<Thing> ingredients)
        {
            base.Notify_IterationCompleted(billDoer, ingredients);

            if (QuarryModule.Instance?.IsEnabled != true) return;
            if (billDoer == null || billDoer.Map == null) return;

            var settings = QuarryModule.ModSettings;
            Map map = billDoer.Map;
            IntVec3 pos = billDoer.Position;

            // Increment excavation count on quarry building
            Building_Quarry quarry = billDoer.CurJob?.GetTarget(Verse.AI.TargetIndex.A).Thing as Building_Quarry
                                  ?? pos.GetFirstThing<Building_Quarry>(map);
            if (quarry != null)
            {
                quarry.TotalExcavationsCompleted++;
                if (quarry.IsDepleted)
                {
                    Messages.Message("MegaMod_QuarryDepleted".Translate(), quarry, MessageTypeDefOf.CautionInput, false);
                }
            }

            // Grant mining skill experience
            if (billDoer.skills != null)
            {
                float xp = 150f * (settings != null ? settings.MiningSpeedMultiplier : 1.0f);
                billDoer.skills.Learn(SkillDefOf.Mining, xp);
            }

            ThingDef outputDef = null;
            int outputCount = 1;

            string recipeName = recipe?.defName ?? "";

            if (recipeName.Contains("MineChunks"))
            {
                float chunkChance = settings?.ChunkDropChance ?? 1f;
                if (Rand.Value > chunkChance)
                {
                    outputDef = null;
                    outputCount = 0;
                }
                else if (recipeName.Contains("Marble"))
                {
                    outputDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkMarble") ?? GetRandomStoneChunkDef();
                }
                else if (recipeName.Contains("Granite"))
                {
                    outputDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkGranite") ?? GetRandomStoneChunkDef();
                }
                else if (recipeName.Contains("Slate"))
                {
                    outputDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlate") ?? GetRandomStoneChunkDef();
                }
                else if (recipeName.Contains("Limestone"))
                {
                    outputDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkLimestone") ?? GetRandomStoneChunkDef();
                }
                else if (recipeName.Contains("Sandstone"))
                {
                    outputDef = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSandstone") ?? GetRandomStoneChunkDef();
                }
                else
                {
                    outputDef = GetRandomStoneChunkDef();
                }
                outputCount = 1;
            }
            else if (recipeName.Contains("MineComponents"))
            {
                float resourceChance = settings?.ResourceDropChance ?? 1f;
                if (Rand.Value <= resourceChance)
                {
                    outputDef = ThingDefOf.ComponentIndustrial;
                    outputCount = Rand.RangeInclusive(1, 2);

                    if (Rand.Value < 0.12f)
                    {
                        outputDef = ThingDefOf.ComponentSpacer;
                        outputCount = 1;
                    }
                }
                else
                {
                    outputDef = null;
                    outputCount = 0;
                }
            }
            else
            {
                float resourceChance = settings?.ResourceDropChance ?? 1f;
                if (Rand.Value <= resourceChance)
                {
                    outputDef = PickWeightedResource(settings, out outputCount);
                }
                else
                {
                    outputDef = null;
                    outputCount = 0;
                }
            }

            if (outputDef != null)
            {
                Thing minedThing = ThingMaker.MakeThing(outputDef);
                minedThing.stackCount = Mathf.Clamp(outputCount, 1, outputDef.stackLimit);
                if (!GenPlace.TryPlaceThing(minedThing, pos, map, ThingPlaceMode.Near))
                {
                    Log.Warning($"[MegaMod][Quarry] No free cell near {pos} for '{outputDef.defName}'; the output was lost.");
                }
            }
        }

        private static ThingDef GetRandomStoneChunkDef()
        {
            if (cachedStoneChunks == null)
            {
                cachedStoneChunks = new List<ThingDef>();
                foreach (ThingDef td in DefDatabase<ThingDef>.AllDefs)
                {
                    if (td.thingCategories != null && td.thingCategories.Contains(ThingCategoryDefOf.StoneChunks))
                    {
                        cachedStoneChunks.Add(td);
                    }
                }
            }

            if (cachedStoneChunks.Count > 0)
            {
                return cachedStoneChunks.RandomElement();
            }

            return ThingDefOf.Steel;
        }

        private static ThingDef PickWeightedResource(QuarrySettings settings, out int count)
        {
            float wSteel = Mathf.Max(0f, settings?.WeightSteel ?? 40f);
            float wPlasteel = Mathf.Max(0f, settings?.WeightPlasteel ?? 15f);
            float wUranium = Mathf.Max(0f, settings?.WeightUranium ?? 10f);
            float wComp = Mathf.Max(0f, settings?.WeightComponents ?? 15f);
            float wGold = Mathf.Max(0f, settings?.WeightGold ?? 8f);
            float wSilver = Mathf.Max(0f, settings?.WeightSilver ?? 12f);

            float total = wSteel + wPlasteel + wUranium + wComp + wGold + wSilver;
            if (total <= 0f)
            {
                wSteel = 40f;
                total = 40f;
            }

            float roll = Rand.Range(0f, total);
            float cumulative = 0f;
            ThingDef fallbackDef = ThingDefOf.Steel;
            int fallbackMin = 20;
            int fallbackMax = 45;

            if (TryPickWeighted(ThingDefOf.Steel, wSteel, 20, 45, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.Steel;
            if (TryPickWeighted(ThingDefOf.Plasteel, wPlasteel, 8, 20, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.Plasteel;
            if (TryPickWeighted(ThingDefOf.Uranium, wUranium, 6, 15, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.Uranium;
            if (TryPickWeighted(ThingDefOf.ComponentIndustrial, wComp, 1, 2, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.ComponentIndustrial;
            if (TryPickWeighted(ThingDefOf.Gold, wGold, 5, 15, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.Gold;
            if (TryPickWeighted(ThingDefOf.Silver, wSilver, 30, 75, roll, ref cumulative, ref fallbackDef, ref fallbackMin, ref fallbackMax, out count)) return ThingDefOf.Silver;

            count = Rand.RangeInclusive(fallbackMin, fallbackMax);
            return fallbackDef;
        }

        private static bool TryPickWeighted(
            ThingDef def,
            float weight,
            int minCount,
            int maxCount,
            float roll,
            ref float cumulative,
            ref ThingDef fallbackDef,
            ref int fallbackMin,
            ref int fallbackMax,
            out int count)
        {
            if (weight > 0f)
            {
                fallbackDef = def;
                fallbackMin = minCount;
                fallbackMax = maxCount;
                cumulative += weight;
                if (roll < cumulative)
                {
                    count = Rand.RangeInclusive(minCount, maxCount);
                    return true;
                }
            }

            count = 0;
            return false;
        }
    }

    [HarmonyPatch(typeof(RecipeDef), nameof(RecipeDef.WorkAmountTotal))]
    public static class Patch_RecipeDef_WorkAmountTotal
    {
        public static void Postfix(RecipeDef __instance, ref float __result)
        {
            if (QuarryModule.Instance?.IsEnabled != true) return;

            if (__instance?.workerClass == typeof(RecipeWorker_Quarry))
            {
                float mult = QuarryModule.ModSettings?.MiningSpeedMultiplier ?? 1.0f;
                if (mult > 0.05f)
                {
                    __result /= mult;
                }
            }
        }
    }
}
