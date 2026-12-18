using System;
using System.Collections.Generic;
using RimWorld;
using SadSeal.MegaMod.WorkManager.Cache;
using UnityEngine;
using Verse;

namespace SadSeal.MegaMod.WorkManager.Core
{
    public class WorkPriorityManager : MapComponent
    {
        private struct PawnScoreEntry
        {
            public Pawn Pawn;
            public float Score;
        }

        private static readonly List<Pawn> capablePawns = new List<Pawn>(32);
        private static readonly List<PawnScoreEntry> candidateScores = new List<PawnScoreEntry>(32);
        private static readonly Comparison<PawnScoreEntry> ScoreComparison = (a, b) => b.Score.CompareTo(a.Score);

        private static WorkTypeDef firefighterDef;
        public static WorkTypeDef FirefighterDef => firefighterDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Firefighter");

        private static WorkTypeDef patientDef;
        public static WorkTypeDef PatientDef => patientDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Patient");

        private static WorkTypeDef patientBedRestDef;
        public static WorkTypeDef PatientBedRestDef => patientBedRestDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("PatientBedRest");

        private static WorkTypeDef basicWorkerDef;
        public static WorkTypeDef BasicWorkerDef => basicWorkerDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("BasicWorker");

        private static WorkTypeDef doctorDef;
        public static WorkTypeDef DoctorDef => doctorDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Doctor");

        private static WorkTypeDef cookingDef;
        public static WorkTypeDef CookingDef => cookingDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Cooking");

        private static WorkTypeDef researchDef;
        public static WorkTypeDef ResearchDef => researchDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Research");

        private static WorkTypeDef wardenDef;
        public static WorkTypeDef WardenDef => wardenDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Warden");

        private static WorkTypeDef handlingDef;
        public static WorkTypeDef HandlingDef => handlingDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Handling");

        private static WorkTypeDef haulingDef;
        public static WorkTypeDef HaulingDef => haulingDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Hauling");

        private static WorkTypeDef cleaningDef;
        public static WorkTypeDef CleaningDef => cleaningDef ??= DefDatabase<WorkTypeDef>.GetNamedSilentFail("Cleaning");

        private bool isDirty = true;
        public void MarkDirty() => isDirty = true;
        public void ClearDirty() => isDirty = false;

        public WorkPriorityManager(Map map) : base(map)
        {
        }

        // Original work priorities, captured before automation first writes them. Used to restore
        // the player's values when the module is turned off or a pawn leaves automation.
        private static readonly Dictionary<Pawn, Dictionary<WorkTypeDef, int>> originalPriorities = new Dictionary<Pawn, Dictionary<WorkTypeDef, int>>();

        public static void ClearCache()
        {
            capablePawns.Clear();
            candidateScores.Clear();
            originalPriorities.Clear();
        }

        private static void SetPriorityTracked(Pawn pawn, WorkTypeDef workType, int priority)
        {
            if (pawn?.workSettings == null || workType == null) return;

            if (!originalPriorities.TryGetValue(pawn, out var saved))
            {
                saved = new Dictionary<WorkTypeDef, int>();
                originalPriorities[pawn] = saved;
            }
            if (!saved.ContainsKey(workType))
            {
                saved[workType] = pawn.workSettings.GetPriority(workType);
            }

            pawn.workSettings.SetPriority(workType, priority);
        }

        private static void RestorePawnPriorities(Pawn pawn)
        {
            if (!originalPriorities.TryGetValue(pawn, out var saved))
            {
                return;
            }

            if (pawn.workSettings != null)
            {
                foreach (var pair in saved)
                {
                    pawn.workSettings.SetPriority(pair.Key, pair.Value);
                }
            }
            originalPriorities.Remove(pawn);
        }

        private void RestoreUntrackedPawns(WorkManagerGameComponent comp)
        {
            // Pawns that left automation (opted out, died, changed faction) get their original priorities back.
            foreach (var tracked in new List<Pawn>(originalPriorities.Keys))
            {
                if (tracked.Destroyed || tracked.Dead)
                {
                    originalPriorities.Remove(tracked);
                    continue;
                }

                bool optedOut = comp != null && !comp.IsPawnPriorityEnabled(tracked);
                bool lostColonist = tracked.Faction != Faction.OfPlayer;
                if ((optedOut || lostColonist) && tracked.MapHeld == map)
                {
                    RestorePawnPriorities(tracked);
                }
            }
        }

        // Save support: the originals are written into the game component so they survive a save and load.
        public static List<OriginalPriorityEntry> CaptureOriginalPriorities()
        {
            var entries = new List<OriginalPriorityEntry>();
            foreach (var pair in originalPriorities)
            {
                Pawn pawn = pair.Key;
                if (pawn == null || pawn.Destroyed || pawn.Dead) continue;

                foreach (var priority in pair.Value)
                {
                    if (priority.Key == null) continue;
                    entries.Add(new OriginalPriorityEntry
                    {
                        pawn = pawn,
                        workTypeDefName = priority.Key.defName,
                        priority = priority.Value
                    });
                }
            }
            return entries;
        }

