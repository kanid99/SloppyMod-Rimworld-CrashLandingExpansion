using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// How the starting crash came about, for the parts still falling: Shot Down's battle (the aggressor, its ship,
    /// the damage both ships took) and the Colony Ship's sturdier hull. Kept in the save; applies only to the
    /// starting map, and only for the first days, so later crashes are ordinary.
    /// </summary>
    public class GameComponent_CrashBattle : GameComponent
    {
        public Faction aggressor;
        public ShipKind aggressorKind = ShipKind.Random;
        public int mapId = -1;
        public int untilTick;
        public bool battle;
        public float wallFactor = 1f;

        public GameComponent_CrashBattle(Game game)
        {
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref aggressor, "aggressor");
            Scribe_Values.Look(ref aggressorKind, "aggressorKind", ShipKind.Random);
            Scribe_Values.Look(ref mapId, "mapId", -1);
            Scribe_Values.Look(ref untilTick, "untilTick", 0);
            Scribe_Values.Look(ref battle, "battle", false);
            Scribe_Values.Look(ref wallFactor, "wallFactor", 1f);
        }

        public static GameComponent_CrashBattle Get
        {
            get { return Verse.Current.Game != null ? Verse.Current.Game.GetComponent<GameComponent_CrashBattle>() : null; }
        }

        /// <summary>The state for parts landing on this map now, or null when the start is over (or was ordinary).</summary>
        public static GameComponent_CrashBattle For(Map map)
        {
            GameComponent_CrashBattle c = Get;
            if (c == null || map == null || c.mapId != map.uniqueID || Find.TickManager.TicksGame > c.untilTick)
                return null;
            return c;
        }

        /// <summary>Shot Down: picks who shot the ship down, and what they were flying.</summary>
        public static void StartBattle(Map map, ShipKind ours)
        {
            GameComponent_CrashBattle c = Get;
            if (c == null)
                return;
            c.mapId = map.uniqueID;
            c.untilTick = Find.TickManager.TicksGame + 2 * GenDate.TicksPerDay;
            c.battle = true;
            c.wallFactor = 1.6f;
            c.aggressor = HumanEnemy();
            // Both ship styles about: the two sides flew different kinds of ship.
            c.aggressorKind = ShipStyle.SosAvailable && ModsConfig.OdysseyActive
                ? (ours == ShipKind.SaveOurShip ? ShipKind.Gravship : ShipKind.SaveOurShip)
                : ours;
        }

        /// <summary>An ordinary crash: whatever battle came before has nothing to do with it.</summary>
        public static void Over()
        {
            GameComponent_CrashBattle c = Get;
            if (c == null)
                return;
            c.untilTick = 0;
            c.battle = false;
            c.wallFactor = 1f;
        }

        /// <summary>Colony Ship: built to carry settlers, the hull holds together better than most.</summary>
        public static void StartSturdy(Map map, float wallFactor)
        {
            GameComponent_CrashBattle c = Get;
            if (c == null)
                return;
            c.mapId = map.uniqueID;
            c.untilTick = Find.TickManager.TicksGame + 2 * GenDate.TicksPerDay;
            c.battle = false;
            c.wallFactor = wallFactor;
        }

        public static Faction HumanEnemy()
        {
            List<Faction> enemies = new List<Faction>();
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.IsPlayer || f.defeated || f.Hidden || !f.def.humanlikeFaction || !f.HostileTo(Faction.OfPlayer))
                    continue;
                if (f.def.techLevel < TechLevel.Industrial)
                    continue;   // nobody shoots down a starship from horseback
                enemies.Add(f);
            }
            Faction pick;
            return enemies.TryRandomElement(out pick) ? pick : null;
        }

        /// <summary>The aggressor, if it is still about and still hostile.</summary>
        public Faction LiveAggressor
        {
            get
            {
                return aggressor != null && !aggressor.defeated && aggressor.HostileTo(Faction.OfPlayer) ? aggressor : null;
            }
        }
    }

    /// <summary>The people aboard the aggressor's ship: armed, and some still fighting.</summary>
    public static class HostileCrew
    {
        /// <summary>
        /// The aggressor's wreck is theirs: its doors (airlocks included) open for its crew, so they come out
        /// through them instead of hacking through their own hull. Yours have to force them.
        /// </summary>
        public static void ClaimDoors(Map map, IEnumerable<IntVec3> cells, Faction faction)
        {
            if (faction == null)
                return;
            HashSet<Thing> done = new HashSet<Thing>();
            foreach (IntVec3 c in cells)
            {
                if (!c.InBounds(map))
                    continue;
                Building_Door d = c.GetEdifice(map) as Building_Door;
                if (d != null && !done.Contains(d) && d.Faction != faction && d.Faction != Faction.OfPlayer)
                {
                    done.Add(d);
                    d.SetFaction(faction);
                }
            }
        }

        public static void Land(Map map, List<IntVec3> floor, List<Thing> lookAt, Faction faction, int count)
        {
            if (faction == null || floor.Count == 0 || count < 1)
                return;
            List<PawnKindDef> kinds = new List<PawnKindDef>();
            foreach (PawnKindDef k in DefDatabase<PawnKindDef>.AllDefsListForReading)
            {
                if (k.defaultFactionDef == faction.def && k.isFighter && k.RaceProps != null && k.RaceProps.Humanlike
                    && k.combatPower >= 40f && k.combatPower <= 160f)
                    kinds.Add(k);
            }
            List<Pawn> fighting = new List<Pawn>();
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < count; i++)
            {
                PawnKindDef kind = kinds.Count > 0 ? kinds.RandomElement() : faction.RandomPawnKind();
                if (kind == null)
                    break;
                Pawn p;
                try
                {
                    p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, faction));
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate the aggressor's crew: " + e.Message);
                    break;
                }
                IntVec3 at = floor.RandomElement();
                float roll = Rand.Value;
                if (roll < 0.35f)
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                if (roll < 0.65f)
                    HealthUtility.DamageUntilDowned(p, true);
                else
                    CrewMaker.Hurt(p, Rand.RangeInclusive(0, 2), 5);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                if (!p.Downed)
                    fighting.Add(p);
                lookAt.Insert(0, p);
            }
            if (fighting.Count > 0)
                LordMaker.MakeNewLord(faction, new LordJob_AssaultColony(faction, true, false), map, fighting);
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);
        }

        /// <summary>A casualty of the battle from the other side, lying where it fell.</summary>
        public static void Casualty(Map map, List<IntVec3> floor, Faction side)
        {
            if (floor.Count == 0)
                return;
            Pawn p;
            try
            {
                if (side != null)
                {
                    PawnKindDef kind = side.RandomPawnKind();
                    if (kind == null)
                        return;
                    p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(kind, side));
                }
                else
                {
                    p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee, null));
                }
            }
            catch (Exception)
            {
                return;
            }
            CrewMaker.SpawnDead(p, floor.RandomElement(), map, new List<Thing>());
        }
    }
}
