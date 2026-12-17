using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.Medical.Autopsy
{
    public static class AutopsyHelper
    {
        // Places an extracted product next to the bill doer. Returns false, with a warning, when
        // there is no free cell nearby, so callers can keep the source and count only real results.
        internal static bool TryPlaceProduct(Thing product, IntVec3 pos, Map map)
        {
            if (product == null || map == null) return false;
            if (GenPlace.TryPlaceThing(product, pos, map, ThingPlaceMode.Near)) return true;
            Log.Warning($"[MegaMod][Autopsy] No free cell near {pos} for '{product.def?.defName}'; the product was not extracted.");
            return false;
        }

        private static readonly Dictionary<string, string> OrganDefMapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Heart", "Heart" },
            { "Lung", "Lung" },
            { "Kidney", "Kidney" },
            { "Liver", "Liver" },
            { "Stomach", "Stomach" },
            { "Eye", "Eye" },
            { "Ear", "Ear" },
            { "Nose", "Nose" }
        };

        public static bool CanPerformAutopsy(Pawn billDoer, Corpse corpse)
        {
            if (billDoer == null || corpse == null || corpse.Destroyed || corpse.InnerPawn == null)
            {
                return false;
            }

            if (MedicalModule.Instance?.IsEnabled != true)
            {
                return false;
            }

            var settings = MedicalModule.ModSettings;
            if (settings == null || !settings.EnableAutopsy)
            {
                return false;
            }

            Pawn pawn = corpse.InnerPawn;
            if (billDoer.Map == null || pawn.health?.hediffSet == null)
            {
                return false;
            }

            if (pawn.RaceProps?.IsMechanoid == true && !settings.ExtractMechanoidParts)
            {
                return false;
            }

            return true;
        }

        public static bool PerformAutopsy(Pawn billDoer, Corpse corpse, Thing medicineUsed = null)
        {
            if (!CanPerformAutopsy(billDoer, corpse))
            {
                return false;
            }

            var settings = MedicalModule.ModSettings;
            Pawn pawn = corpse.InnerPawn;
            Map map = billDoer.Map;
            IntVec3 pos = billDoer.Position;

            float doctorSkill = billDoer.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 5f;
            float baseChance = settings.AutopsySuccessBaseChance + (doctorSkill * settings.AutopsySkillFactor);

            // Medicine scaling
            float medicineBonus = 0f;
            if (medicineUsed != null)
            {
                float potency = medicineUsed.Destroyed
                    ? medicineUsed.def.GetStatValueAbstract(StatDefOf.MedicalPotency, medicineUsed.Stuff)
                    : medicineUsed.GetStatValue(StatDefOf.MedicalPotency);
                // Scaled bonus based on potency: herbal (+2.5%), industrial (+12.5%), ultratech (+27.5%)
                medicineBonus = (potency - 0.5f) * 0.25f;
            }
            else if (settings.AutopsyRequiresMedicine)
            {
                // Severe penalty if medicine was required by settings but none was provided
                baseChance *= 0.50f;
            }

            float successChance = Mathf.Clamp(baseChance + medicineBonus, 0.40f, 0.98f);
            int extractedCount = 0;

            if (pawn.RaceProps?.IsMechanoid == true)
            {
                // Mechanoid extraction
                int steelAmount = Mathf.RoundToInt(pawn.BodySize * 15f * successChance);
                int plasteelAmount = Mathf.RoundToInt(pawn.BodySize * 8f * successChance);

                if (steelAmount > 0)
                {
                    Thing steel = ThingMaker.MakeThing(ThingDefOf.Steel);
                    steel.stackCount = steelAmount;
                    if (TryPlaceProduct(steel, pos, map)) extractedCount++;
                }

                if (plasteelAmount > 0)
                {
                    Thing plasteel = ThingMaker.MakeThing(ThingDefOf.Plasteel);
                    plasteel.stackCount = plasteelAmount;
                    if (TryPlaceProduct(plasteel, pos, map)) extractedCount++;
                }

                // Guaranteed component drop from mechanoid chassis (at least 1, scaling with body size)
                int compAmount = Mathf.Max(1, Mathf.RoundToInt(pawn.BodySize * 0.8f));
                Thing comp = ThingMaker.MakeThing(ThingDefOf.ComponentIndustrial);
                comp.stackCount = compAmount;
                if (TryPlaceProduct(comp, pos, map)) extractedCount++;

                Messages.Message("MegaMod_AutopsyMechanoidSuccess".Translate(billDoer.LabelShort, corpse.LabelShort, extractedCount),
                    MessageTypeDefOf.PositiveEvent, false);
                return true;
            }

            // 1. Extract Bionics and Artificial Implants
            List<Hediff> hediffs = new List<Hediff>(pawn.health.hediffSet.hediffs);
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h?.def == null || !pawn.health.hediffSet.hediffs.Contains(h)) continue;

                bool isAddedPart = h is Hediff_AddedPart;
                bool isImplant = h is Hediff_Implant;
                ThingDef dropDef = null;

                if (h.def.spawnThingOnRemoved != null)
                {
                    dropDef = h.def.spawnThingOnRemoved;
                }
                else if ((isAddedPart || isImplant) && !string.IsNullOrEmpty(h.def.defName))
                {
                    ThingDef direct = DefDatabase<ThingDef>.GetNamedSilentFail(h.def.defName);
                    if (direct != null && direct.category == ThingCategory.Item)
                    {
                        dropDef = direct;
                    }
                }

                if (dropDef != null)
                {
                    if (Rand.Value < (settings.AutopsyBionicExtractChance * successChance))
                    {
                        ThingDef stuff = dropDef.MadeFromStuff ? GenStuff.DefaultStuffFor(dropDef) : null;
                        Thing bionic = ThingMaker.MakeThing(dropDef, stuff);
                        if (!TryPlaceProduct(bionic, pos, map))
                        {
                            // Keep the part in the body rather than removing it and losing the product.
                            continue;
                        }
                        extractedCount++;
                    }

                    BodyPartRecord addedPart = isAddedPart ? h.Part : null;
                    // Remove added part before adding MissingBodyPart because Hediff_AddedPart.PostRemoved restores the part.
                    pawn.health.RemoveHediff(h);

                    if (addedPart != null)
                    {
                        Hediff_MissingPart missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, addedPart);
                        missing.IsFresh = false;
                        pawn.health.hediffSet.AddDirect(missing);
                    }
                }
            }

            // 2. Extract Biological Organs (only from fresh corpses)
            if (corpse.GetRotStage() == RotStage.Fresh)
            {
                List<BodyPartRecord> notMissingParts = new List<BodyPartRecord>(pawn.health.hediffSet.GetNotMissingParts());
                for (int i = 0; i < notMissingParts.Count; i++)
                {
                    BodyPartRecord part = notMissingParts[i];
                    if (part == null || part.def == null) continue;
                    if (pawn.health.hediffSet.GetPartHealth(part) <= 0f) continue;
                    if (HasAddedPartOnSelfOrAncestor(pawn.health.hediffSet, part)) continue;

                    ThingDef organDef = part.def.spawnThingOnRemoved;
                    if (organDef == null && OrganDefMapping.TryGetValue(part.def.defName, out string mapped))
                    {
                        organDef = DefDatabase<ThingDef>.GetNamedSilentFail(mapped);
                    }
                    if (organDef == null)
                    {
                        ThingDef direct = DefDatabase<ThingDef>.GetNamedSilentFail(part.def.defName);
                        if (direct != null && direct.category == ThingCategory.Item)
                        {
                            organDef = direct;
                        }
                    }

                    if (organDef != null)
                    {
                        if (Rand.Value < successChance)
                        {
                            ThingDef stuff = organDef.MadeFromStuff ? GenStuff.DefaultStuffFor(organDef) : null;
                            Thing organ = ThingMaker.MakeThing(organDef, stuff);
                            if (!TryPlaceProduct(organ, pos, map))
                            {
                                // Leave the organ in place: it is not marked missing unless it was extracted.
                                continue;
                            }
                            extractedCount++;
                        }

                        // Mark part as missing so it cannot be extracted again
                        Hediff_MissingPart missing = (Hediff_MissingPart)HediffMaker.MakeHediff(HediffDefOf.MissingBodyPart, pawn, part);
                        missing.IsFresh = false;
                        pawn.health.hediffSet.AddDirect(missing);
                    }
                }
            }

            if (extractedCount > 0)
            {
                Messages.Message("MegaMod_AutopsySuccess".Translate(billDoer.LabelShort, corpse.LabelShort, extractedCount),
                    MessageTypeDefOf.PositiveEvent, false);
            }
            else
            {
                Messages.Message("MegaMod_AutopsyFailed".Translate(billDoer.LabelShort, corpse.LabelShort),
                    MessageTypeDefOf.NeutralEvent, false);
            }

            return true;
        }

        private static bool HasAddedPartOnSelfOrAncestor(HediffSet hediffSet, BodyPartRecord part)
        {
            List<Hediff> hediffs = hediffSet.hediffs;
            for (BodyPartRecord cursor = part; cursor != null; cursor = cursor.parent)
            {
                for (int i = 0; i < hediffs.Count; i++)
                {
                    if (hediffs[i] is Hediff_AddedPart && hediffs[i].Part == cursor)
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
