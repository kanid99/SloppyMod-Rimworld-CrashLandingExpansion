using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Reaches into Crash Landing by name, so this mod builds without its assembly: its settings, the starting
    /// cryptosleep block crash, and the "MT counter" that drops a list of crash parts one after another.
    /// </summary>
    public static class CrashLandingBridge
    {
        public const string SimplePart = "SimpleShipPartCrashIncident";
        public const string StartingBlock = "CryptoSleepBlockCrashIncident_Starting";
        const string Tag = "[Crash Landing Expansion] ";

        static Type settings, utility, ticker;

        static void Init()
        {
            if (settings != null)
                return;
            settings = AccessTools.TypeByName("CrashLanding.CLSettings");
            utility = AccessTools.TypeByName("CrashLanding.Utility");
            ticker = AccessTools.TypeByName("CrashLanding.Ticker_MTcounter");
        }

        static object GetStatic(Type type, string field)
        {
            FieldInfo f = type != null ? AccessTools.Field(type, field) : null;
            return f != null ? f.GetValue(null) : null;
        }

        static void SetStatic(Type type, string field, object value)
        {
            FieldInfo f = type != null ? AccessTools.Field(type, field) : null;
            if (f != null)
                f.SetValue(null, value);
        }

        static void SetField(object obj, string field, object value)
        {
            FieldInfo f = obj != null ? AccessTools.Field(obj.GetType(), field) : null;
            if (f != null)
                f.SetValue(obj, value);
        }

        public static bool SettingBool(string field, bool fallback)
        {
            Init();
            object v = GetStatic(settings, field);
            return v is bool ? (bool)v : fallback;
        }

        /// <summary>Crash Landing's "your tribals know nothing" start, for tribal player factions.</summary>
        public static void MakeTribalsStupidIfTribe(Map map)
        {
            Init();
            if (map.ParentFaction != Faction.OfPlayer || Faction.OfPlayer.def.defName != "PlayerTribe" || utility == null)
                return;
            MethodInfo m = AccessTools.Method(utility, "MakeTribalsStupid");
            if (m != null)
                m.Invoke(null, null);
        }

        /// <summary>
        /// Crashes the starting colonists down in one cryptosleep block, as Crash Landing's hard start does, with
        /// this scenario's injury level and extra crew instead of Crash Landing's global settings.
        /// </summary>
        public static void CrashStartingBlock(Map map, IntVec3 center, int injury, int extraCrew)
        {
            Init();
            IncidentDef def = DefDatabase<IncidentDef>.GetNamedSilentFail(StartingBlock);
            if (def == null)
            {
                Log.Error(Tag + "Crash Landing's starting cryptosleep block crash wasn't found.");
                return;
            }
            IncidentWorker worker = def.Worker;
            int pawns = Find.GameInitData != null ? Find.GameInitData.startingAndOptionalPawns.Count : 0;
            SetField(worker, "colonistCount", pawns + Math.Max(0, extraCrew));
            SetField(worker, "fillColonists", extraCrew > 0);
            object oldInjury = GetStatic(settings, "crashlandedPawnsDamage");
            SetStatic(settings, "crashlandedPawnsDamage", injury);
            try
            {
                IncidentParms parms = new IncidentParms();
                parms.target = map;
                parms.spawnCenter = center;
                parms.podOpenDelay = CellFinderLoose.RandomCellWith(delegate (IntVec3 c) { return c.Standable(map); }, map).x;
                worker.TryExecute(parms);
            }
            finally
            {
                if (oldInjury != null)
                    SetStatic(settings, "crashlandedPawnsDamage", oldInjury);
            }
        }

        /// <summary>
        /// Drops the given crash parts one after another around the map, through Crash Landing's own part sequencer,
        /// each followed by a simple hull fragment as Crash Landing does.
        /// </summary>
        public static bool StartPartSequence(Map map, IntVec3 center, List<IncidentDef> parts)
        {
            return StartPartSequence(map, center, parts, false);
        }

        /// <param name="crewArePlayers">Everyone aboard was the colony's: survivors are colonists already.</param>
        public static bool StartPartSequence(Map map, IntVec3 center, List<IncidentDef> parts, bool crewArePlayers, ShipKind kind = ShipKind.Random, string label = null, string text = null)
        {
            Init();
            ThingDef counterDef = DefDatabase<ThingDef>.GetNamedSilentFail("CrashLanding_MTcounter");
            if (counterDef == null || ticker == null)
            {
                Log.Error(Tag + "Crash Landing's crash sequencer wasn't found; no crash parts will fall.");
                return false;
            }
            SetStatic(utility, "totalSpawnedPrice", 0f);
            if (!center.InBounds(map))
                center = CellFinderLoose.RandomCellWith(delegate (IntVec3 c) { return c.Standable(map); }, map);
            Thing counter = ThingMaker.MakeThing(counterDef);
            GenSpawn.Spawn(counter, center, map);
            ShipStyle.RegisterSequence(counter, kind != ShipKind.Random ? kind : ShipStyle.Decide(ShipKind.Random));   // the starting crash's own ship
            SetField(counter, "randomizedIncidents", parts);
            SetField(counter, "disableRain", SettingBool("disableRain", true) && GenDate.DaysPassed <= 2);
            SetField(counter, "shipFaction", crewArePlayers || SettingBool("allPawnsBelongToOneFaction", false) ? Faction.OfPlayer : null);
            Find.LetterStack.ReceiveLetter(label ?? "LetterLabelMain_BigShipCrash".Translate().ToString(), text ?? "Main_BigShipCrash".Translate().ToString(), LetterDefOf.ThreatBig, label != null ? new LookTargets(new TargetInfo(center, map)) : null);
            return true;
        }

        /// <summary>The crash parts Crash Landing (and this mod) define: every IncidentDef run by a Crash Landing crash worker.</summary>
        public static List<IncidentDef> KnownParts()
        {
            List<IncidentDef> list = new List<IncidentDef>();
            foreach (IncidentDef def in DefDatabase<IncidentDef>.AllDefsListForReading)
            {
                if (def.workerClass == null || def.defName == StartingBlock || def.defName == SimplePart)
                    continue;
                string ns = def.workerClass.Namespace;
                bool crashPart = def.defName.EndsWith("CrashIncident", StringComparison.Ordinal) || def.defName == "ShipAICoreIncident";
                if ((ns == "CrashLanding" || ns == "CrashLandingExpansion") && crashPart)
                    list.Add(def);
            }
            list.SortBy(delegate (IncidentDef d) { return PartLabel(d); });
            return list;
        }

        public static string PartLabel(IncidentDef def)
        {
            string label = def.label ?? def.defName;
            int i = label.IndexOf(" (", StringComparison.Ordinal);
            if (i > 0)
                label = label.Substring(0, i);
            label = label.Replace(" container crash", "").Replace(" crash", "").Replace("endine", "engine");
            return label.CapitalizeFirst();
        }
    }
}
