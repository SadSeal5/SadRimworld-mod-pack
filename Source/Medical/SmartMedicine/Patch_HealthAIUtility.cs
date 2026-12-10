using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;

namespace SadSeal.MegaMod.Medical.SmartMedicine
{
    [HarmonyPatch(typeof(HealthAIUtility), nameof(HealthAIUtility.FindBestMedicine))]
    public static class Patch_HealthAIUtility
    {
        public static void Postfix(Pawn healer, Pawn patient, bool onlyUseInventory, ref Thing __result)
        {
            if (MedicalModule.Instance?.IsEnabled != true) return;
            if (patient == null || patient.health == null) return;

            var settings = MedicalModule.ModSettings;
            if (settings == null) return;

            MedicalCareCategory care = GetMedicalCareCategory(healer, patient);
            if ((int)care <= (int)MedicalCareCategory.NoMeds) return;
            if (Medicine.GetMedicineCountToFullyHeal(patient) <= 0) return;

            // 1. Field Medicine: If healer has no medicine, check patient's inventory
            if (!onlyUseInventory &&
                patient != healer &&
                settings.EnableFieldMedicine &&
                settings.FieldMedicineUsePatientInventory)
            {
                if (__result == null && patient.inventory?.innerContainer != null)
                {
                    Thing patientMed = FindHighestPotencyMedicineInContainer(
                        patient.inventory.innerContainer,
                        care,
                        float.PositiveInfinity);
                    if (patientMed != null)
                    {
                        __result = patientMed;
                    }
                }
            }

            // 2. Smart Medicine rules
            if (__result != null && settings.EnableSmartMedicine)
            {
                bool isUltratech = __result.def == ThingDefOf.MedicineUltratech;
                bool isIndustrial = __result.def == ThingDefOf.MedicineIndustrial;

                if (isUltratech || (isIndustrial && settings.SaveBestMedicineForLethal))
                {
                    bool isDangerous = IsInCriticalCondition(patient, settings.LethalBleedRateThreshold);
                    bool shouldDowngrade = !isDangerous &&
                        (isUltratech
                            ? (settings.NoGlitterOnScratches || settings.SaveBestMedicineForLethal)
                            : settings.SaveBestMedicineForLethal);

                    if (shouldDowngrade)
                    {
                        Thing lowerTier = FindDowngradeMedicine(healer, patient, onlyUseInventory, settings, care, isUltratech);
                        if (lowerTier != null)
                        {
                            __result = lowerTier;
                        }
                    }
                }
            }
        }

        private static MedicalCareCategory GetMedicalCareCategory(Pawn healer, Pawn patient)
        {
            if (patient?.playerSettings != null)
            {
                return patient.playerSettings.medCare;
            }

            if (patient?.Faction != null &&
                !patient.Faction.HostileTo(Faction.OfPlayer) &&
                (healer == null || !patient.HostileTo(healer)))
            {
                return MedicalCareCategory.HerbalOrWorse;
            }

            return MedicalCareCategory.NoMeds;
        }

        private static bool IsMedicineEligible(Thing item, MedicalCareCategory care, float maxPotency)
        {
            if (item?.def == null || !item.def.IsMedicine || !MedicalCareUtility.AllowsMedicine(care, item.def))
            {
                return false;
            }

            if (float.IsPositiveInfinity(maxPotency))
            {
                return true;
            }

            return item.GetStatValue(StatDefOf.MedicalPotency) < maxPotency;
        }

        private static Thing FindHighestPotencyMedicineInContainer(ThingOwner container, MedicalCareCategory care, float maxPotency)
        {
            if (container == null) return null;

            Thing best = null;
            float bestPotency = -1f;

            for (int i = 0; i < container.Count; i++)
            {
                Thing item = container[i];
                if (!IsMedicineEligible(item, care, maxPotency))
                {
                    continue;
                }

                float potency = item.GetStatValue(StatDefOf.MedicalPotency);
                if (potency > bestPotency)
                {
                    bestPotency = potency;
                    best = item;
                }
            }

            return best;
        }

        private static bool IsInCriticalCondition(Pawn patient, float bleedRateThreshold)
        {
            var hediffSet = patient.health.hediffSet;
            if (hediffSet == null) return false;

            if (hediffSet.BleedRateTotal >= bleedRateThreshold)
            {
                return true;
            }

            List<Hediff> hediffs = hediffSet.hediffs;
            for (int i = 0; i < hediffs.Count; i++)
            {
                Hediff h = hediffs[i];
                if (h?.def != null &&
                    h.def.lethalSeverity > 0f &&
                    (h.Severity >= 0.40f || h.CurStage?.lifeThreatening == true))
                {
                    return true;
                }
            }

            return false;
        }

        private static Thing FindDowngradeMedicine(
            Pawn healer,
            Pawn patient,
            bool onlyUseInventory,
            MedicalSettings settings,
            MedicalCareCategory care,
            bool fromUltratech)
        {
            if (settings.SaveBestMedicineForLethal)
            {
                float industrialPotency = ThingDefOf.MedicineIndustrial != null
                    ? ThingDefOf.MedicineIndustrial.GetStatValueAbstract(StatDefOf.MedicalPotency)
                    : 1.0f;

                Thing herbalOrLower = FindLowerTierMedicine(healer, patient, onlyUseInventory, settings, care, industrialPotency);
                if (herbalOrLower != null)
                {
                    return herbalOrLower;
                }
            }

            if (fromUltratech)
            {
                float ultratechPotency = ThingDefOf.MedicineUltratech != null
                    ? ThingDefOf.MedicineUltratech.GetStatValueAbstract(StatDefOf.MedicalPotency)
                    : 1.6f;

                return FindLowerTierMedicine(healer, patient, onlyUseInventory, settings, care, ultratechPotency);
            }

            return null;
        }

        private static Thing FindLowerTierMedicine(
            Pawn healer,
            Pawn patient,
            bool onlyUseInventory,
            MedicalSettings settings,
            MedicalCareCategory care,
            float maxPotency)
        {
            Thing healerMed = FindHighestPotencyMedicineInContainer(healer?.inventory?.innerContainer, care, maxPotency);
            if (healerMed != null)
            {
                return healerMed;
            }

            if (!onlyUseInventory &&
                patient != healer &&
                settings.EnableFieldMedicine &&
                settings.FieldMedicineUsePatientInventory)
            {
                Thing patientMed = FindHighestPotencyMedicineInContainer(patient?.inventory?.innerContainer, care, maxPotency);
                if (patientMed != null)
                {
                    return patientMed;
                }
            }

            if (!onlyUseInventory && healer != null && healer.Map != null)
            {
                TraverseParms traverseParams = TraverseParms.For(healer);
                Thing found = GenClosest.ClosestThing_Global_Reachable(
                    healer.Position,
                    healer.Map,
                    healer.Map.listerThings.ThingsMatching(ThingRequest.ForGroup(ThingRequestGroup.Medicine)),
                    PathEndMode.ClosestTouch,
                    traverseParams,
                    9999f,
                    t => IsMedicineEligible(t, care, maxPotency) &&
                         !t.IsForbidden(healer) && healer.CanReserve(t, 10, 1)
                );
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
