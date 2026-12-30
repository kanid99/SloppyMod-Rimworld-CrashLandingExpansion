using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Convicts from a crashed prison module. Hostile, unarmed, in prison clothes. Once on their feet they go for
    /// the nearest weapon on the map (a crashed armory, your stockpile, a fallen raider's gun); armed, they attack.
    /// If there's nothing to arm themselves with, they run for the map edge instead.
    /// </summary>
    public static class Convicts
    {
        public static Faction HostileFaction()
        {
            Faction f = Find.FactionManager.FirstFactionOfDef(FactionDefOf.AncientsHostile);
            if (f == null)
                f = Find.FactionManager.RandomEnemyFaction(false, false, true, TechLevel.Undefined);
            return f;
        }

        public static List<Pawn> Generate(int min, int max, int cap)
        {
            List<Pawn> list = new List<Pawn>();
            Faction faction = HostileFaction();
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("CLE_Convict") ?? PawnKindDefOf.SpaceRefugee;
            int n = Math.Min(cap, Rand.RangeInclusive(min, max));
            for (int i = 0; i < n; i++)
            {
                PawnGenerationRequest r = new PawnGenerationRequest(kind, faction);
                r.ForceNoGear = true;
                r.MustBeCapableOfViolence = true;
                r.AllowedDevelopmentalStages = DevelopmentalStage.Adult;
                Pawn p = PawnGenerator.GeneratePawn(r);
                Dress(p);
                list.Add(p);
            }
            return list;
        }

        /// <summary>Prison orange, so nobody takes them for the ship's people.</summary>
        static readonly Color Orange = new Color(0.86f, 0.42f, 0.13f);

        static void Dress(Pawn p)
        {
            if (p.equipment != null)
                p.equipment.DestroyAllEquipment();
            if (p.inventory != null)
                p.inventory.DestroyAll();
            if (p.apparel == null)
                return;
            foreach (string name in new string[] { "Apparel_Pants", "Apparel_BasicShirt" })
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (def == null || !ApparelUtility.HasPartsToWear(p, def))
                    continue;
                Apparel a = (Apparel)ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
                a.SetColor(Orange, false);
                p.apparel.Wear(a, false);
            }
        }

        public static bool Armed(Pawn p)
        {
            return p.equipment != null && p.equipment.Primary != null;
        }

        public static Thing FindWeapon(Pawn p)
        {
            if (p.Map == null || p.WorkTagIsDisabled(WorkTags.Violent))
                return null;
            Predicate<Thing> ok = delegate (Thing t)
            {
                return t.def.IsWeapon && !t.IsBurning() && !t.def.IsStuff && EquipmentUtility.CanEquip(t, p)
                    && p.CanReserve(t) && !t.Position.Fogged(t.Map);
            };
            return GenClosest.ClosestThingReachable(p.Position, p.Map, ThingRequest.ForGroup(ThingRequestGroup.Weapon),
                PathEndMode.ClosestTouch, TraverseParms.For(p, Danger.Deadly), 9999f, ok);
        }
    }

    /// <summary>Duty step: go and pick up the nearest weapon.</summary>
    public class JobGiver_ArmUp : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            if (Convicts.Armed(pawn))
                return null;
            Thing weapon = Convicts.FindWeapon(pawn);
            if (weapon == null)
                return null;
            Job job = JobMaker.MakeJob(JobDefOf.Equip, weapon);
            job.expiryInterval = 2500;
            return job;
        }
    }

    public class LordToil_ArmUp : LordToil
    {
        const int TimeoutTicks = GenDate.TicksPerDay;

        public override void UpdateAllDuties()
        {
            DutyDef duty = DefDatabase<DutyDef>.GetNamed("CLE_ArmUp");
            foreach (Pawn p in lord.ownedPawns)
                p.mindState.duty = new PawnDuty(duty);
        }

        public override void LordToilTick()
        {
            if (!lord.ownedPawns.Any() || Find.TickManager.TicksGame % 250 != 0)
                return;
            int able = 0, armed = 0, canArm = 0;
            foreach (Pawn p in lord.ownedPawns)
            {
                if (p.Downed || !p.Spawned)
                    continue;
                able++;
                if (Convicts.Armed(p))
                    armed++;
                else if (Convicts.FindWeapon(p) != null)
                    canArm++;
            }
            if (able == 0)
                return;
            bool timedOut = lord.ticksInToil > TimeoutTicks;
            if (armed > 0 && (canArm == 0 || armed == able || timedOut))
                lord.ReceiveMemo("CLE_Armed");
            else if (armed == 0 && (canArm == 0 || timedOut))
                lord.ReceiveMemo("CLE_NoWeapons");
        }
    }

    public class LordJob_EscapedConvicts : LordJob
    {
        public override StateGraph CreateGraph()
        {
            StateGraph graph = new StateGraph();
            LordToil_ArmUp armUp = new LordToil_ArmUp();
            graph.StartingToil = armUp;
            LordToil_AssaultColony assault = new LordToil_AssaultColony();
            graph.AddToil(assault);
            LordToil_ExitMap flee = new LordToil_ExitMap(LocomotionUrgency.Jog, false, false);
            graph.AddToil(flee);
            Transition toAssault = new Transition(armUp, assault);
            toAssault.AddTrigger(new Trigger_Memo("CLE_Armed"));
            graph.AddTransition(toAssault);
            Transition toFlee = new Transition(armUp, flee);
            toFlee.AddTrigger(new Trigger_Memo("CLE_NoWeapons"));
            graph.AddTransition(toFlee);
            return graph;
        }
    }

    /// <summary>
    /// Keeps track of a map's convicts. Any that are up and about but not yet in a group (woken from a casket,
    /// back on their feet after being downed) join one that arms up, so they behave the same however they woke.
    /// </summary>
    public class MapComponent_Convicts : MapComponent
    {
        List<Pawn> convicts = new List<Pawn>();

        public MapComponent_Convicts(Map map) : base(map)
        {
        }

        public static void Track(Map map, Pawn p)
        {
            MapComponent_Convicts comp = map.GetComponent<MapComponent_Convicts>();
            if (comp != null && !comp.convicts.Contains(p))
                comp.convicts.Add(p);
        }

        public override void MapComponentTick()
        {
            if (Find.TickManager.TicksGame % 250 != 0 || convicts.Count == 0)
                return;
            convicts.RemoveAll(delegate (Pawn p) { return p == null || p.Dead || p.Destroyed || p.Faction == null || !p.HostileTo(Faction.OfPlayer) || p.IsPrisonerOfColony; });
            List<Pawn> free = null;
            foreach (Pawn p in convicts)
            {
                if (!p.Spawned || p.Map != map || p.Downed || p.GetLord() != null || p.InMentalState)
                    continue;
                if (free == null)
                    free = new List<Pawn>();
                free.Add(p);
            }
            if (free != null)
                LordMaker.MakeNewLord(free[0].Faction, new LordJob_EscapedConvicts(), map, free);
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref convicts, "convicts", LookMode.Reference);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (convicts == null)
                    convicts = new List<Pawn>();
                convicts.RemoveAll(delegate (Pawn p) { return p == null; });
                // Before 0.9.98 they went by the game's own pirate kind.
                PawnKindDef convict = DefDatabase<PawnKindDef>.GetNamedSilentFail("CLE_Convict");
                foreach (Pawn p in convicts)
                    if (convict != null && p.kindDef != null && p.kindDef.defName == "Pirate")
                        p.kindDef = convict;
            }
        }
    }
}
