using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// One frame of a ship design: the compartments either side of the corridor over one stretch of its length.
    /// Each entry is a module (an IncidentDef with a ModuleCrashExtension), or several separated by | of which the
    /// first that exists is used.
    /// </summary>
    public class DesignFrame
    {
        public List<string> north = new List<string>();
        public List<string> south = new List<string>();
    }

    /// <summary>What a ship like this can be carrying: its holds (HOLD in the frames) are filled from the list, in
    /// a random order and over again if there are more holds than entries.</summary>
    public class CargoKind
    {
        /// <summary>What the ship is called with this cargo ("medical freighter"); its design's label if none.</summary>
        public string label;
        public float weight = 1f;
        public List<string> holds = new List<string>();
    }

    /// <summary>
    /// A whole ship, bow to stern: a bow compartment (the bridge), frames of compartments either side of one
    /// corridor, and a stern compartment (the engines). It comes down in slices cut between frames: each slice
    /// keeps the ship's outer hull, and is torn open where it was cut.
    /// </summary>
    public class ShipDesignDef : Def
    {
        public List<string> bow = new List<string>();
        public List<string> stern = new List<string>();
        public List<DesignFrame> frames = new List<DesignFrame>();
        /// <summary>The aggressor's ship (Shot Down): crewed by armed enemies.</summary>
        public bool enemy;
        /// <summary>Who travels in a ship like this: its sleepers, crew and lifeboat survivors.</summary>
        public PassengerType passengers = PassengerType.Travellers;
        /// <summary>One of these at random fills the slots marked HOLD.</summary>
        public List<CargoKind> cargoes = new List<CargoKind>();
        const string Hold = "HOLD";

        /// <summary>The module for a slot: the one it names, or the next hold of this ship's cargo.</summary>
        static IncidentDef Fill(string slot, CargoKind cargo, List<string> queue)
        {
            if (slot != Hold)
                return Resolve(slot);
            if (cargo == null || cargo.holds.Count == 0)
                return null;
            if (queue.Count == 0)
            {
                queue.AddRange(cargo.holds);
                queue.Shuffle();
            }
            string next = queue[queue.Count - 1];
            queue.RemoveAt(queue.Count - 1);
            return Resolve(next);
        }

        public static IncidentDef Resolve(string slot)
        {
            if (slot.NullOrEmpty())
                return null;
            foreach (string name in slot.Split('|'))
            {
                IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail(name.Trim());
                if (def != null && def.HasModExtension<ModuleCrashExtension>())
                    return def;
            }
            return null;
        }

        static IncidentDef First(List<string> slots)
        {
            foreach (string s in slots)
            {
                IncidentDef d = Resolve(s);
                if (d != null)
                    return d;
            }
            return null;
        }

        public ShipPlan MakePlan()
        {
            ShipPlan plan = new ShipPlan();
            plan.design = this;
            plan.bow = First(bow);
            plan.stern = First(stern);
            CargoKind cargo = null;
            if (cargoes.Count > 0)
                cargo = cargoes.RandomElementByWeight(delegate (CargoKind k) { return k.weight; });
            plan.cargoLabel = cargo != null ? cargo.label : null;
            List<string> queue = new List<string>();
            foreach (DesignFrame f in frames)
            {
                PlanFrame pf = new PlanFrame();
                foreach (string s in f.north)
                {
                    IncidentDef d = Fill(s, cargo, queue);
                    if (d != null) pf.north.Add(d);
                }
                foreach (string s in f.south)
                {
                    IncidentDef d = Fill(s, cargo, queue);
                    if (d != null) pf.south.Add(d);
                }
                if (pf.north.Count + pf.south.Count > 0)
                    plan.frames.Add(pf);
            }
            return plan;
        }

        public static ShipDesignDef Named(string name)
        {
            return name.NullOrEmpty() ? null : DefDatabase<ShipDesignDef>.GetNamedSilentFail(name);
        }
    }

    public class PlanFrame
    {
        public List<IncidentDef> north = new List<IncidentDef>();
        public List<IncidentDef> south = new List<IncidentDef>();
    }

    /// <summary>A design with its modules picked for this game; cut into the slices that fall.</summary>
    public class ShipPlan
    {
        public ShipDesignDef design;
        /// <summary>A ship from [BTD] Gravship Blueprints instead of a design: cut along its length.</summary>
        public BlueprintShip blueprint;
        /// <summary>The pieces a blueprint ship last broke into (<see cref="Main"/>).</summary>
        List<SliceSpec> broken;

        /// <summary>The ship's name for what it carries, if that varies.</summary>
        public string cargoLabel;

        public string Label
        {
            get { return blueprint != null ? blueprint.label : (!cargoLabel.NullOrEmpty() ? cargoLabel : (design != null ? design.label : null)); }
        }

        public static ShipPlan Of(BlueprintShip ship)
        {
            ShipPlan p = new ShipPlan();
            p.blueprint = ship;
            return p;
        }

        public IncidentDef bow, stern;
        public List<PlanFrame> frames = new List<PlanFrame>();

        IEnumerable<IncidentDef> AllModules()
        {
            if (bow != null) yield return bow;
            foreach (PlanFrame f in frames)
            {
                foreach (IncidentDef d in f.north) yield return d;
                foreach (IncidentDef d in f.south) yield return d;
            }
            if (stern != null) yield return stern;
        }

        /// <summary>About how many people a ship like this carries (sleepers and crew, everything aboard full).</summary>
        public int Capacity()
        {
            if (blueprint != null)
            {
                int n = 0;
                n = blueprint.Berths(null);
                return Math.Max(4, n);
            }
            int total = 0;
            bool colonists = false;
            foreach (IncidentDef d in AllModules())
            {
                // One cryptosleep bay is the colonists' own.
                if (!colonists && CrewManifest.IsBay(d))
                {
                    colonists = true;
                    continue;
                }
                total += CrewManifest.RoomSize(d);
            }
            return Math.Max(4, total);
        }

        /// <summary>About what its cargo is worth, in silver, as usual.</summary>
        public float CargoValue()
        {
            if (blueprint != null)
                return 4000f;
            float total = 0f;
            foreach (IncidentDef d in AllModules())
                total += CargoOf(d);
            return Math.Max(500f, total);
        }

        /// <summary>About what one module's cargo is worth, in silver.</summary>
        public static float CargoOf(IncidentDef d)
        {
            ModuleCrashExtension ext = d.GetModExtension<ModuleCrashExtension>();
            if (ext == null)
                return 0f;
            switch (ext.contents)
            {
                case ModuleContents.Goods: case ModuleContents.OreHold: return ext.goodsValue.Average;
                case ModuleContents.Cargo: case ModuleContents.ResourceHold: case ModuleContents.FoodStore: case ModuleContents.Armory:
                case ModuleContents.Treasure: case ModuleContents.Livestock: case ModuleContents.Fuel: return 1500f;
                default:
                    float value = 0f;
                    if (ext.loot != null)
                        foreach (ModuleLoot l in ext.loot)
                        {
                            ThingDef t = DefDatabase<ThingDef>.GetNamedSilentFail(l.def);
                            if (t != null)
                                value += t.BaseMarketValue * l.count.Average * l.chance;
                        }
                    return value;
            }
        }

        /// <summary>The first frame with a cryptosleep bay in it (where the colonists ride down), or -1.</summary>
        public int BayFrame()
        {
            for (int i = 0; i < frames.Count; i++)
            {
                foreach (IncidentDef d in frames[i].north)
                    if (IsBay(d)) return i;
                foreach (IncidentDef d in frames[i].south)
                    if (IsBay(d)) return i;
            }
            return -1;
        }

        static bool IsBay(IncidentDef d)
        {
            ModuleCrashExtension ext = d.GetModExtension<ModuleCrashExtension>();
            return ext != null && ext.contents == ModuleContents.Cryptosleep;
        }

        /// <summary>Frames first to last (inclusive) as one slice, with the bow or stern if it reaches them.</summary>
        public SliceSpec Slice(int first, int last)
        {
            SliceSpec s = new SliceSpec();
            s.label = Label;
            s.enemy = design != null && design.enemy;
            s.frameCount = last - first + 1;
            if (first == 0 && bow != null)
            {
                s.modules.Add(bow);
                s.sides.Add(SliceSpec.Bow);
                s.frames.Add(-1);
            }
            for (int f = first; f <= last; f++)
            {
                // The bay first, so the colonists' bay is the first cryptosleep module to land.
                foreach (IncidentDef d in frames[f].north)
                {
                    s.modules.Add(d);
                    s.sides.Add(SliceSpec.North);
                    s.frames.Add(f);
                }
                foreach (IncidentDef d in frames[f].south)
                {
                    s.modules.Add(d);
                    s.sides.Add(SliceSpec.South);
                    s.frames.Add(f);
                }
            }
            if (last == frames.Count - 1 && stern != null)
            {
                s.modules.Add(stern);
                s.sides.Add(SliceSpec.Stern);
                s.frames.Add(-1);
            }
            s.tornBow = first > 0;
            s.tornStern = last < frames.Count - 1;
            return s;
        }

        /// <summary>
        /// The main impact: <paramref name="count"/> frames around the colonists' bay. Sets the frames it takes in
        /// <paramref name="first"/> and <paramref name="last"/>.
        /// </summary>
        public SliceSpec Main(int count, out int first, out int last)
        {
            if (blueprint != null)
            {
                // One piece among many, not half the ship: longer when more frames are asked for.
                broken = blueprint.Break(Mathf.Clamp(12 + Mathf.RoundToInt(1.5f * count), 14, 19), new IntRange(9, 13), out first);
                if (first < 0)
                    first = 0;
                last = first;
                return broken[first];
            }
            int bay = Math.Max(0, BayFrame());
            count = Mathf.Clamp(count, 1, frames.Count);
            int lo = Math.Max(0, bay - count + 1), hi = Math.Min(bay, frames.Count - count);
            first = Rand.RangeInclusive(lo, Math.Max(lo, hi));
            last = first + count - 1;
            return Slice(first, last);
        }

        /// <summary>The rest of the ship cut into slices of one or two frames (outside first..last; -1 for none).</summary>
        public List<SliceSpec> Rest(int first, int last)
        {
            return Rest(first, last, new IntRange(1, 2));
        }

        /// <param name="size">How many frames each slice takes.</param>
        public List<SliceSpec> Rest(int first, int last, IntRange size)
        {
            List<SliceSpec> list = new List<SliceSpec>();
            if (blueprint != null)
            {
                if (first < 0 || broken == null)
                {
                    int none;
                    int step = Mathf.Clamp(Mathf.RoundToInt(size.Average * 7f), 7, 14);
                    return blueprint.Break(0, new IntRange(step - 1, step + 3), out none);
                }
                for (int i = 0; i < broken.Count; i++)
                    if (i != first)
                        list.Add(broken[i]);
                return list;
            }
            Cut(0, first - 1, list, size);
            Cut(last + 1, frames.Count - 1, list, size);
            return list;
        }

        void Cut(int from, int to, List<SliceSpec> list, IntRange size)
        {
            int f = from;
            while (f <= to)
            {
                int n = Math.Max(1, size.RandomInRange);
                int end = Math.Min(to, f + n - 1);
                list.Add(Slice(f, end));
                f = end + 1;
            }
        }
    }

    /// <summary>One slice of a ship, as it falls: its modules, where each goes, and which of its ends are torn.</summary>
    public class SliceSpec : IExposable
    {
        public const int North = 0, South = 1, Bow = 2, Stern = 3;
        public List<IncidentDef> modules = new List<IncidentDef>();
        public List<int> sides = new List<int>();
        /// <summary>The frame each module is in; modules of one frame line up, the next frame starts after both rows.</summary>
        public List<int> frames = new List<int>();
        public bool tornBow, tornStern;
        public string label;
        public bool enemy;
        public int frameCount = 1;
        /// <summary>A piece of a blueprint ship (its id), from bpFrom to bpTo along its length; flipped end for end.</summary>
        public string blueprint;
        public int bpFrom, bpTo;
        /// <summary>Its limits across the ship (bpHi -1: all the way).</summary>
        public int bpLo, bpHi = -1;
        public bool flipped;
        /// <summary>Who was aboard this piece, if not this game's ship's people (-1): the other ship in a collision.</summary>
        public int passengers = -1;
        /// <summary>How many people each module holds, from the passenger list (null: as usual); one entry for a blueprint's piece.</summary>
        public List<int> crew;
        /// <summary>People aboard a piece with no quarters.</summary>
        public int spare;
        /// <summary>The flight recorder is in this piece.</summary>
        public bool recorder;

        public int People
        {
            get
            {
                int n = spare;
                if (crew != null)
                    foreach (int c in crew)
                        n += c;
                return n;
            }
        }

        public bool Empty
        {
            get { return blueprint.NullOrEmpty() ? modules.Count == 0 : BlueprintShip.Named(blueprint) == null; }
        }

        public IntVec2 Size(bool turned)
        {
            if (!blueprint.NullOrEmpty())
            {
                BlueprintShip ship = BlueprintShip.Named(blueprint);
                return ship != null ? ship.SliceSize(this, turned) : new IntVec2(9, 9);
            }
            return SectionLayout.Make(this, turned).size;
        }

        /// <summary>Modules with no design: split between the two rows to keep them the same length.</summary>
        public static SliceSpec Balanced(List<IncidentDef> modules)
        {
            SliceSpec s = new SliceSpec();
            int nLen = 0, sLen = 0;
            for (int i = 0; i < modules.Count; i++)
            {
                int w = SectionLayout.ModuleSize(modules[i]).x;
                bool north = i == 0 || nLen <= sLen;
                if (north) nLen += w; else sLen += w;
                s.modules.Add(modules[i]);
                s.sides.Add(north ? North : South);
                s.frames.Add(0);
            }
            s.frameCount = Math.Max(1, modules.Count / 2);
            return s;
        }

        public void ExposeData()
        {
            Scribe_Collections.Look(ref modules, "modules", LookMode.Def);
            Scribe_Collections.Look(ref sides, "sides", LookMode.Value);
            Scribe_Collections.Look(ref frames, "frames", LookMode.Value);
            Scribe_Values.Look(ref tornBow, "tornBow", false);
            Scribe_Values.Look(ref tornStern, "tornStern", false);
            Scribe_Values.Look(ref label, "label");
            Scribe_Values.Look(ref enemy, "enemy", false);
            Scribe_Values.Look(ref frameCount, "frameCount", 1);
            Scribe_Values.Look(ref blueprint, "blueprint");
            Scribe_Values.Look(ref bpFrom, "bpFrom", 0);
            Scribe_Values.Look(ref bpTo, "bpTo", 0);
            Scribe_Values.Look(ref bpLo, "bpLo", 0);
            Scribe_Values.Look(ref bpHi, "bpHi", -1);
            Scribe_Values.Look(ref flipped, "flipped", false);
            Scribe_Values.Look(ref passengers, "passengers", -1);
            Scribe_Collections.Look(ref crew, "crew", LookMode.Value);
            Scribe_Values.Look(ref spare, "spare", 0);
            Scribe_Values.Look(ref recorder, "recorder", false);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (modules == null) modules = new List<IncidentDef>();
                if (sides == null) sides = new List<int>();
                if (frames == null) frames = new List<int>();
                // A module whose mod was removed since: dropped with its place.
                for (int i = modules.Count - 1; i >= 0; i--)
                {
                    if (modules[i] == null || i >= sides.Count || i >= frames.Count)
                    {
                        modules.RemoveAt(i);
                        if (i < sides.Count) sides.RemoveAt(i);
                        if (i < frames.Count) frames.RemoveAt(i);
                        if (crew != null && i < crew.Count) crew.RemoveAt(i);
                    }
                }
            }
        }
    }

    /// <summary>The slices of the game's ships still to fall, in order: ours, and the aggressor's (Shot Down).</summary>
    public class GameComponent_ShipWreck : GameComponent
    {
        public List<SliceSpec> ours = new List<SliceSpec>();
        public List<SliceSpec> enemy = new List<SliceSpec>();
        /// <summary>What the ship was (for the lifeboat's letter).</summary>
        public string shipLabel;
        /// <summary>Who was aboard it (see <see cref="CrewMaker"/>).</summary>
        public PassengerType passengers = PassengerType.Travellers;
        /// <summary>Why it came down, and whether the dead pilot has been found yet.</summary>
        public CrashReason reason = CrashReason.PowerFailure;
        public bool pilotFound;
        /// <summary>What got loose aboard (an outbreak): one kind for every piece of a crash, whether any of it has
        /// turned up yet, and when a piece last landed.</summary>
        OutbreakKind outbreak = OutbreakKind.None;
        public bool outbreakSeen;
        int outbreakTick = -1;

        public OutbreakKind Outbreak
        {
            get
            {
                if (outbreak == OutbreakKind.None)
                    PickOutbreak();
                return outbreak;
            }
        }

        /// <summary>Where our ship's pieces lie, on the map they fell on; and the salvagers who may come for them: when
        /// (-1: they won't), how many craft are still to land, and when the next one does.</summary>
        public List<CellRect> wrecks = new List<CellRect>();
        /// <summary>Its pieces landed with wiring and roofs (since 0.9.102).</summary>
        public bool fitted = true;
        public int wreckMap = -1, salvagersAt = -1, salvagerCraft, nextCraft;
        public Faction salvagers;
        /// <summary>The crews who have come for this wreck so far (each an enemy of the others), how many more will
        /// (-1: not drawn yet), and the part of it they're all after.</summary>
        public List<Faction> crews = new List<Faction>();
        public int crewsToCome = -1;
        public IntVec3 salvageSpot = IntVec3.Invalid;

        /// <summary>The settings of the ship that crashed last, if that was after the opening crash (null: it wasn't);
        /// whether it is falling on the colony, the map, and until when its pieces keep clear of the colony.</summary>
        public ScenPart_CrashLanding later;
        public bool laterHits;
        public int laterMap = -1, laterUntil = -1;

        /// <summary>Weapons lockers still to turn up in the wreckage.</summary>
        public int lockers;

        /// <summary>The ship's guards who came down with it and haven't been asked yet what they'll do next.</summary>
        public List<Pawn> guards = new List<Pawn>();

        /// <summary>How long since a piece last landed.</summary>
        public int QuietFor
        {
            get { return outbreakTick < 0 ? int.MaxValue : Find.TickManager.TicksGame - outbreakTick; }
        }

        public void PickOutbreak()
        {
            outbreak = (OutbreakKind)Rand.RangeInclusive(1, 5);
            outbreakSeen = false;
            outbreakTick = -1;
        }

        /// <summary>A piece is about to land. With the ship all down and a day gone by, a wreck falling on the colony
        /// is another crash, with something else loose in it. (The missing piece lies on a map of its own: same ship.)</summary>
        public void OutbreakLanding(Map map)
        {
            int now = Find.TickManager.TicksGame;
            if (outbreakTick >= 0 && map != null && map.IsPlayerHome && ours.Count == 0 && now - outbreakTick > GenDate.TicksPerDay)
                PickOutbreak();
            outbreakTick = now;
        }
        /// <summary>People in the lifeboat still to land (-1: any number), and those whose piece was lost.</summary>
        public int boatPeople = -1;
        public int stranded;
        /// <summary>The piece that came down somewhere else, and whether the flight recorder has been read.</summary>
        public SliceSpec missing;
        public bool missingFound;
        /// <summary>The mad computer: when it burns out (-1: no piece down yet), whether it has, whether it stands in
        /// the wreck, and the machines it runs.</summary>
        public int aiFailTick = -1;
        public bool aiDead, aiPlaced;
        public List<Pawn> aiMechs = new List<Pawn>();
        /// <summary>Why it went mad, who was behind it (sabotage), and how far the player has got in finding out.</summary>
        public MadCause aiCause;
        public Faction aiCulprit;
        public float aiSitePoints;
        public bool aiSourceFound, aiAnswered;
        /// <summary>The other ship's slices, after a collision: not hostile, just wrecked.</summary>
        public List<SliceSpec> other = new List<SliceSpec>();

        public GameComponent_ShipWreck(Game game)
        {
        }

        int scrapMap = -1, scrapUntil, scrapLatest, nextScrap;
        float scrapRate = 1f;
        /// <summary>The map the ship came down on, and when the last large piece landed (-1: not yet): after that,
        /// stray debris for a few days, less and less of it.</summary>
        int crashMap = -1, tailFrom = -1;

        public void StartScrap(Map map, int duration, float rate)
        {
            scrapMap = map.uniqueID;
            crashMap = scrapMap;
            tailFrom = -1;
            scrapRate = rate;
            nextScrap = Find.TickManager.TicksGame + 600;
            scrapUntil = Find.TickManager.TicksGame + duration;
            scrapLatest = Find.TickManager.TicksGame + duration * 2;
        }

        /// <summary>The last large piece is down. True if small debris goes on falling on this map.</summary>
        public bool StartStrays(Map map)
        {
            if (map == null || scrapRate <= 0f || (map.uniqueID != crashMap && map.uniqueID != scrapMap))
                return false;
            scrapMap = map.uniqueID;
            tailFrom = Find.TickManager.TicksGame;
            scrapUntil = tailFrom + Mathf.RoundToInt(Rand.Range(2f, 3f) * GenDate.TicksPerDay);
            nextScrap = tailFrom + Rand.Range(600, 2500);
            return true;
        }

        public override void GameComponentTick()
        {
            RogueAI.Tick(this);
            if (salvagersAt >= 0 && Find.TickManager.TicksGame % 60 == 0)
                Salvagers.Tick(this);
            if (guards.Count > 0 && Find.TickManager.TicksGame % 250 == 0)
                ShipGuards.Tick(this);
            if (scrapMap < 0)
                return;
            int now = Find.TickManager.TicksGame;
            // Still coming down while slices remain to fall.
            if (tailFrom < 0 && (ours.Count > 0 || enemy.Count > 0 || other.Count > 0))
                scrapUntil = Math.Min(scrapLatest, Math.Max(scrapUntil, now + 2500));
            if (now > scrapUntil)
            {
                scrapMap = -1;
                if (tailFrom >= 0)
                    Messages.Message("CLE_StraysOver".Translate(), MessageTypeDefOf.NeutralEvent, false);
                return;
            }
            if (now < nextScrap)
                return;
            float wait = Rand.Range(200f, 800f) / Math.Max(0.1f, scrapRate);
            if (tailFrom >= 0)
                wait = Rand.Range(200f, 800f) / Mathf.Clamp(scrapRate, 0.1f, 1.5f) * Mathf.Lerp(5f, 20f, (now - tailFrom) / (float)Math.Max(1, scrapUntil - tailFrom));
            nextScrap = now + Mathf.RoundToInt(wait);
            Map map = Find.Maps.Find(delegate (Map m) { return m.uniqueID == scrapMap; });
            if (map == null)
            {
                scrapMap = -1;
                return;
            }
            if (tailFrom >= 0)
                ScrapRain.DropStray(map);
            else
                ScrapRain.Drop(map);
        }

        public static GameComponent_ShipWreck Get()
        {
            return Current.Game != null ? Current.Game.GetComponent<GameComponent_ShipWreck>() : null;
        }

        public override void LoadedGame()
        {
            base.LoadedGame();
            if (fitted)
                return;
            fitted = true;
            HullFittings.Refit(this);
        }

        public override void StartedNewGame()
        {
            base.StartedNewGame();
            OriginalFixes.RestoreTribe();
            if (reason == CrashReason.TemporalAnomaly)
                PastKnowledge.SetResearch();
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref ours, "ours", LookMode.Deep);
            Scribe_Collections.Look(ref enemy, "enemy", LookMode.Deep);
            Scribe_Values.Look(ref shipLabel, "shipLabel");
            Scribe_Values.Look(ref passengers, "passengers", PassengerType.Travellers);
            Scribe_Values.Look(ref reason, "reason", CrashReason.PowerFailure);
            Scribe_Values.Look(ref pilotFound, "pilotFound", false);
            Scribe_Values.Look(ref outbreak, "outbreak", OutbreakKind.None);
            Scribe_Values.Look(ref outbreakSeen, "outbreakSeen", false);
            Scribe_Values.Look(ref outbreakTick, "outbreakTick", -1);
            Scribe_Values.Look(ref lockers, "lockers", 0);
            Scribe_Collections.Look(ref wrecks, "wrecks", LookMode.Value);
            Scribe_Values.Look(ref wreckMap, "wreckMap", -1);
            Scribe_Values.Look(ref fitted, "fitted", false);
            Scribe_Deep.Look(ref later, "later");
            Scribe_Values.Look(ref laterHits, "laterHits", false);
            Scribe_Values.Look(ref laterMap, "laterMap", -1);
            Scribe_Values.Look(ref laterUntil, "laterUntil", -1);
            Scribe_Values.Look(ref salvagersAt, "salvagersAt", -1);
            Scribe_Values.Look(ref salvagerCraft, "salvagerCraft", 0);
            Scribe_Values.Look(ref nextCraft, "nextCraft", 0);
            Scribe_References.Look(ref salvagers, "salvagers");
            Scribe_Collections.Look(ref crews, "crews", LookMode.Reference);
            Scribe_Values.Look(ref crewsToCome, "crewsToCome", -1);
            Scribe_Values.Look(ref salvageSpot, "salvageSpot", IntVec3.Invalid);
            Scribe_Collections.Look(ref guards, "guards", LookMode.Reference);
            Scribe_Collections.Look(ref other, "other", LookMode.Deep);
            Scribe_Values.Look(ref boatPeople, "boatPeople", -1);
            Scribe_Values.Look(ref stranded, "stranded", 0);
            Scribe_Deep.Look(ref missing, "missing");
            Scribe_Values.Look(ref missingFound, "missingFound", false);
            Scribe_Values.Look(ref aiFailTick, "aiFailTick", -1);
            Scribe_Values.Look(ref aiDead, "aiDead", false);
            Scribe_Values.Look(ref aiPlaced, "aiPlaced", false);
            Scribe_Collections.Look(ref aiMechs, "aiMechs", LookMode.Reference);
            Scribe_Values.Look(ref aiCause, "aiCause", MadCause.Hive);
            Scribe_References.Look(ref aiCulprit, "aiCulprit");
            Scribe_Values.Look(ref aiSitePoints, "aiSitePoints", 0f);
            Scribe_Values.Look(ref aiSourceFound, "aiSourceFound", false);
            Scribe_Values.Look(ref aiAnswered, "aiAnswered", false);
            Scribe_Values.Look(ref scrapMap, "scrapMap", -1);
            Scribe_Values.Look(ref crashMap, "crashMap", -1);
            Scribe_Values.Look(ref tailFrom, "tailFrom", -1);
            Scribe_Values.Look(ref scrapUntil, "scrapUntil", 0);
            Scribe_Values.Look(ref nextScrap, "nextScrap", 0);
            Scribe_Values.Look(ref scrapLatest, "scrapLatest", 0);
            Scribe_Values.Look(ref scrapRate, "scrapRate", 1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (ours == null) ours = new List<SliceSpec>();
                if (enemy == null) enemy = new List<SliceSpec>();
                if (other == null) other = new List<SliceSpec>();
                if (aiMechs == null) aiMechs = new List<Pawn>();
                if (wrecks == null) wrecks = new List<CellRect>();
                if (crews == null) crews = new List<Faction>();
                if (guards == null) guards = new List<Pawn>();
                guards.RemoveAll(delegate (Pawn p) { return p == null; });
                aiMechs.RemoveAll(delegate (Pawn p) { return p == null; });
            }
        }
    }

    public class ShipSliceExtension : DefModExtension
    {
        public ThingDef skyfaller;
        public bool enemy;
        /// <summary>The other ship in a collision.</summary>
        public bool other;
    }

    /// <summary>The next slice of the ship (or the aggressor's) comes down.</summary>
    public class IncidentWorker_ShipSlice : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            ShipSliceExtension ext = def.GetModExtension<ShipSliceExtension>();
            GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
            if (map == null || ext == null || ext.skyfaller == null || wreck == null)
                return false;
            List<SliceSpec> queue = ext.other ? wreck.other : ext.enemy ? wreck.enemy : wreck.ours;
            while (queue.Count > 0 && queue[0].Empty)
                queue.RemoveAt(0);
            if (queue.Count == 0)
                return false;
            SliceSpec slice = queue[0];
            IntVec2 size = slice.Size(false);
            IntVec3 cell;
            bool turned;
            queue.RemoveAt(0);
            // Anywhere on the map if not near where Crash Landing aimed it; if nowhere at all, it's lost.
            if (!ModuleLanding.TryFindSectionSite(map, parms.spawnCenter, size, out cell, out turned)
                && !ModuleLanding.TryFindSectionSite(map, IntVec3.Invalid, size, out cell, out turned))
            {
                // Its people, and the flight recorder, are in the next piece instead.
                CrewManifest.Strand(slice.People);
                if (slice.recorder && queue.Count > 0)
                    queue[0].recorder = true;
                return false;
            }
            SectionSkyfaller faller = (SectionSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller, ThingDefOf.ShipChunk);
            faller.slice = slice;
            faller.modules = new List<IncidentDef>(slice.modules);
            faller.sizeLabel = slice.frameCount >= 3 ? "CLE_SectionHuge" : "CLE_SectionLarge";
            faller.shipFaction = parms.faction;
            faller.kind = ShipStyle.Current;
            if (ext.enemy || slice.enemy)
            {
                // The aggressor's ship, not ours.
                GameComponent_CrashBattle battle = GameComponent_CrashBattle.Get;
                faller.shipFaction = battle != null ? battle.LiveAggressor : null;
                if (battle != null && battle.aggressorKind != ShipKind.Random)
                    faller.kind = battle.aggressorKind;
            }
            faller.turned = turned;
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }
}
