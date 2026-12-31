using System.Collections.Generic;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// A marine who goes down either dies of it or is saved. Left lying for a day, they die. Brought to one of the colony's
    /// beds, they're its patient: their comrades don't wait for them, and once back on their feet they join the colony.
    /// </summary>
    public class GameComponent_FallenMarines : GameComponent
    {
        public class Marine : IExposable
        {
            public Pawn pawn;
            /// <summary>Since when they've been down (-1: they aren't).</summary>
            public int down = -1;
            /// <summary>The colony has taken them in.</summary>
            public bool rescued;

            public void ExposeData()
            {
                Scribe_References.Look(ref pawn, "pawn");
                Scribe_Values.Look(ref down, "down", -1);
                Scribe_Values.Look(ref rescued, "rescued", false);
            }
        }

        const int Lasts = GenDate.TicksPerDay;
        List<Marine> marines = new List<Marine>();

        public GameComponent_FallenMarines(Game game)
        {
        }

        static GameComponent_FallenMarines Get
        {
            get { return Current.Game != null ? Current.Game.GetComponent<GameComponent_FallenMarines>() : null; }
        }

        public static void Track(List<Pawn> squad)
        {
            GameComponent_FallenMarines c = Get;
            if (c == null)
                return;
            foreach (Pawn p in squad)
            {
                if (p == null || p.Dead || p.Destroyed || p.Faction == Faction.OfPlayer || c.marines.Exists(delegate (Marine m) { return m.pawn == p; }))
                    continue;
                Marine n = new Marine();
                n.pawn = p;
                c.marines.Add(n);
                // Otherwise the game kills most strangers the moment they go down, and there'd be nobody to rescue.
                p.health.overrideDeathOnDownedChance = 0.25f;
            }
        }

        /// <summary>In the colony's care, and not one of its own yet.</summary>
        public static bool Patient(Pawn p)
        {
            GameComponent_FallenMarines c = Get;
            if (c == null || p == null || p.Faction == Faction.OfPlayer)
                return false;
            foreach (Marine m in c.marines)
                if (m.pawn == p)
                    return m.rescued || (p.Downed && InOurBed(p));
            return false;
        }

        static bool InOurBed(Pawn p)
        {
            Building_Bed bed = p.Spawned ? p.CurrentBed() : null;
            return bed != null && bed.Faction == Faction.OfPlayer;
        }

        public override void GameComponentTick()
        {
            if (marines.Count == 0 || Find.TickManager.TicksGame % 250 != 0)
                return;
            int now = Find.TickManager.TicksGame;
            marines.RemoveAll(delegate (Marine m)
            {
                return m.pawn == null || m.pawn.Dead || m.pawn.Destroyed || m.pawn.Faction == Faction.OfPlayer || m.pawn.IsPrisoner || m.pawn.IsSlave;
            });
            foreach (Marine m in new List<Marine>(marines))
            {
                Pawn p = m.pawn;
                // Between a comrade's craft and the sky, or on somebody's shoulder.
                if (!p.Spawned)
                    continue;
                if (p.Downed)
                {
                    if (InOurBed(p))
                        m.rescued = true;
                    if (m.down < 0)
                        m.down = now;
                    if (!m.rescued && now - m.down > Lasts)
                    {
                        Messages.Message("CLE_MarineDied".Translate(p.LabelShort), new TargetInfo(p.Position, p.Map), MessageTypeDefOf.NegativeEvent);
                        p.Kill(null);
                    }
                    continue;
                }
                m.down = -1;
                if (!m.rescued || p.InMentalState)
                    continue;
                marines.Remove(m);
                p.SetFaction(Faction.OfPlayer);
                Find.LetterStack.ReceiveLetter("CLE_MarineJoinsLabel".Translate(p.LabelShort), "CLE_MarineJoinsText".Translate(p.Name.ToStringFull), LetterDefOf.PositiveEvent, p);
            }
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref marines, "marines", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (marines == null)
                    marines = new List<Marine>();
                marines.RemoveAll(delegate (Marine m) { return m == null || m.pawn == null; });
            }
        }
    }
}
