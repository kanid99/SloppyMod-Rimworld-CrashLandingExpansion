using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The people who live through a later crash. They're strangers with lives of their own: they see to their
    /// wounds and keep by the wreck for a while, then make up their minds, families together. Some ask to join the
    /// colony (more of them if it took care of them), the rest walk away.
    /// </summary>
    public class GameComponent_Survivors : GameComponent
    {
        public class Survivor : IExposable
        {
            public Pawn pawn;
            /// <summary>Since when they've been on their feet (-1: they aren't), how long they take to decide, when
            /// they asked to join (-1: they haven't), and whether the colony put them to bed.</summary>
            public int up = -1, wait, asked = -1;
            public bool helped;

            public void ExposeData()
            {
                Scribe_References.Look(ref pawn, "pawn");
                Scribe_Values.Look(ref up, "up", -1);
                Scribe_Values.Look(ref wait, "wait", 0);
                Scribe_Values.Look(ref asked, "asked", -1);
                Scribe_Values.Look(ref helped, "helped", false);
            }
        }

        const int Answer = 2 * GenDate.TicksPerDay, Patience = 6 * GenDate.TicksPerDay;
        List<Survivor> people = new List<Survivor>();
        string ship;

        public GameComponent_Survivors(Game game)
        {
        }

        /// <summary>People off a ship that crashes now are their own; the opening crash's ask to join at once.</summary>
        public static bool Independent
        {
            get
            {
                GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
                return w != null && w.later != null;
            }
        }

        public static Faction Folk()
        {
            return Marines.Allies("CLE_Survivors", FactionRelationKind.Neutral);
        }

        public static void Track(List<Pawn> landed)
        {
            GameComponent_Survivors c = Current.Game.GetComponent<GameComponent_Survivors>();
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (c == null)
                return;
            c.ship = w != null ? w.shipLabel : null;
            foreach (Pawn p in landed)
            {
                if (p == null || p.Dead || p.Destroyed || p.Faction == Faction.OfPlayer || c.people.Exists(delegate (Survivor s) { return s.pawn == p; }))
                    continue;
                Survivor n = new Survivor();
                n.pawn = p;
                n.wait = Rand.RangeInclusive(GenDate.TicksPerDay / 3, GenDate.TicksPerDay);
                c.people.Add(n);
            }
        }

        static bool Gone(Survivor s)
        {
            Pawn p = s.pawn;
            return p == null || p.Dead || p.Destroyed || p.Faction == null || p.Faction == Faction.OfPlayer || p.IsPrisoner || p.IsSlave || p.MapHeld == null
                || p.HostileTo(Faction.OfPlayer);
        }

        /// <summary>On their feet, and not in the middle of anything that comes first.</summary>
        static bool Ready(Pawn p)
        {
            return p.Spawned && !p.Downed && !p.InMentalState && !(p.InBed() && HealthAIUtility.ShouldSeekMedicalRest(p));
        }

        public override void GameComponentTick()
        {
            if (people.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
                return;
            people.RemoveAll(Gone);
            int now = Find.TickManager.TicksGame;
            foreach (Survivor s in people)
            {
                Pawn p = s.pawn;
                Building_Bed bed = p.Spawned ? p.CurrentBed() : null;
                if (bed != null && bed.Faction == Faction.OfPlayer)
                    s.helped = true;
                if (!Ready(p))
                {
                    s.up = -1;
                    continue;
                }
                if (s.up < 0)
                    s.up = now;
                if (p.GetLord() != null)
                    continue;
                if (p.guest != null && p.guest.HostFaction == Faction.OfPlayer)
                    p.guest.SetGuestStatus(null);
                LordMaker.MakeNewLord(p.Faction, new LordJob_Survivors(p.Position), p.Map, new List<Pawn> { p });
            }
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.ours.Count == 0)
                Decide(now);
        }

        void Decide(int now)
        {
            List<Pawn> asking = new List<Pawn>(), leaving = new List<Pawn>();
            HashSet<Survivor> seen = new HashSet<Survivor>(), done = new HashSet<Survivor>();
            foreach (Survivor first in people)
            {
                if (seen.Contains(first))
                    continue;
                List<Survivor> family = Family(first, seen);
                // Asked, and nobody answered.
                if (family.Exists(delegate (Survivor s) { return s.asked >= 0; }))
                {
                    foreach (Survivor s in family)
                        if (s.asked >= 0 && now - s.asked > Answer && Ready(s.pawn))
                        {
                            leaving.Add(s.pawn);
                            done.Add(s);
                        }
                    continue;
                }
                List<Survivor> up = family.FindAll(delegate (Survivor s) { return s.up >= 0; });
                if (!up.Exists(delegate (Survivor s) { return now - s.up > s.wait; }))
                    continue;
                // Nobody leaves without their own, hurt or asleep, unless it goes on for days.
                if (up.Count < family.Count && !up.Exists(delegate (Survivor s) { return now - s.up > Patience; }))
                    continue;
                float chance = CrashLandingExpansionMod.Settings.joinChance;
                if (chance > 0f && family.Exists(delegate (Survivor s) { return s.helped; }))
                    chance = Mathf.Min(1f, chance + 0.3f);
                bool ask = Rand.Chance(chance);
                foreach (Survivor s in up)
                {
                    if (ask)
                    {
                        s.asked = now;
                        asking.Add(s.pawn);
                    }
                    else
                    {
                        leaving.Add(s.pawn);
                        done.Add(s);
                    }
                }
            }
            people.RemoveAll(delegate (Survivor s) { return done.Contains(s); });
            string name = ship.NullOrEmpty() ? "ship" : ship;
            if (leaving.Count > 0)
            {
                Messages.Message("CLE_SurvivorsLeave".Translate(leaving.Count, name), new LookTargets(leaving), MessageTypeDefOf.NeutralEvent);
                foreach (Pawn p in leaving)
                    Letter_LifeboatJoin.SetOff(p);
                // Too late to answer them now.
                foreach (Letter l in new List<Letter>(Find.LetterStack.LettersListForReading))
                {
                    Letter_LifeboatJoin question = l as Letter_LifeboatJoin;
                    if (question != null && question.people.Count > 0 && question.people.TrueForAll(delegate (Pawn p) { return leaving.Contains(p); }))
                        Find.LetterStack.RemoveLetter(question);
                }
            }
            if (asking.Count > 0)
            {
                Letter_LifeboatJoin letter = new Letter_LifeboatJoin(asking, asking[0].Map);
                letter.Label = "CLE_SurvivorsJoinLabel".Translate();
                letter.Text = "CLE_SurvivorsAsk".Translate(asking.Count, name);
                Find.LetterStack.ReceiveLetter(letter);
            }
        }

        List<Survivor> Family(Survivor first, HashSet<Survivor> seen)
        {
            List<Survivor> family = new List<Survivor> { first };
            seen.Add(first);
            for (int i = 0; i < family.Count; i++)
                foreach (Survivor s in people)
                    if (!seen.Contains(s) && Related(family[i].pawn, s.pawn))
                    {
                        seen.Add(s);
                        family.Add(s);
                    }
            return family;
        }

        static bool Related(Pawn a, Pawn b)
        {
            if (a.relations == null || b.relations == null)
                return false;
            foreach (DirectPawnRelation r in a.relations.DirectRelations)
                if (r.otherPawn == b && (r.def.familyByBloodRelation || r.def == PawnRelationDefOf.Spouse || r.def == PawnRelationDefOf.Parent))
                    return true;
            foreach (DirectPawnRelation r in b.relations.DirectRelations)
                if (r.otherPawn == a && (r.def.familyByBloodRelation || r.def == PawnRelationDefOf.Spouse || r.def == PawnRelationDefOf.Parent))
                    return true;
            return false;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref people, "people", LookMode.Deep);
            Scribe_Values.Look(ref ship, "ship");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (people == null)
                    people = new List<Survivor>();
                people.RemoveAll(delegate (Survivor s) { return s == null || s.pawn == null; });
            }
        }
    }

    /// <summary>Keep by the wreck: see to wounds, eat what they have, and fight only if armed and it comes close.</summary>
    public class LordJob_Survivors : LordJob
    {
        IntVec3 spot;

        public LordJob_Survivors()
        {
        }

        public LordJob_Survivors(IntVec3 spot)
        {
            this.spot = spot;
        }

        public override bool AddFleeToil
        {
            get { return false; }
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil stay = new LordToil_MarinesHunt(spot, "CLE_StayByWreck");
            graph.AddToil(stay);
            graph.StartingToil = stay;
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref spot, "spot");
        }
    }

    public class JobGiver_ArmedFight : JobGiver_AIFightEnemies
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            return pawn.equipment != null && pawn.equipment.Primary != null ? base.TryGiveJob(pawn) : null;
        }
    }
}
