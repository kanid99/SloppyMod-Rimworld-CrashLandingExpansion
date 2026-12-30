using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>Why the ship came down (Shot Down has its own scenario).</summary>
    public enum CrashReason { Random, PowerFailure, Collision, Asteroid, Emp, RogueAI, DeadPilot, TemporalAnomaly, AnomalyOutbreak }

    /// <summary>What got loose aboard, in an anomaly outbreak: one of these for the whole crash.</summary>
    public enum OutbreakKind { None, Shamblers, Metalhorror, Sightstealers, Gorehulks, Fleshbeasts }

    /// <summary>
    /// What each reason leaves in the wreckage, applied to every piece as it lands: a second ship's pieces after a
    /// collision, rock and worse damage after an asteroid strike, burnt-out machines after an EMP, locked doors and
    /// security machines after the computer turned on the crew, the pilot dead behind a locked door.
    /// </summary>
    public static class CrashReasons
    {
        static readonly CrashReason[] AllPicks = { CrashReason.PowerFailure, CrashReason.Collision, CrashReason.Asteroid, CrashReason.Emp, CrashReason.RogueAI, CrashReason.DeadPilot, CrashReason.TemporalAnomaly, CrashReason.AnomalyOutbreak };

        /// <summary>Whether a reason can happen with the DLCs active (an outbreak needs Anomaly).</summary>
        public static bool Available(CrashReason r)
        {
            return r != CrashReason.AnomalyOutbreak || ModsConfig.AnomalyActive;
        }

        /// <summary>The reasons a random crash can have.</summary>
        public static List<CrashReason> Picks
        {
            get
            {
                List<CrashReason> list = new List<CrashReason>();
                foreach (CrashReason r in AllPicks)
                    if (Available(r))
                        list.Add(r);
                return list;
            }
        }

        public static CrashReason Current
        {
            get
            {
                GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
                return w != null ? w.reason : CrashReason.PowerFailure;
            }
        }

        static readonly HashSet<string> PilotSeats = new HashSet<string> { "PilotConsole", "ShipPilotSeatMini", "CLE_ShipDeadPilotSeat", "VGE_PilotCockpit", "VGE_PilotBridge" };

        /// <summary>Of the machines an EMP hits, how many were shielded and still work.</summary>
        const float ShieldedChance = 0.12f;

        public static bool IsPilotSeat(ThingDef def)
        {
            return def != null && PilotSeats.Contains(def.defName);
        }

        public static bool IsPilotSeat(string defName)
        {
            return defName != null && PilotSeats.Contains(defName);
        }

        /// <summary>Call before a piece is put down: everything made after has this id or a later one, so
        /// <see cref="Apply"/> can tell the wreck from what stood there already, whoever owns either.</summary>
        public static int Mark(Map map)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w != null && w.reason == CrashReason.AnomalyOutbreak)
                w.OutbreakLanding(map);
            return Find.UniqueIDsManager.GetNextThingID();
        }

        /// <summary>The reason's mark on a piece of the ship that has just landed on <paramref name="area"/>.</summary>
        /// <param name="guarded">Big enough to have had guards aboard (a torn-off stretch of hull isn't).</param>
        public static void Apply(Map map, CellRect area, int firstNew, bool guarded = true)
        {
            CrashReason reason = Current;
            if (reason == CrashReason.PowerFailure || reason == CrashReason.Random)
                return;
            area = area.ClipInsideMap(map);
            List<Building> buildings = new List<Building>();
            HashSet<Thing> seen = new HashSet<Thing>();
            foreach (IntVec3 c in area)
            {
                foreach (Thing t in c.GetThingList(map))
                {
                    Building b = t as Building;
                    if (b != null && b.thingIDNumber >= firstNew && !seen.Contains(b))
                    {
                        seen.Add(b);
                        buildings.Add(b);
                    }
                }
            }
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            switch (reason)
            {
                case CrashReason.Collision:
                case CrashReason.Asteroid:
                    // Holed by the impact: more of the hull gone, and (asteroid) rock through it.
                    foreach (Building b in buildings)
                    {
                        if (b.Destroyed || !SectionHull.IsHull(b) || !Rand.Chance(CrashSettings.Chance(reason == CrashReason.Asteroid ? 0.14f : 0.1f)))
                            continue;
                        IntVec3 at = b.Position;
                        b.Destroy(DestroyMode.Vanish);
                        if (slag != null && Rand.Chance(0.4f) && at.Standable(map))
                            GenSpawn.Spawn(ThingMaker.MakeThing(slag), at, map);
                    }
                    if (reason == CrashReason.Asteroid)
                    {
                        ThingDef rock = RockChunk(map);
                        for (int i = 0; i < Rand.RangeInclusive(3, 7) && rock != null; i++)
                        {
                            IntVec3 at = area.RandomCell;
                            if (at.Standable(map) && at.GetEdifice(map) == null)
                                GenSpawn.Spawn(ThingMaker.MakeThing(rock), at, map);
                        }
                    }
                    break;
                case CrashReason.Emp:
                    // Every circuit fried: nearly anything that ran on power is burnt out for good (scorched, half
                    // wrecked, never to be powered again), batteries flat, and nothing burning.
                    ThingDef ash = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Ash");
                    foreach (Building b in buildings)
                    {
                        if (b.Destroyed)
                            continue;
                        CompPower power = b.TryGetComp<CompPower>();
                        CompPowerBattery bat = b.TryGetComp<CompPowerBattery>();
                        if (bat != null && bat.StoredEnergy > 0f)
                            bat.DrawPower(bat.StoredEnergy);
                        // Bare cable has nothing in it to burn, and the caskets run on their own cells.
                        if (power == null || power is CompPowerTransmitter || b is Building_Casket)
                            continue;
                        // Now and then something was shielded well enough to come through.
                        if (Rand.Chance(ShieldedChance))
                            continue;
                        CompBreakdownable br = b.TryGetComp<CompBreakdownable>();
                        if (br != null && !br.BrokenDown)
                            br.DoBreakdown();
                        if (b.def.useHitPoints)
                            b.HitPoints = Mathf.Max(1, Mathf.Min(b.HitPoints, Mathf.RoundToInt(b.MaxHitPoints * Mathf.Lerp(1f, Rand.Range(0.25f, 0.6f), CrashSettings.Damage))));
                        if (ash != null)
                            FilthMaker.TryMakeFilth(b.OccupiedRect().RandomCell, map, ash, Rand.RangeInclusive(1, 2));
                        FleckMaker.ThrowMicroSparks(b.TrueCenter(), map);
                        BurntOut.Burn(b);
                    }
                    foreach (IntVec3 c in area)
                    {
                        List<Thing> things = c.GetThingList(map);
                        for (int i = things.Count - 1; i >= 0; i--)
                            if (things[i] is Fire)
                                things[i].Destroy(DestroyMode.Vanish);
                    }
                    break;
                case CrashReason.RogueAI:
                    // The computer sealed the ship against its crew and set its security machines on them.
                    RogueAI.Landed(map, area, buildings);
                    break;
                case CrashReason.DeadPilot:
                    DeadPilot(map, buildings);
                    break;
                case CrashReason.AnomalyOutbreak:
                    if (guarded)
                        ShipGuards.Land(map, area);
                    Outbreak(map, area);
                    break;
            }
        }

        static ThingDef RockChunk(Map map)
        {
            string[] names = { "ChunkGranite", "ChunkSlate", "ChunkLimestone", "ChunkMarble", "ChunkSandstone" };
            List<ThingDef> found = new List<ThingDef>();
            foreach (string n in names)
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                if (d != null)
                    found.Add(d);
            }
            return found.Count > 0 ? found.RandomElement() : null;
        }

        /// <summary>
        /// Whatever got loose aboard: one kind of thing for the whole crash, in the first piece for certain and in
        /// most of the others. (A metalhorror hides in the living instead: see CrewMaker.)
        /// </summary>
        static void Outbreak(Map map, CellRect area)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (!ModsConfig.AnomalyActive || w == null)
                return;
            OutbreakKind kind = w.Outbreak;
            Faction entities = Faction.OfEntities;
            if (kind == OutbreakKind.Metalhorror || entities == null)
                return;
            bool first = !w.outbreakSeen;
            if (kind == OutbreakKind.Shamblers)
            {
                // The ship's own dead, getting up again.
                int raised = 0;
                List<Corpse> corpses = new List<Corpse>();
                foreach (IntVec3 c in area)
                    foreach (Thing t in c.GetThingList(map))
                    {
                        Corpse body = t as Corpse;
                        if (body != null && body.InnerPawn != null && body.InnerPawn.RaceProps.Humanlike)
                            corpses.Add(body);
                    }
                foreach (Corpse body in corpses)
                {
                    if (!Rand.Chance(0.6f))
                        continue;
                    try
                    {
                        if (MutantUtility.CanResurrectAsShambler(body, true))
                        {
                            MutantUtility.ResurrectAsShambler(body.InnerPawn, -1, entities);
                            raised++;
                        }
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[Crash Landing Expansion] Couldn't raise a shambler: " + e.Message);
                    }
                }
                if (raised == 0 && (first || Rand.Chance(OutbreakChance)))
                    raised = Guards(map, area, entities, new[] { "ShamblerSwarmer" }, Rand.RangeInclusive(1, 2)).Count;
                if (raised > 0)
                    w.outbreakSeen = true;
                return;
            }
            if (!first && !Rand.Chance(OutbreakChance))
                return;
            string[] kinds = kind == OutbreakKind.Sightstealers ? new[] { "Sightstealer" }
                : kind == OutbreakKind.Gorehulks ? new[] { "Gorehulk" }
                : new[] { "Fingerspike", "Fingerspike", "Toughspike", "Trispike", "Bulbfreak" };
            if (Guards(map, area, entities, kinds, Rand.RangeInclusive(1, 2)).Count > 0)
                w.outbreakSeen = true;
        }

        /// <summary>How many of the pieces after the first have the outbreak in them.</summary>
        const float OutbreakChance = 0.6f;

        public static List<Pawn> SecurityMechs(Map map, CellRect area, Faction mechs, int count)
        {
            // Mostly light ones: this is a ship's security, not an army.
            return Guards(map, area, mechs, new[] { "Mech_Militor", "Mech_Militor", "Mech_Militor", "Mech_Scyther", "Mech_Lancer", "Mech_Pikeman" }, count);
        }

        /// <summary>A few hostile things holding a piece of the wreck.</summary>
        static List<Pawn> Guards(Map map, CellRect area, Faction faction, string[] kinds, int count)
        {
            List<PawnKindDef> found = new List<PawnKindDef>();
            foreach (string k in kinds)
            {
                PawnKindDef d = DefDatabase<PawnKindDef>.GetNamedSilentFail(k);
                if (d != null)
                    found.Add(d);
            }
            List<Pawn> pawns = new List<Pawn>();
            if (found.Count == 0)
                return pawns;
            Faction mechs = faction;
            for (int i = 0; i < count; i++)
            {
                IntVec3 at;
                if (!CellFinder.TryFindRandomCellInsideWith(area, delegate (IntVec3 c) { return c.Standable(map) && !c.Fogged(map); }, out at))
                    break;
                Pawn p;
                try
                {
                    p = PawnGenerator.GeneratePawn(new PawnGenerationRequest(found.RandomElement(), mechs));
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate a guard for the wreck: " + e.Message);
                    break;
                }
                GenSpawn.Spawn(p, at, map);
                pawns.Add(p);
            }
            if (pawns.Count > 0)
                LordMaker.MakeNewLord(mechs, new LordJob_DefendPoint(area.CenterCell, 8f, null, false, true), map, pawns);
            return pawns;
        }

        /// <summary>The pilot, dead at the controls, behind doors locked from the inside: once, at the bridge.</summary>
        static void DeadPilot(Map map, List<Building> buildings)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.pilotFound)
                return;
            Building seat = null;
            foreach (Building b in buildings)
            {
                if (!b.Destroyed && PilotSeats.Contains(b.def.defName))
                {
                    seat = b;
                    break;
                }
            }
            if (seat == null)
                return;
            w.pilotFound = true;
            IntVec3 at = seat.InteractionCell.IsValid && seat.InteractionCell.InBounds(map) ? seat.InteractionCell : seat.Position;
            Pawn pilot;
            try
            {
                pilot = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.SpaceRefugee, null));
            }
            catch (Exception)
            {
                return;
            }
            List<Thing> bodies = new List<Thing>();
            CrewMaker.SpawnDead(pilot, at, map, bodies);
            // Locked in: the cockpit's doors won't open for anyone. Your colonists will have to force them.
            Faction locked = Faction.OfAncientsHostile ?? Faction.OfMechanoids;
            if (locked == null)
                return;
            foreach (Building b in buildings)
                if (!b.Destroyed && b is Building_Door && b.Position.InHorDistOf(seat.Position, 9f))
                    b.SetFaction(locked);
        }

        /// <summary>A meteorite of rock from the asteroid that hit the ship, as part of the falling scrap.</summary>
        public static void DropRock(Map map, List<Pawn> ours)
        {
            ThingDef faller = ThingDefOf.MeteoriteIncoming;
            if (faller == null)
                return;
            IntVec3 cell;
            if (!CellFinderLoose.TryGetRandomCellWith(delegate (IntVec3 c)
            {
                if (!c.Standable(map) || c.Roofed(map) || c.GetEdifice(map) != null || LaterCrash.Spared(map, c))
                    return false;
                foreach (IntVec3 x in GenAdj.CellsAdjacent8Way(new TargetInfo(c, map)))
                    if (!x.InBounds(map) || x.GetEdifice(map) != null)
                        return false;
                foreach (Pawn p in ours)
                    if (p.Position.InHorDistOf(c, 6f))
                        return false;
                return true;
            }, map, 300, out cell))
                return;
            string[] rocks = { "Granite", "Slate", "Limestone", "Marble", "Sandstone" };
            ThingDef rock = null;
            for (int i = 0; i < 5 && rock == null; i++)
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(rocks.RandomElement());
                if (d != null && d.building != null && d.building.isNaturalRock)
                    rock = d;
            }
            if (rock == null)
                return;
            List<Thing> contents = new List<Thing>();
            for (int i = 0; i < Rand.RangeInclusive(2, 4); i++)
                contents.Add(ThingMaker.MakeThing(rock));
            SkyfallerMaker.SpawnSkyfaller(faller, contents, cell, map);
        }

        /// <summary>The game-start letter saying why the ship came down.</summary>
        public static void Announce(CrashReason reason, string ship, string other)
        {
            if (reason == CrashReason.Random)
                return;
            string text = ("CLE_Reason_" + reason + "_Text").Translate(ship ?? "ship", other ?? "another ship");
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (reason == CrashReason.AnomalyOutbreak && w != null)
                text += "\n\n" + ("CLE_Outbreak_" + w.Outbreak).Translate();
            Find.LetterStack.ReceiveLetter(("CLE_Reason_" + reason).Translate(), text, LetterDefOf.NeutralEvent);
        }
    }
}
