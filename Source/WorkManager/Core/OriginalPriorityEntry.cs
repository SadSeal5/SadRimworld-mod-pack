using Verse;

namespace SadSeal.MegaMod.WorkManager.Core
{
    // One saved original work priority: the pawn, the work type defName, and the value the player set.
    public class OriginalPriorityEntry : IExposable
    {
        public Pawn pawn;
        public string workTypeDefName;
        public int priority;

        public void ExposeData()
        {
            Scribe_References.Look(ref pawn, "pawn");
            Scribe_Values.Look(ref workTypeDefName, "workType");
            Scribe_Values.Look(ref priority, "priority", 0);
        }
    }
}
