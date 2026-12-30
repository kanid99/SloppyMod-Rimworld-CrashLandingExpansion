using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Deluxe: Crash Landing's random ship crash, later in a game, is a ship of its own: its own design, cargo,
    /// people and reason, or the loser of a battle in orbit. It is planned with the same settings object as the
    /// opening crash (a <see cref="ScenPart_CrashLanding"/> kept in <see cref="GameComponent_ShipWreck.later"/>),
    /// keeps clear of the settlement, and its survivors are nobody's (see <see cref="GameComponent_Survivors"/>).
    /// </summary>
    public static class LaterCrash
    {
        const string Counter = "CrashLanding_MTcounter";
        const float ShotDownChance = 0.35f, WholeChance = 0.12f;
        /// <summary>How far from anything of the colony's a piece has to stay.</summary>
        const int Margin = 7;

        static BoolGrid settlement;
        static int settlementMap = -1, settlementTick;

        public static void Apply(Harmony harmony)
        {
            Frequency();
            if (!CrashLandingExpansionMod.Deluxe)
                return;
            System.Type worker = AccessTools.TypeByName("CrashLanding.IncidentWorker_EventRandomShipCrash");
            System.Reflection.MethodInfo run = worker != null ? AccessTools.DeclaredMethod(worker, "TryExecuteWorker") : null;
            System.Reflection.MethodInfo can = worker != null ? AccessTools.DeclaredMethod(worker, "CanFireNowSub") : null;
            if (run == null || can == null)
            {
                Log.Warning("[Crash Landing Expansion] Crash Landing's random ship crash has changed; it is left as it is.");
                return;
            }
            harmony.Patch(run, new HarmonyMethod(typeof(LaterCrash), "Instead"));
            harmony.Patch(can, null, new HarmonyMethod(typeof(LaterCrash), "NotTwo"));
        }

        /// <summary>How often it happens, as the mod options say (1: as often as Crash Landing has it).</summary>
        public static void Frequency()
        {
            IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail("RandomShipCrashIncident");
            if (def == null)
                return;
            float f = CrashLandingExpansionMod.Settings.crashFrequency;
            def.baseChance = 2f * f;
            def.minRefireDays = 30f / Mathf.Max(1f, f);
        }

        static bool Instead(IncidentParms parms, ref bool __result)
        {
            __result = Start(parms.target as Map);
            return false;
        }

        static void NotTwo(IncidentParms parms, ref bool __result)
        {
            if (__result && Busy(parms.target as Map))
                __result = false;
        }

        /// <summary>One ship at a time: the last one is still coming down, or being picked over.</summary>
        static bool Busy(Map map)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (map == null || w == null)
                return true;
            ThingDef counter = DefDatabase<ThingDef>.GetNamedSilentFail(Counter);
            return w.ours.Count + w.enemy.Count + w.other.Count > 0 || w.salvagersAt >= 0
                || (counter != null && map.listerThings.ThingsOfDef(counter).Count > 0);
        }

        public static List<string> Designs(bool enemy)
        {
            List<string> names = new List<string>();
            foreach (ShipDesignDef d in DefDatabase<ShipDesignDef>.AllDefsListForReading)
                if (d.enemy == enemy)
                    names.Add(d.defName);
            return names;
        }

        static CrashReason Reason(GameComponent_ShipWreck w)
        {
            List<CrashReason> picks = CrashReasons.Picks;
            picks.Remove(CrashReason.PowerFailure);
            // The last mad computer's story isn't over yet.
            if (w.aiPlaced && !w.aiAnswered)
                picks.Remove(CrashReason.RogueAI);
            return Rand.Chance(0.35f) || picks.Count == 0 ? CrashReason.PowerFailure : picks.RandomElement();
        }

        public static bool Start(Map map)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (Busy(map) || (map.Biome != null && map.Biome.inVacuum))
                return false;
            List<string> enemies = Designs(true);
            bool battle = Rand.Chance(ShotDownChance) && enemies.Count > 0 && GameComponent_CrashBattle.HumanEnemy() != null;
            // A battle: both ships fall, or the one that was attacked, or the one that attacked it.
            float how = Rand.Value;
            bool victim = !battle || how < 0.8f, attacker = battle && (how < 0.45f || how >= 0.8f);
            bool whole = CrashLandingExpansionMod.Settings.wholeShips && Rand.Chance(WholeChance);

            ScenPart_CrashLanding s = new ScenPart_CrashLanding();
            s.def = DefDatabase<ScenPartDef>.GetNamedSilentFail("CLE_CrashLanding");
            s.designs = Rand.Chance(0.25f) && BlueprintShip.Active ? new List<string> { BlueprintShip.Token } : Designs(false);
            if (attacker)
                s.enemyDesigns = enemies;
            s.sliceFrames = whole ? new IntRange(1, 2) : new IntRange(1, 1);
            s.fragments = 0.6f;
            s.scrapRate = whole ? 0.8f : 0.5f;
            s.lifeboatChance = victim ? 0.2f : 0f;
            s.salvagerChance = battle ? 0.5f : 0.35f;
            s.fill = Rand.Range(0.4f, 1f);
            s.damage = Rand.Range(0.7f, 1f);
            s.crashReason = battle ? CrashReason.PowerFailure : Reason(w);

            bool hits = Rand.Chance(CrashLandingExpansionMod.Settings.hitChance);
            settlement = null;
            IntVec3 center = Center(map, hits);
            if (!s.FallLater(map, center, victim, battle, whole ? 99 : Rand.Chance(0.6f) ? Rand.RangeInclusive(1, 2) : Rand.RangeInclusive(3, 4), hits))
                return false;
            // Whoever won may come down for what's left of the loser.
            if (battle && victim && Rand.Chance(attacker ? 0.35f : 0.7f))
                GameComponent_CrashFollowUp.Schedule(map, Find.TickManager.TicksGame + Rand.RangeInclusive(2 * GenDate.TicksPerDay, 4 * GenDate.TicksPerDay), AttackerKind.Pirates, 0.8f);
            return true;
        }

        /// <summary>What the first letter says: what is falling, why, and where it's headed.</summary>
        public static string Story(ScenPart_CrashLanding s, string ship, string other, bool victim, bool battle, bool whole, bool hits)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            GameComponent_CrashBattle b = GameComponent_CrashBattle.Get;
            string text;
            if (battle)
            {
                string foe = b != null && b.aggressor != null ? b.aggressor.Name : "CLE_LaterSomeone".Translate().ToString();
                text = (!victim ? "CLE_Later_Attacker" : s.enemyDesigns.Count > 0 ? "CLE_Later_Battle" : "CLE_Later_Victim").Translate(ship, foe);
            }
            else
            {
                text = ("CLE_Later_" + s.crashReason).Translate(ship, other ?? "ship");
                if (s.crashReason == CrashReason.AnomalyOutbreak)
                    text += "\n\n" + ("CLE_Outbreak_" + w.Outbreak).Translate();
            }
            text += "\n\n" + (whole ? "CLE_LaterWhole" : "CLE_LaterPieces").Translate();
            text += " " + (hits ? "CLE_LaterHits" : "CLE_LaterMisses").Translate();
            if (victim)
                text += "\n\n" + "CLE_LaterSurvivors".Translate();
            return text;
        }

        // ---- Where ----

        /// <summary>While a later crash comes down clear of the colony: whether this cell is too near it.</summary>
        public static bool Spared(Map map, IntVec3 c)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.later == null || w.laterHits || map.uniqueID != w.laterMap || Find.TickManager.TicksGame > w.laterUntil)
                return false;
            return Settlement(map)[c];
        }

        /// <summary>The home area, everything built, and the fields and stockpiles, with a margin round them.</summary>
        static BoolGrid Settlement(Map map)
        {
            int now = Find.TickManager.TicksGame;
            if (settlement != null && settlementMap == map.uniqueID && now - settlementTick < 2500 && now >= settlementTick)
                return settlement;
            settlement = new BoolGrid(map);
            settlementMap = map.uniqueID;
            settlementTick = now;
            List<IntVec3> edge = new List<IntVec3>();
            foreach (IntVec3 c in map.areaManager.Home.ActiveCells)
                Mark(map, c, edge);
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
                foreach (IntVec3 c in b.OccupiedRect())
                    Mark(map, c, edge);
            foreach (Zone z in map.zoneManager.AllZones)
                foreach (IntVec3 c in z.Cells)
                    Mark(map, c, edge);
            for (int step = 0; step < Margin; step++)
            {
                List<IntVec3> next = new List<IntVec3>();
                foreach (IntVec3 c in edge)
                    for (int i = 0; i < 8; i++)
                        Mark(map, c + GenAdj.AdjacentCells[i], next);
                edge = next;
            }
            return settlement;
        }

        static void Mark(Map map, IntVec3 c, List<IntVec3> list)
        {
            if (!c.InBounds(map) || settlement[c])
                return;
            settlement[c] = true;
            list.Add(c);
        }

        /// <summary>
        /// What the ship falls towards: open ground well away from the colony, or, once in a long while, the colony.
        /// (Even then a piece only comes down between buildings, never through one.)
        /// </summary>
        static IntVec3 Center(Map map, bool hits)
        {
            List<IntVec3> built = new List<IntVec3>();
            foreach (Building b in map.listerBuildings.allBuildingsColonist)
                built.Add(b.Position);
            if (hits && built.Count > 0)
            {
                IntVec3 near;
                if (CellFinder.TryFindRandomCellNear(built.RandomElement(), map, 12, delegate (IntVec3 c) { return c.Standable(map) && !c.Fogged(map); }, out near))
                    return near;
            }
            BoolGrid colony = Settlement(map);
            IntVec3 best = IntVec3.Invalid;
            float bestScore = float.MinValue;
            int edge = Mathf.Min(25, map.Size.x / 5);
            for (int i = 0; i < 300; i++)
            {
                IntVec3 c = CellFinder.RandomNotEdgeCell(edge, map);
                RoofDef roof = c.GetRoof(map);
                if (!c.Standable(map) || c.Fogged(map) || colony[c] || (roof != null && roof.isThickRoof))
                    continue;
                float nearest = 60f;
                for (int k = 0; k < 40 && k < built.Count; k++)
                    nearest = Mathf.Min(nearest, c.DistanceTo(built.RandomElement()));
                // Any spot 60 tiles off will do; after that it's chance.
                float score = nearest + Rand.Range(0f, 25f);
                if (score > bestScore)
                {
                    bestScore = score;
                    best = c;
                }
            }
            return best.IsValid ? best : CellFinderLoose.RandomCellWith(delegate (IntVec3 c) { return c.Standable(map); }, map);
        }
    }
}
