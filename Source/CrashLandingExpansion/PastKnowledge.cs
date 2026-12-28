using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// After a temporal anomaly the colony knows what its people know: the crafts of the 17th century and nothing
    /// later. Its faction becomes a medieval one, so that later research costs more, as it does for a tribe.
    /// </summary>
    public static class PastKnowledge
    {
        /// <summary>While the map is made: the colony's faction and its people's belongings.</summary>
        public static void TakeOver()
        {
            Faction ours = Faction.OfPlayer;
            FactionDef past = DefDatabase<FactionDef>.GetNamedSilentFail("CLE_PlayerAdrift");
            if (ours != null && past != null && ours.def.techLevel > TechLevel.Medieval)
                ours.def = past;
            // What the colonists had in their pockets went with whoever they were.
            if (Find.GameInitData != null && Find.GameInitData.startingPossessions != null)
                foreach (KeyValuePair<Pawn, List<ThingDefCount>> kv in Find.GameInitData.startingPossessions)
                    if (kv.Value != null)
                        kv.Value.Clear();
        }

        static bool Old(ResearchProjectDef p, int depth)
        {
            if (p.techLevel == TechLevel.Undefined || p.techLevel > TechLevel.Medieval || depth > 30)
                return false;
            if (p.prerequisites != null)
                foreach (ResearchProjectDef q in p.prerequisites)
                    if (!Old(q, depth + 1))
                        return false;
            if (p.hiddenPrerequisites != null)
                foreach (ResearchProjectDef q in p.hiddenPrerequisites)
                    if (!Old(q, depth + 1))
                        return false;
            return true;
        }

        /// <summary>Once the game has handed out its starting research: forget the modern, know the old.</summary>
        public static void SetResearch()
        {
            ResearchManager research = Find.ResearchManager;
            Dictionary<ResearchProjectDef, float> progress = AccessTools.Field(typeof(ResearchManager), "progress").GetValue(research) as Dictionary<ResearchProjectDef, float>;
            if (progress == null)
            {
                Log.Warning("[Crash Landing Expansion] Couldn't reach the colony's research; it keeps its modern knowledge.");
                return;
            }
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                if (p.baseCost > 0f && p.techLevel > TechLevel.Medieval && progress.ContainsKey(p))
                    progress[p] = 0f;
            foreach (ResearchProjectDef p in DefDatabase<ResearchProjectDef>.AllDefsListForReading)
                if (p.baseCost > 0f && !p.IsFinished && p.TechprintCount == 0 && Old(p, 0))
                    research.FinishProject(p, false, null, false);
        }
    }
}
