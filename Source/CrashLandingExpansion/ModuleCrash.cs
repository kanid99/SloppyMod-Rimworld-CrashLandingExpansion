using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public enum ModuleContents
    {
        None,
        Treasure,
        Anomaly,
        Vehicles,
        Fuel,
        Reactor,
        Cargo,
        Dining,
        Habitat,
        Cryptosleep,
        PrisonBlock,
        PrisonCryptosleep,
        Armory,
        FoodStore,
        ResourceHold,
        Medical,
        Livestock,
        Bridge,
        Power,
        Goods,
        Infested,
        OreHold
    }

    /// <summary>
    /// Describes a crashing ship module, on its IncidentDef: what falls (a skyfaller), the structure it lands as
    /// (a prefab, with Odyssey), what is inside, and the letter. The IncidentDef can then be listed in Crash Landing's
    /// crash templates and this mod's crash plans like any of Crash Landing's own parts.
    /// </summary>
    public class ModuleCrashExtension : DefModExtension
    {
        public ThingDef skyfaller;
        public string prefab;
        /// <summary>Alternative structures; one is picked at random when <see cref="prefab"/> is empty.</summary>
        public List<string> prefabs;                 // a PrefabDef, used with Odyssey; without it the contents land in a pile of wreckage
        public IntVec2 size = new IntVec2(7, 7);
        public ModuleContents contents = ModuleContents.None;
        public int fires = 4;
        public float wallBreakChance = 0.15f;
        public string letterLabel;
        public string letterText;
        public string letterTextNoBiotech;     // optional, for modules that behave differently without Biotech
        public LetterDef letterDef;
        /// <summary>Optional fittings from other mods, set down on free deck if their def exists.</summary>
        public List<ModuleExtra> extras;
        /// <summary>Versions of the module used instead when another mod is active (first match wins).</summary>
        public List<ModuleVariant> modVariants;
        /// <summary>For Goods: the thing categories the cargo is drawn from, its total value and how many lots.</summary>
        public List<string> goodsCategories;
        public FloatRange goodsValue = new FloatRange(1500f, 3500f);
        public IntRange goodsCount = new IntRange(5, 10);
        /// <summary>Items set down in the module whatever its contents.</summary>
        public List<ModuleLoot> loot;
        /// <summary>For Infested: how many insect hives took the module over.</summary>
        public IntRange hives = new IntRange(2, 3);
        /// <summary>For Cryptosleep: how many aboard, the chance each stayed asleep in a working casket, and the
        /// chance one thrown out didn't survive.</summary>
        public IntRange crew = new IntRange(3, 6);
        public float sleepChance = 0.65f;
        public float deathChance = 0.1f;
        /// <summary>
        /// Part of the aggressor's ship (Shot Down): it lands as their kind of ship, with their armed crew aboard,
        /// some of them still fighting.
        /// </summary>
        public bool enemy;
        /// <summary>The ship's bow (the bridge): shaped only as a tapered nose, on the side away from the door.</summary>
        public bool bow;
        public IntRange hostiles = new IntRange(2, 4);

        public ModuleVariant ActiveVariant
        {
            get
            {
                if (modVariants != null)
                    foreach (ModuleVariant v in modVariants)
                        if (!v.mod.NullOrEmpty() && ModsConfig.IsActive(v.mod)
                            && (v.mod != ShipStyle.SaveOurShip || ShipStyle.SosActive))
                            return v;
                return null;
            }
        }
    }

    public class ModuleVariant
    {
        public string mod;           // packageId
        public string prefab;
        public string letterText;
    }

    public class ModuleLoot
    {
        public string def;
        public IntRange count = new IntRange(1, 1);
        public float chance = 1f;
        /// <summary>Goes in the module's hoppers, if any are left.</summary>
        public bool hopper;
    }

    /// <summary>
    /// A fitting that depends on another mod or on the ship (Save Our Ship 2's life support, Vanilla Gravship
    /// Expanded's consoles). With <see cref="cells"/> it has a set place in the module's layout, in the layout's
    /// own coordinates and facing (turned with the module): one there per cell, each at its chance, only where
    /// it fits; when several are listed for the same cell, the first that is placed takes it. Without cells it
    /// goes wherever it fits.
    /// </summary>
    public class ModuleExtra
    {
        public string def;
        public string stuff;
        public int count = 1;
        public float chance = 1f;
        public List<IntVec3> cells;
        public RotationDirection rotation = RotationDirection.None;
    }

    /// <summary>Drops one module: finds room for its structure near where the crash is happening and sends it down.</summary>
    public class IncidentWorker_ModuleCrash : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            ModuleCrashExtension ext = def.GetModExtension<ModuleCrashExtension>();
            if (map == null || ext == null || ext.skyfaller == null)
                return false;
            IntVec3 cell;
            if (!ModuleLanding.TryFindSite(map, parms.spawnCenter, ext.size, out cell))
                return false;
            ModuleSkyfaller faller = (ModuleSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller, ThingDefOf.ShipChunk);
            faller.module = def;
            faller.shipFaction = parms.faction;
            faller.kind = ShipStyle.Current;
            if (ext.enemy)
            {
                // The aggressor's ship, not ours.
                GameComponent_CrashBattle battle = GameComponent_CrashBattle.Get;
                faller.shipFaction = battle != null ? battle.LiveAggressor : null;
                if (battle != null && battle.aggressorKind != ShipKind.Random)
                    faller.kind = battle.aggressorKind;
            }
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }

    /// <summary>The falling module. It explodes on impact like any skyfaller, then the module lands in its place.</summary>
    public class ModuleSkyfaller : Skyfaller
    {
        public IncidentDef module;
        public Faction shipFaction;
        public ShipKind kind = ShipKind.Random;   // the ship it fell from
        /// <summary>The game's start: the colonists ride down in it (in its container), landing in its bay.</summary>
        public bool carriesStart;
        public int injury = 20;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Defs.Look(ref module, "module");
            Scribe_References.Look(ref shipFaction, "shipFaction");
            Scribe_Values.Look(ref kind, "kind", ShipKind.Random);
            Scribe_Values.Look(ref carriesStart, "carriesStart", false);
            Scribe_Values.Look(ref injury, "injury", 20);
        }

        IntVec2 Footprint
        {
            get
            {
                ModuleCrashExtension ext = module != null ? module.GetModExtension<ModuleCrashExtension>() : null;
                return ext != null ? ext.size : new IntVec2(5, 5);
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            CrashFall.Draw(drawLoc, Position, Footprint, angle, TimeInAnimation, thingIDNumber, CrashFall.ArtFor(module));
        }

        protected override void Tick()
        {
            base.Tick();
            if (Spawned && !hasImpacted)
                CrashFall.Trail(DrawPos, Map, Footprint, ageTicks);
        }

        // The ship chunk it carries is only for looks while falling; the module lands in its place.
        protected override void SpawnThings()
        {
            innerContainer.ClearAndDestroyContents();
        }

        protected override void Impact()
        {
            Map map = Map;
            IntVec3 cell = Position;
            IncidentDef landed = module;
            Faction faction = shipFaction;
            ModuleContentsMaker.StartingCrew crew = carriesStart ? StartImpact.TakeCrew(innerContainer, injury) : null;
            IntVec2 size = Footprint;
            int side = Math.Min(size.x, size.z);   // it may come to rest turned any way: what's under it whichever way that is
            if (landed != null)
                Crushed.Under(map, new CellRect(cell.x - side / 2, cell.z - side / 2, side, side));
            base.Impact();
            if (map == null || landed == null)
                return;
            CrashFall.Impact(map, new CellRect(cell.x - size.x / 2, cell.z - size.z / 2, size.x, size.z));
            ShipStyle.Override = kind == ShipKind.Random ? (ShipKind?)null : kind;
            ModuleContentsMaker.Starting = crew;
            try
            {
                if (crew != null)
                    ModuleLanding.LandModule(landed, map, cell, Rot4.Random, faction, new List<Thing>(), false);
                else
                    ModuleLanding.Land(landed, map, cell, faction);
            }
            finally
            {
                ShipStyle.Override = null;
                StartImpact.SetDownLeftovers(map, cell);
            }
        }
    }

    public static class ModuleLanding
    {
        static TerrainAffordanceDef walkable;

        /// <summary>
        /// Whether the ground here can carry a ship's deck: whatever a gravship's substructure can be laid on
        /// (land, shallow water, marsh, mud), not deep water, chasms or lava. Ignores any deck already there.
        /// </summary>
        public static bool Holds(Map map, IntVec3 c)
        {
            TerrainDef t = map.terrainGrid.BaseTerrainAt(c);
            if (t == null || t.passability == Traversability.Impassable)
                return false;
            if (walkable == null)
                walkable = DefDatabase<TerrainAffordanceDef>.GetNamedSilentFail("Walkable");
            if (walkable == null || t.affordances == null)
                return true;
            return t.affordances.Contains(walkable);
        }

        /// <summary>
        /// The part of a wreck over ground that can't carry it (deep water and the like) is gone: its deck, and
        /// whatever stood on it, sank. Those cells are taken out of <paramref name="deck"/>.
        /// </summary>
        public static void Sink(Map map, List<IntVec3> deck)
        {
            List<IntVec3> lost = new List<IntVec3>();
            foreach (IntVec3 c in deck)
            {
                if (c.InBounds(map) && !Holds(map, c))
                    lost.Add(c);
            }
            if (lost.Count == 0)
                return;
            foreach (IntVec3 c in lost)
            {
                List<Thing> things = new List<Thing>(c.GetThingList(map));
                for (int i = 0; i < things.Count; i++)
                {
                    Thing t = things[i];
                    if (t.Destroyed || t is Pawn)
                        continue;
                    Building_Casket casket = t as Building_Casket;
                    if (casket != null && casket.HasAnyContents)
                        continue;
                    t.Destroy(DestroyMode.Vanish);
                }
                TerrainDef f = map.terrainGrid.FoundationAt(c);
                if (f != null && f.IsSubstructure)
                    map.terrainGrid.RemoveFoundation(c, false);
            }
            HashSet<IntVec3> gone = new HashSet<IntVec3>(lost);
            deck.RemoveAll(delegate (IntVec3 c) { return gone.Contains(c); });
        }

        /// <summary>
        /// How well a wreck would sit on <paramref name="rect"/>: -1 if it can't land there at all (off the map,
        /// under mountain, on the colony's buildings, more than <paramref name="sinkShare"/> of it over deep water,
        /// or too many obstacles), otherwise lower is better (less of it lost, fewer obstacles flattened).
        /// </summary>
        static int Score(Map map, CellRect rect, float sinkShare, float blockShare, bool fogBlocks)
        {
            if (!rect.InBounds(map))
                return -1;
            int sunk = 0, blocked = 0;
            int maxSunk = (int)(rect.Area * sinkShare), maxBlocked = (int)(rect.Area * blockShare);
            foreach (IntVec3 x in rect)
            {
                RoofDef roof = x.GetRoof(map);
                if (roof != null && roof.isThickRoof)
                    return -1;
                Building b = x.GetEdifice(map);
                if ((b != null && b.Faction == Faction.OfPlayer) || LaterCrash.Spared(map, x))
                    return -1;
                if (!Holds(map, x))
                {
                    if (++sunk > maxSunk)
                        return -1;
                }
                else if ((x.Fogged(map) && fogBlocks) || !x.Standable(map))
                {
                    if (++blocked > maxBlocked)
                        return -1;
                }
            }
            return sunk * 3 + blocked * 2;
        }

        /// <summary>
        /// The best of many candidate spots for a rect of <paramref name="size"/> (plus a margin): fitted to the
        /// ground, so it lands where most of it is carried, near <paramref name="near"/> if it can.
        /// </summary>
        static bool BestSite(Map map, IntVec3 near, IntVec2 size, int margin, float sinkShare, float blockShare, bool fogBlocks, int nearRadius, out IntVec3 result)
        {
            int best;
            return BestSite(map, near, size, margin, sinkShare, blockShare, fogBlocks, nearRadius, out result, out best);
        }

        static bool BestSite(Map map, IntVec3 near, IntVec2 size, int margin, float sinkShare, float blockShare, bool fogBlocks, int nearRadius, out IntVec3 result, out int best)
        {
            result = IntVec3.Invalid;
            best = int.MaxValue;
            int edge = Math.Max(size.x, size.z) / 2 + margin + 2;
            bool hasNear = near.IsValid && near.InBounds(map);
            for (int i = 0; i < 500; i++)
            {
                IntVec3 c;
                if (hasNear && i < 300)
                    c = near + new IntVec3(Rand.RangeInclusive(-nearRadius, nearRadius), 0, Rand.RangeInclusive(-nearRadius, nearRadius));
                else
                    c = CellFinder.RandomNotEdgeCell(edge, map);
                if (!c.InBounds(map))
                    continue;
                CellRect rect = new CellRect(c.x - size.x / 2 - margin, c.z - size.z / 2 - margin, size.x + margin * 2, size.z + margin * 2);
                int score = Score(map, rect, sinkShare, blockShare, fogBlocks);
                if (score < 0)
                    continue;
                if (hasNear)
                    score += (int)c.DistanceTo(near) / 3;
                if (score < best)
                {
                    best = score;
                    result = c;
                    if (score == 0)
                        break;
                }
            }
            return result.IsValid;
        }

        /// <summary>
        /// Somewhere a ship section (laid out east-west, never turned) can land: the spot near
        /// <paramref name="near"/> where most of it is carried by the ground, a little of it allowed over deep water
        /// (that part sinks) and a few rocks or other obstacles under it (it flattens them).
        /// </summary>
        public static bool TryFindSectionSite(Map map, IntVec3 near, IntVec2 size, out IntVec3 result)
        {
            return BestSite(map, near, size, 1, 0.15f, 0.025f, true, 40, out result);
        }

        /// <summary>
        /// As above, but the section may also lie north-south (<paramref name="turned"/>) where that suits the
        /// ground better: along a coast or valley running that way. <paramref name="size"/> is its east-west size.
        /// </summary>
        public static bool TryFindSectionSite(Map map, IntVec3 near, IntVec2 size, out IntVec3 result, out bool turned)
        {
            IntVec3 across, along = IntVec3.Invalid;
            int scoreAcross, scoreAlong = int.MaxValue;
            bool okAcross = BestSite(map, near, size, 1, 0.15f, 0.025f, true, 40, out across, out scoreAcross);
            bool okAlong = false;
            if (size.x != size.z)
                okAlong = BestSite(map, near, new IntVec2(size.z, size.x), 1, 0.15f, 0.025f, true, 40, out along, out scoreAlong);
            if (!okAlong)
                scoreAlong = int.MaxValue;
            turned = okAlong && (!okAcross || scoreAlong < scoreAcross || (scoreAlong == scoreAcross && Rand.Bool));
            result = turned ? along : across;
            return okAcross || okAlong;
        }

        public static bool TryFindSite(Map map, IntVec3 near, IntVec2 size, out IntVec3 result)
        {
            int m = Math.Max(size.x, size.z) + 2;   // the structure lands turned any way
            return BestSite(map, near, new IntVec2(m, m), 0, 0.1f, 0f, true, 25, out result);
        }

        static void NewDeck(Map map, IntVec3 center, int radius, HashSet<IntVec3> before, List<IntVec3> deck)
        {
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (c.InBounds(map) && !before.Contains(c) && c.GetTerrain(map).IsSubstructure)
                    deck.Add(c);
            }
        }

        public static void Land(IncidentDef module, Map map, IntVec3 center, Faction shipFaction)
        {
            List<Thing> lookAt = new List<Thing>();
            if (!LandModule(module, map, center, Rot4.Random, shipFaction, lookAt, true))
                return;
        }

        /// <summary>
        /// Lands one module at <paramref name="center"/> turned to <paramref name="rot"/>: the structure (with
        /// Odyssey), its contents and fires. Adds what's worth looking at to <paramref name="lookAt"/>, and sends
        /// the module's own letter if asked (a ship section sends one letter for all its modules).
        /// </summary>
        public static bool LandModule(IncidentDef module, Map map, IntVec3 center, Rot4 rot, Faction shipFaction, List<Thing> lookAt, bool sendLetter)
        {
            return LandModule(module, map, center, rot, shipFaction, lookAt, sendLetter, false);
        }

        /// <param name="inSection">One of several modules of a ship section: only its outer side is reshaped.</param>
        public static bool LandModule(IncidentDef module, Map map, IntVec3 center, Rot4 rot, Faction shipFaction, List<Thing> lookAt, bool sendLetter, bool inSection)
        {
            ModuleCrashExtension ext = module.GetModExtension<ModuleCrashExtension>();
            if (ext == null)
                return false;
            int firstNew = CrashReasons.Mark(map);
            int firstLook = lookAt.Count;
            int radius = Math.Max(ext.size.x, ext.size.z) + 7;   // room for the hull's pods, nose and struts
            // Seen coming down: nothing of it is hidden in fog.
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (c.InBounds(map) && c.Fogged(map))
                    map.fogGrid.Unfog(c);
            }
            HashSet<IntVec3> before = new HashSet<IntVec3>();
            foreach (IntVec3 c in GenRadial.RadialCellsAround(center, radius, true))
            {
                if (c.InBounds(map) && c.GetTerrain(map).IsSubstructure)
                    before.Add(c);
            }

            List<Thing> spawned = new List<Thing>();
            List<IntVec3> deck = new List<IntVec3>();
            ModuleVariant variant = ext.ActiveVariant;
            string prefabName = variant != null && !variant.prefab.NullOrEmpty() ? variant.prefab : ext.prefab;
            if (prefabName.NullOrEmpty() && ext.prefabs != null && ext.prefabs.Count > 0)
                prefabName = ext.prefabs.RandomElement();
            PrefabDef prefab = ModsConfig.OdysseyActive && !prefabName.NullOrEmpty() ? DefDatabase<PrefabDef>.GetNamedSilentFail(prefabName) : null;
            if (prefab != null)
            {
                PrefabUtility.SpawnPrefab(prefab, map, center, rot, null, spawned);
                NewDeck(map, center, radius, before, deck);
                // A piece of a ship, not a box: bevelled corners, pods, a nose, a torn-off connector.
                // In a section the section's own hull gives the shape (SectionHull); alone, the module is shaped.
                HashSet<IntVec3> outline = inSection ? new HashSet<IntVec3>() : HullShaper.Reshape(map, spawned, deck, inSection, ext.bow);
                deck.Clear();
                NewDeck(map, center, radius, before, deck);
                spawned = ShipStyle.Restyle(spawned, map);
                GameComponent_CrashBattle state = GameComponent_CrashBattle.For(map);
                BreakUp(spawned, CrashSettings.Chance(Mathf.Clamp01(ext.wallBreakChance * (state != null ? state.wallFactor : 1f))), outline);
                Sink(map, deck);
                if (!inSection)
                    SectionHull.OuterDoors(map, CellRect.CenteredOn(center, radius));
            }
            if (deck.Count == 0)
            {
                // No Odyssey (or the structure didn't fit): the contents land in a pile of wreckage.
                foreach (IntVec3 c in GenRadial.RadialCellsAround(center, 2.9f, true))
                    if (c.InBounds(map) && c.Standable(map))
                        deck.Add(c);
                ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
                GenPlace.TryPlaceThing(ThingMaker.MakeThing(ThingDefOf.ShipChunk), center, map, ThingPlaceMode.Near);
                for (int i = 0; slag != null && i < 5; i++)
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), center, map, ThingPlaceMode.Near);
            }

            // Fittings go in before the people and cargo, so nothing is set down underneath them.
            if (ext.extras != null && prefab != null)
                PlaceExtras(map, ext.extras, deck, prefab, center, rot);

            List<IntVec3> floor = deck.FindAll(delegate (IntVec3 c) { return c.Standable(map) && c.GetEdifice(map) == null; });
            if (floor.Count == 0)
                floor = deck;
            CrewMaker.Floor = floor;
            try
            {
            switch (ext.contents)
            {
                case ModuleContents.Treasure:
                    ModuleContentsMaker.Treasure(map, floor, lookAt);
                    break;
                case ModuleContents.Anomaly:
                    ModuleContentsMaker.Anomaly(map, floor, lookAt);
                    break;
                case ModuleContents.Vehicles:
                    ModuleContentsMaker.Vehicles(map, deck, floor, lookAt);
                    break;
                case ModuleContents.Fuel:
                    ModuleContentsMaker.Fuel(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.Cargo:
                    ModuleContentsMaker.Cargo(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.Dining:
                    ModuleContentsMaker.Dining(map, floor, lookAt);
                    break;
                case ModuleContents.Habitat:
                    ModuleContentsMaker.Habitat(map, spawned, floor, lookAt, shipFaction);
                    break;
                case ModuleContents.Cryptosleep:
                    ModuleContentsMaker.Cryptosleep(map, spawned, floor, lookAt, shipFaction, ext);
                    break;
                case ModuleContents.PrisonBlock:
                    ModuleContentsMaker.PrisonBlock(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.PrisonCryptosleep:
                    ModuleContentsMaker.PrisonCryptosleep(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.Armory:
                    ModuleContentsMaker.Armory(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.FoodStore:
                    ModuleContentsMaker.FoodStore(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.ResourceHold:
                    ModuleContentsMaker.ResourceHold(map, spawned, floor, lookAt);
                    break;
                case ModuleContents.OreHold:
                    ModuleContentsMaker.OreHold(map, spawned, floor, lookAt, ext);
                    break;
                case ModuleContents.Medical:
                    ModuleContentsMaker.Medical(map, spawned, floor, lookAt, shipFaction);
                    break;
                case ModuleContents.Goods:
                    ModuleContentsMaker.Goods(map, spawned, floor, lookAt, ext);
                    break;
                case ModuleContents.Infested:
                    ModuleContentsMaker.Goods(map, spawned, floor, lookAt, ext);
                    ModuleContentsMaker.Infest(map, floor, lookAt, ext.hives.RandomInRange);
                    break;
                case ModuleContents.Power:
                    ModuleContentsMaker.Power(map, deck, floor, lookAt);
                    break;
                case ModuleContents.Bridge:
                    ModuleContentsMaker.Bridge(map, floor, lookAt, shipFaction);
                    break;
                case ModuleContents.Livestock:
                    ModuleContentsMaker.Livestock(map, floor, lookAt);
                    break;
                case ModuleContents.Reactor:
                    ModuleContentsMaker.Reactor(map, center, spawned, floor, lookAt);
                    break;
            }

            if (ext.loot != null)
                ModuleContentsMaker.Loot(map, spawned, floor, lookAt, ext.loot);
            ModuleContentsMaker.SpillPaste(map, spawned);
            GameComponent_CrashBattle battleState = GameComponent_CrashBattle.For(map);
            if (ext.enemy)
            {
                Faction aggressor = shipFaction != null && shipFaction.HostileTo(Faction.OfPlayer) ? shipFaction
                    : (battleState != null ? battleState.LiveAggressor : null) ?? GameComponent_CrashBattle.HumanEnemy();
                HostileCrew.ClaimDoors(map, CellRect.CenteredOn(center, radius).ClipInsideMap(map), aggressor);
                HostileCrew.Land(map, floor, lookAt, aggressor, ext.hostiles.RandomInRange);
            }
            if (battleState != null && battleState.battle)
            {
                // The battle reached inside: the other side's dead among the wreckage.
                if (ext.enemy && Rand.Chance(0.4f))
                    HostileCrew.Casualty(map, floor, null);
                else if (!ext.enemy && Rand.Chance(0.5f) && battleState.LiveAggressor != null)
                    HostileCrew.Casualty(map, floor, battleState.LiveAggressor);
            }
            }
            finally
            {
                CrewMaker.Floor = null;
            }

            if (prefab != null)
            {
                ShipStyle.Plate(deck, map);
                ShipStyle.Dress(deck, map);
            }

            GameComponent_CrashBattle fireState = GameComponent_CrashBattle.For(map);
            int fires = CrashSettings.Count(ext.fires + (fireState != null && fireState.battle ? 2 : 0));
            for (int i = 0; i < fires && deck.Count > 0; i++)
                FireUtility.TryStartFireIn(deck.RandomElement(), map, Rand.Range(0.3f, 0.8f), null);

            // A section applies the crash's reason once over the whole section; a module alone, here.
            if (!inSection)
            {
                if (!ext.enemy)
                    Salvagers.Wreck(map, CellRect.CenteredOn(center, Math.Max(ext.size.x, ext.size.z) / 2 + 1));
                LooseItems.Tidy(map, CellRect.CenteredOn(center, radius), firstNew);
                if (prefab != null)
                    HullFittings.Wire(map, deck, true);
                CrashReasons.Apply(map, CellRect.CenteredOn(center, radius), firstNew, module.defName != "CLE_HullFragmentCrashIncident");
                if (prefab != null)
                    HullFittings.Roof(map, deck, true);
            }
            if (sendLetter && !ext.letterLabel.NullOrEmpty())
            {
                List<Thing> mine = lookAt.GetRange(firstLook, lookAt.Count - firstLook);
                LookTargets targets = mine.Count > 0 ? new LookTargets(mine) : new LookTargets(new TargetInfo(center, map));
                string text = !ModsConfig.BiotechActive && !ext.letterTextNoBiotech.NullOrEmpty() ? ext.letterTextNoBiotech : ext.letterText;
                if (variant != null && !variant.letterText.NullOrEmpty())
                    text = variant.letterText;
                Find.LetterStack.ReceiveLetter(ext.letterLabel.Translate(), text.Translate(), ext.letterDef ?? LetterDefOf.NeutralEvent, targets);
            }
            return true;
        }

        /// <summary>
        /// A fitting from a ship mod only goes in that mod's kind of ship: Save Our Ship 2's parts in its ships,
        /// Vanilla Gravship Expanded's in gravships. Everything else (vanilla furniture) goes in either.
        /// </summary>
        /// <summary>Odyssey's gravship parts: only in gravships.</summary>
        static readonly HashSet<string> GravshipParts = new HashSet<string>
        {
            "GravEngine", "PilotConsole", "GravcorePowerCell", "ChemfuelTank", "LargeChemfuelTank",
            "SmallThruster", "LargeThruster", "GravshipHull", "PassengerShuttle"
        };

        public static bool FitsShip(ThingDef def)
        {
            if (GravshipParts.Contains(def.defName))
                return !ShipStyle.SosActive;
            // This mod's inert stand-ins for Save Our Ship 2's parts: only in its ships.
            if (def.defName.StartsWith("CLE_Ship"))
                return ShipStyle.SosActive;
            string pkg = def.modContentPack != null ? def.modContentPack.PackageId : null;
            if (pkg.NullOrEmpty())
                return true;
            pkg = pkg.ToLowerInvariant();
            if (pkg == ShipStyle.SaveOurShip)
                return ShipStyle.SosActive;
            if (pkg.StartsWith("vanillaexpanded.gravship"))
                return ShipStyle.GravshipActive;
            return true;
        }

        static void PlaceExtras(Map map, List<ModuleExtra> extras, List<IntVec3> deck, PrefabDef prefab, IntVec3 center, Rot4 rot)
        {
            Rot4 moduleRot = PrefabUtility.ValidateRotation(prefab, rot);
            IntVec3 root = PrefabUtility.GetRoot(prefab, center, moduleRot);
            HashSet<IntVec3> onDeck = new HashSet<IntVec3>(deck);
            foreach (ModuleExtra x in extras)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(x.def);
                if (def == null || !FitsShip(def))
                    continue;
                ThingDef stuff = x.stuff.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(x.stuff);
                if (def.MadeFromStuff && stuff == null)
                    stuff = GenStuff.DefaultStuffFor(def);
                if (x.cells != null)
                {
                    // Its place in the layout, turned with the module.
                    Rot4 thingRot = def.rotatable ? moduleRot.Rotated(x.rotation) : Rot4.North;
                    foreach (IntVec3 local in x.cells)
                    {
                        if (!Rand.Chance(x.chance))
                            continue;
                        IntVec3 at = root + PrefabUtility.GetAdjustedThingLocalPosition(def, moduleRot, local);
                        bool clear = at.InBounds(map);
                        if (clear)
                        {
                            foreach (IntVec3 o in GenAdj.OccupiedRect(at, thingRot, def.size))
                            {
                                if (!o.InBounds(map) || !onDeck.Contains(o) || o.GetEdifice(map) != null)
                                {
                                    clear = false;
                                    break;
                                }
                            }
                        }
                        if (clear)
                            SpawnExtra(def, stuff, at, thingRot, map);
                    }
                    continue;
                }
                if (!Rand.Chance(x.chance))
                    continue;
                for (int n = 0; n < x.count; n++)
                {
                    foreach (IntVec3 c in deck.InRandomOrder())
                    {
                        Rot4 anyRot = def.rotatable ? Rot4.Random : Rot4.North;
                        bool clear = true;
                        foreach (IntVec3 o in GenAdj.OccupiedRect(c, anyRot, def.size))
                        {
                            if (!deck.Contains(o) || !o.Standable(map) || o.GetEdifice(map) != null)
                            {
                                clear = false;
                                break;
                            }
                        }
                        if (!clear)
                            continue;
                        SpawnExtra(def, stuff, c, anyRot, map);
                        break;
                    }
                }
            }
        }

        static void SpawnExtra(ThingDef def, ThingDef stuff, IntVec3 c, Rot4 rot, Map map)
        {
            // Gravship stations now and then come down as Vanilla Gravship Expanded's wrecked versions.
            ThingDef wreck = WreckOf(def);
            if (wreck != null && Rand.Chance(0.35f) && GenSpawn.CanSpawnAt(wreck, c, map, wreck.rotatable ? rot : Rot4.North))
            {
                GenSpawn.Spawn(ThingMaker.MakeThing(wreck), c, map, wreck.rotatable ? rot : Rot4.North);
                return;
            }
            Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? stuff : null);
            if (t.def.useHitPoints)
                t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.4f, 0.9f)));
            GenSpawn.Spawn(t, c, map, rot);
        }

        /// <summary>
        /// Gravship parts that, torn away, leave a wrecked hulk behind (Vanilla Gravship Expanded's destroyed
        /// buildings, scrap to deconstruct) instead of vanishing. Only used when that mod is active.
        /// </summary>
        static readonly Dictionary<string, string> Wrecked = new Dictionary<string, string>
        {
            { "GravEngine", "VGE_DestroyedGravEngine" },
            { "LargeChemfuelTank", "VGE_DestroyedLargeChemfuelTank" },
            { "ChemfuelTank", "VQEA_DestroyedSmallAstrofuelTank" },
            { "SmallThruster", "VQEA_DestroyedSmallThruster" },
            { "LargeThruster", "VQEA_DestroyedLargeThruster" },
            { "GravcorePowerCell", "VGE_DestroyedGravcorePowerCell" },
            { "VGE_SmallOxygenTank", "VQEA_DestroyedSmallOxygenTank" },
            { "VGE_LargeOxygenTank", "VGE_DestroyedLargeOxygenTank" },
            { "VGE_LifeSupportSystem", "VGE_DestroyedLifeSupportSystem" },
            { "VGE_EngineeringConsole", "VGE_DestroyedEngineeringConsole" },
            { "VGE_AstrofuelGenerator", "VGE_DestroyedAstrofuelGenerator" },
            { "VGE_GiantAstrofuelTank", "VGE_DestroyedGiantAstrofuelTank" },
            { "VGE_SmallElectricThruster", "VGE_DestroyedSmallElectricThruster" },
            { "VGE_LargeElectricThruster", "VGE_DestroyedLargeElectricThruster" },
            { "PilotConsole", "VGE_DestroyedPilotConsole" },
            { "VGE_PilotCockpit", "VGE_DestroyedPilotCockpit" },
            { "VGE_PilotBridge", "VGE_DestroyedPilotBridge" },
            { "VGE_CopilotConsole", "VGE_DestroyedCopilotConsole" },
            { "VGE_FlightComputer", "VGE_DestroyedFlightComputer" },
            { "VGE_TargetingConsole", "VGE_DestroyedTargetingConsole" },
            { "VGE_GravtechConsole", "VGE_DestroyedGravtechConsole" },
            { "VGE_GiantElectricThruster", "VGE_DestroyedGiantElectricThruster" },
        };

        public static ThingDef WreckOf(ThingDef def)
        {
            if (!ShipStyle.GravshipActive)
                return null;
            string name;
            return def != null && Wrecked.TryGetValue(def.defName, out name) ? DefDatabase<ThingDef>.GetNamedSilentFail(name) : null;
        }

        /// <summary>Breaks the structure up: some walls and fittings are torn away, the rest is damaged.</summary>
        static void BreakUp(List<Thing> spawned, float breakChance, HashSet<IntVec3> keep)
        {
            foreach (Thing t in spawned)
            {
                if (t.Destroyed || !t.def.useHitPoints || !(t is Building))
                    continue;
                ThingDef wreck = WreckOf(t.def);
                if (wreck != null && Rand.Chance(breakChance * 2f))
                {
                    // Wrecked outright: a scrap hulk where the part stood.
                    IntVec3 at = t.Position;
                    Rot4 rot = t.Rotation;
                    Map map = t.Map;
                    t.Destroy(DestroyMode.Vanish);
                    GenSpawn.Spawn(ThingMaker.MakeThing(wreck), at, map, wreck.rotatable ? rot : Rot4.North);
                    continue;
                }
                if (t.TryGetComp<CompExplosive>() != null || t.TryGetComp<CompRefuelable>() != null || t is Building_CryptosleepCasket)
                {
                    // Fuel tanks, reactors and the like: the point of the module. Battered, never torn away.
                    t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.5f, 0.9f)));
                    continue;
                }
                if (Rand.Chance(breakChance) && (keep == null || !keep.Contains(t.Position)))
                {
                    // Torn away: gone, now and then leaving a lump of slag, never a heap of loose materials.
                    IntVec3 at = t.Position;
                    Map map = t.Map;
                    t.Destroy(DestroyMode.Vanish);
                    ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
                    if (slag != null && Rand.Chance(0.3f) && at.Standable(map) && at.GetFirstItem(map) == null)
                        GenSpawn.Spawn(ThingMaker.MakeThing(slag), at, map);
                    continue;
                }
                t.HitPoints = Mathf.Max(1, Mathf.RoundToInt(t.MaxHitPoints * Rand.Range(0.3f, 0.9f)));
            }
        }
    }
}
