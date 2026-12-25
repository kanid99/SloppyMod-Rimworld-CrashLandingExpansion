using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>What drove the ship's computer mad: found out at the place its last orders came from.</summary>
    public enum MadCause { Hive, Sabotage, Laboratory }

    /// <summary>Studied at a research bench: carried there, like a mechanoid datacore.</summary>
    public class CompUsable_AtBench : CompUsable
    {
        public override LocalTargetInfo GetExtraTarget(Pawn pawn)
        {
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForGroup(ThingRequestGroup.ResearchBench),
                PathEndMode.InteractionCell, TraverseParms.For(pawn, Danger.Some), 9999f, delegate (Thing t) { return pawn.CanReserve(t); });
        }

        public override AcceptanceReport CanBeUsedBy(Pawn p, bool forced = false, bool ignoreReserveAndReachable = false)
        {
            AcceptanceReport result = base.CanBeUsedBy(p, forced, ignoreReserveAndReachable);
            if (!result.Accepted)
                return result;
            if (!GetExtraTarget(p).HasThing)
                return "NoResearchBench".Translate().ToString();
            return true;
        }
    }

    /// <summary>The burnt core gives up its last secret: where the signal that changed it came from.</summary>
    public class CompUseEffect_StudyCore : CompUseEffect
    {
        const int DaysLeft = 60;

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.aiSourceFound)
                return "CLE_RecorderNothing".Translate().ToString();
            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            SitePartDef part = DefDatabase<SitePartDef>.GetNamedSilentFail("CLE_SignalSource");
            Map map = usedBy.MapHeld;
            if (w == null || w.aiSourceFound || part == null || map == null)
                return;
            PlanetTile tile;
            if (!TileFinder.TryFindNewSiteTile(out tile, map.Tile, 4, 14, false, null, 0f)
                && !TileFinder.TryFindNewSiteTile(out tile, map.Tile, 2, 30, false, null, 0f))
            {
                Messages.Message("CLE_RecorderNoFix".Translate(), usedBy, MessageTypeDefOf.RejectInput, false);
                return;
            }
            MadComputerMystery.PickCause(w);
            w.aiSitePoints = Mathf.Clamp(StorytellerUtility.DefaultThreatPointsNow(map) * 0.4f, 100f, 1200f);
            string ship = w.shipLabel.NullOrEmpty() ? "ship" : w.shipLabel;
            Site site = SiteMaker.MakeSite(part, tile, null, true, 0f);
            site.customLabel = "CLE_SignalSourceLabel".Translate();
            TimeoutComp timeout = site.GetComponent<TimeoutComp>();
            if (timeout != null)
                timeout.StartTimeout(DaysLeft * GenDate.TicksPerDay);
            Find.WorldObjects.Add(site);
            w.aiSourceFound = true;
            string guards = ("CLE_CoreGuards_" + w.aiCause).Translate();
            Find.LetterStack.ReceiveLetter("CLE_CoreStudiedLabel".Translate(), "CLE_CoreStudiedText".Translate(ship, usedBy.LabelShort, guards, DaysLeft),
                LetterDefOf.PositiveEvent, new LookTargets(site));
            if (!parent.Destroyed)
                parent.Destroy(DestroyMode.Vanish);
        }
    }

    /// <summary>The console at the source of the signal: read, it says why, and what was kept there is yours.</summary>
    public class CompUseEffect_SignalConsole : CompUseEffect
    {
        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.aiAnswered)
                return "CLE_RecorderNothing".Translate().ToString();
            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.aiAnswered)
                return;
            w.aiAnswered = true;
            string ship = w.shipLabel.NullOrEmpty() ? "ship" : w.shipLabel;
            string who = w.aiCulprit != null ? w.aiCulprit.Name : "CLE_Saboteurs".Translate().ToString();
            List<Thing> found = MadComputerMystery.Reward(w.aiCause);
            List<string> names = new List<string>();
            foreach (Thing t in found)
            {
                names.Add(t.LabelCap);
                GenPlace.TryPlaceThing(t, usedBy.Position, usedBy.Map, ThingPlaceMode.Near);
            }
            Find.LetterStack.ReceiveLetter(("CLE_Answer_" + w.aiCause).Translate(), ("CLE_Answer_" + w.aiCause + "_Text").Translate(ship, usedBy.LabelShort, who)
                + "\n\n" + "CLE_AnswerFound".Translate(string.Join(", ", names.ToArray())), LetterDefOf.PositiveEvent, new LookTargets(parent));
        }
    }

    public static class MadComputerMystery
    {
        public static void PickCause(GameComponent_ShipWreck w)
        {
            List<MadCause> causes = new List<MadCause> { MadCause.Laboratory };
            if (Faction.OfMechanoids != null)
                causes.Add(MadCause.Hive);
            w.aiCulprit = Find.FactionManager.RandomEnemyFaction(false, false, false, TechLevel.Industrial);
            if (w.aiCulprit != null)
                causes.Add(MadCause.Sabotage);
            w.aiCause = causes.RandomElement();
        }

        static void Add(List<Thing> list, string defName, int count)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            while (def != null && count > 0)
            {
                Thing t = ThingMaker.MakeThing(def);
                t.stackCount = Math.Min(count, def.stackLimit);
                count -= t.stackCount;
                list.Add(t);
            }
        }

        public static List<Thing> Reward(MadCause cause)
        {
            List<Thing> list = new List<Thing>();
            switch (cause)
            {
                case MadCause.Hive:
                    Add(list, "Plasteel", Rand.RangeInclusive(90, 160));
                    Add(list, "ComponentSpacer", Rand.RangeInclusive(3, 5));
                    break;
                case MadCause.Sabotage:
                    Add(list, "Silver", Rand.RangeInclusive(700, 1200));
                    Add(list, "ComponentSpacer", Rand.RangeInclusive(2, 3));
                    break;
                default:
                    Add(list, "ComponentSpacer", Rand.RangeInclusive(3, 5));
                    Add(list, "MedicineUltratech", Rand.RangeInclusive(2, 4));
                    if (Rand.Chance(0.25f))
                        Add(list, "AIPersonaCore", 1);
                    break;
            }
            return list;
        }

        /// <summary>The computer has burst: its core is left where it stood.</summary>
        public static void DropCore(Map map, IntVec3 at)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_MadCore");
            if (def != null)
                GenPlace.TryPlaceThing(ThingMaker.MakeThing(def), at, map, ThingPlaceMode.Near);
        }
    }

    /// <summary>A small walled station with the console in it, and whoever still holds it.</summary>
    public class GenStep_SignalSource : GenStep
    {
        const int Width = 13, Height = 11;

        public override int SeedPart
        {
            get { return 380214771; }
        }

        static bool Buildable(Map map, CellRect rect)
        {
            foreach (IntVec3 c in rect)
                if (!c.InBounds(map) || !c.GetTerrain(map).affordances.Contains(TerrainAffordanceDefOf.Heavy))
                    return false;
            return true;
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null)
                return;
            CellRect rect = CellRect.CenteredOn(map.Center, Width, Height);
            for (int i = 0; i < 300; i++)
            {
                IntVec3 c = map.Center + new IntVec3(Rand.RangeInclusive(-40, 40), 0, Rand.RangeInclusive(-40, 40));
                CellRect r = CellRect.CenteredOn(c, Width, Height);
                if (!r.ExpandedBy(3).InBounds(map) || !Buildable(map, r))
                    continue;
                rect = r;
                break;
            }
            try
            {
                Build(map, rect, w.aiCause);
                Guard(map, rect, w);
            }
            catch (Exception e)
            {
                Log.Error("[Crash Landing Expansion] Couldn't lay out the source of the signal: " + e);
            }
        }

        static void Build(Map map, CellRect rect, MadCause cause)
        {
            foreach (IntVec3 c in rect.ExpandedBy(1).ClipInsideMap(map))
            {
                List<Thing> things = new List<Thing>(c.GetThingList(map));
                foreach (Thing t in things)
                    if (!(t is Pawn) && !t.Destroyed && t.def.destroyable)
                        t.Destroy(DestroyMode.Vanish);
                RoofDef roof = c.GetRoof(map);
                if (roof != null && rect.Contains(c))
                    map.roofGrid.SetRoof(c, null);
            }
            ThingDef steel = ThingDefOf.Steel;
            IntVec3 door = new IntVec3(rect.CenterCell.x, 0, rect.minZ);
            // An old station gone to ruin, except where someone still lives in it.
            float broken = cause == MadCause.Sabotage ? 0f : 0.07f;
            foreach (IntVec3 c in rect)
            {
                map.terrainGrid.SetTerrain(c, TerrainDefOf.Concrete);
                map.roofGrid.SetRoof(c, RoofDefOf.RoofConstructed);
                bool edge = c.x == rect.minX || c.x == rect.maxX || c.z == rect.minZ || c.z == rect.maxZ;
                if (!edge)
                    continue;
                if (c == door)
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Door, steel), c, map);
                else if (!Rand.Chance(broken))
                    GenSpawn.Spawn(ThingMaker.MakeThing(ThingDefOf.Wall, steel), c, map);
            }
            ThingDef console = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_SignalConsole");
            if (console != null)
                GenSpawn.Spawn(ThingMaker.MakeThing(console), new IntVec3(rect.CenterCell.x, 0, rect.maxZ - 3), map, Rot4.South);
            // What the place was, by what stands in it.
            string[] fittings = cause == MadCause.Laboratory ? new[] { "SimpleResearchBench", "ToolCabinet", "Shelf" }
                : cause == MadCause.Sabotage ? new[] { "Shelf", "Bedroll", "Bedroll" } : new[] { "ToolCabinet", "Shelf" };
            int x = rect.minX + 3;
            foreach (string name in fittings)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                IntVec3 at = new IntVec3(x, 0, rect.minZ + 3);
                x += 3;
                if (Mathf.Abs(at.x - door.x) <= 1)
                {
                    at.x = door.x + 3;
                    x = at.x + 3;
                }
                if (def == null || at.x >= rect.maxX - 1 || !GenSpawn.CanSpawnAt(def, at, map, Rot4.North, false))
                    continue;
                GenSpawn.Spawn(ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null), at, map, Rot4.North);
            }
            ThingDef filth = DefDatabase<ThingDef>.GetNamedSilentFail(cause == MadCause.Laboratory ? "Filth_Ash" : "Filth_Dirt");
            if (filth != null)
                for (int i = 0; i < 14; i++)
                    FilthMaker.TryMakeFilth(rect.ContractedBy(1).RandomCell, map, filth);
        }

        static void Guard(Map map, CellRect rect, GameComponent_ShipWreck w)
        {
            Faction faction = w.aiCause == MadCause.Hive ? Faction.OfMechanoids : w.aiCause == MadCause.Sabotage ? w.aiCulprit : null;
            if (faction == null || (w.aiCause == MadCause.Sabotage && !faction.HostileTo(Faction.OfPlayer)))
                return;   // long abandoned; or they've made peace with you since, and moved out
            PawnGroupMakerParms parms = new PawnGroupMakerParms();
            parms.groupKind = PawnGroupKindDefOf.Combat;
            parms.tile = map.Tile;
            parms.faction = faction;
            parms.points = Mathf.Max(w.aiSitePoints, faction.def.MinPointsToGeneratePawnGroup(PawnGroupKindDefOf.Combat) * 1.05f);
            parms.generateFightersOnly = true;
            List<Pawn> placed = new List<Pawn>();
            foreach (Pawn p in PawnGroupMakerUtility.GeneratePawns(parms).ToList())
            {
                IntVec3 at;
                if (!CellFinder.TryFindRandomCellNear(rect.CenterCell, map, 10, delegate (IntVec3 c) { return c.Standable(map); }, out at))
                    at = CellFinder.RandomClosewalkCellNear(rect.CenterCell, map, 15);
                GenSpawn.Spawn(p, at, map);
                placed.Add(p);
            }
            if (placed.Count > 0)
                LordMaker.MakeNewLord(faction, new LordJob_DefendPoint(rect.CenterCell, 12f, null, false, true), map, placed);
        }
    }
}
