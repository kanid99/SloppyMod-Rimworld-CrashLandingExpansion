using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public enum CrashArrival
    {
        /// <summary>The colonists land safely in drop pods; the rest of the ship crashes around them.</summary>
        DropPods,
        /// <summary>The colonists crash down hard in a cryptosleep block, injured.</summary>
        Crash,
        /// <summary>The colonists crash-land in their gravship (Odyssey), which comes down wrecked.</summary>
        Gravship,
        /// <summary>
        /// The colonists crash in a cryptosleep bay that lands as a gravship room (Odyssey): some still asleep in
        /// their caskets, the rest thrown clear and hurt. Without Odyssey, the same as Crash.
        /// </summary>
        CryptosleepBay
    }

    public enum AttackerKind
    {
        Pirates,
        Mechanoids,
        Either
    }

    /// <summary>A crash part that always falls, this many times.</summary>
    public class CrashPartCount
    {
        public string part;
        public int count = 1;

        public CrashPartCount()
        {
        }

        public CrashPartCount(string part, int count)
        {
            this.part = part;
            this.count = count;
        }
    }

    /// <summary>A crash part that can be picked for the random share of the wreckage, by weight, at most limit times.</summary>
    public class CrashPartWeight
    {
        public string part;
        public float weight = 50f;
        public int limit = -1;

        public CrashPartWeight()
        {
        }

        public CrashPartWeight(string part, float weight, int limit)
        {
            this.part = part;
            this.weight = weight;
            this.limit = limit;
        }
    }

    /// <summary>
    /// The whole crash landing as one scenario part, editable in the scenario editor: how the colonists arrive,
    /// how badly they are hurt, which ship parts come down and how many, and whoever shot the ship down coming to
    /// pick over the wreck. Replaces Crash Landing's two arrival parts and its fixed starting crash list.
    /// </summary>
    public class ScenPart_CrashLanding : ScenPart
    {
        public CrashArrival arrival = CrashArrival.Crash;
        public int injury = 20;              // Crash Landing's "crash-landed pawns damage"
        public int extraCrew;                // non-player crew crashing in the colonists' own block
        public IntRange randomParts = new IntRange(7, 15);
        public List<CrashPartCount> guaranteed = new List<CrashPartCount>();
        public List<CrashPartWeight> random = new List<CrashPartWeight>();
        public bool followUpAttack;
        public IntRange attackDelayDays = new IntRange(2, 4);
        public AttackerKind attacker = AttackerKind.Either;
        public float attackStrength = 1.2f;
        public bool wreckGravship = true;    // Gravship arrival: the gravship comes down damaged and burning
        public ShipKind shipKind = ShipKind.Random;   // what kind of ship it was: decided once per game
        /// <summary>
        /// The main impact: a great piece of the ship that comes down first, with the colonists' own bay in it
        /// (CryptosleepBay arrival, with Odyssey). The modules either side of its corridor, the first of them a
        /// cryptosleep bay.
        /// </summary>
        public List<string> mainImpact = new List<string>();
        /// <summary>Everyone aboard was the colony's own: survivors of the falling parts are colonists already.</summary>
        public bool crewArePlayers;
        /// <summary>Colony Ship: the hull holds together better (walls break this much as often), for the first days.</summary>
        public float sturdyHull;
        /// <summary>Shot Down: parts of the aggressor's ship that fall with ours, crewed by armed enemies.</summary>
        public List<CrashPartCount> enemyParts = new List<CrashPartCount>();

        static FieldInfo arriveMethodField;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref arrival, "arrival", CrashArrival.Crash);
            Scribe_Values.Look(ref injury, "injury", 20);
            Scribe_Values.Look(ref extraCrew, "extraCrew", 0);
            Scribe_Values.Look(ref randomParts, "randomParts", new IntRange(7, 15));
            Scribe_Collections.Look(ref guaranteed, "guaranteed", LookMode.Deep);
            Scribe_Collections.Look(ref random, "random", LookMode.Deep);
            Scribe_Values.Look(ref followUpAttack, "followUpAttack", false);
            Scribe_Values.Look(ref attackDelayDays, "attackDelayDays", new IntRange(2, 4));
            Scribe_Values.Look(ref attacker, "attacker", AttackerKind.Either);
            Scribe_Values.Look(ref attackStrength, "attackStrength", 1.2f);
            Scribe_Values.Look(ref wreckGravship, "wreckGravship", true);
            Scribe_Values.Look(ref shipKind, "shipKind", ShipKind.Random);
            Scribe_Collections.Look(ref mainImpact, "mainImpact", LookMode.Value);
            Scribe_Values.Look(ref crewArePlayers, "crewArePlayers", false);
            Scribe_Values.Look(ref sturdyHull, "sturdyHull", 0f);
            Scribe_Collections.Look(ref enemyParts, "enemyParts", LookMode.Deep);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (mainImpact == null) mainImpact = new List<string>();
                if (enemyParts == null) enemyParts = new List<CrashPartCount>();
                if (guaranteed == null) guaranteed = new List<CrashPartCount>();
                if (random == null) random = new List<CrashPartWeight>();
            }
        }

        // ScenPart.CopyForEditing is a shallow copy, so a copy being edited would share these lists with the
        // scenario it came from; it takes its own copies before the first change.
        [Unsaved] bool listsOwned;

        void OwnLists()
        {
            if (listsOwned)
                return;
            List<CrashPartCount> g2 = new List<CrashPartCount>();
            foreach (CrashPartCount g in guaranteed)
                g2.Add(new CrashPartCount(g.part, g.count));
            List<CrashPartWeight> r2 = new List<CrashPartWeight>();
            foreach (CrashPartWeight r in random)
                r2.Add(new CrashPartWeight(r.part, r.weight, r.limit));
            guaranteed = g2;
            random = r2;
            listsOwned = true;
        }

        // ------------------------------------------------------------------ the crash

        public override void GenerateIntoMap(Map map)
        {
            if (Find.GameInitData == null)
                return;
            // The colonists' own gravship arrival is a gravship, so that game's wreckage is too.
            ShipKind ours = ShipStyle.Decide(arrival == CrashArrival.Gravship ? ShipKind.Gravship : shipKind);
            if (enemyParts.Count > 0)
                GameComponent_CrashBattle.StartBattle(map, ours);
            else if (sturdyHull > 0f)
                GameComponent_CrashBattle.StartSturdy(map, sturdyHull);
            IntVec3 center = MapGenerator.PlayerStartSpot;
            bool inBay = arrival == CrashArrival.CryptosleepBay && ModsConfig.OdysseyActive && LandInBay(map, ref center);
            if (inBay)
            {
                // The colonists are already down, in their bay.
            }
            else if (arrival == CrashArrival.Crash || arrival == CrashArrival.CryptosleepBay)
            {
                CrashLandingBridge.MakeTribalsStupidIfTribe(map);
                foreach (Pawn p in Find.GameInitData.startingAndOptionalPawns)
                {
                    ThoughtDef survived = DefDatabase<ThoughtDef>.GetNamedSilentFail("CrashLandingSurvive");
                    if (survived != null && p.needs != null && p.needs.mood != null)
                        p.needs.mood.thoughts.memories.TryGainMemory(survived);
                    p.SetFactionDirect(Faction.OfPlayer);
                }
                CrashLandingBridge.CrashStartingBlock(map, center, injury, extraCrew);
            }
            else
            {
                // Drop pods or the gravship: the game's own arrival, with this part's method.
                ScenPart_PlayerPawnsArriveMethod vanilla = new ScenPart_PlayerPawnsArriveMethod();
                vanilla.def = DefDatabase<ScenPartDef>.GetNamed("PlayerPawnsArriveMethod");
                if (arriveMethodField == null)
                    arriveMethodField = AccessTools.Field(typeof(ScenPart_PlayerPawnsArriveMethod), "method");
                bool gravship = arrival == CrashArrival.Gravship && ModsConfig.OdysseyActive;
                arriveMethodField.SetValue(vanilla, gravship ? PlayerPawnsArriveMethod.Gravship : PlayerPawnsArriveMethod.DropPods);
                vanilla.GenerateIntoMap(map);
                center = MapGenerator.PlayerStartSpot;
            }
            List<IncidentDef> parts = BuildPartList();
            if (parts.Count > 0)
                CrashLandingBridge.StartPartSequence(map, center, parts, crewArePlayers);
        }

        /// <summary>The colonists, any extra crew and the starting gear come down together in a cryptosleep bay.</summary>
        bool LandInBay(Map map, ref IntVec3 center)
        {
            IncidentDef bay = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_CryptosleepBayCrashIncident");
            ModuleCrashExtension ext = bay != null ? bay.GetModExtension<ModuleCrashExtension>() : null;
            IntVec3 site;
            if (ext == null || !ModuleLanding.TryFindSite(map, center, ext.size, out site))
                return false;
            ModuleContentsMaker.StartingCrew crew = new ModuleContentsMaker.StartingCrew();
            crew.injury = injury;
            ThoughtDef survived = DefDatabase<ThoughtDef>.GetNamedSilentFail("CrashLandingSurvive");
            foreach (Pawn p in Find.GameInitData.startingAndOptionalPawns)
            {
                p.SetFactionDirect(Faction.OfPlayer);
                if (survived != null && p.needs != null && p.needs.mood != null)
                    p.needs.mood.thoughts.memories.TryGainMemory(survived);
                crew.colonists.Add(p);
            }
            if (extraCrew > 0)
                crew.colonists.AddRange(CrewMaker.Generate(extraCrew, extraCrew, extraCrew, null));
            foreach (ScenPart part in Find.Scenario.AllParts)
                crew.items.AddRange(part.PlayerStartingThings());
            CrashLandingBridge.MakeTribalsStupidIfTribe(map);
            // They come down in the first seconds of the game, aboard the falling bay or the whole main hull.
            IntVec3 main;
            List<IncidentDef> hull;
            bool turned;
            if (TryFindMainImpact(map, center, out main, out hull, out turned))
            {
                SectionSkyfaller big = (SectionSkyfaller)SkyfallerMaker.MakeSkyfaller(DefDatabase<ThingDef>.GetNamed("CLE_MainImpactIncoming"));
                big.modules = hull;
                big.shipFaction = crewArePlayers ? Faction.OfPlayer : null;
                big.kind = ShipStyle.Current;
                big.carriesStart = true;
                big.injury = injury;
                big.turned = turned;
                StartImpact.Load(big, crew);
                GenSpawn.Spawn(big, main, map);
                center = main;
            }
            else
            {
                ModuleSkyfaller faller = (ModuleSkyfaller)SkyfallerMaker.MakeSkyfaller(DefDatabase<ThingDef>.GetNamed("CLE_StartModuleIncoming"));
                faller.module = bay;
                faller.shipFaction = Faction.OfPlayer;
                faller.kind = ShipStyle.Current;
                faller.carriesStart = true;
                faller.injury = injury;
                StartImpact.Load(faller, crew);
                GenSpawn.Spawn(faller, site, map);
                center = site;
            }
            MapGenerator.PlayerStartSpot = center;
            return true;
        }

        /// <summary>
        /// The main impact: the colonists' bay comes down inside a great piece of the ship, its other modules either
        /// side of one corridor. Smaller pieces of it are tried if the whole won't fit.
        /// </summary>
        bool TryFindMainImpact(Map map, IntVec3 near, out IntVec3 at, out List<IncidentDef> modules, out bool turned)
        {
            at = near;
            turned = false;
            modules = new List<IncidentDef>();
            foreach (string name in mainImpact)
            {
                IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail(name);
                if (def != null && def.HasModExtension<ModuleCrashExtension>())
                    modules.Add(def);
            }
            if (modules.Count < 2)
                return false;
            while (modules.Count >= 2)
            {
                SectionLayout layout = SectionLayout.Make(modules);
                IntVec3 site;
                if (ModuleLanding.TryFindSectionSite(map, near, layout.size, out site, out turned))
                {
                    at = site;
                    return true;
                }
                // Too big for the ground here: drop the last two modules and try again.
                modules.RemoveRange(Math.Max(1, modules.Count - 2), Math.Min(2, modules.Count - 1));
            }
            return false;
        }

        public override void PostMapGenerate(Map map)
        {
            if (Find.GameInitData != null && arrival != CrashArrival.Gravship)
                PawnUtility.GiveAllStartingPlayerPawnsThought(ThoughtDefOf.CrashedTogether);
        }

        public override void PostGameStart()
        {
            Map map = Find.AnyPlayerHomeMap;
            if (map == null)
                return;
            if (arrival == CrashArrival.Gravship && wreckGravship && ModsConfig.OdysseyActive)
                GravshipWreck.Wreck(map, injury);
            if (followUpAttack)
            {
                int days = attackDelayDays.RandomInRange;
                GameComponent_CrashFollowUp.Schedule(map, Find.TickManager.TicksGame + days * GenDate.TicksPerDay, attacker, attackStrength);
                Find.LetterStack.ReceiveLetter("CLE_ShotDownLabel".Translate(), "CLE_ShotDownText".Translate(days), LetterDefOf.ThreatBig);
            }
        }

        /// <summary>
        /// The parts that fall: the guaranteed and random ones shuffled together, each followed by a hull fragment.
        /// </summary>
        public List<IncidentDef> BuildPartList()
        {
            List<IncidentDef> fixedParts = new List<IncidentDef>();
            foreach (CrashPartCount g in guaranteed)
            {
                IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail(g.part);
                if (def == null)
                    continue;
                for (int i = 0; i < g.count; i++)
                    fixedParts.Add(def);
            }
            fixedParts.Reverse();

            List<IncidentDef> randomParts = new List<IncidentDef>();
            Dictionary<CrashPartWeight, int> used = new Dictionary<CrashPartWeight, int>();
            int n = this.randomParts.RandomInRange;
            for (int i = 0; i < n; i++)
            {
                List<CrashPartWeight> open = new List<CrashPartWeight>();
                foreach (CrashPartWeight r in random)
                {
                    int u;
                    used.TryGetValue(r, out u);
                    if (r.weight > 0f && (r.limit < 0 || u < r.limit) && DefDatabase<IncidentDef>.GetNamedSilentFail(r.part) != null)
                        open.Add(r);
                }
                CrashPartWeight pick;
                if (!open.TryRandomElementByWeight(delegate (CrashPartWeight r) { return r.weight; }, out pick))
                    break;
                int c;
                used.TryGetValue(pick, out c);
                used[pick] = c + 1;
                randomParts.Add(DefDatabase<IncidentDef>.GetNamed(pick.part));
            }
            // Guaranteed and random parts fall mixed together, so the modules don't all wait until the end.
            List<IncidentDef> all = new List<IncidentDef>(fixedParts);
            all.AddRange(randomParts);
            all.Shuffle();
            // The aggressor's wreckage comes down among ours, after the first few of our parts.
            foreach (CrashPartCount e in enemyParts)
            {
                IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail(e.part);
                if (def == null)
                    continue;
                for (int i = 0; i < e.count; i++)
                    all.Insert(Rand.RangeInclusive(Math.Min(3, all.Count), all.Count), def);
            }

            // Each part is followed by a smaller piece of hull, as in Crash Landing. With Odyssey it is one of
            // this mod's hull fragments (a broken stretch of deck and wall); otherwise Crash Landing's own chunk.
            IncidentDef simple = ModsConfig.OdysseyActive ? DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_HullFragmentCrashIncident") : null;
            if (simple == null)
                simple = DefDatabase<IncidentDef>.GetNamedSilentFail(CrashLandingBridge.SimplePart);
            List<IncidentDef> list = new List<IncidentDef>();
            foreach (IncidentDef def in all)
            {
                list.Add(def);
                if (simple != null) list.Add(simple);
            }
            return list;
        }

        // ------------------------------------------------------------------ scenario editor

        public override string Summary(Scenario scen)
        {
            string how;
            if (arrival == CrashArrival.DropPods) how = "CLE_SummaryPods".Translate();
            else if (arrival == CrashArrival.Gravship) how = "CLE_SummaryGravship".Translate();
            else if (arrival == CrashArrival.CryptosleepBay) how = "CLE_SummaryBay".Translate();
            else how = "CLE_SummaryCrash".Translate();
            int fixedCount = 0;
            foreach (CrashPartCount g in guaranteed)
                fixedCount += g.count;
            string text = how + " " + "CLE_SummaryParts".Translate(fixedCount, randomParts.min, randomParts.max);
            if (followUpAttack)
                text += " " + "CLE_SummaryAttack".Translate(attackDelayDays.min, attackDelayDays.max);
            if (ShipStyle.SosAvailable && arrival != CrashArrival.Gravship)
                text += " " + ("CLE_SummaryShipKind_" + shipKind).Translate();
            return text;
        }

        public override void DoEditInterface(Listing_ScenEdit listing)
        {
            List<IncidentDef> known = CrashLandingBridge.KnownParts();
            float rows = 10 + known.Count + 1;
            Rect rect = listing.GetScenPartRect(this, rows * RowHeight);
            editRect = rect;
            editRow = 0;

            // How the colonists arrive.
            Rect line = Row();
            string arrivalLabel = ("CLE_Arrival_" + arrival).Translate();
            if (Widgets.ButtonText(line, "CLE_EditArrival".Translate(arrivalLabel)))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (CrashArrival value in Enum.GetValues(typeof(CrashArrival)))
                {
                    if ((value == CrashArrival.Gravship || value == CrashArrival.CryptosleepBay) && !ModsConfig.OdysseyActive)
                        continue;
                    CrashArrival local = value;
                    options.Add(new FloatMenuOption(("CLE_Arrival_" + value).Translate(), delegate { arrival = local; }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            if (ShipStyle.SosAvailable)
            {
                if (Widgets.ButtonText(Row(), "CLE_EditShipKind".Translate(("CLE_ShipKind_" + shipKind).Translate())))
                {
                    List<FloatMenuOption> kinds = new List<FloatMenuOption>();
                    foreach (ShipKind value in Enum.GetValues(typeof(ShipKind)))
                    {
                        ShipKind local = value;
                        kinds.Add(new FloatMenuOption(("CLE_ShipKind_" + value).Translate(), delegate { shipKind = local; }));
                    }
                    Find.WindowStack.Add(new FloatMenu(kinds));
                }
            }
            else
            {
                Row();
            }
            Stepper(Row(), "CLE_EditInjury".Translate(injury), ref injury, 5, 0, 100);
            Stepper(Row(), "CLE_EditExtraCrew".Translate(extraCrew), ref extraCrew, 1, 0, 8);
            int min = randomParts.min, max = randomParts.max;
            Stepper(Row(), "CLE_EditRandomMin".Translate(min), ref min, 1, 0, 60);
            Stepper(Row(), "CLE_EditRandomMax".Translate(max), ref max, 1, 0, 60);
            randomParts = new IntRange(Math.Min(min, max), Math.Max(min, max));
            Widgets.CheckboxLabeled(Row(), "CLE_EditFollowUp".Translate(), ref followUpAttack);
            int dmin = attackDelayDays.min;
            Stepper(Row(), "CLE_EditAttackDays".Translate(dmin, dmin + 2), ref dmin, 1, 1, 30);
            attackDelayDays = new IntRange(dmin, dmin + 2);
            line = Row();
            if (Widgets.ButtonText(line, "CLE_EditAttacker".Translate(("CLE_Attacker_" + attacker).Translate())))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                foreach (AttackerKind value in Enum.GetValues(typeof(AttackerKind)))
                {
                    AttackerKind local = value;
                    options.Add(new FloatMenuOption(("CLE_Attacker_" + value).Translate(), delegate { attacker = local; }));
                }
                Find.WindowStack.Add(new FloatMenu(options));
            }
            if (ModsConfig.OdysseyActive)
                Widgets.CheckboxLabeled(Row(), "CLE_EditWreckGravship".Translate(), ref wreckGravship);
            else
                Row();

            // One row per ship part: how many always fall, and how likely it is among the random ones.
            Text.Font = GameFont.Tiny;
            Widgets.Label(Row(), "CLE_EditPartsHeader".Translate());
            foreach (IncidentDef part in known)
            {
                Rect r = Row();
                CrashPartCount g = guaranteed.Find(delegate (CrashPartCount x) { return x.part == part.defName; });
                CrashPartWeight w = random.Find(delegate (CrashPartWeight x) { return x.part == part.defName; });
                int count = g != null ? g.count : 0;
                int weight = w != null ? Mathf.RoundToInt(w.weight) : 0;
                Widgets.Label(new Rect(r.x, r.y, r.width * 0.4f, r.height), CrashLandingBridge.PartLabel(part));
                Rect countRect = new Rect(r.x + r.width * 0.4f, r.y, r.width * 0.3f, r.height);
                Rect weightRect = new Rect(r.x + r.width * 0.7f, r.y, r.width * 0.3f, r.height);
                int newCount = count, newWeight = weight;
                Stepper(countRect, newCount.ToString(), ref newCount, 1, 0, 10);
                Stepper(weightRect, newWeight.ToString(), ref newWeight, 10, 0, 300);
                if (newCount != count || newWeight != weight)
                {
                    OwnLists();
                    g = guaranteed.Find(delegate (CrashPartCount x) { return x.part == part.defName; });
                    w = random.Find(delegate (CrashPartWeight x) { return x.part == part.defName; });
                }
                if (newCount != count)
                {
                    if (g == null) { g = new CrashPartCount(part.defName, 0); guaranteed.Add(g); }
                    g.count = newCount;
                    if (newCount == 0) guaranteed.Remove(g);
                }
                if (newWeight != weight)
                {
                    if (w == null) { w = new CrashPartWeight(part.defName, 0f, -1); random.Add(w); }
                    w.weight = newWeight;
                    if (newWeight == 0) random.Remove(w);
                }
            }
            Text.Font = GameFont.Small;
        }

        Rect editRect;
        int editRow;

        Rect Row()
        {
            Rect r = new Rect(editRect.x, editRect.y + editRow * RowHeight, editRect.width, RowHeight);
            editRow++;
            return r;
        }

        /// <summary>A label with - and + buttons either side.</summary>
        static void Stepper(Rect rect, string label, ref int value, int step, int min, int max)
        {
            float b = Math.Min(28f, rect.height);
            if (Widgets.ButtonText(new Rect(rect.x, rect.y, b, rect.height), "-"))
                value = Math.Max(min, value - step);
            if (Widgets.ButtonText(new Rect(rect.xMax - b, rect.y, b, rect.height), "+"))
                value = Math.Min(max, value + step);
            TextAnchor old = Text.Anchor;
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(new Rect(rect.x + b, rect.y, rect.width - 2 * b, rect.height), label);
            Text.Anchor = old;
        }

        public override bool CanCoexistWith(ScenPart other)
        {
            string cls = other.GetType().FullName;
            if (other is ScenPart_PlayerPawnsArriveMethod || cls == "CrashLanding.ScenPart_PlayerPawnsArriveMethodCrash"
                || cls == "CrashLanding.ScenPart_PlayerPawnsArriveMethodPods")
                return false;
            return !(other is ScenPart_CrashLanding);
        }
    }
}
