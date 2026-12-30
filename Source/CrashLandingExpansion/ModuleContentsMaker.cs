using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>What lands inside each kind of module.</summary>
    public static class ModuleContentsMaker
    {
        const string Tag = "[Crash Landing Expansion] ";

        static void Drop(ThingDef def, int count, Map map, List<IntVec3> floor, List<Thing> lookAt)
        {
            count = CrashSettings.Goods(def, count);
            if (def == null || count <= 0 || floor.Count == 0)
                return;
            while (count > 0)
            {
                Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
                t.stackCount = Math.Min(count, def.stackLimit);
                count -= t.stackCount;
                Thing placed;
                if (GenPlace.TryPlaceThing(t, floor.RandomElement(), map, ThingPlaceMode.Near, out placed))
                {
                    placed.SetForbidden(true, false);
                    if (lookAt.Count < 1)
                        lookAt.Add(placed);
                }
            }
        }

        /// <summary>
        /// A hold of one kind of cargo: things from the module's categories, about the module's value in all, each
        /// lot a sensible stack. Furniture and art come crated (minified). On the hold's shelves where they stand.
        /// </summary>
        public static void Goods(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, ModuleCrashExtension ext)
        {
            if (ext.goodsCategories == null || floor.Count == 0)
                return;
            List<ThingDef> pool = new List<ThingDef>();
            foreach (string name in ext.goodsCategories)
            {
                ThingCategoryDef cat = DefDatabase<ThingCategoryDef>.GetNamedSilentFail(name);
                if (cat == null)
                    continue;
                foreach (ThingDef d in cat.DescendantThingDefs)
                {
                    if (!pool.Contains(d) && d.tradeability.TraderCanSell() && d.BaseMarketValue > 0f && ThingSetMakerUtility.CanGenerate(d))
                        pool.Add(d);
                }
            }
            if (pool.Count == 0)
                return;
            List<IntVec3> spots = new List<IntVec3>();
            foreach (Thing t in spawned)
            {
                Building_Storage shelf = t as Building_Storage;
                if (shelf != null && !shelf.Destroyed)
                    foreach (IntVec3 c in shelf.OccupiedRect())
                        spots.Add(c);
            }
            if (spots.Count == 0)
                spots = floor;
            float budget = ext.goodsValue.RandomInRange * CrashSettings.Cargo;
            int lots = ext.goodsCount.RandomInRange;
            float each = budget / Math.Max(1, lots);
            for (int i = 0; i < lots && budget > 0f; i++)
            {
                ThingDef def = pool.RandomElement();
                ThingDef stuff = def.MadeFromStuff ? GenStuff.RandomStuffFor(def) : null;
                Thing t = ThingMaker.MakeThing(def, stuff);
                CompQuality q = t.TryGetComp<CompQuality>();
                if (q != null)
                    q.SetQuality(QualityUtility.GenerateQualityTraderItem(), ArtGenerationContext.Outsider);
                float unit = t.MarketValue;
                if (def.stackLimit > 1 && unit > 0f)
                    t.stackCount = Mathf.Clamp(Mathf.RoundToInt(each / unit), 1, def.stackLimit);
                if (def.Minifiable)
                    t = t.TryMakeMinified();
                budget -= t.MarketValue * t.stackCount;
                Thing placed;
                if (GenPlace.TryPlaceThing(t, spots.RandomElement(), map, ThingPlaceMode.Near, out placed))
                {
                    placed.SetForbidden(true, false);
                    if (lookAt.Count < 1)
                        lookAt.Add(placed);
                }
            }
        }

        /// <summary>Insects got into the hold before it fell: their hives are in there with the cargo.</summary>
        public static void Infest(Map map, List<IntVec3> floor, List<Thing> lookAt, int hives)
        {
            Faction insects = Find.FactionManager.OfInsects;
            if (insects == null || floor.Count == 0)
                return;
            for (int i = 0; i < hives; i++)
            {
                IntVec3 at = floor.RandomElement();
                if (!at.Standable(map) || at.GetEdifice(map) != null)
                    continue;
                Thing hive = ThingMaker.MakeThing(ThingDefOf.Hive);
                hive.SetFaction(insects);
                GenSpawn.Spawn(hive, at, map);
                lookAt.Insert(0, hive);
            }
            Drop(ThingDefOf.InsectJelly, Rand.RangeInclusive(20, 60), map, floor, lookAt);
        }

        /// <summary>
        /// A module's fixed loot: on its shelves, if it has any left, and on the floor otherwise. What a paste
        /// dispenser runs on (raw food) goes in its hoppers first.
        /// </summary>
        public static void Loot(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, List<ModuleLoot> loot)
        {
            List<IntVec3> hoppers = new List<IntVec3>();
            foreach (Thing t in spawned)
                if (!t.Destroyed && t.def.building != null && t.def.building.isHopper)
                    hoppers.Add(t.Position);
            List<IntVec3> spots = ShelfCells(spawned);
            spots.RemoveAll(delegate (IntVec3 c) { return hoppers.Contains(c); });
            if (spots.Count == 0)
                spots = floor;
            foreach (ModuleLoot l in loot)
            {
                if (!Rand.Chance(l.chance))
                    continue;
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(l.def);
                if (def == null || !ModuleLanding.FitsShip(def))
                    continue;
                int n = l.count.RandomInRange;
                if (l.hopper && hoppers.Count > 0)
                {
                    // Shared out, one stack at most in each.
                    foreach (IntVec3 h in hoppers)
                        Drop(def, Math.Min(n / hoppers.Count, def.stackLimit), map, new List<IntVec3> { h }, lookAt);
                    continue;
                }
                Drop(def, n, map, spots, lookAt);
            }
        }

        /// <summary>Nutrient paste slopped out of a dispenser that was thrown about: a pool at its front, spatter round it.</summary>
        public static void SpillPaste(Map map, List<Thing> spawned)
        {
            ThingDef paste = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_Filth_NutrientPaste");
            if (paste == null)
                return;
            foreach (Thing t in spawned)
            {
                Building_NutrientPasteDispenser d = t as Building_NutrientPasteDispenser;
                if (d == null || d.Destroyed || !d.Spawned)
                    continue;
                foreach (IntVec3 c in GenRadial.RadialCellsAround(d.InteractionCell, 2.9f, true))
                {
                    if (!c.InBounds(map) || !c.Standable(map))
                        continue;
                    float near = c.DistanceTo(d.InteractionCell);
                    if (near <= 1f || Rand.Chance(near < 2f ? 0.6f : 0.25f))
                        FilthMaker.TryMakeFilth(c, map, paste, near <= 1f ? Rand.RangeInclusive(2, 3) : 1);
                }
            }
        }

        /// <summary>A ship's strongroom: a great deal of gold and silver, and a little jade.</summary>
        public static void Treasure(Map map, List<IntVec3> floor, List<Thing> lookAt)
        {
            Drop(ThingDefOf.Gold, Rand.RangeInclusive(300, 900), map, floor, lookAt);
            Drop(ThingDefOf.Silver, Rand.RangeInclusive(2500, 8000), map, floor, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Jade"), Rand.RangeInclusive(0, 60), map, floor, lookAt);
        }

        /// <summary>
        /// A fuel module: with Odyssey its chemfuel tanks landed with the structure, so they are left part full;
        /// otherwise (or if every tank was torn away) the fuel lands as barrels of chemfuel.
        /// </summary>
        public static void Fuel(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            bool anyTank = false;
            foreach (Thing t in spawned)
            {
                ThingWithComps tank = t as ThingWithComps;
                if (tank == null || tank.Destroyed)
                    continue;
                CompRefuelable fuel = tank.GetComp<CompRefuelable>();
                if (fuel == null)
                    continue;
                float add = fuel.Props.fuelCapacity * Rand.Range(0.2f, 0.7f) - fuel.Fuel;
                if (add > 0f)
                    fuel.Refuel(add);
                anyTank = true;
                if (lookAt.Count < 1)
                    lookAt.Add(tank);
            }
            if (!anyTank)
                Drop(ThingDefOf.Chemfuel, Rand.RangeInclusive(150, 400), map, floor, lookAt);
            else
                Drop(ThingDefOf.Chemfuel, Rand.RangeInclusive(0, 60), map, floor, lookAt);
            // A Save Our Ship 2 ship also carried uranium fuel pods for its reactors and shuttles.
            ThingDef pods = ShipStyle.SosActive ? DefDatabase<ThingDef>.GetNamedSilentFail("ShuttleFuelPods") : null;
            if (pods != null)
                Drop(pods, Rand.RangeInclusive(20, 70), map, floor, lookAt);
        }

        /// <summary>
        /// A power module: a bank of batteries (Save Our Ship 2's capacitors in its ships), still holding some of
        /// their charge. Wire them in and they're the colony's.
        /// </summary>
        public static void Power(Map map, List<IntVec3> deck, List<IntVec3> floor, List<Thing> lookAt)
        {
            HashSet<Thing> seen = new HashSet<Thing>();
            foreach (IntVec3 c in deck)
            {
                if (!c.InBounds(map))
                    continue;
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    ThingWithComps b = things[i] as ThingWithComps;
                    if (b == null || !seen.Add(b))
                        continue;
                    CompPowerBattery battery = b.GetComp<CompPowerBattery>();
                    if (battery == null)
                        continue;
                    if (b.Faction != Faction.OfPlayer && b.def.CanHaveFaction)
                        b.SetFaction(Faction.OfPlayer);
                    battery.AddEnergy(battery.Props.storedEnergyMax * Rand.Range(0.1f, 0.6f));
                    if (lookAt.Count < 1)
                        lookAt.Add(b);
                }
            }
        }

        /// <summary>
        /// A cargo hold: a random mix of goods worth 1,500-4,000 silver, stacked on the hold's shelves where they
        /// survived (on the floor otherwise).
        /// </summary>
        public static void Cargo(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            List<IntVec3> shelves = new List<IntVec3>();
            foreach (Thing t in spawned)
            {
                Building_Storage shelf = t as Building_Storage;
                if (shelf == null || shelf.Destroyed)
                    continue;
                foreach (IntVec3 c in shelf.OccupiedRect())
                    shelves.Add(c);
            }
            List<IntVec3> spots = shelves.Count > 0 ? shelves : floor;
            if (spots.Count == 0)
                return;
            ThingSetMakerParams parms = default(ThingSetMakerParams);
            parms.totalMarketValueRange = new FloatRange(1500f, 4000f);
            parms.countRange = new IntRange(6, 14);
            List<Thing> goods;
            try
            {
                goods = ThingSetMakerDefOf.Reward_ItemsStandard.root.Generate(parms);
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "Couldn't generate cargo: " + e.Message);
                return;
            }
            foreach (Thing t in goods)
            {
                Thing placed;
                if (GenPlace.TryPlaceThing(t, spots.RandomElement(), map, ThingPlaceMode.Near, out placed))
                {
                    placed.SetForbidden(true, false);
                    if (lookAt.Count < 1)
                        lookAt.Add(placed);
                }
            }
        }

        /// <summary>The galley's stores: meals, packaged survival meals and a little beer.</summary>
        public static void Dining(Map map, List<IntVec3> floor, List<Thing> lookAt)
        {
            Drop(ThingDefOf.MealSimple, Rand.RangeInclusive(6, 16), map, floor, lookAt);
            Drop(ThingDefOf.MealFine, Rand.RangeInclusive(0, 8), map, floor, lookAt);
            Drop(ThingDefOf.MealSurvivalPack, Rand.RangeInclusive(10, 25), map, floor, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Beer"), Rand.RangeInclusive(0, 15), map, floor, lookAt);
        }

        /// <summary>
        /// Crew quarters: the people living here were in their bunks when it came down. Some are dead; the rest
        /// are badly hurt and need rescuing.
        /// </summary>
        public static void Habitat(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, Faction shipFaction)
        {
            if (floor.Count == 0)
                return;
            List<IntVec3> beds = new List<IntVec3>();
            foreach (Thing t in spawned)
                if (t is Building_Bed && !t.Destroyed && t.Position.GetFirstPawn(map) == null)
                    beds.Add(t.Position);
            List<Pawn> people = CrewMaker.Generate(3, 6, Math.Max(2, beds.Count), shipFaction);
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < people.Count; i++)
            {
                Pawn p = people[i];
                IntVec3 at = i < beds.Count ? beds[i] : floor.RandomElement();
                if (Rand.Chance(0.35f))
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                CrewMaker.Down(p, true);
                CrewMaker.Hurt(p, Rand.RangeInclusive(0, 2), 6);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                lookAt.Add(p);
            }
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);
        }

        /// <summary>
        /// A cryptosleep bay: most sleepers are still in their caskets, alive and only knocked about. Some
        /// caskets broke open on impact and threw their sleeper out: hurt, sometimes badly, now and then killed,
        /// but better off than anyone awake in the habitat.
        /// </summary>
        /// <summary>
        /// A casket that burst open on impact: replaced where it stood by a wrecked casket (deconstructible scrap),
        /// in the style of the ship it came from.
        /// </summary>
        static void WreckCasket(Building_CryptosleepCasket casket, Map map)
        {
            if (casket == null || casket.Destroyed || casket.HasAnyContents)
                return;
            IntVec3 at = casket.Position;
            Rot4 rot = casket.Rotation;
            casket.Destroy(DestroyMode.Vanish);
            // Vanilla caskets come apart two ways: the lid torn off, or the lid on with its canopy smashed.
            ThingDef wreck = (ShipStyle.SosActive ? DefDatabase<ThingDef>.GetNamedSilentFail("CLE_WreckedShipCasket") : null)
                ?? (Rand.Chance(0.6f) ? DefDatabase<ThingDef>.GetNamedSilentFail("CLE_WreckedCasketOpen") : null)
                ?? DefDatabase<ThingDef>.GetNamedSilentFail("CLE_WreckedCasket");
            if (wreck != null)
            {
                Thing t = ThingMaker.MakeThing(wreck);
                t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.3f, 0.8f)));
                GenSpawn.Spawn(t, at, map, rot, WipeMode.VanishOrMoveAside);
                return;
            }
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            if (slag != null)
                GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), at, map, ThingPlaceMode.Near);
        }

        /// <summary>Set by the scenario when the colonists themselves arrive in a cryptosleep bay.</summary>
        public static StartingCrew Starting;

        public class StartingCrew
        {
            public List<Pawn> colonists = new List<Pawn>();
            public List<Thing> items = new List<Thing>();
            public int injury = 20;
        }

        /// <summary>
        /// The colonists' own bay: no one dies. Some are still asleep in their caskets (open them to wake them);
        /// the rest were thrown clear, hurt as badly as the scenario's injury setting says. The starting gear
        /// landed with them.
        /// </summary>
        static void StartingBay(Map map, List<Thing> spawned, List<Building_CryptosleepCasket> caskets, List<IntVec3> floor, List<Thing> lookAt, StartingCrew crew)
        {
            float severity = Mathf.Clamp01(crew.injury / 100f);
            // Too few caskets for everyone: more are fitted into the bay's rows, as far as there is room.
            MoreCaskets(map, caskets, floor, crew.colonists.Count);
            // Most caskets held: about half the colonists are still asleep, never fewer than one in three.
            int n = crew.colonists.Count;
            int sleepers = Mathf.Clamp(Mathf.RoundToInt(n * Rand.Range(0.4f, 0.65f)), n >= 2 ? Mathf.CeilToInt(n / 3f) : 0, Math.Min(n, caskets.Count));
            for (int i = 0; i < crew.colonists.Count; i++)
            {
                Pawn p = crew.colonists[i];
                Building_CryptosleepCasket casket = i < caskets.Count ? caskets[i] : null;
                if (casket != null && i < sleepers && casket.TryAcceptThing(p, false))
                    continue;
                // Thrown out: the casket burst open and is wrecked. One casket per sleeper, so the bay shows
                // exactly who was in it: a sealed casket for each sleeper, wreckage for each one thrown clear.
                IntVec3 at = casket != null ? casket.Position : Berth(map, spawned, floor);
                WreckCasket(casket, map);
                if (Rand.Chance(severity * 0.6f))
                    CrewMaker.Down(p, false);
                else
                    CrewMaker.Hurt(p, Mathf.RoundToInt(severity * 8f) + Rand.RangeInclusive(0, 1), 5);
                if (p.Dead)
                    continue;
                if (!p.Spawned)
                    CrewMaker.Spawn(p, at, map);
                if (p.Spawned)
                    lookAt.Add(p);
            }
            foreach (Thing t in crew.items)
            {
                if (t.def.CanHaveFaction)
                    t.SetFactionDirect(Faction.OfPlayer);
                if (floor.Count > 0)
                    GenPlace.TryPlaceThing(t, floor.RandomElement(), map, ThingPlaceMode.Near);
            }
        }

        /// <summary>
        /// More caskets for a bay that is short of them, until there are <paramref name="wanted"/> or no more fit:
        /// each beside one of the bay's own, in line with it and facing the same way, clear of doors and of the
        /// spot each casket is opened from. A ship with no caskets in it gets none: its people were in their bunks.
        /// </summary>
        static void MoreCaskets(Map map, List<Building_CryptosleepCasket> caskets, List<IntVec3> floor, int wanted)
        {
            HashSet<IntVec3> space = new HashSet<IntVec3>(floor);
            // Grows as it goes, so a row can carry on from a casket just added.
            for (int i = 0; i < caskets.Count && caskets.Count < wanted; i++)
            {
                Building_CryptosleepCasket own = caskets[i];
                IntVec3 side = own.Rotation.RighthandCell;
                for (int k = 0; k < 2 && caskets.Count < wanted; k++)
                {
                    IntVec3 c = own.Position + (k == 0 ? side : -side);
                    if (!CasketFits(map, own.def, c, own.Rotation, space, caskets))
                        continue;
                    Thing t = ThingMaker.MakeThing(own.def, own.Stuff);
                    if (t.def.CanHaveFaction)
                        t.SetFaction(Faction.OfPlayer);
                    Building_CryptosleepCasket casket = GenSpawn.Spawn(t, c, map, own.Rotation) as Building_CryptosleepCasket;
                    if (casket != null)
                        caskets.Add(casket);
                }
            }
        }

        static bool CasketFits(Map map, ThingDef def, IntVec3 at, Rot4 rot, HashSet<IntVec3> space, List<Building_CryptosleepCasket> caskets)
        {
            CellRect rect = GenAdj.OccupiedRect(at, rot, def.size);
            foreach (IntVec3 c in rect)
            {
                if (!c.InBounds(map) || !space.Contains(c) || !c.Standable(map) || c.GetEdifice(map) != null || c.GetFirstPawn(map) != null)
                    return false;
                foreach (Building_CryptosleepCasket o in caskets)
                    if (o.def.hasInteractionCell && o.InteractionCell == c)
                        return false;
            }
            foreach (IntVec3 c in rect.ExpandedBy(1))
                if (c.InBounds(map) && c.GetEdifice(map) is Building_Door)
                    return false;
            // The way in from a door stays open: caskets block the way, and a full row would shut off the far side.
            for (int i = -8; i <= 8; i++)
            {
                IntVec3 c = at + rot.FacingCell * i;
                if (c.InBounds(map) && c.GetEdifice(map) is Building_Door)
                    return false;
            }
            if (!def.hasInteractionCell)
                return true;
            IntVec3 open = ThingUtility.InteractionCellWhenAt(def, at, rot, map);
            return open.InBounds(map) && open.Standable(map);
        }

        /// <summary>Where someone with no casket was when it came down: a bunk nobody else is in, or somewhere on deck.</summary>
        static IntVec3 Berth(Map map, List<Thing> spawned, List<IntVec3> floor)
        {
            foreach (Thing t in spawned)
                if (t is Building_Bed && !t.Destroyed && t.Spawned && t.Position.GetFirstPawn(map) == null)
                    return t.Position;
            return floor.RandomElement();
        }

        public static void Cryptosleep(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, Faction shipFaction, ModuleCrashExtension ext)
        {
            if (floor.Count == 0)
                return;
            List<Building_CryptosleepCasket> caskets = new List<Building_CryptosleepCasket>();
            foreach (Thing t in spawned)
            {
                Building_CryptosleepCasket c = t as Building_CryptosleepCasket;
                if (c != null && !c.Destroyed)
                {
                    c.SetFaction(Faction.OfPlayer);
                    caskets.Add(c);
                }
            }
            caskets.Shuffle();
            if (Starting != null)
            {
                StartingCrew crew = Starting;
                Starting = null;
                StartingBay(map, spawned, caskets, floor, lookAt, crew);
                return;
            }
            IntRange aboard = ext != null ? ext.crew : new IntRange(3, 6);
            float sleep = ext != null ? ext.sleepChance : 0.65f;
            float death = CrashSettings.Chance(ext != null ? ext.deathChance : 0.1f);
            List<Pawn> people = CrewMaker.Generate(aboard.min, aboard.max, Math.Max(aboard.max, caskets.Count), shipFaction);
            // One casket each, as in the colonists' own bay.
            MoreCaskets(map, caskets, floor, people.Count);
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < people.Count; i++)
            {
                Pawn p = people[i];
                Building_CryptosleepCasket casket = i < caskets.Count ? caskets[i] : null;
                if (casket != null && Rand.Chance(sleep))
                {
                    CrewMaker.Hurt(p, Rand.RangeInclusive(0, 2), 5);
                    if (!p.Dead && casket.TryAcceptThing(p, false))
                    {
                        if (lookAt.Count < 1)
                            lookAt.Add(casket);
                        continue;
                    }
                }
                // Thrown out: the casket is wrecked.
                IntVec3 at = casket != null ? casket.Position : Berth(map, spawned, floor);
                WreckCasket(casket, map);
                if (p.Spawned || p.Dead)
                    continue;
                if (Rand.Chance(death))
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                if (Rand.Chance(0.5f))
                    CrewMaker.Down(p, true);
                else
                    CrewMaker.Hurt(p, Rand.RangeInclusive(2, 4), 6);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                lookAt.Add(p);
            }
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);
        }

        static List<IntVec3> ShelfCells(List<Thing> spawned)
        {
            List<IntVec3> cells = new List<IntVec3>();
            foreach (Thing t in spawned)
            {
                Building_Storage shelf = t as Building_Storage;
                if (shelf != null && !shelf.Destroyed)
                    foreach (IntVec3 c in shelf.OccupiedRect())
                        cells.Add(c);
            }
            return cells;
        }

        /// <summary>
        /// A prison block: convicts awake in their cells when it hit. Some died; some are down; the rest are on
        /// their feet, hurt, hostile and looking for weapons.
        /// </summary>
        public static void PrisonBlock(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            if (floor.Count == 0)
                return;
            List<IntVec3> beds = new List<IntVec3>();
            foreach (Thing t in spawned)
            {
                Building_Bed bed = t as Building_Bed;
                if (bed == null || bed.Destroyed)
                    continue;
                beds.Add(bed.Position);
                // Prisoner beds, orange sheets and all, so the block looks like what it is.
                bed.ForPrisoners = true;
            }
            List<Pawn> convicts = Convicts.Generate(3, 6, 6);
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < convicts.Count; i++)
            {
                Pawn p = convicts[i];
                IntVec3 at = i < beds.Count ? beds[i] : floor.RandomElement();
                float roll = Rand.Value;
                if (roll < 0.25f)
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                if (roll < 0.6f)
                    CrewMaker.Down(p, true);
                else
                    CrewMaker.Hurt(p, Rand.RangeInclusive(2, 4), 6);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                MapComponent_Convicts.Track(map, p);
                lookAt.Add(p);
            }
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);
        }

        /// <summary>
        /// A prisoner transport's cryptosleep bay: most convicts are still asleep in their caskets (open one and
        /// you have a hostile convict on your hands). Those thrown clear are awake, hurt and hostile.
        /// </summary>
        public static void PrisonCryptosleep(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            if (floor.Count == 0)
                return;
            List<Building_CryptosleepCasket> caskets = new List<Building_CryptosleepCasket>();
            foreach (Thing t in spawned)
            {
                Building_CryptosleepCasket c = t as Building_CryptosleepCasket;
                if (c != null && !c.Destroyed)
                {
                    c.SetFaction(Faction.OfPlayer);
                    caskets.Add(c);
                }
            }
            caskets.Shuffle();
            List<Pawn> convicts = Convicts.Generate(3, 6, Math.Max(3, caskets.Count));
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < convicts.Count; i++)
            {
                Pawn p = convicts[i];
                Building_CryptosleepCasket casket = i < caskets.Count ? caskets[i] : null;
                if (casket != null && Rand.Chance(0.65f))
                {
                    CrewMaker.Hurt(p, Rand.RangeInclusive(0, 2), 5);
                    if (!p.Dead && casket.TryAcceptThing(p, false))
                    {
                        MapComponent_Convicts.Track(map, p);
                        if (lookAt.Count < 1)
                            lookAt.Add(casket);
                        continue;
                    }
                }
                IntVec3 at = casket != null ? casket.Position : floor.RandomElement();
                WreckCasket(casket, map);
                if (p.Spawned || p.Dead)
                    continue;
                float roll = Rand.Value;
                if (roll < 0.1f)
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                if (roll < 0.4f)
                    CrewMaker.Down(p, true);
                else
                    CrewMaker.Hurt(p, Rand.RangeInclusive(2, 4), 6);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                MapComponent_Convicts.Track(map, p);
                lookAt.Add(p);
            }
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);
        }

        /// <summary>The ship's armory: a rack of guns and blades, industrial to spacer, on the shelves.</summary>
        public static void Armory(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            List<IntVec3> spots = ShelfCells(spawned);
            if (spots.Count == 0)
                spots = floor;
            if (spots.Count == 0)
                return;
            List<ThingDef> weapons = DefDatabase<ThingDef>.AllDefsListForReading.FindAll(delegate (ThingDef d)
            {
                return d.IsWeapon && !d.IsStuff && d.category == ThingCategory.Item && d.tradeability.TraderCanSell()
                    && d.techLevel >= TechLevel.Industrial && d.techLevel <= TechLevel.Spacer && !d.destroyOnDrop
                    && d.BaseMarketValue < 1500f && d.equipmentType == EquipmentType.Primary;
            });
            // After an outbreak the armory is the ship's own: what its guards were issued with.
            bool issued = CrashReasons.Current == CrashReason.AnomalyOutbreak && ModsConfig.AnomalyActive;
            if (issued)
            {
                List<ThingDef> own = ShipGuards.Arms(ShipGuards.ShipType);
                if (own.Count > 0)
                    weapons = own;
                ShipGuards.StockArmor(map, spots);
            }
            if (weapons.Count == 0)
                return;
            int n = Rand.RangeInclusive(4, 8);
            for (int i = 0; i < n; i++)
            {
                ThingDef def = weapons.RandomElement();
                Thing w = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.RandomStuffFor(def) : null);
                CompQuality q = w.TryGetComp<CompQuality>();
                if (q != null)
                    q.SetQuality(QualityUtility.GenerateQualityTraderItem(), ArtGenerationContext.Outsider);
                Thing placed;
                if (GenPlace.TryPlaceThing(w, spots.RandomElement(), map, ThingPlaceMode.Near, out placed))
                {
                    placed.SetForbidden(true, false);
                    if (lookAt.Count < 1)
                        lookAt.Add(placed);
                }
            }
        }

        /// <summary>The ship's food stores: survival meals, pemmican and sacks of raw food, on the shelves.</summary>
        public static void FoodStore(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            List<IntVec3> spots = ShelfCells(spawned);
            if (spots.Count == 0)
                spots = floor;
            Drop(ThingDefOf.MealSurvivalPack, Rand.RangeInclusive(15, 35), map, spots, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Pemmican"), Rand.RangeInclusive(40, 120), map, spots, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("RawRice"), Rand.RangeInclusive(60, 200), map, spots, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("RawPotatoes"), Rand.RangeInclusive(0, 150), map, spots, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("RawCorn"), Rand.RangeInclusive(0, 150), map, spots, lookAt);
        }

        /// <summary>The ship's resource hold: steel, components, plasteel, cloth and timber, on the shelves.</summary>
        public static void ResourceHold(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            List<IntVec3> spots = ShelfCells(spawned);
            if (spots.Count == 0)
                spots = floor;
            Drop(ThingDefOf.Steel, Rand.RangeInclusive(150, 400), map, spots, lookAt);
            Drop(ThingDefOf.ComponentIndustrial, Rand.RangeInclusive(5, 15), map, spots, lookAt);
            Drop(ThingDefOf.Plasteel, Rand.RangeInclusive(20, 60), map, spots, lookAt);
            Drop(ThingDefOf.Cloth, Rand.RangeInclusive(50, 150), map, spots, lookAt);
            Drop(ThingDefOf.WoodLog, Rand.RangeInclusive(100, 250), map, spots, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Uranium"), Rand.RangeInclusive(0, 20), map, spots, lookAt);
        }

        /// <summary>
        /// An ore hold: what comes out of the ground and nothing else. Mostly one ore, some of a second, and loose
        /// rock on the deck. The ores are whatever this game's mountains hold, so other mods' ores turn up too.
        /// </summary>
        public static void OreHold(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, ModuleCrashExtension ext)
        {
            if (floor.Count == 0)
                return;
            Dictionary<ThingDef, float> ores = new Dictionary<ThingDef, float>();
            ThingCategoryDef made = DefDatabase<ThingCategoryDef>.GetNamedSilentFail("Manufactured");
            foreach (ThingDef rock in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (rock.building == null || !rock.building.isResourceRock || rock.building.mineableThing == null)
                    continue;
                ThingDef ore = rock.building.mineableThing;
                // Compacted machinery is dug up too, but it's no ore.
                if (rock.building.mineableScatterCommonality <= 0f || ore.BaseMarketValue <= 0f || ore == ThingDefOf.ComponentIndustrial
                    || (made != null && ore.thingCategories != null && ore.thingCategories.Contains(made)))
                    continue;
                float w;
                ores.TryGetValue(ore, out w);
                ores[ore] = w + rock.building.mineableScatterCommonality;
            }
            if (ores.Count == 0)
                ores[ThingDefOf.Steel] = 1f;
            List<IntVec3> spots = ShelfCells(spawned);
            if (spots.Count == 0)
                spots = floor;
            float value = ext.goodsValue.RandomInRange;
            ThingDef main = ores.Keys.RandomElementByWeight(delegate (ThingDef d) { return ores[d]; });
            ores.Remove(main);
            bool mixed = ores.Count > 0;
            Drop(main, OreCount(main, value * (mixed ? 0.75f : 1f)), map, spots, lookAt);
            if (mixed)
            {
                ThingDef second = ores.Keys.RandomElementByWeight(delegate (ThingDef d) { return ores[d]; });
                Drop(second, OreCount(second, value * 0.25f), map, spots, lookAt);
            }
            // Waste rock that was still to be sorted out.
            List<ThingDef> chunks = new List<ThingDef>();
            foreach (ThingDef d in DefDatabase<ThingDef>.AllDefsListForReading)
                if (d.thingCategories != null && d.thingCategories.Contains(ThingCategoryDefOf.StoneChunks))
                    chunks.Add(d);
            if (chunks.Count > 0)
                Drop(chunks.RandomElement(), Rand.RangeInclusive(3, 6), map, floor, lookAt);
        }

        static int OreCount(ThingDef ore, float value)
        {
            return Mathf.Clamp(Mathf.RoundToInt(value / ore.BaseMarketValue), 1, ore.stackLimit * 8);
        }

        /// <summary>
        /// The ship's sickbay: medicine on the shelf, and now and then the ship's doctor or a patient, hurt, in one
        /// of the beds.
        /// </summary>
        public static void Medical(Map map, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt, Faction shipFaction)
        {
            List<IntVec3> spots = ShelfCells(spawned);
            if (spots.Count == 0)
                spots = floor;
            Drop(ThingDefOf.MedicineIndustrial, Rand.RangeInclusive(10, 25), map, spots, lookAt);
            Drop(ThingDefOf.MedicineHerbal, Rand.RangeInclusive(5, 20), map, spots, lookAt);
            Drop(ThingDefOf.MedicineUltratech, Rand.RangeInclusive(0, 3), map, spots, lookAt);
            if (!CrewMaker.Quota.HasValue && !Rand.Chance(0.5f))
                return;
            List<IntVec3> beds = new List<IntVec3>();
            foreach (Thing t in spawned)
                if (t is Building_Bed && !t.Destroyed)
                    beds.Add(t.Position);
            List<Pawn> people = CrewMaker.Generate(1, 2, 2, shipFaction);
            for (int i = 0; i < people.Count; i++)
            {
                Pawn p = people[i];
                CrewMaker.Down(p, true);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, i < beds.Count ? beds[i] : floor.RandomElement(), map);
                lookAt.Add(p);
            }
        }

        /// <summary>
        /// The livestock hold: a few farm animals of one or two kinds, already tame, some hurt or killed in the
        /// crash, and the hay they were eating.
        /// </summary>
        public static void Livestock(Map map, List<IntVec3> floor, List<Thing> lookAt)
        {
            if (floor.Count == 0)
                return;
            List<PawnKindDef> kinds = new List<PawnKindDef>();
            foreach (string name in new string[] { "Chicken", "Duck", "Cow", "Pig", "Goat", "Sheep", "Alpaca", "Yak" })
            {
                PawnKindDef k = DefDatabase<PawnKindDef>.GetNamedSilentFail(name);
                if (k != null)
                    kinds.Add(k);
            }
            if (kinds.Count == 0)
                return;
            List<PawnKindDef> herd = new List<PawnKindDef> { kinds.RandomElement() };
            if (Rand.Chance(0.5f))
                herd.Add(kinds.RandomElement());
            int n = Rand.RangeInclusive(3, 8);
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < n; i++)
            {
                Pawn a = PawnGenerator.GeneratePawn(new PawnGenerationRequest(herd.RandomElement(), Faction.OfPlayer));
                IntVec3 at = floor.RandomElement();
                if (Rand.Chance(0.2f))
                {
                    CrewMaker.SpawnDead(a, at, map, bodies);
                    continue;
                }
                CrewMaker.Hurt(a, Rand.RangeInclusive(0, 3), 6);
                if (a.Dead)
                    continue;
                CrewMaker.Spawn(a, at, map);
                if (lookAt.Count < 1)
                    lookAt.Add(a);
            }
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Hay"), Rand.RangeInclusive(50, 200), map, floor, lookAt);
        }

        /// <summary>
        /// A reactor room: Crash Landing's crashed reactor, cracked (a quarter to half health) and nearly out of
        /// uranium. With Odyssey it landed with the room; otherwise it is set down where the room would have been.
        /// </summary>
        public const string SaveOurShip = "kentington.saveourship2";

        public static void Reactor(Map map, IntVec3 center, List<Thing> spawned, List<IntVec3> floor, List<Thing> lookAt)
        {
            // With Save Our Ship 2 the room holds its fission reactor (10,000 W, burns uranium fuel pods);
            // otherwise Crash Landing's own crashed reactor (4,000 W, burns uranium).
            bool sos = ShipStyle.SosActive && DefDatabase<ThingDef>.GetNamedSilentFail("Ship_Reactor") != null;
            ThingDef reactorDef = DefDatabase<ThingDef>.GetNamedSilentFail(sos ? "Ship_Reactor" : "Ship_Reactor_CrashLanded");
            if (reactorDef == null)
                return;
            Thing reactor = null;
            foreach (Thing t in spawned)
            {
                if (t.def == reactorDef && !t.Destroyed)
                {
                    reactor = t;
                    break;
                }
            }
            if (reactor == null)
                reactor = GenSpawn.Spawn(ThingMaker.MakeThing(reactorDef), center, map, reactorDef.rotatable ? Rot4.Random : Rot4.North, WipeMode.VanishOrMoveAside);
            if (reactor == null || reactor.Destroyed)
                return;
            // Save Our Ship 2's reactor can blow if badly damaged, so it lands battered but above its wick.
            FloatRange health = sos ? new FloatRange(0.35f, 0.6f) : new FloatRange(0.25f, 0.5f);
            reactor.HitPoints = Mathf.Max(1, Mathf.RoundToInt(reactor.MaxHitPoints * health.RandomInRange));
            CompRefuelable fuel = reactor.TryGetComp<CompRefuelable>();
            if (fuel != null)
            {
                float keep = sos ? Rand.Range(40f, 120f) : Rand.Range(3f, 10f);
                if (fuel.Fuel > keep)
                    fuel.ConsumeFuel(fuel.Fuel - keep);
                else if (fuel.Fuel < keep)
                    fuel.Refuel(keep - fuel.Fuel);
            }
            if (sos)
                Drop(DefDatabase<ThingDef>.GetNamedSilentFail("ShuttleFuelPods"), Rand.RangeInclusive(0, 30), map, floor, new List<Thing>());
            lookAt.Insert(0, reactor);
        }

        /// <summary>
        /// A containment module: bioferrite and shards, and the bodies of the crew who ran it. Some time after the
        /// crash, the dead rise as shamblers.
        /// </summary>
        public static void Anomaly(Map map, List<IntVec3> floor, List<Thing> lookAt)
        {
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Bioferrite"), Rand.RangeInclusive(40, 100), map, floor, lookAt);
            Drop(DefDatabase<ThingDef>.GetNamedSilentFail("Shard"), Rand.RangeInclusive(1, 3), map, floor, lookAt);
            if (!ModsConfig.AnomalyActive || floor.Count == 0)
                return;
            List<Corpse> dead = new List<Corpse>();
            int crew = Rand.RangeInclusive(2, 4);
            for (int i = 0; i < crew; i++)
            {
                Pawn pawn = PawnGenerator.GeneratePawn(new PawnGenerationRequest(PawnKindDefOf.Colonist, null));
                if (CrewMaker.FromThePast)
                    CrewMaker.Antiquate(pawn);
                GenSpawn.Spawn(pawn, floor.RandomElement(), map);
                pawn.Kill(null);
                if (pawn.Corpse != null)
                {
                    dead.Add(pawn.Corpse);
                    pawn.Corpse.SetForbidden(true, false);
                }
            }
            if (dead.Count == 0)
                return;
            lookAt.Add(dead[0]);
            ThingDef riserDef = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_DelayedRise");
            if (riserDef == null)
                return;
            DelayedRise riser = (DelayedRise)ThingMaker.MakeThing(riserDef);
            riser.corpses = dead;
            riser.ticksLeft = Rand.RangeInclusive(2500, 10000);
            GenSpawn.Spawn(riser, dead[0].Position, map);
        }

        /// <summary>
        /// A vehicle bay. First the ship's own shuttle, from the ship it fell from: one of Save Our Ship 2's
        /// shuttles from one of its ships, Odyssey's passenger shuttle from a gravship. Then a ground vehicle or two
        /// from Vehicle Framework mods (Vanilla Vehicles Expanded and the like). All battered; repair and refuel
        /// them and they're the colony's. With none of those mods, the bay holds a crashed shuttle's hulk and its
        /// spilled fuel.
        /// </summary>
        public static void Vehicles(Map map, List<IntVec3> deck, List<IntVec3> floor, List<Thing> lookAt)
        {
            HashSet<IntVec3> space = new HashSet<IntVec3>(floor);
            List<ThingDef> shuttles = new List<ThingDef>();
            List<ThingDef> ground = new List<ThingDef>();
            FrameworkVehicles(shuttles, ground);
            int landed = 0;

            // The ship's own shuttle.
            if (Rand.Chance(0.75f))
            {
                if (ShipStyle.SosActive && shuttles.Count > 0)
                {
                    if (SpawnFrameworkVehicle(map, shuttles.RandomElement(), space, lookAt))
                        landed++;
                }
                else if (!ShipStyle.SosActive && ModsConfig.OdysseyActive)
                {
                    ThingDef passenger = DefDatabase<ThingDef>.GetNamedSilentFail("PassengerShuttle");
                    if (passenger != null && SpawnBuiltVehicle(map, passenger, space, lookAt))
                        landed++;
                }
            }

            // Ground vehicles.
            int wanted = Rand.RangeInclusive(1, 2) - landed;
            for (int n = 0; n < Math.Max(wanted, landed == 0 ? 1 : 0) && ground.Count > 0; n++)
            {
                if (SpawnFrameworkVehicle(map, ground.RandomElement(), space, lookAt))
                    landed++;
            }

            if (landed > 0)
                return;
            // Nothing that drives or flies: the hulk of a shuttle, and its fuel spilled across the deck.
            ThingDef hulk = DefDatabase<ThingDef>.GetNamedSilentFail("ShuttleCrashed");
            IntVec3 at;
            Rot4 rot;
            if (hulk != null && TryFindVehicleSpot(map, hulk, space, out at, out rot))
            {
                Thing t = GenSpawn.Spawn(ThingMaker.MakeThing(hulk), at, map, rot);
                lookAt.Add(t);
                foreach (IntVec3 c in t.OccupiedRect())
                    space.Remove(c);
            }
            Thing fuel = ThingMaker.MakeThing(ThingDefOf.Chemfuel);
            fuel.stackCount = Rand.RangeInclusive(30, 80);
            if (space.Count > 0)
                GenPlace.TryPlaceThing(fuel, space.RandomElement(), map, ThingPlaceMode.Near);
        }

        /// <summary>
        /// Vehicle Framework's vehicles that fit in a bay, sorted into ship's shuttles (Save Our Ship 2's) and the
        /// rest. Leaves both empty without Vehicle Framework.
        /// </summary>
        static void FrameworkVehicles(List<ThingDef> shuttles, List<ThingDef> ground)
        {
            Type vehicleDefType = AccessTools.TypeByName("Vehicles.VehicleDef");
            if (vehicleDefType == null)
                return;
            FieldInfo typeField = AccessTools.Field(vehicleDefType, "type");
            FieldInfo buildField = AccessTools.Field(vehicleDefType, "buildDef");
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefsListForReading)
            {
                if (!vehicleDefType.IsInstanceOfType(def))
                    continue;
                if (buildField != null && buildField.GetValue(def) == null)
                    continue;   // not a buildable vehicle (event-only, abstract helpers)
                string kind = typeField != null ? Convert.ToString(typeField.GetValue(def)) : "Land";
                if (kind == "Sea")
                    continue;
                if (def.size.x > 7 || def.size.z > 7)
                    continue;
                string pkg = def.modContentPack != null ? def.modContentPack.PackageId.ToLowerInvariant() : "";
                if (pkg == ShipStyle.SaveOurShip)
                    shuttles.Add(def);
                else if (ModuleLanding.FitsShip(def))
                    ground.Add(def);
            }
        }

        static bool SpawnFrameworkVehicle(Map map, ThingDef pick, HashSet<IntVec3> space, List<Thing> lookAt)
        {
            Type spawner = AccessTools.TypeByName("Vehicles.VehicleSpawner");
            MethodInfo spawn = spawner != null ? AccessTools.Method(spawner, "SpawnVehicleRandomized") : null;
            IntVec3 at;
            Rot4 rot;
            if (spawn == null || !TryFindVehicleSpot(map, pick, space, out at, out rot))
                return false;
            try
            {
                Thing vehicle = (Thing)spawn.Invoke(null, new object[] { pick, at, map, Faction.OfPlayer, (Rot4?)rot, false });
                if (vehicle == null)
                    return false;
                foreach (IntVec3 c in vehicle.OccupiedRect())
                    space.Remove(c);
                for (int i = 0; i < 3; i++)
                    vehicle.TakeDamage(new DamageInfo(DamageDefOf.Blunt, Rand.Range(10, 40)));
                lookAt.Add(vehicle);
                return true;
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "Couldn't land a " + pick.defName + " in the vehicle bay: " + (e.InnerException ?? e).Message);
                return false;
            }
        }

        /// <summary>A vehicle that is a building, like Odyssey's passenger shuttle: set down built, battered, the colony's.</summary>
        static bool SpawnBuiltVehicle(Map map, ThingDef def, HashSet<IntVec3> space, List<Thing> lookAt)
        {
            IntVec3 at;
            Rot4 rot;
            if (!TryFindVehicleSpot(map, def, space, out at, out rot))
                return false;
            Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            if (t.def.CanHaveFaction)
                t.SetFaction(Faction.OfPlayer);
            if (t.def.useHitPoints)
                t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.4f, 0.8f)));
            GenSpawn.Spawn(t, at, map, rot);
            foreach (IntVec3 c in t.OccupiedRect())
                space.Remove(c);
            lookAt.Add(t);
            return true;
        }

        /// <summary>
        /// The bridge: the officers on watch when the ship went down, most of them dead or badly hurt, the captain
        /// with a sidearm. Components can be pulled from the wrecked stations, and now and then the ship's AI core
        /// came through intact.
        /// </summary>
        public static void Bridge(Map map, List<IntVec3> floor, List<Thing> lookAt, Faction shipFaction)
        {
            if (floor.Count == 0)
                return;
            List<Pawn> officers = CrewMaker.Generate(2, 4, 4, shipFaction);
            List<Thing> bodies = new List<Thing>();
            for (int i = 0; i < officers.Count; i++)
            {
                Pawn p = officers[i];
                if (i == 0)
                    Arm(p, Rand.Chance(0.5f) ? "Gun_Autopistol" : "Gun_MachinePistol");
                IntVec3 at = floor.RandomElement();
                if (Rand.Chance(0.45f))
                {
                    CrewMaker.SpawnDead(p, at, map, bodies);
                    continue;
                }
                CrewMaker.Down(p, true);
                CrewMaker.Hurt(p, Rand.RangeInclusive(0, 2), 6);
                if (p.Dead)
                    continue;
                CrewMaker.Spawn(p, at, map);
                lookAt.Add(p);
            }
            if (lookAt.Count == 0 && bodies.Count > 0)
                lookAt.Add(bodies[0]);

            Loot(map, floor, ThingDefOf.ComponentIndustrial, Rand.RangeInclusive(2, 5), lookAt, false);
            Loot(map, floor, ThingDefOf.ComponentSpacer, Rand.RangeInclusive(0, 2), lookAt, false);
            if (Rand.Chance(0.12f))
                Loot(map, floor, ThingDefOf.AIPersonaCore, 1, lookAt, true);
        }

        static void Arm(Pawn p, string weapon)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(weapon);
            if (def == null || p.equipment == null || p.equipment.Primary != null)
                return;
            p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null));
        }

        static void Loot(Map map, List<IntVec3> floor, ThingDef def, int count, List<Thing> lookAt, bool look)
        {
            count = CrashSettings.Goods(def, count);
            if (def == null || count < 1)
                return;
            Thing t = ThingMaker.MakeThing(def);
            t.stackCount = count;
            if (GenPlace.TryPlaceThing(t, floor.RandomElement(), map, ThingPlaceMode.Near) && look)
                lookAt.Add(t);
        }

        static bool TryFindVehicleSpot(Map map, ThingDef def, HashSet<IntVec3> space, out IntVec3 at, out Rot4 rot)
        {
            Rot4[] rots = def.rotatable ? new Rot4[] { Rot4.North, Rot4.East, Rot4.South, Rot4.West } : new Rot4[] { Rot4.North };
            foreach (IntVec3 c in space.InRandomOrder())
            {
                foreach (Rot4 r in rots)
                {
                    bool ok = true;
                    foreach (IntVec3 x in GenAdj.OccupiedRect(c, r, def.size))
                    {
                        if (!space.Contains(x) || !x.Standable(map))
                        {
                            ok = false;
                            break;
                        }
                    }
                    if (ok)
                    {
                        at = c;
                        rot = r;
                        return true;
                    }
                }
            }
            at = IntVec3.Invalid;
            rot = Rot4.North;
            return false;
        }
    }

    /// <summary>Holds the dead crew of a crashed containment module until they rise as shamblers.</summary>
    public class DelayedRise : Thing
    {
        public List<Corpse> corpses = new List<Corpse>();
        public int ticksLeft = 5000;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref corpses, "corpses", LookMode.Reference);
            Scribe_Values.Look(ref ticksLeft, "ticksLeft", 5000);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && corpses == null)
                corpses = new List<Corpse>();
        }

        protected override void Tick()
        {
            base.Tick();
            if (--ticksLeft > 0)
                return;
            List<Thing> risen = new List<Thing>();
            if (ModsConfig.AnomalyActive)
            {
                foreach (Corpse corpse in corpses)
                {
                    if (corpse == null || corpse.Destroyed || !corpse.Spawned || corpse.InnerPawn == null)
                        continue;
                    Pawn pawn = corpse.InnerPawn;
                    try
                    {
                        MutantUtility.ResurrectAsShambler(pawn, -1, Faction.OfEntities);
                        if (pawn.Spawned)
                            risen.Add(pawn);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[Crash Landing Expansion] A crew corpse couldn't rise: " + e.Message);
                    }
                }
            }
            if (risen.Count > 0)
                Find.LetterStack.ReceiveLetter("CLE_ShamblersRiseLabel".Translate(), "CLE_ShamblersRiseText".Translate(risen.Count),
                    LetterDefOf.ThreatSmall, new LookTargets(risen));
            Destroy();
        }
    }
}