        public static void RestoreOriginalPriorities(List<OriginalPriorityEntry> entries)
        {
            if (entries == null) return;

            for (int i = 0; i < entries.Count; i++)
            {
                OriginalPriorityEntry entry = entries[i];
                if (entry == null || entry.pawn == null || entry.pawn.Destroyed || entry.pawn.Dead) continue;

                WorkTypeDef workType = DefDatabase<WorkTypeDef>.GetNamedSilentFail(entry.workTypeDefName);
                if (workType == null) continue;

                if (!originalPriorities.TryGetValue(entry.pawn, out var saved))
                {
                    saved = new Dictionary<WorkTypeDef, int>();
                    originalPriorities[entry.pawn] = saved;
                }
                if (!saved.ContainsKey(workType))
                {
                    saved[workType] = entry.priority;
                }
            }
        }

        private static void RestoreAllTracked()
        {
            if (originalPriorities.Count == 0) return;

            foreach (var pawn in new List<Pawn>(originalPriorities.Keys))
            {
                RestorePawnPriorities(pawn);
            }
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();

            if (WorkManagerModule.Instance?.IsEnabled != true)
            {
                // Module turned off in this session: give the player back the priorities automation overwrote.
                RestoreAllTracked();
                return;
            }

            if (Find.TickManager.CurTimeSpeed == TimeSpeed.Paused)
            {
                return;
            }

            var settings = WorkManagerModule.ModSettings;
            if (settings == null || !settings.EnableWorkManager || !settings.ManageWorkPriorities)
            {
                return;
            }

            int interval = Mathf.Clamp(settings.PriorityUpdateIntervalTicks, 250, 2500);
            if (isDirty || (Find.TickManager.TicksGame + map.Index * 37) % interval == 0)
            {
                ClearDirty();
                UpdateWorkPriorities();
            }
        }

        public void UpdateWorkPriorities()
        {
            if (WorkManagerModule.Instance?.IsEnabled != true) return;
            if (Current.Game == null || map == null) return;

            var settings = WorkManagerModule.ModSettings;
            if (settings == null) return;

            ClearDirty();

            var comp = WorkManagerGameComponent.Instance;

            // Runs before the early returns below, so pawns that left automation still get
            // their original priorities back even when this map has no free colonists.
            RestoreUntrackedPawns(comp);

            // Manual priorities (1-4) must be active for assigned priorities to
            // have any effect. Never flip this core game setting silently unless
            // the player explicitly opted in.
            if (!Current.Game.playSettings.useWorkPriorities)
            {
                if (!settings.ForceManualPriorities) return;
                Current.Game.playSettings.useWorkPriorities = true;
            }

            // Collect capable player colonists on this map
            capablePawns.Clear();
            var freeColonists = map.mapPawns.FreeColonistsSpawned;
            if (freeColonists == null || freeColonists.Count == 0) return;

            for (int i = 0; i < freeColonists.Count; i++)
            {
                var pawn = freeColonists[i];
                if (pawn == null || pawn.Dead || pawn.Downed || pawn.InMentalState || !pawn.Spawned || pawn.Suspended || pawn.IsQuestLodger()) continue;
                if (pawn.workSettings == null || !pawn.workSettings.EverWork) continue;
                if (comp != null && !comp.IsPawnPriorityEnabled(pawn)) continue;

                capablePawns.Add(pawn);
            }

            if (capablePawns.Count == 0) return;

            // 1. Emergency Work Types: Always priority 1 for capable pawns
            AssignEmergencyWork(FirefighterDef);
            AssignEmergencyWork(PatientDef);
            AssignEmergencyWork(PatientBedRestDef);
            AssignEmergencyWork(BasicWorkerDef);

            // 2. Dedicated Specialist Roles
            if (settings.UseDedicatedWorkers)
            {
                AssignDedicatedWorkers(DoctorDef, settings.TargetDoctors, 1);
                AssignDedicatedWorkers(CookingDef, settings.TargetCooks, 2);
                AssignDedicatedWorkers(ResearchDef, settings.TargetResearchers, 2);
                AssignDedicatedWorkers(WardenDef, settings.TargetWardens, 2);
                AssignDedicatedWorkers(HandlingDef, settings.TargetHandlers, 2);
            }

            // 3. Other general work types: Rank-based priorities (2, 3, 4)
            var allWorkTypes = DefDatabase<WorkTypeDef>.AllDefsListForReading;
            for (int i = 0; i < allWorkTypes.Count; i++)
            {
                var workType = allWorkTypes[i];
                if (!workType.visible) continue;

                // Skip emergency types already handled
                if (workType == FirefighterDef || workType == PatientDef ||
                    workType == PatientBedRestDef || workType == BasicWorkerDef)
                {
                    continue;
                }

                // If dedicated workers is active, skip the dedicated types
                if (settings.UseDedicatedWorkers &&
                    (workType == DoctorDef || workType == CookingDef || workType == ResearchDef ||
                     workType == WardenDef || workType == HandlingDef))
                {
                    continue;
                }

                AssignGeneralWorkType(workType);
            }

            // 4. Assign Work to Idle Pawns (Elevate Hauling / Cleaning)
            if (settings.AssignWorkToIdlePawns)
            {
                for (int i = 0; i < capablePawns.Count; i++)
                {
                    var pawn = capablePawns[i];
                    if (pawn.mindState != null && pawn.mindState.IsIdle && !pawn.Drafted)
                    {
                        if (HaulingDef != null && !pawn.WorkTypeIsDisabled(HaulingDef))
                        {
                            int cur = pawn.workSettings.GetPriority(HaulingDef);
                            if (cur == 0 || cur > 2)
                            {
                                SetPriorityTracked(pawn, HaulingDef, 2);
                            }
                        }

                        if (CleaningDef != null && !pawn.WorkTypeIsDisabled(CleaningDef))
                        {
                            int cur = pawn.workSettings.GetPriority(CleaningDef);
                            if (cur == 0 || cur > 3)
                            {
                                SetPriorityTracked(pawn, CleaningDef, 3);
                            }
                        }
                    }
                }
            }
        }

