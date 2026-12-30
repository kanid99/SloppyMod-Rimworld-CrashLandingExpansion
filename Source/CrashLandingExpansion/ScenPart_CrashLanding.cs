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
    public class CrashPartCount : IExposable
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

        public void ExposeData()
        {
            Scribe_Values.Look(ref part, "part");
            Scribe_Values.Look(ref count, "count", 1);
        }
    }

    /// <summary>A crash part that can be picked for the random share of the wreckage, by weight, at most limit times.</summary>
    public class CrashPartWeight : IExposable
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

        public void ExposeData()
        {
            Scribe_Values.Look(ref part, "part");
            Scribe_Values.Look(ref weight, "weight", 50f);
            Scribe_Values.Look(ref limit, "limit", -1);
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
        /// <summary>
        /// The ship it was (ShipDesignDefs, one picked at random): everything that falls is a slice of it, and the
        /// parts lists above are not used. Empty for the old way: separate parts from the lists.
        /// </summary>
        public List<string> designs = new List<string>();
        /// <summary>Shot Down: the aggressor's ship (ShipDesignDefs, one at random), sliced and falling among ours.</summary>
        public List<string> enemyDesigns = new List<string>();
        /// <summary>How many frames of the ship the main impact (the slice the colonists ride down in) takes.</summary>
        public IntRange mainFrames = new IntRange(1, 2);
        /// <summary>Chance the ship got its lifeboat away: it lands whole later, with up to twelve aboard.</summary>
        public float lifeboatChance = 0.1f;
        /// <summary>The chance salvagers come for the wreck, whatever brought it down.</summary>
        public float salvagerChance = 0.35f;
        /// <summary>After an outbreak: the chance marines answer the ship's distress call. No lifeboat gets away then.</summary>
        public float marineChance = 0.35f;
        /// <summary>Offer the ship and passenger choices on their own page before the colonists are chosen.</summary>
        public bool setupPage;
        /// <summary>The ship the player picked on that page ("" for any of <see cref="designs"/>).</summary>
        public string chosenShip = "";
        /// <summary>Who else was aboard: families, strangers, or a mix.</summary>
        public PassengerMode passengers = PassengerMode.Mixed;
        /// <summary>The passengers' xenotypes (Biotech): baseliners, any at random, or as usual.</summary>
        public XenotypeMode xenotypes = XenotypeMode.Usual;
        /// <summary>What sort of people a blueprint ship carried (our own ships say so themselves).</summary>
        public PassengerType passengerType = PassengerType.Auto;
        /// <summary>Why the ship came down (Random: one of the reasons, picked at the start).</summary>
        public CrashReason crashReason = CrashReason.PowerFailure;
        /// <summary>Shot Down: the attacker the player picked ("" for any of <see cref="enemyDesigns"/>).</summary>
        public string chosenEnemy = "";
        /// <summary>How full the ship was (0 empty .. 1 full), what its cargo was worth (multiples of the usual),
        /// and how hard it hit (0 intact .. 1 the hardest).</summary>
        public float fill = 1f;
        public FloatRange cargo = new FloatRange(1f, 1f);
        public float damage = 1f;
        /// <summary>The setup page's numbers: people aboard (-1 for as many as it holds), and cargo worth in silver
        /// (unset: as usual). Turned into <see cref="fill"/> and <see cref="cargo"/> for the ship that crashes.</summary>
        public int passengerCount = -1;
        public FloatRange cargoSilver = new FloatRange(0f, 0f);

        [Unsaved] ShipPlan otherPlan;
        /// <summary>How many frames each slice after the main impact takes: smaller means more, smaller pieces.</summary>
        public IntRange sliceFrames = new IntRange(1, 2);
        /// <summary>Broken hull fragments falling with each slice, on average (Shot Down: a ship blown apart).</summary>
        public float fragments = 0f;
        /// <summary>How hard it rains worthless burning, bursting, leaking scrap while the ship comes down (0 for none).</summary>
        public float scrapRate = 1f;

        [Unsaved] List<SliceSpec> pendingOurs;
        [Unsaved] ShipPlan plan;
        [Unsaved] SliceSpec mainSlice;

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
            Scribe_Collections.Look(ref designs, "designs", LookMode.Value);
            Scribe_Collections.Look(ref enemyDesigns, "enemyDesigns", LookMode.Value);
            Scribe_Values.Look(ref mainFrames, "mainFrames", new IntRange(1, 2));
            Scribe_Values.Look(ref lifeboatChance, "lifeboatChance", 0.1f);
            Scribe_Values.Look(ref salvagerChance, "salvagerChance", 0.35f);
            Scribe_Values.Look(ref marineChance, "marineChance", 0.35f);
            Scribe_Values.Look(ref setupPage, "setupPage", false);
            Scribe_Values.Look(ref chosenShip, "chosenShip", "");
            Scribe_Values.Look(ref passengers, "passengers", PassengerMode.Mixed);
            Scribe_Values.Look(ref xenotypes, "xenotypes", XenotypeMode.Usual);
            Scribe_Values.Look(ref passengerType, "passengerType", PassengerType.Auto);
            Scribe_Values.Look(ref crashReason, "crashReason", CrashReason.PowerFailure);
            Scribe_Values.Look(ref chosenEnemy, "chosenEnemy", "");
            Scribe_Values.Look(ref fill, "fill", 1f);
            Scribe_Values.Look(ref cargo, "cargo", new FloatRange(1f, 1f));
            Scribe_Values.Look(ref damage, "damage", 1f);
            Scribe_Values.Look(ref passengerCount, "passengerCount", -1);
            Scribe_Values.Look(ref cargoSilver, "cargoSilver", new FloatRange(0f, 0f));
            Scribe_Values.Look(ref sliceFrames, "sliceFrames", new IntRange(1, 2));
            Scribe_Values.Look(ref fragments, "fragments", 0f);
            Scribe_Values.Look(ref scrapRate, "scrapRate", 1f);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (designs == null) designs = new List<string>();
                if (enemyDesigns == null) enemyDesigns = new List<string>();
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
            plan = PickPlan(chosenShip.NullOrEmpty() ? designs : new List<string> { chosenShip });
            if (setupPage && plan != null)
            {
                // The page's numbers, as a share of what this ship holds.
                fill = passengerCount < 0 ? 1f : Mathf.Clamp01(passengerCount / (float)plan.Capacity());
                float usual = plan.CargoValue();
                cargo = cargoSilver.max > 0f ? new FloatRange(cargoSilver.min / usual, cargoSilver.max / usual) : new FloatRange(1f, 1f);
            }
            GameComponent_ShipWreck shipWreck = GameComponent_ShipWreck.Get();
            if (shipWreck != null)
                shipWreck.passengers = passengerType != PassengerType.Auto && !chosenShip.NullOrEmpty() && chosenShip.StartsWith("BTD:") ? passengerType   // a blueprint doesn't say who flew it
                    : plan != null && plan.design != null ? plan.design.passengers : PassengerType.Travellers;
            // Why it came down: Shot Down has its own story; otherwise as chosen, or one at random.
            CrashReason reason = enemyDesigns.Count > 0 ? CrashReason.PowerFailure
                : crashReason == CrashReason.Random || !CrashReasons.Available(crashReason) ? CrashReasons.Picks.RandomElement() : crashReason;
            otherPlan = null;
            if (reason == CrashReason.Collision && plan != null)
            {
                // The other ship: any of the designs but ours.
                List<string> others = new List<string>();
                foreach (ShipDesignDef d in DefDatabase<ShipDesignDef>.AllDefsListForReading)
                    if (!d.enemy && (plan.design == null || d != plan.design))
                        others.Add(d.defName);
                otherPlan = PickPlan(others);
            }
            if (shipWreck != null)
            {
                shipWreck.reason = reason;
                shipWreck.PickOutbreak();
                shipWreck.pilotFound = false;
            }
            // A temporal anomaly swapped everyone aboard, your colonists too, for people out of the 17th century.
            if (reason == CrashReason.TemporalAnomaly && Find.GameInitData != null && Find.GameInitData.startingAndOptionalPawns != null)
            {
                foreach (Pawn p in Find.GameInitData.startingAndOptionalPawns)
                    if (p != null && !p.Dead)
                        CrewMaker.Antiquate(p);
                PastKnowledge.TakeOver();
            }
            if (setupPage && enemyDesigns.Count == 0 && plan != null)
                CrashReasons.Announce(reason, plan.Label, otherPlan != null ? otherPlan.Label : null);
            pendingOurs = null;
            mainSlice = null;
            if (enemyParts.Count > 0 || (enemyDesigns.Count > 0 && plan != null))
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
                CrashLandingBridge.CrashStartingBlock(map, center, Mathf.RoundToInt(injury * CrashSettings.Damage), extraCrew);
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
            if (plan != null && pendingOurs == null)
                pendingOurs = plan.Rest(-1, -1, sliceFrames);
            List<IncidentDef> parts = plan != null ? BuildSlices() : BuildPartList();
            // Something got loose aboard: the ship's armory came away on its own, and falls early on.
            IncidentDef armory = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_ArmoryCrashIncident");
            if (armory != null && ModsConfig.AnomalyActive && CrashReasons.Current == CrashReason.AnomalyOutbreak)
                parts.Insert(Math.Min(Rand.RangeInclusive(0, 1), parts.Count), armory);
            if (parts.Count > 0)
                CrashLandingBridge.StartPartSequence(map, center, parts, crewArePlayers);
            // Scrap rains down for as long as the ship keeps falling: about as long as Crash Landing takes to drop
            // every part, an hour and a quarter each on average, and a while after.
            GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
            if (wreck != null)
                Salvagers.Schedule(wreck, map, Mathf.RoundToInt(2500f * 1.25f * parts.Count), salvagerChance);
            if (wreck != null && scrapRate > 0f)
                wreck.StartScrap(map, Mathf.RoundToInt(2500f * (1.25f * parts.Count + 3f)), scrapRate);
        }

        /// <summary>A later crash: how many pieces of each ship reach the ground here (0: this is the opening crash).</summary>
        [Unsaved] int laterPieces;

        void Trim(List<SliceSpec> slices)
        {
            if (laterPieces > 0 && slices.Count > laterPieces)
                slices.RemoveRange(laterPieces, slices.Count - laterPieces);
        }

        /// <summary>
        /// A ship that comes down later in the game (see <see cref="LaterCrash"/>), with nobody of the colony's
        /// aboard. False if there's no such ship to build.
        /// </summary>
        /// <param name="victim">The ship itself falls (not only the one that attacked it).</param>
        /// <param name="pieces">How many pieces of it; the rest came down somewhere else.</param>
        public bool FallLater(Map map, IntVec3 center, bool victim, bool battle, int pieces, bool hits)
        {
            GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
            if (wreck == null)
                return false;
            laterPieces = Math.Max(1, pieces);
            ShipKind kind = ShipStyle.RandomKind();
            ShipKind? outer = ShipStyle.Override;
            ShipStyle.Override = kind;
            try
            {
                plan = victim ? PickPlan(designs) : null;
                // Blueprint ships are gravships: none of them can fall as a Save Our Ship 2 wreck.
                if (victim && plan == null)
                {
                    designs = LaterCrash.Designs(false);
                    plan = PickPlan(designs);
                }
                if (plan == null && enemyDesigns.Count == 0)
                    return false;
                otherPlan = null;
                if (crashReason == CrashReason.Collision && plan != null)
                {
                    List<string> others = new List<string>();
                    foreach (ShipDesignDef d in DefDatabase<ShipDesignDef>.AllDefsListForReading)
                        if (!d.enemy && d != plan.design)
                            others.Add(d.defName);
                    otherPlan = PickPlan(others);
                }
                wreck.later = this;
                wreck.laterHits = hits;
                wreck.laterMap = map.uniqueID;
                wreck.passengers = plan != null && plan.design != null ? plan.design.passengers : PassengerType.Travellers;
                wreck.reason = crashReason;
                wreck.PickOutbreak();
                wreck.pilotFound = false;
                mainSlice = null;
                pendingOurs = plan != null ? plan.Rest(-1, -1, sliceFrames) : new List<SliceSpec>();
                pendingOurs.Shuffle();
                Trim(pendingOurs);
                if (battle)
                    GameComponent_CrashBattle.StartBattle(map, kind);
                else
                    GameComponent_CrashBattle.Over();
                List<IncidentDef> parts = BuildSlices();
                IncidentDef armory = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_ArmoryCrashIncident");
                if (armory != null && ModsConfig.AnomalyActive && crashReason == CrashReason.AnomalyOutbreak)
                    parts.Insert(Math.Min(Rand.RangeInclusive(0, 1), parts.Count), armory);
                if (parts.Count == 0)
                    return false;
                int falling = Mathf.RoundToInt(2500f * 1.25f * parts.Count);
                wreck.laterUntil = Find.TickManager.TicksGame + 2 * falling + 4 * GenDate.TicksPerDay;
                string label = wreck.shipLabel.NullOrEmpty() ? "ship" : wreck.shipLabel;
                string story = LaterCrash.Story(this, label, otherPlan != null ? otherPlan.Label : null, plan != null, battle, pieces > 20, hits);
                if (!CrashLandingBridge.StartPartSequence(map, center, parts, false, kind, "CLE_LaterLabel".Translate(label.CapitalizeFirst()), story))
                    return false;
                Salvagers.Schedule(wreck, map, falling, salvagerChance);
                if (scrapRate > 0f)
                    wreck.StartScrap(map, falling + 7500, scrapRate);
                return true;
            }
            finally
            {
                ShipStyle.Override = outer;
            }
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
            crew.injury = Mathf.RoundToInt(injury * CrashSettings.Damage);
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
            if (plan != null)
            {
                int first, last;
                SliceSpec slice;
                IntVec3 at;
                bool along;
                if (TryFindMainSlice(map, center, out at, out slice, out first, out last, out along))
                {
                    SectionSkyfaller ship = (SectionSkyfaller)SkyfallerMaker.MakeSkyfaller(DefDatabase<ThingDef>.GetNamed("CLE_MainImpactIncoming"));
                    ship.slice = slice;
                    mainSlice = slice;
                    ship.modules = new List<IncidentDef>(slice.modules);
                    ship.shipFaction = crewArePlayers ? Faction.OfPlayer : null;
                    ship.kind = ShipStyle.Current;
                    ship.carriesStart = true;
                    ship.injury = Mathf.RoundToInt(injury * CrashSettings.Damage);
                    ship.turned = along;
                    StartImpact.Load(ship, crew);
                    GenSpawn.Spawn(ship, at, map);
                    pendingOurs = plan.Rest(first, last, sliceFrames);
                    MapGenerator.PlayerStartSpot = at;
                    center = at;
                    return true;
                }
            }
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
                big.injury = Mathf.RoundToInt(injury * CrashSettings.Damage);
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
                faller.injury = Mathf.RoundToInt(injury * CrashSettings.Damage);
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

        static string DesignLabel(string name)
        {
            if (name == BlueprintShip.Token)
                return "CLE_DesignAnyBlueprint".Translate().ToString();
            if (name.StartsWith("BTD:"))
            {
                BlueprintShip b = BlueprintShip.Named(name.Substring(4));
                return b != null ? b.label : name.Substring(4);
            }
            ShipDesignDef d = ShipDesignDef.Named(name);
            return d != null ? d.label : "CLE_DesignAny".Translate().ToString();
        }

        /// <summary>One of these designs that can be built with the mods active, as this game's ship.</summary>
        static ShipPlan PickPlan(List<string> names)
        {
            List<ShipPlan> plans = new List<ShipPlan>();
            foreach (string name in names)
            {
                // [BTD] Gravship Blueprints' ships, when that mod is active (gravships: not in a Save Our Ship 2 game).
                if (name == BlueprintShip.Token || name.StartsWith("BTD:"))
                {
                    if (!BlueprintShip.Active || ShipStyle.SosActive)
                        continue;
                    foreach (BlueprintShip b in BlueprintShip.All)
                        if (name == BlueprintShip.Token || name == "BTD:" + b.id)
                            plans.Add(ShipPlan.Of(b));
                    continue;
                }
                ShipDesignDef d = ShipDesignDef.Named(name);
                if (d == null)
                    continue;
                ShipPlan p = d.MakePlan();
                if (p.frames.Count > 0)
                    plans.Add(p);
            }
            return plans.Count > 0 ? plans.RandomElement() : null;
        }

        /// <summary>
        /// The main impact: a slice of the ship around the colonists' bay, as many frames as the ground here takes.
        /// </summary>
        bool TryFindMainSlice(Map map, IntVec3 near, out IntVec3 at, out SliceSpec slice, out int first, out int last, out bool turned)
        {
            at = near;
            turned = false;
            for (int k = mainFrames.RandomInRange; k >= 1; k--)
            {
                slice = plan.Main(k, out first, out last);
                IntVec3 site;
                if (ModuleLanding.TryFindSectionSite(map, near, slice.Size(false), out site, out turned))
                {
                    at = site;
                    return true;
                }
            }
            slice = null;
            first = last = -1;
            return false;
        }

        /// <summary>
        /// The slices still to fall, queued in a random order with the aggressor's among them after the first few;
        /// one part of Crash Landing's sequence for each.
        /// </summary>
        List<IncidentDef> BuildSlices()
        {
            GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
            IncidentDef ourDef = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_ShipSliceIncident");
            IncidentDef enemyDef = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_EnemySliceIncident");
            List<IncidentDef> list = new List<IncidentDef>();
            if (wreck == null || ourDef == null)
                return list;
            List<SliceSpec> ours = new List<SliceSpec>(pendingOurs ?? new List<SliceSpec>());
            ours.Shuffle();
            wreck.stranded = 0;
            wreck.lockers = Rand.RangeInclusive(1, 2);
            wreck.boatPeople = -1;
            bool later = laterPieces > 0;
            // A later crash leaves what the player may still be looking into: the lost piece, the mad computer.
            if (!later)
            {
                wreck.missing = null;
                wreck.missingFound = false;
            }
            if (!later || wreck.reason == CrashReason.RogueAI)
            {
                wreck.aiFailTick = -1;
                wreck.aiDead = false;
                wreck.aiPlaced = false;
                wreck.aiMechs.Clear();
                wreck.aiSourceFound = false;
                wreck.aiAnswered = false;
                wreck.aiCulprit = null;
            }
            if (!later)
                HideOne(wreck, ours);
            wreck.ours = ours;
            wreck.shipLabel = plan != null ? plan.Label : null;
            foreach (SliceSpec s in ours)
                list.Add(ourDef);
            IncidentDef lifeboat = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_LifeboatIncident");
            // Something got loose aboard: marines may answer the distress call, in place of a lifeboat.
            IncidentDef marines = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_MarinesIncident");
            bool rescue = marines != null && ModsConfig.AnomalyActive && wreck.reason == CrashReason.AnomalyOutbreak && Rand.Chance(marineChance);
            bool boat = !rescue && lifeboat != null && Rand.Chance(lifeboatChance);
            // The number of people chosen on the setup page, exactly: so many in the lifeboat, the rest in the pieces.
            if (setupPage && plan != null)
            {
                int cap = plan.Capacity();
                int inBoat = CrewManifest.Assign(passengerCount < 0 ? cap : Math.Min(passengerCount, cap), mainSlice, ours, boat);
                if (boat)
                    wreck.boatPeople = inBoat;
            }
            if (boat)
                list.Insert(Rand.RangeInclusive(Math.Min(1, list.Count), list.Count), lifeboat);
            if (rescue)
                list.Insert(Rand.RangeInclusive((list.Count + 1) / 2, list.Count), marines);   // once there's something to fight
            ShipPlan enemyPlan = PickPlan(chosenEnemy.NullOrEmpty() ? enemyDesigns : new List<string> { chosenEnemy });
            // After a collision, the other ship's pieces come down too: wrecked, not hostile, with their own people.
            IncidentDef otherDef = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_OtherSliceIncident");
            wreck.other = otherPlan != null ? otherPlan.Rest(-1, -1, sliceFrames) : new List<SliceSpec>();
            wreck.other.Shuffle();
            Trim(wreck.other);
            PassengerType otherPeople = otherPlan != null && otherPlan.design != null ? otherPlan.design.passengers : PassengerType.Travellers;
            foreach (SliceSpec s in wreck.other)
                s.passengers = (int)otherPeople;
            if (otherDef != null)
                foreach (SliceSpec s in wreck.other)
                    list.Insert(Rand.RangeInclusive(Math.Min(1, list.Count), list.Count), otherDef);
            wreck.enemy = enemyPlan != null ? enemyPlan.Rest(-1, -1, sliceFrames) : new List<SliceSpec>();
            wreck.enemy.Shuffle();
            Trim(wreck.enemy);
            if (plan == null && enemyPlan != null)
                wreck.shipLabel = enemyPlan.Label;
            if (enemyDef != null)
                foreach (SliceSpec s in wreck.enemy)
                    list.Insert(Rand.RangeInclusive(Math.Min(2, list.Count), list.Count), enemyDef);
            // A ship blown apart: broken stretches of hull among the slices.
            IncidentDef fragment = DefDatabase<IncidentDef>.GetNamedSilentFail("CLE_HullFragmentCrashIncident");
            if (fragment != null && fragments > 0f)
            {
                int pieces = list.Count;
                int extra = 0;
                for (int i = 0; i < pieces; i++)
                    extra += Mathf.FloorToInt(fragments) + (Rand.Chance(fragments - Mathf.Floor(fragments)) ? 1 : 0);
                for (int i = 0; i < extra; i++)
                    list.Insert(Rand.RangeInclusive(Math.Min(1, list.Count), list.Count), fragment);
            }
            return list;
        }

        /// <summary>
        /// One piece of the ship broke away early and came down somewhere else; the flight recorder, in the bridge's
        /// wreck if there is one, says where. Only if enough of the ship is left to fall here.
        /// </summary>
        void HideOne(GameComponent_ShipWreck wreck, List<SliceSpec> ours)
        {
            if (ours.Count < 4)
                return;
            SliceSpec holder = mainSlice != null && CrewManifest.HasBridge(mainSlice) ? mainSlice : ours.Find(CrewManifest.HasBridge);
            if (holder == null)
                holder = mainSlice ?? ours[0];
            List<SliceSpec> others = ours.FindAll(delegate (SliceSpec s) { return s != holder && !s.Empty; });
            if (others.Count == 0)
                return;
            // Something worth the trip: the best stocked of them.
            SliceSpec best = null;
            float bestValue = -1f;
            foreach (SliceSpec s in others)
            {
                float v = Rand.Value * 200f;
                foreach (IncidentDef m in s.modules)
                    v += ShipPlan.CargoOf(m);
                if (!s.blueprint.NullOrEmpty())
                    v += BlueprintShip.Named(s.blueprint) != null ? BlueprintShip.Named(s.blueprint).CellsIn(s) * 3f : 0f;
                if (v > bestValue)
                {
                    bestValue = v;
                    best = s;
                }
            }
            holder.recorder = true;
            ours.Remove(best);
            CrewManifest.Empty(best);
            wreck.missing = best;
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
                GravshipWreck.Wreck(map, Mathf.RoundToInt(injury * CrashSettings.Damage));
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

        public override IEnumerable<Page> GetConfigPages()
        {
            if (setupPage)
                yield return new Page_ShipSetup(this);
        }

        /// <summary>This game's crash-landing settings (passengers, xenotypes), if it has any.</summary>
        public static ScenPart_CrashLanding Current
        {
            get
            {
                // A ship that crashed later in the game has settings of its own.
                GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
                if (w != null && w.later != null)
                    return w.later;
                if (Find.Scenario == null)
                    return null;
                foreach (ScenPart p in Find.Scenario.AllParts)
                {
                    ScenPart_CrashLanding c = p as ScenPart_CrashLanding;
                    if (c != null)
                        return c;
                }
                return null;
            }
        }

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
            string text = how + " ";
            if (designs.Count > 0)
            {
                string d = designs.Count == 1 ? DesignLabel(designs[0]) : "CLE_DesignAny".Translate().ToString();
                text += "CLE_SummaryDesign".Translate(d);
            }
            else
            {
                text += "CLE_SummaryParts".Translate(fixedCount, randomParts.min, randomParts.max);
            }
            if (followUpAttack)
                text += " " + "CLE_SummaryAttack".Translate(attackDelayDays.min, attackDelayDays.max);
            if (ShipStyle.SosAvailable && arrival != CrashArrival.Gravship)
                text += " " + ("CLE_SummaryShipKind_" + shipKind).Translate();
            return text;
        }

        public override void DoEditInterface(Listing_ScenEdit listing)
        {
            List<IncidentDef> known = CrashLandingBridge.KnownParts();
            float rows = 15 + known.Count + 1 + (ModsConfig.AnomalyActive ? 1 : 0);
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
            string designLabel = designs.Count == 0 ? "CLE_DesignNone".Translate().ToString()
                : designs.Count == 1 ? DesignLabel(designs[0]).CapitalizeFirst()
                : "CLE_DesignAny".Translate().ToString();
            if (Widgets.ButtonText(Row(), "CLE_EditDesign".Translate(designLabel)))
            {
                List<FloatMenuOption> options = new List<FloatMenuOption>();
                List<string> all = new List<string>();
                foreach (ShipDesignDef d in DefDatabase<ShipDesignDef>.AllDefsListForReading)
                    if (!d.enemy)
                        all.Add(d.defName);
                if (BlueprintShip.Active)
                    all.Add(BlueprintShip.Token);
                options.Add(new FloatMenuOption("CLE_DesignAny".Translate(), delegate { designs = new List<string>(all); }));
                foreach (string name in all)
                {
                    string local = name;
                    if (name == BlueprintShip.Token)
                        continue;
                    options.Add(new FloatMenuOption(ShipDesignDef.Named(name).LabelCap, delegate { designs = new List<string> { local }; }));
                }
                if (BlueprintShip.Active)
                {
                    options.Add(new FloatMenuOption("CLE_DesignAnyBlueprint".Translate(), delegate { designs = new List<string> { BlueprintShip.Token }; }));
                    foreach (BlueprintShip b in BlueprintShip.All)
                    {
                        string local = "BTD:" + b.id;
                        options.Add(new FloatMenuOption("CLE_DesignBlueprint".Translate(b.label), delegate { designs = new List<string> { local }; }));
                    }
                }
                options.Add(new FloatMenuOption("CLE_DesignNone".Translate(), delegate { designs = new List<string>(); }));
                Find.WindowStack.Add(new FloatMenu(options));
            }
            int scrap = Mathf.RoundToInt(scrapRate * 100f);
            Stepper(Row(), "CLE_EditScrap".Translate(scrap), ref scrap, 25, 0, 300);
            scrapRate = scrap / 100f;
            int frag = Mathf.RoundToInt(fragments * 100f);
            Stepper(Row(), "CLE_EditFragments".Translate(frag), ref frag, 50, 0, 400);
            fragments = frag / 100f;
            int boat = Mathf.RoundToInt(lifeboatChance * 100f);
            Stepper(Row(), "CLE_EditLifeboat".Translate(boat), ref boat, 25, 0, 100);
            lifeboatChance = boat / 100f;
            int salvage = Mathf.RoundToInt(salvagerChance * 100f);
            Stepper(Row(), "CLE_EditSalvagers".Translate(salvage), ref salvage, 5, 0, 100);
            salvagerChance = salvage / 100f;
            if (ModsConfig.AnomalyActive)
            {
                int squad = Mathf.RoundToInt(marineChance * 100f);
                Stepper(Row(), "CLE_EditMarines".Translate(squad), ref squad, 5, 0, 100);
                marineChance = squad / 100f;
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
