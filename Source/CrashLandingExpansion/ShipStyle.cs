using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// How a landed module looks. With Save Our Ship 2 active, its wreck parts replace the gravship ones: wrecked
    /// hull for gravship hull, damaged airlocks for doors, hull wreckage plating over the deck, and its own
    /// cryptosleep caskets. Those are the parts Save Our Ship 2 itself builds its wrecks from, so the module
    /// salvages like one of its wrecks and never counts as a flyable ship. Then every module gets dressed as a
    /// crash site: rubble, ash, scattered machine parts and scorch marks.
    /// </summary>
    public enum ShipKind
    {
        Random,
        Gravship,
        SaveOurShip
    }

    /// <summary>
    /// Which kind of ship crashed in this game. Decided once, at game start (by the scenario, or at random among
    /// the kinds the active mods allow), and saved with the game, so every piece of wreckage that falls for the
    /// rest of it comes from the same kind of ship.
    /// </summary>
    public class GameComponent_ShipKind : GameComponent
    {
        /// <summary>The ship the colonists crashed in at the start of the game.</summary>
        public ShipKind kind = ShipKind.Random;
        /// <summary>Each crash sequence (Crash Landing's part ticker, by thing id) and the ship it is dropping.</summary>
        public Dictionary<int, ShipKind> sequences = new Dictionary<int, ShipKind>();

        public GameComponent_ShipKind(Game game)
        {
        }

        public override void ExposeData()
        {
            Scribe_Values.Look(ref kind, "kind", ShipKind.Random);
            Scribe_Collections.Look(ref sequences, "sequences", LookMode.Value, LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit && sequences == null)
                sequences = new Dictionary<int, ShipKind>();
        }
    }

    public static class ShipStyle
    {
        public const string SaveOurShip = "kentington.saveourship2";

        static readonly Dictionary<string, string> SosSwap = new Dictionary<string, string>
        {
            { "GravshipHull", "CLE_ShipWreckedHull" },
            { "Door", "CLE_ShipWreckedAirlock" },
            { "CryptosleepCasket", "Ship_CryptosleepCasket" },
        };

        /// <summary>Save Our Ship 2 is loaded with the parts this mod builds from.</summary>
        public static bool SosAvailable
        {
            get { return ModsConfig.IsActive(SaveOurShip) && DefDatabase<ThingDef>.GetNamedSilentFail("CLE_ShipWreckedHull") != null; }
        }

        static GameComponent_ShipKind Component
        {
            get { return Verse.Current.Game != null ? Verse.Current.Game.GetComponent<GameComponent_ShipKind>() : null; }
        }

        /// <summary>Fixes this game's kind of ship: the scenario's choice, or a random one if it leaves it open.</summary>
        public static ShipKind Decide(ShipKind wanted)
        {
            GameComponent_ShipKind comp = Component;
            if (comp == null)
                return ShipKind.Gravship;
            if (comp.kind != ShipKind.Random)
                return comp.kind;
            ShipKind k = wanted;
            if (k == ShipKind.SaveOurShip && !SosAvailable)
                k = ShipKind.Gravship;
            if (k == ShipKind.Random)
                k = SosAvailable && (!ModsConfig.OdysseyActive || Rand.Bool) ? ShipKind.SaveOurShip : ShipKind.Gravship;
            comp.kind = k;
            return k;
        }

        /// <summary>
        /// The ship whose wreckage is being placed right now: set while a crash event's parts fall and land, so
        /// everything from one event matches. Outside any event, the starting crash's ship.
        /// </summary>
        public static ShipKind? Override;

        public static ShipKind Current
        {
            get { return Override.HasValue ? Override.Value : Decide(ShipKind.Random); }
        }

        /// <summary>A ship for a new crash event: either kind, at random, among those the active mods allow.</summary>
        public static ShipKind RandomKind()
        {
            if (!SosAvailable)
                return ShipKind.Gravship;
            return !ModsConfig.OdysseyActive || Rand.Bool ? ShipKind.SaveOurShip : ShipKind.Gravship;
        }

        /// <summary>
        /// The ship a crash sequence is dropping. The starting crash's sequence was registered with the starting
        /// ship; any other (Crash Landing's random ship crashes) gets its own ship, at random, the first time.
        /// </summary>
        public static ShipKind ForSequence(Thing ticker)
        {
            GameComponent_ShipKind comp = Component;
            if (comp == null)
                return ShipKind.Gravship;
            ShipKind k;
            if (!comp.sequences.TryGetValue(ticker.thingIDNumber, out k))
            {
                k = RandomKind();
                comp.sequences[ticker.thingIDNumber] = k;
            }
            return k;
        }

        public static void RegisterSequence(Thing ticker, ShipKind k)
        {
            GameComponent_ShipKind comp = Component;
            if (comp != null && ticker != null)
                comp.sequences[ticker.thingIDNumber] = k;
        }

        /// <summary>The wreckage being placed comes from a Save Our Ship 2 ship.</summary>
        public static bool SosActive
        {
            get { return SosAvailable && Current == ShipKind.SaveOurShip; }
        }

        /// <summary>The wreckage being placed comes from an Odyssey gravship: Vanilla Gravship Expanded's wrecked parts fit it.</summary>
        public static bool GravshipActive
        {
            get { return !SosActive; }
        }

        /// <summary>Swaps gravship parts for Save Our Ship 2's wreck parts, in place. Returns the new list.</summary>
        public static List<Thing> Restyle(List<Thing> spawned, Map map)
        {
            if (!SosActive)
                return spawned;
            List<Thing> result = new List<Thing>();
            foreach (Thing t in spawned)
            {
                string name;
                ThingDef swap = !t.Destroyed && SosSwap.TryGetValue(t.def.defName, out name) ? DefDatabase<ThingDef>.GetNamedSilentFail(name) : null;
                if (swap == null)
                {
                    result.Add(t);
                    continue;
                }
                IntVec3 at = t.Position;
                Rot4 rot = t.Rotation;
                Faction faction = t.Faction;
                t.Destroy(DestroyMode.Vanish);
                Thing n = ThingMaker.MakeThing(swap, swap.MadeFromStuff ? GenStuff.DefaultStuffFor(swap) : null);
                if (faction != null && n.def.CanHaveFaction)
                    n.SetFaction(faction);
                result.Add(GenSpawn.Spawn(n, at, map, swap.rotatable ? rot : Rot4.North));
            }
            return result;
        }

        /// <summary>
        /// Save Our Ship 2's hull wreckage over the deck, wherever it fits without displacing anything. Save Our
        /// Ship 2's ships have no gravship substructure, so it then goes from under the whole module: where a plate
        /// was torn away, the ground shows through.
        /// </summary>
        public static void Plate(List<IntVec3> deck, Map map)
        {
            if (!SosActive)
                return;
            ThingDef plate = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_ShipHullPlate");
            if (plate == null)
                return;
            // The gravship deck goes first, so nothing is ever set down on it.
            foreach (IntVec3 c in deck)
            {
                TerrainDef f = c.InBounds(map) ? map.terrainGrid.FoundationAt(c) : null;
                if (f != null && f.IsSubstructure)
                    map.terrainGrid.RemoveFoundation(c, false);
            }
            foreach (IntVec3 c in deck)
            {
                if (!c.InBounds(map) || Rand.Chance(0.08f))
                    continue;   // a few torn-away plates show the deck beneath
                bool clear = true;
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    if (things[i].def == plate || GenSpawn.SpawningWipes(plate, things[i].def))
                    {
                        clear = false;
                        break;
                    }
                }
                if (!clear)
                    continue;
                Thing p = ThingMaker.MakeThing(plate);
                p.HitPoints = Mathf.Max(1, Mathf.RoundToInt(p.MaxHitPoints * Rand.Range(0.3f, 1f)));
                GenSpawn.Spawn(p, c, map);
            }
        }

        /// <summary>The look of a crash: rubble, ash and machine bits on the deck, worst near the walls.</summary>
        public static void Dress(List<IntVec3> deck, Map map)
        {
            if (deck.Count == 0)
                return;
            ThingDef rubble = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_RubbleBuilding");
            ThingDef ash = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_Ash");
            ThingDef bits = DefDatabase<ThingDef>.GetNamedSilentFail("Filth_MachineBits");
            int n = Mathf.Max(4, deck.Count / 5);
            for (int i = 0; i < n; i++)
            {
                IntVec3 c = deck.RandomElement();
                if (!c.InBounds(map) || !c.Standable(map))
                    continue;
                float r = Rand.Value;
                ThingDef def = r < 0.45f ? rubble : (r < 0.8f ? ash : bits);
                if (def != null)
                    FilthMaker.TryMakeFilth(c, map, def, Rand.RangeInclusive(1, 3));
            }
            // Debris blown out around the hull.
            ThingDef slag = DefDatabase<ThingDef>.GetNamedSilentFail("ChunkSlagSteel");
            CellRect bounds = CellRect.FromLimits(deck[0], deck[0]);
            foreach (IntVec3 c in deck)
                bounds = bounds.Encapsulate(c);
            CellRect around = bounds.ExpandedBy(3).ClipInsideMap(map);
            for (int i = 0; i < Rand.RangeInclusive(2, 5); i++)
            {
                IntVec3 c = around.RandomCell;
                if (bounds.Contains(c) || !c.Standable(map))
                    continue;
                if (rubble != null)
                    FilthMaker.TryMakeFilth(c, map, rubble, 2);
                if (slag != null && Rand.Chance(0.5f))
                    GenPlace.TryPlaceThing(ThingMaker.MakeThing(slag), c, map, ThingPlaceMode.Near);
            }
        }
    }
}