        private void AssignEmergencyWork(WorkTypeDef workType)
        {
            if (workType == null) return;

            for (int i = 0; i < capablePawns.Count; i++)
            {
                var pawn = capablePawns[i];
                if (!pawn.WorkTypeIsDisabled(workType))
                {
                    SetPriorityTracked(pawn, workType, 1);
                }
                else
                {
                    SetPriorityTracked(pawn, workType, 0);
                }
            }
        }

        private void AssignDedicatedWorkers(WorkTypeDef workType, int targetCount, int primaryPriority)
        {
            if (workType == null || targetCount <= 0) return;

            candidateScores.Clear();
            for (int i = 0; i < capablePawns.Count; i++)
            {
                var pawn = capablePawns[i];
                float score = PawnSuitabilityScorer.CalculateScore(pawn, workType);
                if (score > -9000f)
                {
                    candidateScores.Add(new PawnScoreEntry { Pawn = pawn, Score = score });
                }
                else
                {
                    SetPriorityTracked(pawn, workType, 0);
                }
            }

            candidateScores.Sort(ScoreComparison);

            int assigned = 0;
            for (int i = 0; i < candidateScores.Count; i++)
            {
                var entry = candidateScores[i];
                if (entry.Score > 0f && assigned < targetCount)
                {
                    int prio = (assigned == 0) ? primaryPriority : Math.Min(primaryPriority + 1, 3);
                    SetPriorityTracked(entry.Pawn, workType, prio);
                    assigned++;
                }
                else if (entry.Score >= 40f && assigned < targetCount + 2)
                {
                    SetPriorityTracked(entry.Pawn, workType, 3);
                    assigned++;
                }
                else
                {
                    SetPriorityTracked(entry.Pawn, workType, 0);
                }
            }

            if (assigned == 0 && candidateScores.Count > 0)
            {
                int fallbackCount = Math.Min(targetCount, candidateScores.Count);
                for (int i = 0; i < fallbackCount; i++)
                {
                    SetPriorityTracked(candidateScores[i].Pawn, workType, 3);
                }
            }
        }

        private void AssignGeneralWorkType(WorkTypeDef workType)
        {
            candidateScores.Clear();
            for (int i = 0; i < capablePawns.Count; i++)
            {
                var pawn = capablePawns[i];
                float score = PawnSuitabilityScorer.CalculateScore(pawn, workType);
                if (score > -9000f)
                {
                    candidateScores.Add(new PawnScoreEntry { Pawn = pawn, Score = score });
                }
                else
                {
                    SetPriorityTracked(pawn, workType, 0);
                }
            }

            if (candidateScores.Count == 0) return;

            candidateScores.Sort(ScoreComparison);

            int posCount = 0;
            for (int i = 0; i < candidateScores.Count; i++)
            {
                if (candidateScores[i].Score > 0f)
                {
                    posCount++;
                }
                else
                {
                    break;
                }
            }

            if (posCount == 0)
            {
                for (int i = 0; i < candidateScores.Count; i++)
                {
                    SetPriorityTracked(candidateScores[i].Pawn, workType, 4);
                }
                return;
            }

            int topTierCount = Math.Max(1, posCount / 3);
            int midTierCount = Math.Max(1, posCount * 2 / 3);

            for (int i = 0; i < candidateScores.Count; i++)
            {
                var entry = candidateScores[i];
                if (entry.Score <= 0f)
                {
                    SetPriorityTracked(entry.Pawn, workType, 0);
                }
                else if (i < topTierCount)
                {
                    SetPriorityTracked(entry.Pawn, workType, 2);
                }
                else if (i < midTierCount || entry.Score >= 40f)
                {
                    SetPriorityTracked(entry.Pawn, workType, 3);
                }
                else if (workType.relevantSkills != null && workType.relevantSkills.Count > 0 && entry.Score < 25f)
                {
                    SetPriorityTracked(entry.Pawn, workType, 0);
                }
                else
                {
                    SetPriorityTracked(entry.Pawn, workType, 4);
                }
            }
        }
    }
}
