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
    /// Crash Landing's part sequencer picks where each part lands from cells a quarter of the map away from every
    /// edge. On a map where all of that is mountain it finds nothing and leaves the target at the map's corner,
    /// usually under rock, where falling parts (people in cryptosleep blocks included) vanish against the roof.
    /// This replaces only that choice: parts aim for open ground near the crash site first, then anywhere open
    /// on the map, and wait for the next tick if the map truly has nowhere to put them.
    /// </summary>
    public static class CrashSequenceTargeting
    {
        const string Tag = "[Crash Landing Expansion] ";
        static FieldInfo timeDelay, partCounter, incidents, destroyIt, disableRain, shipFaction, coefficient;

        public static void Apply(Harmony harmony)
        {
            Type ticker = AccessTools.TypeByName("CrashLanding.Ticker_MTcounter");
            MethodInfo doSpawn = ticker != null ? AccessTools.Method(ticker, "DoSpawn") : null;
            if (doSpawn == null)
                return;
            timeDelay = AccessTools.Field(ticker, "timeDelay");
            partCounter = AccessTools.Field(ticker, "partCounter");
            incidents = AccessTools.Field(ticker, "randomizedIncidents");
            destroyIt = AccessTools.Field(ticker, "destroyIt");
            disableRain = AccessTools.Field(ticker, "disableRain");
            shipFaction = AccessTools.Field(ticker, "shipFaction");
            coefficient = AccessTools.Field(ticker, "timeDelayCoefficient");
            if (timeDelay == null || partCounter == null || incidents == null || destroyIt == null)
            {
                Log.Warning(Tag + "Crash Landing's part sequencer has changed; leaving its landing spots alone.");
                return;
            }
            harmony.Patch(doSpawn, new HarmonyMethod(typeof(CrashSequenceTargeting), "Prefix"));
        }

        static bool Fits(IntVec3 x, Map map)
        {
            foreach (IntVec3 c in GenAdj.OccupiedRect(x, Rot4.North, new IntVec2(3, 3)))
            {
                if (!c.InBounds(map) || c.Fogged(map) || !c.Standable(map) || LaterCrash.Spared(map, c))
                    return false;
                RoofDef roof = c.GetRoof(map);
                if (roof != null && roof.isThickRoof)
                    return false;
                List<Thing> things = c.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                    if (things[i].def.preventSkyfallersLandingOn)
                        return false;
            }
            return true;
        }

        static bool TryFindTarget(Thing ticker, out IntVec3 cell)
        {
            Map map = ticker.Map;
            Predicate<IntVec3> ok = delegate (IntVec3 c) { return Fits(c, map); };
            // Vanilla spreads them over the middle of the map, as Crash Landing does.
            if (CrashLandingExpansionMod.Deluxe && CellFinder.TryFindRandomCellNear(ticker.Position, map, 45, ok, out cell))
                return true;
            if (CellFinderLoose.TryFindRandomNotEdgeCellWith(map.Size.x / 4, ok, map, out cell))
                return true;
            if (CellFinderLoose.TryFindRandomNotEdgeCellWith(8, ok, map, out cell))
                return true;
            return CellFinderLoose.TryGetRandomCellWith(ok, map, 5000, out cell);
        }

        static float RainDelayDays()
        {
            Type settings = AccessTools.TypeByName("CrashLanding.CLSettings");
            FieldInfo f = settings != null ? AccessTools.Field(settings, "rainTimeDelay") : null;
            return f != null ? (float)f.GetValue(null) : 2f;
        }

        static int NextDelay()
        {
            OriginalFixes.FreshSettings();
            float k = coefficient != null ? (float)coefficient.GetValue(null) : 1f;
            return Mathf.RoundToInt(Rand.Range(0.5f, 1f) * 2500f * k * 1.5f);
        }

        // Same as Crash Landing's DoSpawn, with the landing spot chosen above.
        static bool Prefix(Thing __instance, int tickAmt)
        {
            try
            {
                Map map = __instance.Map;
                if (map == null)
                    return true;
                int delay = (int)timeDelay.GetValue(__instance) - tickAmt;
                timeDelay.SetValue(__instance, delay);
                if (delay > 0)
                    return false;
                if ((bool)destroyIt.GetValue(__instance))
                {
                    __instance.Destroy();   // the sequence is over and the rain hold has run out
                    return false;
                }
                List<IncidentDef> parts = (List<IncidentDef>)incidents.GetValue(__instance);
                int counter = (int)partCounter.GetValue(__instance);
                if (parts != null && counter < parts.Count)
                {
                    IntVec3 target;
                    if (!TryFindTarget(__instance, out target))
                    {
                        timeDelay.SetValue(__instance, 250);   // nowhere open right now; try again shortly
                        return false;
                    }
                    IncidentParms parms = new IncidentParms();
                    parms.faction = shipFaction != null ? (Faction)shipFaction.GetValue(__instance) : null;
                    parms.podOpenDelay = __instance.Position.x;
                    parms.target = map;
                    parms.spawnCenter = target;
                    ShipStyle.Override = ShipStyle.ForSequence(__instance);
                    try
                    {
                        OriginalFixes.FreshPart(parts[counter]);
                        parts[counter].Worker.TryExecute(parms);
                    }
                    finally
                    {
                        ShipStyle.Override = null;
                    }
                    partCounter.SetValue(__instance, counter + 1);
                    timeDelay.SetValue(__instance, NextDelay());
                }
                else
                {
                    destroyIt.SetValue(__instance, true);
                    GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
                    if (wreck != null && wreck.StartStrays(map))
                        Find.LetterStack.ReceiveLetter("CLE_CrashOverLabel".Translate(), "CLE_CrashOverText".Translate(wreck.shipLabel.NullOrEmpty() ? "ship" : wreck.shipLabel), LetterDefOf.NeutralEvent);
                    else
                        Find.LetterStack.ReceiveLetter("LetterLabelMain_BigShipCrash_Ends".Translate(), "Main_BigShipCrash_Ends".Translate(), LetterDefOf.NeutralEvent);
                    timeDelay.SetValue(__instance, Mathf.RoundToInt(2500f * RainDelayDays()));
                }
                if (disableRain != null && (bool)disableRain.GetValue(__instance))
                    map.weatherDecider.DisableRainFor((int)timeDelay.GetValue(__instance) + 2500);
                return false;
            }
            catch (Exception e)
            {
                Log.ErrorOnce(Tag + "Crash part targeting failed, using Crash Landing's own: " + e, 0x3c1e7a);
                return true;
            }
        }
    }
}
