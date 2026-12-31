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
    /// A day or two after any crash, salvagers may come for the wreck: a few craft land beside it one after another.
    /// Each crew steals what it can carry, strips the hull and takes anyone lying helpless, loads it all into its own
    /// craft, and flies out when that is full, time is up or half of them are down. Stop a craft and what it took is
    /// still inside.
    /// </summary>
    public static class Salvagers
    {
        public static ThingDef Craft
        {
            get { return DefDatabase<ThingDef>.GetNamedSilentFail("CLE_SalvagerCraft"); }
        }

        /// <summary>A piece of our ship has come down here.</summary>
        public static void Wreck(Map map, CellRect area)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null)
                return;
            if (w.wreckMap < 0)
                w.wreckMap = map.uniqueID;
            if (w.wreckMap == map.uniqueID)
                w.wrecks.Add(area.ClipInsideMap(map));
        }

        /// <param name="falling">About how long the ship takes to come down.</param>
        public static void Schedule(GameComponent_ShipWreck w, Map map, int falling, float chance)
        {
            w.wrecks.Clear();
            w.wreckMap = map.uniqueID;
            Reset(w);
            w.salvagerCraft = 0;
            w.salvagersAt = Rand.Chance(chance) ? Find.TickManager.TicksGame + falling + Rand.RangeInclusive(GenDate.TicksPerDay / 2, GenDate.TicksPerDay * 5 / 2) : -1;
        }

        /// <summary>A visit starts from nothing: nobody has come yet, and how many crews will is still to be drawn.</summary>
        public static void Reset(GameComponent_ShipWreck w)
        {
            w.salvagers = null;
            w.crews.Clear();
            w.crewsToCome = -1;
        }

        /// <summary>How many crews come for the same wreck: mostly one, sometimes two, now and then three.</summary>
        static int Crews()
        {
            return Rand.Chance(0.4f) ? (Rand.Chance(0.25f) ? 3 : 2) : 1;
        }

        /// <param name="before">Those already here: the next lot has to be an enemy of every one of them.</param>
        static Faction Pick(List<Faction> before)
        {
            // Odyssey's own salvagers; without them, any gang with a grudge.
            FactionDef def = DefDatabase<FactionDef>.GetNamedSilentFail("Salvagers");
            Faction f = def != null ? Find.FactionManager.FirstFactionOfDef(def) : null;
            if (f != null && !f.defeated && f.HostileTo(Faction.OfPlayer) && Rivals(f, before))
                return f;
            List<Faction> found = new List<Faction>();
            foreach (Faction o in Find.FactionManager.AllFactionsListForReading)
                if (!o.IsPlayer && !o.defeated && !o.Hidden && !o.temporary && o.def.humanlikeFaction && o.def.techLevel >= TechLevel.Industrial
                    && o.HostileTo(Faction.OfPlayer) && Rivals(o, before) && Kinds(o).Count > 0)
                    found.Add(o);
            return found.Count > 0 ? found.RandomElement() : null;
        }

        static bool Rivals(Faction f, List<Faction> before)
        {
            foreach (Faction b in before)
                if (b == f || (b != null && !b.HostileTo(f)))
                    return false;
            return true;
        }

        /// <summary>Its rank and file: nobody heavily armed comes to strip a wreck.</summary>
        static List<PawnGenOption> Kinds(Faction f)
        {
            List<PawnGenOption> found = new List<PawnGenOption>();
            if (f.def.pawnGroupMakers == null)
                return found;
            foreach (PawnGroupMaker g in f.def.pawnGroupMakers)
                if (g.kindDef == PawnGroupKindDefOf.Combat && g.options != null)
                    foreach (PawnGenOption o in g.options)
                        if (o.kind != null && o.kind.RaceProps.Humanlike && o.kind.combatPower <= 90f)
                            found.Add(o);
            return found;
        }

        public static List<Pawn> Crew(Faction f)
        {
            List<Pawn> crew = new List<Pawn>();
            List<PawnGenOption> kinds = Kinds(f);
            if (kinds.Count == 0)
                return crew;
            for (int i = Rand.RangeInclusive(2, 3); i > 0; i--)
            {
                try
                {
                    PawnKindDef kind = kinds.RandomElementByWeight(delegate (PawnGenOption o) { return o.selectionWeight; }).kind;
                    PawnGenerationRequest r = new PawnGenerationRequest(kind, f, PawnGenerationContext.NonPlayer, null, true);
                    r.MustBeCapableOfViolence = true;
                    r.AllowDowned = false;
                    crew.Add(PawnGenerator.GeneratePawn(r));
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate a salvager: " + e.Message);
                }
            }
            return crew;
        }

        public static void Tick(GameComponent_ShipWreck w)
        {
            int now = Find.TickManager.TicksGame;
            if (now < w.salvagersAt)
                return;
            // They wait until it has all come down.
            if (w.salvagers == null && w.ours.Count > 0)
            {
                w.salvagersAt = now + 5000;
                return;
            }
            Map map = Find.Maps.Find(delegate (Map m) { return m.uniqueID == w.wreckMap; });
            if (map == null)
            {
                w.salvagersAt = -1;
                return;
            }
            if (w.salvagers == null)
            {
                bool first = w.crews.Count == 0;
                if (first)
                {
                    // All of them make for the same part of the wreck.
                    w.salvageSpot = w.wrecks.Count > 0 ? w.wrecks.RandomElement().CenterCell : IntVec3.Invalid;
                    if (w.crewsToCome < 0)
                        w.crewsToCome = Crews();
                }
                w.salvagers = Pick(w.crews);
                if (w.salvagers == null)
                {
                    w.salvagersAt = -1;
                    return;
                }
                w.crews.Add(w.salvagers);
                w.crewsToCome--;
                // Rivals who have to share a wreck come in smaller numbers.
                w.salvagerCraft = !first || w.crewsToCome > 0 ? 2 : Math.Max(2, Math.Min(4, 1 + map.mapPawns.FreeColonistsSpawnedCount / 4));
                w.nextCraft = now;
                IntVec3 look = w.salvageSpot.IsValid && w.salvageSpot.InBounds(map) ? w.salvageSpot : map.Center;
                Find.LetterStack.ReceiveLetter((first ? "CLE_SalvagersLabel" : "CLE_RivalsLabel").Translate(),
                    (first ? "CLE_SalvagersText" : "CLE_RivalsText").Translate(w.salvagers.Name, w.salvagerCraft),
                    LetterDefOf.ThreatSmall, new TargetInfo(look, map), w.salvagers);
            }
            if (now < w.nextCraft)
                return;
            Drop(w, map);
            w.salvagerCraft--;
            w.nextCraft = now + Rand.RangeInclusive(300, 900);
            if (w.salvagerCraft <= 0)
            {
                w.salvagers = null;
                // The next crew is close behind: while the first is still at work.
                w.salvagersAt = w.crewsToCome > 0 ? now + Rand.RangeInclusive(1200, 3000) : -1;
            }
        }

        static void Drop(GameComponent_ShipWreck w, Map map)
        {
            ThingDef incoming = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_SalvagerCraftIncoming");
            if (incoming == null || Craft == null)
                return;
            IntVec3 near = w.salvageSpot;
            IntVec3 cell;
            if (!ModuleLanding.TryFindSite(map, near, Lifeboat.Size, out cell) && !ModuleLanding.TryFindSite(map, IntVec3.Invalid, Lifeboat.Size, out cell))
                return;
            // With no wreck on record, wherever the first one lands is where the rest are heading.
            if (!w.salvageSpot.IsValid)
                w.salvageSpot = cell;
            SalvagerCraftSkyfaller faller = (SalvagerCraftSkyfaller)SkyfallerMaker.MakeSkyfaller(incoming);
            faller.boatRot = Rot4.Random;
            faller.shipFaction = w.salvagers;
            GenSpawn.Spawn(faller, cell, map);
        }

        /// <summary>Worth a salvager's time: in or close to the wreck, or close to the craft.</summary>
        public static bool InReach(IntVec3 c, Building_SalvagerCraft craft)
        {
            if (c.InHorDistOf(craft.Position, 18f))
                return true;
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.wreckMap != craft.Map.uniqueID || !c.InHorDistOf(craft.Position, 60f))
                return false;
            foreach (CellRect r in w.wrecks)
                if (r.ExpandedBy(4).Contains(c))
                    return true;
            return false;
        }
    }

    public class IncidentWorker_Salvagers : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (map == null || w == null)
                return false;
            if (w.wreckMap != map.uniqueID)
            {
                w.wrecks.Clear();
                w.wreckMap = map.uniqueID;
            }
            Salvagers.Reset(w);
            if (def.defName == "CLE_RivalSalvagersIncident")
                w.crewsToCome = 2;
            w.salvagersAt = Find.TickManager.TicksGame;
            return true;
        }
    }

    public class SalvagerCraftSkyfaller : LifeboatSkyfaller
    {
        protected override void DrawAt(UnityEngine.Vector3 drawLoc, bool flip = false)
        {
            CrashFall.DrawBoat(Salvagers.Craft, drawLoc, Position, boatRot, TimeInAnimation, thingIDNumber);
        }

        protected override void Landed(Map map, IntVec3 cell)
        {
            if (shipFaction == null)
                return;
            Building_SalvagerCraft craft = Lifeboat.Land(Salvagers.Craft, map, cell, boatRot, shipFaction) as Building_SalvagerCraft;
            if (craft != null)
                craft.Board(Salvagers.Crew(shipFaction), false);
        }
    }

    public class SalvagerCraftLeaving : MarineCraftLeaving
    {
        protected override ThingDef Craft
        {
            get { return Salvagers.Craft; }
        }
    }

    /// <summary>A salvager craft on the ground: its crew's base, and the hold for what they take.</summary>
    public class Building_SalvagerCraft : Building_MarineCraft
    {
        /// <summary>The hold: so many stacks, with each few pieces cut from the wreck counting as another.</summary>
        const int Capacity = 14, PiecesPerLoad = 3, IdleFor = 1500;

        int idleSince = -1, loads, pieces;

        protected override ThingDef Shuttle { get { return null; } }
        protected override bool CanBeSaved { get { return false; } }
        protected override int WaitForWounded { get { return 0; } }
        protected override int WaitForStragglers { get { return 3000; } }

        protected override LordJob Orders(IntVec3 spot, bool stands)
        {
            return new LordJob_Salvagers(stands ? this : null, spot);
        }

        protected override ThingDef Leaving
        {
            get { return DefDatabase<ThingDef>.GetNamedSilentFail("CLE_SalvagerCraftLeaving"); }
        }

        protected override string Working
        {
            get { return "CLE_SalvagerCraftWorking"; }
        }

        protected override string Stocked
        {
            get { return "CLE_SalvagerCraftLoaded"; }
        }

        protected override string Boarding
        {
            get { return "CLE_SalvagerCraftBoarding"; }
        }

        public bool Full
        {
            get { return StoreCount + pieces / PiecesPerLoad >= Capacity; }
        }

        /// <summary>Nothing left worth taking.</summary>
        public bool Idle
        {
            get { return idleSince >= 0 && Find.TickManager.TicksGame - idleSince > IdleFor; }
        }

        public void Busy(bool found)
        {
            if (found)
                idleSince = -1;
            else if (idleSince < 0)
                idleSince = Find.TickManager.TicksGame;
        }

        /// <summary>Someone they've taken is inside.</summary>
        public Pawn Captive
        {
            get
            {
                for (int i = 0; i < aboard.Count; i++)
                {
                    Pawn p = aboard[i] as Pawn;
                    if (p != null && !people.Contains(p))
                        return p;
                }
                return null;
            }
        }

        /// <summary>A piece of the wreck, taken apart: about half of what it was made of goes in the hold.</summary>
        public void TakeApart(Building b)
        {
            Building_SalvagerCraft other = b as Building_SalvagerCraft;
            if (other != null)
            {
                other.HandOver(aboard);
                return;
            }
            List<ThingDefCountClass> cost = b.CostListAdjusted();
            if (cost != null)
                foreach (ThingDefCountClass c in cost)
                {
                    int n = GenMath.RoundRandom(c.count * 0.5f);
                    while (n > 0)
                    {
                        Thing t = ThingMaker.MakeThing(c.thingDef);
                        t.stackCount = Math.Min(n, c.thingDef.stackLimit);
                        n -= t.stackCount;
                        aboard.TryAdd(t, true);
                    }
                }
            pieces++;
            b.Destroy(DestroyMode.Vanish);
        }

        /// <summary>None of its crew are left and there's still loot in it.</summary>
        public bool UpForGrabs
        {
            get { return Faction == null && Open && StoreCount > 0; }
        }

        /// <summary>One load of it goes to another crew.</summary>
        void HandOver(ThingOwner to)
        {
            for (int i = 0; i < aboard.Count; i++)
                if (!(aboard[i] is Pawn))
                {
                    aboard.TryTransferToContainer(aboard[i], to, aboard[i].stackCount);
                    return;
                }
        }

        protected override void Abandoned()
        {
            // Whoever they'd taken is free; the rest waits to be unloaded.
            Pawn p;
            while ((p = Captive) != null)
            {
                aboard.Remove(p);
                GenSpawn.Spawn(p, CellBeside(), Map);
            }
            Messages.Message("CLE_SalvagersLost".Translate(), this, MessageTypeDefOf.PositiveEvent);
        }

        protected override void Leave(Pawn p)
        {
            loads = StoreCount;
            if (people.Contains(p))
            {
                base.Leave(p);
                return;
            }
            if (p.Faction != null && p.Faction.IsPlayer && Faction != null && Faction.kidnapped != null)
            {
                Pawn taker = people.Find(delegate (Pawn o) { return o != null && !o.Dead; });
                Faction.kidnapped.Kidnap(p, taker);
                return;
            }
            Messages.Message("CLE_SalvagerTook".Translate(p.LabelShortCap), MessageTypeDefOf.NegativeEvent);
            base.Leave(p);
        }

        protected override void Gone(IntVec3 at, Map map)
        {
            Messages.Message(loads > 0 ? "CLE_SalvagersGone".Translate(loads) : "CLE_SalvagersGoneBare".Translate(), new TargetInfo(at, map), MessageTypeDefOf.NeutralEvent);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref idleSince, "idleSince", -1);
            Scribe_Values.Look(ref pieces, "pieces", 0);
        }
    }

    /// <summary>Work the wreck, then back to the craft; on foot off the map if it's gone.</summary>
    public class LordJob_Salvagers : LordJob
    {
        const int AtMost = 17500;

        Building_SalvagerCraft craft;
        IntVec3 spot;
        int since = -1;

        public LordJob_Salvagers()
        {
        }

        public LordJob_Salvagers(Building_SalvagerCraft craft, IntVec3 spot)
        {
            this.craft = craft;
            this.spot = spot;
            since = Find.TickManager.TicksGame;
        }

        public override bool AddFleeToil
        {
            get { return false; }
        }

        public override bool GuiltyOnDowned
        {
            get { return true; }
        }

        public Building_SalvagerCraft Craft
        {
            get { return craft != null && !craft.Destroyed && craft.Spawned ? craft : null; }
        }

        bool Done()
        {
            Building_SalvagerCraft c = Craft;
            return c != null && (c.Full || c.Idle || Find.TickManager.TicksGame - since > AtMost || lord.numPawnsLostViolently >= Math.Max(1, lord.ownedPawns.Count));
        }

        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil work = new LordToil_SalvagersWork(spot);
            graph.AddToil(work);
            graph.StartingToil = work;
            LordToil board = new LordToil_MarinesBoard(spot);
            graph.AddToil(board);
            LordToil exit = new LordToil_ExitMap(LocomotionUrgency.Jog, true);
            graph.AddToil(exit);
            Transition back = new Transition(work, board);
            back.AddTrigger(new Trigger_TickCondition(delegate { return Done(); }, 60));
            back.AddPreAction(new TransitionAction_Message("CLE_SalvagersLeaving".Translate(), MessageTypeDefOf.NeutralEvent));
            graph.AddTransition(back);
            Transition walk = new Transition(work, exit);
            walk.AddSource(board);
            walk.AddTrigger(new Trigger_TickCondition(delegate { return Craft == null; }, 60));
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

    public class LordToil_SalvagersWork : LordToil
    {
        readonly IntVec3 spot;

        public LordToil_SalvagersWork(IntVec3 spot)
        {
            this.spot = spot;
        }

        public override IntVec3 FlagLoc
        {
            get { return spot; }
        }

        public override void UpdateAllDuties()
        {
            DutyDef work = DefDatabase<DutyDef>.GetNamed("CLE_SalvagerWork");
            foreach (Pawn p in lord.ownedPawns)
                if (p.mindState != null)
                    p.mindState.duty = new PawnDuty(work, spot);
        }
    }

    /// <summary>What next: someone helpless, something valuable, or a piece of the wreck itself.</summary>
    public class JobGiver_SalvagerWork : ThinkNode_JobGiver
    {
        static JobDef Load
        {
            get { return DefDatabase<JobDef>.GetNamed("CLE_LoadSalvage"); }
        }

        static JobDef Strip
        {
            get { return DefDatabase<JobDef>.GetNamed("CLE_StripWreck"); }
        }

        protected override Job TryGiveJob(Pawn pawn)
        {
            Lord lord = pawn.GetLord();
            LordJob_Salvagers orders = lord != null ? lord.LordJob as LordJob_Salvagers : null;
            Building_SalvagerCraft craft = orders != null ? orders.Craft : null;
            if (craft == null || craft.Full)
                return null;
            // Already at it: carry on.
            if (pawn.CurJob != null && (pawn.CurJob.def == Load || pawn.CurJob.def == Strip))
                return pawn.CurJob;
            Job job = Kidnap(pawn, craft, lord);
            if (job == null)
                job = Rand.Chance(0.6f) ? Steal(pawn, craft) ?? TakeApart(pawn, craft) : TakeApart(pawn, craft) ?? Steal(pawn, craft);
            craft.Busy(job != null);
            if (job != null)
            {
                job.expiryInterval = 400;
                job.checkOverrideOnExpire = true;   // drop it if there's a fight
            }
            return job;
        }

        static Job Make(JobDef def, Thing what, Building_SalvagerCraft craft, int count)
        {
            Job job = JobMaker.MakeJob(def, what, craft);
            job.count = count;
            return job;
        }

        /// <summary>One to a craft.</summary>
        static Job Kidnap(Pawn pawn, Building_SalvagerCraft craft, Lord lord)
        {
            if (craft.Captive != null)
                return null;
            foreach (Pawn o in lord.ownedPawns)
                if (o != pawn && o.CurJob != null && o.CurJob.def == Load && o.CurJob.targetA.Thing is Pawn)
                    return null;
            Pawn best = null;
            float bestDist = 40f * 40f;
            foreach (Pawn p in pawn.Map.mapPawns.AllPawnsSpawned)
            {
                if (!p.Downed || p.Dead || !p.RaceProps.Humanlike || p.Faction == pawn.Faction || p.IsSubhuman || p.IsBurning())
                    continue;
                float d = p.Position.DistanceToSquared(craft.Position);
                if (d < bestDist && pawn.CanReserveAndReach(p, PathEndMode.ClosestTouch, Danger.Some))
                {
                    bestDist = d;
                    best = p;
                }
            }
            return best != null ? Make(Load, best, craft, 1) : null;
        }

        static Job Steal(Pawn pawn, Building_SalvagerCraft craft)
        {
            List<Thing> found = new List<Thing>();
            foreach (Thing t in pawn.Map.listerThings.ThingsInGroup(ThingRequestGroup.HaulableEver))
                if (t.Spawned && !(t is Corpse) && t.def.stealable && t.MarketValue * t.stackCount >= 40f && !t.IsBurning() && Salvagers.InReach(t.Position, craft))
                    found.Add(t);
            // One of the best few they can get to.
            found.SortByDescending(delegate (Thing t) { return t.MarketValue * t.stackCount; });
            int skip = Rand.RangeInclusive(0, 3);
            Thing last = null;
            foreach (Thing t in found)
            {
                if (!pawn.CanReserveAndReach(t, PathEndMode.ClosestTouch, Danger.Some))
                    continue;
                last = t;
                if (skip-- <= 0)
                    break;
            }
            if (last == null)
                return null;
            int n = Math.Min(last.stackCount, pawn.carryTracker.MaxStackSpaceEver(last.def));
            return n > 0 ? Make(Load, last, craft, n) : null;
        }

        static Job TakeApart(Pawn pawn, Building_SalvagerCraft craft)
        {
            // A beaten crew's craft first: it's loaded already.
            foreach (Thing t in pawn.Map.listerThings.ThingsOfDef(craft.def))
            {
                Building_SalvagerCraft other = t as Building_SalvagerCraft;
                if (other != null && other != craft && other.UpForGrabs && other.Position.InHorDistOf(craft.Position, 60f) && pawn.CanReserveAndReach(other, PathEndMode.Touch, Danger.Some))
                    return Make(Strip, other, craft, 1);
            }
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.wrecks.Count == 0 || w.wreckMap != pawn.Map.uniqueID)
                return null;
            List<CellRect> near = w.wrecks.FindAll(delegate (CellRect r) { return r.CenterCell.InHorDistOf(craft.Position, 60f); });
            for (int i = 0; i < 60 && near.Count > 0; i++)
            {
                IntVec3 c = near.RandomElement().ExpandedBy(1).RandomCell;
                Building b = c.InBounds(pawn.Map) ? c.GetEdifice(pawn.Map) : null;
                if (b == null || b.Faction != null || !b.def.destroyable || b is Building_Lifeboat || b.def.building == null || b.def.building.isNaturalRock || !b.def.building.IsDeconstructible)
                    continue;
                Building_Casket casket = b as Building_Casket;
                if (casket != null && casket.HasAnyContents)
                    continue;
                if (b.CostListAdjusted().NullOrEmpty() || !pawn.CanReserveAndReach(b, PathEndMode.Touch, Danger.Some))
                    continue;
                return Make(Strip, b, craft, 1);
            }
            return null;
        }
    }

    /// <summary>Carry it, or them, to the craft and put it in the hold.</summary>
    public class JobDriver_LoadSalvage : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            this.FailOn(delegate
            {
                Pawn p = job.targetA.Thing as Pawn;
                return p != null && !p.Downed;
            });
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch).FailOnSomeonePhysicallyInteracting(TargetIndex.A);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.Touch);
            Toil put = ToilMaker.MakeToil("CLE_PutAboard");
            put.initAction = delegate
            {
                Building_SalvagerCraft craft = job.targetB.Thing as Building_SalvagerCraft;
                Thing load = pawn.carryTracker.CarriedThing;
                if (craft != null && load != null)
                    pawn.carryTracker.innerContainer.TryTransferToContainer(load, craft.GetDirectlyHeldThings(), load.stackCount);
            };
            put.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return put;
        }
    }

    /// <summary>Cut a piece out of the wreck, or empty a beaten rival's craft, a load at a time.</summary>
    public class JobDriver_StripWreck : JobDriver
    {
        const int Work = 420;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(job.targetA, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil cut = Toils_General.Wait(Work, TargetIndex.A);
            cut.WithProgressBarToilDelay(TargetIndex.A);
            cut.WithEffect(EffecterDefOf.ConstructMetal, TargetIndex.A);
            cut.FailOnCannotTouch(TargetIndex.A, PathEndMode.Touch);
            yield return cut;
            Toil take = ToilMaker.MakeToil("CLE_TakeApart");
            take.initAction = delegate
            {
                Building_SalvagerCraft craft = job.targetB.Thing as Building_SalvagerCraft;
                Building b = job.targetA.Thing as Building;
                if (craft != null && b != null && !b.Destroyed)
                    craft.TakeApart(b);
            };
            take.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return take;
        }
    }
}
