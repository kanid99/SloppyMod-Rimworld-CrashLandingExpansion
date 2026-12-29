using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>A 17th-century life only a man or only a woman of the time would have led.</summary>
    public class PastStoryExtension : DefModExtension
    {
        public Gender gender = Gender.None;
    }

    /// <summary>
    /// Swaps someone's backstory for a 17th-century one, and what they learned in the old life for what they learned
    /// in the new. Their traits, passions and looks stay as they were.
    /// </summary>
    public static class PastLives
    {
        static BackstoryDef Pick(BackstorySlot slot, string category, Gender gender)
        {
            List<BackstoryDef> found = new List<BackstoryDef>();
            foreach (BackstoryDef b in DefDatabase<BackstoryDef>.AllDefsListForReading)
            {
                if (b.slot != slot || b.spawnCategories == null || !b.spawnCategories.Contains(category))
                    continue;
                PastStoryExtension ext = b.GetModExtension<PastStoryExtension>();
                if (ext == null || ext.gender == Gender.None || ext.gender == gender)
                    found.Add(b);
            }
            return found.Count > 0 ? found.RandomElement() : null;
        }

        /// <summary>What someone's backstories add to a skill.</summary>
        public static int Gain(Pawn p, SkillDef skill)
        {
            int n = 0;
            if (p.story == null)
                return n;
            foreach (BackstoryDef b in p.story.AllBackstories)
                if (b != null && b.skillGains != null)
                    foreach (SkillGain g in b.skillGains)
                        if (g.skill == skill)
                            n += g.amount;
            return n;
        }

        public static void Give(Pawn p)
        {
            if (p.story == null || p.skills == null || p.DevelopmentalStage == DevelopmentalStage.Baby || p.DevelopmentalStage == DevelopmentalStage.Newborn)
                return;
            bool grown = p.DevelopmentalStage == DevelopmentalStage.Adult;
            BackstoryDef child = Pick(BackstorySlot.Childhood, grown ? "CLE_Past" : "CLE_PastChild", p.gender);
            BackstoryDef adult = p.story.Adulthood != null ? Pick(BackstorySlot.Adulthood, "CLE_Past", p.gender) : null;
            if (child == null)
                return;
            Dictionary<SkillRecord, int> before = new Dictionary<SkillRecord, int>();
            HashSet<SkillRecord> couldnt = new HashSet<SkillRecord>();
            foreach (SkillRecord r in p.skills.skills)
            {
                before[r] = Gain(p, r.def);
                if (r.TotallyDisabled)
                    couldnt.Add(r);
            }
            p.story.Childhood = child;
            if (adult != null)
                p.story.Adulthood = adult;
            p.story.Title = null;
            p.Notify_DisabledWorkTypesChanged();
            foreach (SkillRecord r in p.skills.skills)
            {
                if (r.TotallyDisabled)
                    continue;
                // The game adds a backstory's gains at 1 to 1.4 times their face value.
                int level = couldnt.Contains(r) ? Rand.RangeInclusive(0, 4) : r.levelInt - Mathf.RoundToInt(before[r] * 1.2f);
                r.levelInt = Mathf.Clamp(Mathf.Max(level, 0) + Mathf.RoundToInt(Gain(p, r.def) * 1.2f), 0, 20);
            }
        }
    }
}
