using System.Collections.Generic;
using System.Text;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The computer that brought the ship down, still running in the wreck of its bridge, and with it the machines
    /// it set on the crew. It is burning itself out: some hours after the crash it fails in a burst of EMP, which
    /// shuts its machines down and lets go of the doors. Wrecking it sooner does the same.
    /// </summary>
    public class Building_MadComputer : Building
    {
        public override string GetInspectString()
        {
            StringBuilder s = new StringBuilder(base.GetInspectString());
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w != null && !w.aiDead && w.aiFailTick > 0)
            {
                if (s.Length > 0)
                    s.AppendLine();
                int left = Mathf.Max(0, w.aiFailTick - Find.TickManager.TicksGame);
                s.Append("CLE_ComputerInspect".Translate(left.ToStringTicksToPeriod()));
            }
            return s.ToString();
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Spawned ? Map : null;
            IntVec3 at = Position;
            base.Destroy(mode);
            if (map != null && mode != DestroyMode.Vanish)
            {
                RogueAI.Fail(map, at);
                MadComputerMystery.DropCore(map, at);
            }
        }
    }

    public static class RogueAI
    {
        const float BurstRadius = 14.9f;

        /// <summary>A piece has landed. The first one is the colonists' own: nothing hunts them there.</summary>
        public static void Landed(Map map, CellRect area, List<Building> buildings)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            Faction mechs = Faction.OfMechanoids;
            if (w == null || w.aiDead || mechs == null)
                return;   // its computer is dead already: the doors are open, the machines off
            bool first = w.aiFailTick < 0;
            if (first)
                w.aiFailTick = Find.TickManager.TicksGame + Mathf.RoundToInt(Rand.Range(10f, 16f) * GenDate.TicksPerHour);
            foreach (Building b in buildings)
                if (!b.Destroyed && b is Building_Door && Rand.Chance(0.6f))
                    b.SetFaction(mechs);
            if (!w.aiPlaced && map.IsPlayerHome)
                PlaceComputer(w, map, area, buildings, mechs);
            if (!first && Rand.Chance(0.45f))
                w.aiMechs.AddRange(CrashReasons.SecurityMechs(map, area, mechs, Rand.RangeInclusive(1, 2)));
        }

        /// <summary>In the bridge, or in the last piece to land if none of them has one.</summary>
        static void PlaceComputer(GameComponent_ShipWreck w, Map map, CellRect area, List<Building> buildings, Faction mechs)
        {
            Building seat = buildings.Find(delegate (Building b) { return !b.Destroyed && CrashReasons.IsPilotSeat(b.def); });
            if (seat == null && (w.ours.Count > 1 || w.ours.Exists(CrewManifest.HasBridge)))
                return;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MadComputer");
            if (def == null)
                return;
            IntVec3 near = seat != null ? seat.Position : area.CenterCell;
            IntVec3 best = IntVec3.Invalid;
            float bestDist = float.MaxValue;
            foreach (IntVec3 c in area)
            {
                float d = c.DistanceToSquared(near);
                if (d < bestDist && Fits(map, c, def))
                {
                    bestDist = d;
                    best = c;
                }
            }
            if (!best.IsValid)
                return;
            Thing computer = ThingMaker.MakeThing(def);
            computer.SetFaction(mechs);
            GenSpawn.Spawn(computer, best, map, Rot4.North);
            w.aiPlaced = true;
            Find.LetterStack.ReceiveLetter("CLE_ComputerLabel".Translate(), "CLE_ComputerText".Translate(
                Mathf.Max(0, w.aiFailTick - Find.TickManager.TicksGame).ToStringTicksToPeriod()), LetterDefOf.ThreatSmall, new LookTargets(computer));
        }

        /// <summary>Clear deck, with no door beside it and room to get round it.</summary>
        static bool Fits(Map map, IntVec3 at, ThingDef def)
        {
            CellRect rect = GenAdj.OccupiedRect(at, Rot4.North, def.size);
            foreach (IntVec3 c in rect)
                if (!c.InBounds(map) || !SectionHull.IsDeck(map, c) || !c.Standable(map) || c.GetEdifice(map) != null || c.GetFirstPawn(map) != null || c.GetFirstItem(map) != null)
                    return false;
            int blocked = 0;
            foreach (IntVec3 c in rect.ExpandedBy(1).EdgeCells)
            {
                Building b = c.InBounds(map) ? c.GetEdifice(map) : null;
                if (b is Building_Door)
                    return false;
                if (!c.InBounds(map) || !c.Standable(map))
                    blocked++;
            }
            return blocked <= 7;
        }

        /// <summary>From the game component, every tick.</summary>
        public static void Tick(GameComponent_ShipWreck w)
        {
            if (w.aiFailTick < 0 || w.aiDead || Find.TickManager.TicksGame < w.aiFailTick)
                return;
            foreach (Map map in Find.Maps)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MadComputer");
                List<Thing> found = def != null ? map.listerThings.ThingsOfDef(def) : null;
                if (found != null && found.Count > 0)
                {
                    found[0].Destroy(DestroyMode.KillFinalize);   // which calls Fail
                    return;
                }
            }
            Fail(null, IntVec3.Invalid);
        }

        /// <summary>The computer is gone: a burst of EMP where it stood, its machines dead, its doors let go.</summary>
        public static void Fail(Map map, IntVec3 at)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.aiDead)
                return;
            w.aiDead = true;
            if (map != null)
                GenExplosion.DoExplosion(at, map, BurstRadius, DamageDefOf.EMP, null);
            List<Pawn> mechs = new List<Pawn>(w.aiMechs);
            w.aiMechs.Clear();
            int off = 0;
            foreach (Pawn p in mechs)
            {
                if (p == null || p.Dead || p.Destroyed || p.Faction != Faction.OfMechanoids)
                    continue;
                if (p.Spawned)
                    FleckMaker.ThrowMicroSparks(p.DrawPos, p.Map);
                p.Kill(null);
                off++;
            }
            foreach (Map m in Find.Maps)
            {
                List<Building> doors = new List<Building>();
                foreach (Thing t in m.listerThings.ThingsInGroup(ThingRequestGroup.BuildingArtificial))
                    if (t is Building_Door && t.Faction != null && t.Faction == Faction.OfMechanoids)
                        doors.Add((Building)t);
                foreach (Building d in doors)
                    d.SetFaction(null);
            }
            string text = map != null ? "CLE_ComputerDeadText".Translate(off) : "CLE_ComputerLostText".Translate(off);
            Find.LetterStack.ReceiveLetter("CLE_ComputerDeadLabel".Translate(), text, LetterDefOf.PositiveEvent, map != null ? new LookTargets(new TargetInfo(at, map)) : null);
        }
    }
}
