using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// After something gets loose aboard, marines may answer the ship's distress call: three of them, in a craft like
    /// the lifeboat. They fight whatever is hostile to the colony, then go back to the craft and fly out. They are a
    /// small hidden faction of their own, always allied, whoever else the colony has fallen out with.
    /// </summary>
    public static class Marines
    {
        public const int Squad = 3;

        static readonly string[] Guns = { "Gun_ChargeRifle", "Gun_ChargeRifle", "Gun_ChargeLance" };

        public static ThingDef Craft
        {
            get { return DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MarineCraft"); }
        }

        public static Faction Patrol()
        {
            return Allies("CLE_Marines");
        }

        /// <summary>The game tints a friendly name by a number each faction draws at random, and some of the tints are
        /// pale. This picks the plainest blue.</summary>
        public static void BlueNames(Faction f)
        {
            if (f != null && f.randomKey % 10 != 2)
                f.randomKey = f.randomKey - f.randomKey % 10 + 2;
        }

        /// <summary>One of the small hidden factions on the colony's side, made the first time it's needed.</summary>
        public static Faction Allies(string defName, FactionRelationKind colony = FactionRelationKind.Ally)
        {
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail(defName);
            if (def == null)
                return null;
            Faction patrol = Find.FactionManager.FirstFactionOfDef(def);
            bool made = patrol == null;
            if (made)
            {
                patrol = FactionGenerator.NewGeneratedFactionWithRelations(def, new List<FactionRelation>(), true);
                Find.FactionManager.Add(patrol);
            }
            if (colony == FactionRelationKind.Ally)
                BlueNames(patrol);
            foreach (Faction f in Find.FactionManager.AllFactionsListForReading)
            {
                if (f == patrol)
                    continue;
                // The colony's enemies are theirs, for as long as they're here.
                FactionRelationKind kind = f.IsPlayer ? colony
                    : f.HostileTo(Faction.OfPlayer) || f.def.PermanentlyHostileTo(def) ? FactionRelationKind.Hostile : FactionRelationKind.Neutral;
                bool changed = patrol.RelationKindWith(f) != kind;
                if (changed)
                {
                    int goodwill = kind == FactionRelationKind.Hostile ? -100 : kind == FactionRelationKind.Ally ? 100 : 0;
                    patrol.SetRelation(new FactionRelation(f, kind));
                    patrol.RelationWith(f).baseGoodwill = goodwill;
                    f.RelationWith(patrol).baseGoodwill = goodwill;
                }
                // Each map lists who a faction can attack as things appear on it. A faction newly made, or newly an
                // enemy, isn't on the list for anything already there until the map is told to look again.
                if (made || changed)
                    foreach (Map map in Find.Maps)
                        if (map.attackTargetsCache != null)
                            map.attackTargetsCache.Notify_FactionHostilityChanged(patrol, f);
            }
            return patrol;
        }

        public static List<Pawn> Generate(Faction patrol)
        {
            List<Pawn> squad = new List<Pawn>();
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("CLE_Marine");
            if (kind == null || patrol == null)
                return squad;
            for (int i = 0; i < Squad; i++)
            {
                try
                {
                    PawnGenerationRequest r = new PawnGenerationRequest(kind, patrol, PawnGenerationContext.NonPlayer, null, true);
                    r.MustBeCapableOfViolence = true;
                    r.CanGeneratePawnRelations = false;
                    r.AllowDowned = false;
                    Pawn p = PawnGenerator.GeneratePawn(r);
                    Arm(p, Guns[i]);
                    squad.Add(p);
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate a marine: " + e.Message);
                }
            }
            return squad;
        }

        /// <summary>Marine armor and a charge weapon, locked to whoever carries them: no use to anyone else.</summary>
        static void Arm(Pawn p, string gun)
        {
            foreach (string name in new[] { "Apparel_PowerArmor", "Apparel_PowerArmorHelmet" })
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (def == null || p.apparel == null || !ApparelUtility.HasPartsToWear(p, def))
                    continue;
                Apparel a = (Apparel)Make(def);
                p.apparel.Wear(a, false);
                Lock(a, p);
            }
            ThingDef weapon = DefDatabase<ThingDef>.GetNamedSilentFail(gun);
            if (weapon == null || p.equipment == null)
                return;
            p.equipment.DestroyAllEquipment();
            ThingWithComps w = (ThingWithComps)Make(weapon);
            p.equipment.AddEquipment(w);
            Lock(w, p);
        }

        static Thing Make(ThingDef def)
        {
            Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            CompQuality q = t.TryGetComp<CompQuality>();
            if (q != null)
                q.SetQuality(QualityCategory.Good, ArtGenerationContext.Outsider);
            return t;
        }

        static void Lock(Thing t, Pawn p)
        {
            CompBiocodable code = t.TryGetComp<CompBiocodable>();
            if (code != null && !code.Biocoded)
                code.CodeFor(p);
        }
    }

    /// <summary>The marines' craft comes down somewhere it can land whole.</summary>
    public class IncidentWorker_Marines : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            ThingDef incoming = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MarineCraftIncoming");
            if (map == null || incoming == null || Marines.Craft == null)
                return false;
            IntVec3 cell;
            if (!ModuleLanding.TryFindSite(map, parms.spawnCenter, Lifeboat.Size, out cell)
                && !ModuleLanding.TryFindSite(map, IntVec3.Invalid, Lifeboat.Size, out cell))
                return false;
            MarineCraftSkyfaller faller = (MarineCraftSkyfaller)SkyfallerMaker.MakeSkyfaller(incoming);
            faller.boatRot = Rot4.Random;
            faller.shipLabel = GameComponent_ShipWreck.Get() != null ? GameComponent_ShipWreck.Get().shipLabel : null;
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }

    public class MarineCraftSkyfaller : LifeboatSkyfaller
    {
        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            CrashFall.DrawBoat(Marines.Craft, drawLoc, Position, boatRot, TimeInAnimation, thingIDNumber);
        }

        protected override void Landed(Map map, IntVec3 cell)
        {
            Faction patrol = Marines.Patrol();
            Building_MarineCraft craft = Lifeboat.Land(Marines.Craft, map, cell, boatRot, patrol) as Building_MarineCraft;
            if (craft == null)
                return;
            craft.Board(Marines.Generate(patrol), false);
            Find.LetterStack.ReceiveLetter("CLE_MarinesLabel".Translate(), "CLE_MarinesText".Translate(shipLabel.NullOrEmpty() ? "ship" : shipLabel),
                LetterDefOf.PositiveEvent, new LookTargets(craft));
        }
    }

    /// <summary>The craft lifting off again.</summary>
    public class MarineCraftLeaving : LifeboatSkyfaller
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad)
                ticksToImpact = 0;   // from the ground up
        }

        protected virtual ThingDef Craft
        {
            get { return Marines.Craft; }
        }

        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            CrashFall.DrawBoat(Craft, drawLoc, Position, boatRot, 1f - TimeInAnimation, thingIDNumber);
        }
    }

    /// <summary>
    /// The craft on the ground. Its marines climb out and go hunting; once they head back it takes them aboard one by
    /// one, waits a while for anyone who is down, and lifts off.
    /// </summary>
    public class Building_MarineCraft : Building_Lifeboat
    {
        /// <summary>How long it waits, once its people are boarding, for those who are down and those who are late.</summary>
        protected virtual int WaitForWounded { get { return 15000; } }
        protected virtual int WaitForStragglers { get { return 10000; } }

        /// <summary>Its people join the colony if it saves their lives.</summary>
        protected virtual bool CanBeSaved { get { return true; } }

        /// <summary>What its people do once they're out.</summary>
        protected virtual LordJob Orders(IntVec3 spot, bool stands)
        {
            return new LordJob_Marines(stands ? this : null, spot);
        }

        protected virtual ThingDef Leaving
        {
            get { return DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MarineCraftLeaving"); }
        }

        /// <summary>None of its people are left.</summary>
        protected virtual void Abandoned()
        {
            Messages.Message("CLE_MarinesLost".Translate(), this, MessageTypeDefOf.NeutralEvent);
        }

        /// <summary>It is lifting off with <paramref name="p"/> inside.</summary>
        protected virtual void Leave(Pawn p)
        {
            Find.WorldPawns.PassToWorld(p, PawnDiscardDecideMode.Decide);
        }

        protected virtual void Gone(IntVec3 at, Map map)
        {
            Messages.Message("CLE_MarinesOut".Translate(), new TargetInfo(at, map), MessageTypeDefOf.NeutralEvent);
        }

        protected virtual string Working
        {
            get { return "CLE_MarineCraftHunting"; }
        }

        protected virtual string Boarding
        {
            get { return "CLE_MarineCraftWaiting"; }
        }

        int boardingSince = -1;
        bool out_;

        public override void Stock()
        {
        }

        /// <summary>The foot of the ramp, behind it.</summary>
        IntVec3 Ramp
        {
            get { return Position - Rotation.FacingCell * 4; }
        }

        /// <summary>Down the ramp, unless something is in the way.</summary>
        protected override IntVec3 CellOutside()
        {
            IntVec3 across = Rotation.RighthandCell;
            for (int back = 0; back <= 1; back++)
                foreach (int side in new[] { 0, 1, -1 })
                {
                    IntVec3 c = Ramp - Rotation.FacingCell * back + across * side;
                    if (c.InBounds(Map) && c.Standable(Map) && c.GetFirstPawn(Map) == null)
                        return c;
                }
            return CellBeside();
        }

        /// <summary>Everyone is out: off they go.</summary>
        protected override void AskToJoin()
        {
            out_ = true;
            List<Pawn> squad = Loose(false);
            if (squad.Count == 0)
                return;
            Map map = squad[0].Map;
            IntVec3 spot = Spawned ? CellOutside() : squad[0].Position;
            LordMaker.MakeNewLord(squad[0].Faction, Orders(spot, Spawned), map, squad);
        }

        /// <summary>Marines on their feet on the map; with <paramref name="led"/>, whether or not they have orders.</summary>
        List<Pawn> Loose(bool led)
        {
            List<Pawn> found = new List<Pawn>();
            foreach (Pawn p in people)
                if (OnMap(p) && !p.Downed && (led || p.GetLord() == null))
                    found.Add(p);
            return found;
        }

        /// <summary>Alive somewhere on this map and still one of them: on foot, in a bed, or being carried to one.</summary>
        bool StillHere(Pawn p)
        {
            return p != null && !p.Dead && !p.Destroyed && p.MapHeld == Map && !aboard.Contains(p) && !p.IsPrisoner && p.Faction != null && p.Faction != Faction.OfPlayer
                && !GameComponent_FallenMarines.Patient(p);
        }

        static bool OnMap(Pawn p)
        {
            return p != null && !p.Dead && p.Spawned && !p.IsPrisoner && p.Faction != null && p.Faction != Faction.OfPlayer && !GameComponent_FallenMarines.Patient(p);
        }

        int Aboard
        {
            get
            {
                int n = 0;
                for (int i = 0; i < aboard.Count; i++)
                {
                    Pawn p = aboard[i] as Pawn;
                    if (p != null && !p.Dead && people.Contains(p))
                        n++;
                }
                return n;
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Spawned && Faction == Faction.OfPlayer && Find.TickManager.TicksGame % 45 == 0 && Refit())
                return;
            if (!Spawned || !out_ || Faction == null || Find.TickManager.TicksGame % 45 != 0)
                return;
            int now = Find.TickManager.TicksGame;
            if (CanBeSaved)
                GameComponent_FallenMarines.Track(people);
            List<Pawn> up = Loose(true);
            bool wounded = people.Exists(delegate (Pawn p) { return StillHere(p) && (p.Downed || !p.Spawned); });
            int inside = Aboard;
            if (up.Count == 0 && inside == 0 && (!wounded || WaitForWounded <= 0))
            {
                // Only somebody in the colony's care: it stands and waits to see how that ends.
                if (people.Exists(delegate (Pawn p) { return p != null && !p.Dead && p.MapHeld == Map && GameComponent_FallenMarines.Patient(p); }))
                {
                    boardingSince = -1;
                    return;
                }
                // The last of them has joined the colony, and brings the craft along.
                if (CanBeSaved && people.Exists(delegate (Pawn p) { return p != null && !p.Dead && p.Faction == Faction.OfPlayer; }))
                {
                    SetFaction(Faction.OfPlayer);
                    if (Shuttle == null)
                        Messages.Message("CLE_MarineCraftOurs".Translate(), this, MessageTypeDefOf.PositiveEvent);
                    return;
                }
                // Nobody left to fly it.
                SetFaction(null);
                Abandoned();
                return;
            }
            // Anyone back on their feet rejoins the others.
            Lord lord = null;
            foreach (Pawn p in up)
                if (p.GetLord() != null)
                    lord = p.GetLord();
            foreach (Pawn p in Loose(false))
            {
                if (lord == null)
                    lord = LordMaker.MakeNewLord(p.Faction, Orders(CellOutside(), true), Map);
                lord.AddPawn(p);
            }
            bool boarding = inside > 0 || (lord != null && lord.CurLordToil is LordToil_MarinesBoard);
            if (!boarding)
            {
                boardingSince = -1;
                return;
            }
            if (boardingSince < 0)
                boardingSince = now;
            if (lord != null && lord.CurLordToil is LordToil_MarinesBoard)
            {
                CellRect near = this.OccupiedRect().ExpandedBy(4);
                foreach (Pawn p in up)
                {
                    // Up the ramp; if that can't be reached, from beside it.
                    if (!p.Position.InHorDistOf(Ramp, 3.9f) && (now - boardingSince < 1500 || !near.Contains(p.Position)))
                        continue;
                    Lord own = p.GetLord();
                    if (own != null)
                        own.Notify_PawnLost(p, PawnLostCondition.LeftVoluntarily);
                    Thing load = p.carryTracker != null ? p.carryTracker.CarriedThing : null;
                    if (load != null)
                        p.carryTracker.innerContainer.TryTransferToContainer(load, aboard, load.stackCount);
                    p.DeSpawn(DestroyMode.Vanish);
                    aboard.TryAdd(p, false);
                    return;   // one at a time
                }
            }
            int waited = now - boardingSince;
            if (inside > 0 && (up.Count == 0 || waited > WaitForStragglers) && (!wounded || waited > WaitForWounded))
                LiftOff();
        }

        /// <summary>What it becomes in the colony's hands (Odyssey), or null to stay as it is.</summary>
        protected virtual ThingDef Shuttle
        {
            get { return ModsConfig.OdysseyActive ? DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MarineShuttle") : null; }
        }

        /// <summary>Claimed by the colony: from now on it's a shuttle like the game's own, with some fuel left in it.</summary>
        bool Refit()
        {
            ThingDef def = Shuttle;
            if (def == null)
                return false;
            Map map = Map;
            IntVec3 at = Position;
            Rot4 rot = Rotation;
            float health = (float)HitPoints / MaxHitPoints;
            aboard.TryDropAll(CellOutside(), map, ThingPlaceMode.Near);
            bool selected = Find.Selector.IsSelected(this);
            Destroy(DestroyMode.Vanish);
            Thing shuttle = ThingMaker.MakeThing(def);
            shuttle.SetFaction(Faction.OfPlayer);
            GenSpawn.Spawn(shuttle, at, map, rot);
            shuttle.HitPoints = UnityEngine.Mathf.Max(1, UnityEngine.Mathf.RoundToInt(shuttle.MaxHitPoints * health));
            CompRefuelable fuel = shuttle.TryGetComp<CompRefuelable>();
            if (fuel != null)
                fuel.Refuel(fuel.Props.fuelCapacity * Rand.Range(0.3f, 0.6f));
            if (selected)
                Find.Selector.Select(shuttle, false, false);
            Messages.Message("CLE_MarineShuttleReady".Translate(), shuttle, MessageTypeDefOf.PositiveEvent);
            return true;
        }

        void LiftOff()
        {
            Map map = Map;
            IntVec3 at = Position;
            Rot4 rot = Rotation;
            Pawn p;
            while ((p = NextOut()) != null)
            {
                aboard.Remove(p);
                Leave(p);
            }
            Destroy(DestroyMode.Vanish);
            ThingDef leaving = Leaving;
            if (leaving != null)
            {
                MarineCraftLeaving faller = (MarineCraftLeaving)SkyfallerMaker.MakeSkyfaller(leaving);
                faller.boatRot = rot;
                GenSpawn.Spawn(faller, at, map);
            }
            Gone(at, map);
            for (int i = 0; i < 10; i++)
                FleckMaker.ThrowDustPuffThick(CellRect.CenteredOn(at, 3).RandomCell.ToVector3Shifted(), map, Rand.Range(1.5f, 3f), new UnityEngine.Color(0.75f, 0.7f, 0.6f));
        }

        public override string GetInspectString()
        {
            string s = base.GetInspectString();
            if (!out_ || Faction == null)
                return s;
            string line = boardingSince >= 0 ? Boarding.Translate(Aboard) : Working.Translate();
            return s.NullOrEmpty() ? line : s + "\n" + line;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref boardingSince, "boardingSince", -1);
            Scribe_Values.Look(ref out_, "allOut", false);
        }
    }

    /// <summary>
    /// Hunt, and patrol between fights, for a day at least: longer while anything hostile is about, seen or not (never
    /// longer than three days). Then back to the craft; on foot off the map if it's gone.
    /// </summary>
    public class LordJob_Marines : LordJob
    {
        const int AtLeast = 60000, HiddenThreat = 90000, AtMost = 180000;

        Building_MarineCraft craft;
        IntVec3 spot;
        int since = -1;

        public LordJob_Marines()
        {
        }

        public LordJob_Marines(Building_MarineCraft craft, IntVec3 spot)
        {
            this.craft = craft;
            this.spot = spot;
            since = Find.TickManager.TicksGame;
        }

        public override bool AddFleeToil
        {
            get { return false; }
        }

        bool HasCraft
        {
            get { return craft != null && !craft.Destroyed && craft.Spawned; }
        }

        bool Threat
        {
            get
            {
                if (GenHostility.AnyHostileActiveThreatToPlayer(Map))
                    return true;
                // The game doesn't count what nobody can see: a sightstealer, or anything still in the dark.
                Faction entities = ModsConfig.AnomalyActive ? Faction.OfEntities : null;
                if (entities == null)
                    return false;
                foreach (Pawn p in Map.mapPawns.AllPawnsSpawned)
                    if (p.Faction == entities && !p.Dead && !p.Downed && p.HostileTo(Faction.OfPlayer))
                        return true;
                return false;
            }
        }

        int Age
        {
            get { return Find.TickManager.TicksGame - since; }
        }

        bool Done()
        {
            if (Age > AtMost)
                return true;
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            // A metalhorror takes its time to show itself: they stay a day and a half for it.
            int stay = w != null && w.reason == CrashReason.AnomalyOutbreak && w.Outbreak == OutbreakKind.Metalhorror ? HiddenThreat : AtLeast;
            return Age > stay && (w == null || w.ours.Count == 0) && !Threat;
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil hunt = new LordToil_MarinesPatrol(spot);
            graph.AddToil(hunt);
            graph.StartingToil = hunt;
            LordToil board = new LordToil_MarinesBoard(spot);
            graph.AddToil(board);
            LordToil exit = new LordToil_ExitMap(LocomotionUrgency.Jog, true);
            graph.AddToil(exit);
            Transition back = new Transition(hunt, board);
            back.AddTrigger(new Trigger_TickCondition(delegate { return HasCraft && Done(); }, 120));
            back.AddPreAction(new TransitionAction_Message("CLE_MarinesBoarding".Translate(), MessageTypeDefOf.NeutralEvent));
            back.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(back);
            Transition again = new Transition(board, hunt);
            again.AddTrigger(new Trigger_TickCondition(delegate { return HasCraft && Age <= AtMost && Threat; }, 120));
            again.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(again);
            Transition walk = new Transition(hunt, exit);
            walk.AddSource(board);
            walk.AddTrigger(new Trigger_TickCondition(delegate { return !HasCraft && Done(); }, 120));
            walk.AddPostAction(new TransitionAction_EndAllJobs());
            graph.AddTransition(walk);
            return graph;
        }

        public override void ExposeData()
        {
            Scribe_References.Look(ref craft, "craft");
            Scribe_Values.Look(ref spot, "spot");
            Scribe_Values.Look(ref since, "since", -1);
        }
    }

    public class LordToil_MarinesHunt : LordToil
    {
        readonly IntVec3 spot;
        readonly string orders;

        public LordToil_MarinesHunt(IntVec3 spot, string orders = "CLE_MarineHunt")
        {
            this.spot = spot;
            this.orders = orders;
        }

        public override IntVec3 FlagLoc
        {
            get { return spot; }
        }

        public override void UpdateAllDuties()
        {
            DutyDef hunt = DefDatabase<DutyDef>.GetNamed(orders);
            foreach (Pawn p in lord.ownedPawns)
                if (p.mindState != null)
                    p.mindState.duty = new PawnDuty(hunt, spot);
        }
    }

    /// <summary>With nothing to fight they walk the place: from colonist to colonist, round the wreck, and by their craft.</summary>
    public class LordToil_MarinesPatrol : LordToil_MarinesHunt
    {
        const int Leg = 2000;
        readonly IntVec3 home;
        IntVec3 next;
        int since;

        public LordToil_MarinesPatrol(IntVec3 home) : base(home)
        {
            this.home = home;
            next = home;
        }

        public override IntVec3 FlagLoc
        {
            get { return next; }
        }

        public override void LordToilTick()
        {
            base.LordToilTick();
            int now = Find.TickManager.TicksGame;
            if (since == 0)
                since = now;
            if (now - since < Leg || lord.ownedPawns.Count == 0)
                return;
            since = now;
            next = Pick(lord.ownedPawns[0]);
            UpdateAllDuties();
        }

        IntVec3 Pick(Pawn leader)
        {
            Map map = leader.Map;
            if (map == null)
                return home;
            for (int i = 0; i < 20; i++)
            {
                IntVec3 c;
                Pawn friend;
                float roll = Rand.Value;
                if (roll < 0.5f && map.mapPawns.FreeColonistsSpawned.TryRandomElement(out friend))
                    c = friend.Position;
                else if (roll < 0.9f)
                    c = home + GenRadial.RadialPattern[Rand.Range(0, GenRadial.NumCellsInRadius(40f))];
                else
                    c = home;
                if (c.InBounds(map) && c.Standable(map) && leader.CanReach(c, PathEndMode.OnCell, Danger.Deadly))
                    return c;
            }
            return home;
        }

        public override void UpdateAllDuties()
        {
            DutyDef hunt = DefDatabase<DutyDef>.GetNamed("CLE_MarineHunt");
            foreach (Pawn p in lord.ownedPawns)
                if (p.mindState != null)
                    p.mindState.duty = new PawnDuty(hunt, next);
        }
    }

    /// <summary>Back beside the craft, still ready to fight; the craft takes them aboard.</summary>
    public class LordToil_MarinesBoard : LordToil_DefendPoint
    {
        public LordToil_MarinesBoard(IntVec3 spot) : base(spot, 12f, 2f)
        {
        }
    }
}
