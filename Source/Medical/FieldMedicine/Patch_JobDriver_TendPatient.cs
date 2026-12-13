using SadSeal.Common;
using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace SadSeal.MegaMod.Medical.FieldMedicine
{
    internal static class PatientInventoryMedicineHelper
    {
        public static bool TryGetPatientInventoryMedicine(JobDriver_TendPatient driver, out Pawn patient, out Medicine med)
        {
            patient = null;
            med = null;

            if (MedicalModule.Instance?.IsEnabled != true) return false;
            var settings = MedicalModule.ModSettings;
            if (settings == null || !settings.EnableFieldMedicine || !settings.FieldMedicineUsePatientInventory)
            {
                return false;
            }

            if (driver?.pawn == null || driver.job == null) return false;

            patient = driver.job.targetA.Thing as Pawn;
            med = driver.job.targetB.Thing as Medicine;

            if (patient == null || med == null || patient == driver.pawn) return false;
            if (med.Destroyed || med.Spawned) return false;

            return patient.inventory?.innerContainer != null &&
                   patient.inventory.innerContainer.Contains(med);
        }
    }

    [HarmonyPatch(typeof(JobDriver_TendPatient), nameof(JobDriver_TendPatient.TryMakePreToilReservations))]
    public static class Patch_JobDriver_TendPatient_Reservations
    {
        public static bool Prefix(JobDriver_TendPatient __instance, bool errorOnFailed, ref bool __result)
        {
            if (!PatientInventoryMedicineHelper.TryGetPatientInventoryMedicine(__instance, out Pawn patient, out _))
            {
                return true;
            }

            Pawn doctor = __instance.pawn;
            // Skip reserving unspawned medicine inside patient.inventory; reserving patient prevents concurrent doctors.
            __result = doctor.Reserve(patient, __instance.job, 1, -1, null, errorOnFailed);
            return false;
        }
    }

    [HarmonyPatch(typeof(JobDriver_TendPatient), "MakeNewToils")]
    public static class Patch_JobDriver_TendPatient_MakeNewToils
    {
        [HarmonyPrepare]
        public static bool Prepare() => PatchTargets.HasMethod(typeof(JobDriver_TendPatient), "MakeNewToils");

        public static void Postfix(JobDriver_TendPatient __instance, ref IEnumerable<Toil> __result)
        {
            if (!PatientInventoryMedicineHelper.TryGetPatientInventoryMedicine(__instance, out Pawn patient, out Medicine sourceMed))
            {
                return;
            }

            __result = BuildPatientInventoryTendToils(__instance, patient, sourceMed);
        }

        private static IEnumerable<Toil> BuildPatientInventoryTendToils(JobDriver_TendPatient driver, Pawn patient, Medicine sourceMed)
        {
            Pawn doctor = driver.pawn;

            driver.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            driver.FailOnAggroMentalState(TargetIndex.A);
            driver.FailOn(() => patient.Dead || patient.HostileTo(doctor));

            Toil gotoPatient = Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            gotoPatient.FailOn(() =>
                sourceMed.Destroyed ||
                patient.inventory?.innerContainer == null ||
                !patient.inventory.innerContainer.Contains(sourceMed));
            yield return gotoPatient;

            Toil takeMedFromPatient = ToilMaker.MakeToil("TakeMedicineFromPatientInventory");
            takeMedFromPatient.initAction = () =>
            {
                if (sourceMed.Destroyed ||
                    patient.inventory?.innerContainer == null ||
                    !patient.inventory.innerContainer.Contains(sourceMed))
                {
                    doctor.jobs.EndCurrentJob(JobCondition.Incompletable);
                    return;
                }

                Thing taken = null;
                if (doctor.inventory?.innerContainer != null)
                {
                    int transferred = patient.inventory.innerContainer.TryTransferToContainer(
                        sourceMed,
                        doctor.inventory.innerContainer,
                        1,
                        out taken,
                        false);
                    if (transferred <= 0 || taken == null)
                    {
                        doctor.jobs.EndCurrentJob(JobCondition.Incompletable);
                        return;
                    }
                }
                else
                {
                    Thing split = sourceMed.SplitOff(1);
                    if (doctor.Map == null ||
                        !GenPlace.TryPlaceThing(split, doctor.Position, doctor.Map, ThingPlaceMode.Near, out taken))
                    {
                        taken = split;
                    }
                }

                driver.job.targetB = taken;
            };
            takeMedFromPatient.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return takeMedFromPatient;

            float tendSpeed = Mathf.Max(0.05f, doctor.GetStatValue(StatDefOf.MedicalTendSpeed));
            int tendDuration = Mathf.Max(1, Mathf.RoundToInt(600f / tendSpeed));

            Toil waitToil = Toils_General.Wait(tendDuration, TargetIndex.A)
                .FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch)
                .WithProgressBarToilDelay(TargetIndex.A);
            waitToil.activeSkill = () => SkillDefOf.Medicine;

            SoundDef interactTend = DefDatabase<SoundDef>.GetNamedSilentFail("Interact_Tend");
            if (interactTend != null)
            {
                waitToil.PlaySustainerOrSound(interactTend);
            }
            yield return waitToil;

            yield return Toils_Tend.FinalizeTend(patient);

            yield return Toils_Jump.JumpIf(gotoPatient, () =>
                MedicalModule.Instance?.IsEnabled == true &&
                MedicalModule.ModSettings?.EnableFieldMedicine == true &&
                MedicalModule.ModSettings?.FieldMedicineUsePatientInventory == true &&
                patient.health?.HasHediffsNeedingTend() == true &&
                !sourceMed.Destroyed &&
                patient.inventory?.innerContainer != null &&
                patient.inventory.innerContainer.Contains(sourceMed));
        }
    }
}
