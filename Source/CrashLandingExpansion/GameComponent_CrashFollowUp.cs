using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Shot Down: whoever shot the ship down comes to pick over the wreck a few days after the crash. Kept in the
    /// save; fires the game's own raid at the chosen time, strengthened a little.
    /// </summary>
    public class GameComponent_CrashFollowUp : GameComponent
    {
        public class Pending : IExposable
        {
            public int tick;
            public int mapId;
            public AttackerKind attacker;
            public float strength = 1f;

            public void ExposeData()
            {
                Scribe_Values.Look(ref tick, "tick", 0);
                Scribe_Values.Look(ref mapId, "mapId", -1);
                Scribe_Values.Look(ref attacker, "attacker", AttackerKind.Either);
                Scribe_Values.Look(ref strength, "strength", 1f);
            }
        }

        List<Pending> pending = new List<Pending>();

        public GameComponent_CrashFollowUp(Game game)
        {
        }

        public static void Schedule(Map map, int tick, AttackerKind attacker, float strength)
        {
            GameComponent_CrashFollowUp comp = Current.Game.GetComponent<GameComponent_CrashFollowUp>();
            if (comp == null)
                return;
            Pending p = new Pending();
            p.tick = tick;
            p.mapId = map.uniqueID;
            p.attacker = attacker;
            p.strength = strength;
            comp.pending.Add(p);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref pending, "pending", LookMode.Deep);
            if (pending == null)
                pending = new List<Pending>();
        }

        public override void GameComponentTick()
        {
            if (pending.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
                return;
            int now = Find.TickManager.TicksGame;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                if (pending[i].tick > now)
                    continue;
                Pending p = pending[i];
                pending.RemoveAt(i);
                Fire(p);
            }
        }

        static void Fire(Pending p)
        {
            Map map = Find.Maps.Find(delegate (Map m) { return m.uniqueID == p.mapId; }) ?? Find.AnyPlayerHomeMap;
            if (map == null)
                return;
            // Whoever shot the ship down, if the crash had a battle and they're still about.
            GameComponent_CrashBattle battle = GameComponent_CrashBattle.Get;
            Faction faction = p.attacker != AttackerKind.Mechanoids && battle != null ? battle.LiveAggressor : null;
            if (faction == null)
                faction = PickFaction(p.attacker);
            if (faction == null)
            {
                Log.Message("[Crash Landing Expansion] Nobody left to come for the wreck; the follow-up attack is skipped.");
                return;
            }
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.faction = faction;
            parms.forced = true;
            parms.points = Mathf.Max(parms.points * p.strength, 250f * p.strength);
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.raidArrivalMode = faction == Faction.OfMechanoids ? PawnsArrivalModeDefOf.EdgeDrop : PawnsArrivalModeDefOf.EdgeWalkIn;
            if (!IncidentDefOf.RaidEnemy.Worker.TryExecute(parms))
                Log.Warning("[Crash Landing Expansion] The follow-up attack on the wreck couldn't start.");
        }

        static Faction PickFaction(AttackerKind kind)
        {
            List<Faction> pirates = new List<Faction>();
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f.IsPlayer || f.defeated || f.Hidden || !f.def.humanlikeFaction || !f.HostileTo(Faction.OfPlayer))
                    continue;
                pirates.Add(f);
            }
            Faction pirate;
            pirates.TryRandomElement(out pirate);
            Faction mechs = Faction.OfMechanoids;
            if (mechs != null && mechs.defeated)
                mechs = null;
            if (kind == AttackerKind.Pirates)
                return pirate ?? mechs;
            if (kind == AttackerKind.Mechanoids)
                return mechs ?? pirate;
            if (pirate != null && mechs != null)
                return Rand.Bool ? pirate : mechs;
            return pirate ?? mechs;
        }
    }
}
