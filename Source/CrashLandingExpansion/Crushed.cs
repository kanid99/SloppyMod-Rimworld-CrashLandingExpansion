using System;
using System.Collections.Generic;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// People and animals under a piece of ship when it lands. The skyfaller's own blast is small (it's there for the
    /// noise and the fires), so the weight is dealt with here, before the piece is put down: whoever is beneath it is
    /// crushed, usually to death; whoever stands right beside it is battered.
    /// The crew riding down inside aren't on the map yet, so they aren't touched.
    /// </summary>
    public static class Crushed
    {
        public static void Under(Map map, CellRect body)
        {
            if (map == null)
                return;
            CellRect beside = body.ExpandedBy(1);
            List<Pawn> all = new List<Pawn>(map.mapPawns.AllPawnsSpawned);
            foreach (Pawn p in all)
            {
                if (p == null || p.Dead || !p.Spawned || !beside.Contains(p.Position))
                    continue;
                try
                {
                    if (body.Contains(p.Position))
                        Hit(p, Rand.RangeInclusive(4, 5), 15f, 30f, 0.9f);
                    else
                        Hit(p, Rand.RangeInclusive(1, 3), 7f, 14f, 0.3f);
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Could not crush " + p + ": " + e);
                }
            }
        }

        /// <summary>A big animal or mech takes blows in proportion, so a falling ship is no lighter to a thrumbo.</summary>
        static void Hit(Pawn p, int blows, float low, float high, float penetration)
        {
            float scale = Math.Max(1f, p.HealthScale);
            for (int i = 0; i < blows && !p.Dead && !p.Destroyed; i++)
                p.TakeDamage(new DamageInfo(DamageDefOf.Crush, Rand.Range(low, high) * scale, penetration));
        }
    }
}
