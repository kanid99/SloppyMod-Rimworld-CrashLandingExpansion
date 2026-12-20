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
            foreach (DesignFrame f in frames)
            {
                PlanFrame pf = new PlanFrame();
                foreach (string s in f.north)
                {
                    IncidentDef d = Resolve(s);
                    if (d != null) pf.north.Add(d);
                }
                foreach (string s in f.south)
                {
                    IncidentDef d = Resolve(s);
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
        public IncidentDef bow, stern;
        public List<PlanFrame> frames = new List<PlanFrame>();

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
            s.label = design != null ? design.label : null;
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

        public GameComponent_ShipWreck(Game game)
        {
        }

        int scrapMap = -1, scrapUntil, scrapLatest, nextScrap;
        float scrapRate = 1f;

        public void StartScrap(Map map, int duration, float rate)
        {
            scrapMap = map.uniqueID;
            scrapRate = rate;
            nextScrap = Find.TickManager.TicksGame + 600;
            scrapUntil = Find.TickManager.TicksGame + duration;
            scrapLatest = Find.TickManager.TicksGame + duration * 2;
        }

        public override void GameComponentTick()
        {
            if (scrapMap < 0)
                return;
            int now = Find.TickManager.TicksGame;
            // Still coming down while slices remain to fall.
            if (ours.Count > 0 || enemy.Count > 0)
                scrapUntil = Math.Min(scrapLatest, Math.Max(scrapUntil, now + 2500));
            if (now > scrapUntil)
            {
                scrapMap = -1;
                return;
            }
            if (now < nextScrap)
                return;
            nextScrap = now + Mathf.RoundToInt(Rand.Range(200f, 800f) / Math.Max(0.1f, scrapRate));
            Map map = Find.Maps.Find(delegate (Map m) { return m.uniqueID == scrapMap; });
            if (map == null)
            {
                scrapMap = -1;
                return;
            }
            ScrapRain.Drop(map);
        }

        public static GameComponent_ShipWreck Get()
        {
            return Current.Game != null ? Current.Game.GetComponent<GameComponent_ShipWreck>() : null;
        }

        public override void ExposeData()
        {
            Scribe_Collections.Look(ref ours, "ours", LookMode.Deep);
            Scribe_Collections.Look(ref enemy, "enemy", LookMode.Deep);
            Scribe_Values.Look(ref shipLabel, "shipLabel");
            Scribe_Values.Look(ref scrapMap, "scrapMap", -1);
            Scribe_Values.Look(ref scrapUntil, "scrapUntil", 0);
            Scribe_Values.Look(ref nextScrap, "nextScrap", 0);
            Scribe_Values.Look(ref scrapLatest, "scrapLatest", 0);
            Scribe_Values.Look(ref scrapRate, "scrapRate", 1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (ours == null) ours = new List<SliceSpec>();
                if (enemy == null) enemy = new List<SliceSpec>();
            }
        }
    }

    public class ShipSliceExtension : DefModExtension
    {
        public ThingDef skyfaller;
        public bool enemy;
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
            List<SliceSpec> queue = ext.enemy ? wreck.enemy : wreck.ours;
            while (queue.Count > 0 && queue[0].modules.Count == 0)
                queue.RemoveAt(0);
            if (queue.Count == 0)
                return false;
            SliceSpec slice = queue[0];
            SectionLayout layout = SectionLayout.Make(slice, false);
            IntVec3 cell;
            bool turned;
            queue.RemoveAt(0);
            // Anywhere on the map if not near where Crash Landing aimed it; if nowhere at all, it's lost.
            if (!ModuleLanding.TryFindSectionSite(map, parms.spawnCenter, layout.size, out cell, out turned)
                && !ModuleLanding.TryFindSectionSite(map, IntVec3.Invalid, layout.size, out cell, out turned))
                return false;
            SectionSkyfaller faller = (SectionSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller, ThingDefOf.ShipChunk);
            faller.slice = slice;
            faller.modules = new List<IncidentDef>(slice.modules);
            faller.sizeLabel = slice.frameCount >= 3 ? "CLE_SectionHuge" : "CLE_SectionLarge";
            faller.shipFaction = parms.faction;
            faller.kind = ShipStyle.Current;
            faller.turned = turned;
            GenSpawn.Spawn(faller, cell, map);
            return true;
        }
    }
}
