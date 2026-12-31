using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Faults in Crash Landing itself, put right whichever way this mod is run. (Its bullet patch, its landing spots
    /// and its claimable timers are dealt with in CrashLandingExpansion, CrashSequenceTargeting and the XML patches.)
    /// Each stands alone: if Crash Landing changes, the one that no longer fits logs a warning and the rest go on.
    /// </summary>
    public static class OriginalFixes
    {
        const string Tag = "[Crash Landing Expansion] ";
        static Type settings;
        static FieldInfo delayCoefficient, reactorCounter, reactorShielding;
        static List<ResearchProjectTagDef> tribeResearch, tribeTechprints;
        static FactionDef tribe;
        static bool prisonBlock;

        /// <summary>
        /// Vanilla Gravship Expanded - Chapter 2: selecting an escape pod that is empty and nobody's is an error, because it
        /// asks who is inside without checking that anybody is. Wrecked gravships leave just such pods lying about.
        /// </summary>
        static void EmptyEscapePods(Harmony harmony)
        {
            try
            {
                Type pod = AccessTools.TypeByName("VanillaGravshipExpanded2.CompEscapePod");
                MethodInfo claim = pod != null ? AccessTools.DeclaredMethod(pod, "CompPreventClaimingBy") : null;
                if (claim != null)
                    harmony.Patch(claim, prefix: new HarmonyMethod(typeof(OriginalFixes), "EmptyPodCanBeClaimed"));
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "Couldn't guard the empty escape pods: " + e.GetType().Name + ": " + e.Message);
            }
        }

        static bool EmptyPodCanBeClaimed(object __instance, ref bool __result)
        {
            IThingHolder pod = __instance as IThingHolder;
            ThingOwner held = pod != null ? pod.GetDirectlyHeldThings() : null;
            if (held == null || held.Count > 0)
                return true;
            __result = false;
            return false;
        }

        public static void Apply(Harmony harmony)
        {
            settings = AccessTools.TypeByName("CrashLanding.CLSettings");
            Type ticker = AccessTools.TypeByName("CrashLanding.Ticker_MTcounter");
            delayCoefficient = ticker != null ? AccessTools.Field(ticker, "timeDelayCoefficient") : null;

            EmptyEscapePods(harmony);
            // Settings read once when the game loads, and never again.
            Patch(harmony, "ScenPart_PlayerPawnsArriveMethodCrash", "GenerateIntoMap", "FreshSettings", null, null);
            Patch(harmony, "IncidentWorker_Main_BigShipCrash", "TryExecuteWorker", "FreshSettings", null, null);
            Patch(harmony, "IncidentWorker_EventRandomShipCrash", "TryExecuteWorker", "FreshSettings", null, null);
            // Ships that fall out of the sky onto a map that is already in space.
            Patch(harmony, "IncidentWorker_EventRandomShipCrash", "CanFireNowSub", null, "NotInSpace", null);
            // "Your tribals know nothing" wipes the tribe's starting research for every later game until a restart.
            Patch(harmony, "Utility", "MakeTribalsStupid", "RememberTribe", null, null);
            // No faction of the wanted sort in the game: an error, and no people in the wreck.
            Patch(harmony, "Utility", "GetRandomFaction", null, "SomeFaction", null);
            // Escaped prisoners go by the name of pirates; Crash Landing has a prisoner kind it never uses.
            Patch(harmony, "IncidentWorker_PrisonBlockCrash", "TryExecuteWorker", "PrisonersNext", null, "PrisonersDone");
            Patch(harmony, "Utility", "GeneratePassengerPawn", null, "NamePrisoner", null);
            // The hit that destroys an engine can set off its fuel, on a map the engine is no longer on.
            Patch(harmony, "Building_CrashedShipEngine", "PostApplyDamage", "StillThere", null, null);
            if (!CrashLandingExpansionMod.Pollution)
            {
                Type reactor = AccessTools.TypeByName("CrashLanding.Building_CrashedShipReactor");
                reactorCounter = reactor != null ? AccessTools.Field(reactor, "counter") : null;
                reactorShielding = reactor != null ? AccessTools.Field(reactor, "radiationShielding") : null;
                // Something destroyed midway through a radiation pulse cuts it short and starts it over next tick.
                if (reactorCounter != null && reactorShielding != null)
                    Patch(harmony, "Building_CrashedShipReactor", "DoTickerWork", null, "OnePulse", null);
                Patch(harmony, "Building_CrashedShipReactor", "GetInspectStringLowPriority", null, "OwnLine", null);
            }
        }

        static void Patch(Harmony harmony, string type, string method, string prefix, string postfix, string finalizer)
        {
            try
            {
                Type t = AccessTools.TypeByName("CrashLanding." + type);
                MethodInfo m = t != null ? AccessTools.DeclaredMethod(t, method) : null;
                if (m == null)
                {
                    Log.Warning(Tag + "Crash Landing's " + type + "." + method + " wasn't found; one of its fixes is skipped.");
                    return;
                }
                harmony.Patch(m, Mine(prefix), Mine(postfix), null, Mine(finalizer));
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "Couldn't fix Crash Landing's " + type + "." + method + ": " + e.GetType().Name + ": " + e.Message);
            }
        }

        static HarmonyMethod Mine(string name)
        {
            return name == null ? null : new HarmonyMethod(typeof(OriginalFixes), name);
        }

        static object Setting(string name)
        {
            FieldInfo f = settings != null ? AccessTools.Field(settings, name) : null;
            return f != null ? f.GetValue(null) : null;
        }

        static void Set(object on, string field, object value)
        {
            FieldInfo f = on != null && value != null ? AccessTools.Field(on.GetType(), field) : null;
            if (f != null)
                f.SetValue(on, value);
        }

        public static void FreshSettings()
        {
            object delay = Setting("partsTimeDelayMultiplier");
            if (delayCoefficient != null && delay != null)
                delayCoefficient.SetValue(null, delay);
            IncidentDef start = DefDatabase<IncidentDef>.GetNamedSilentFail(CrashLandingBridge.StartingBlock);
            if (start != null)
            {
                Set(start.Worker, "colonistCount", Setting("colonistPerBlockCount"));
                Set(start.Worker, "fillColonists", Setting("fillStartColonistsBlock"));
            }
        }

        /// <summary>The same for a part about to fall: how many people are in a cryptosleep or prison block.</summary>
        public static void FreshPart(IncidentDef part)
        {
            if (part.workerClass != null && part.workerClass.Namespace == "CrashLanding" && part.defName != CrashLandingBridge.StartingBlock)
                Set(part.Worker, "colonistCount", Setting("colonistPerBlockCount"));
        }

        public static void NotInSpace(IncidentParms parms, ref bool __result)
        {
            Map map = parms != null ? parms.target as Map : null;
            if (map != null && map.Biome != null && map.Biome.inVacuum)
                __result = false;
        }

        public static void RememberTribe()
        {
            if (tribe != null)
                return;
            tribe = DefDatabase<FactionDef>.GetNamedSilentFail("PlayerTribe");
            if (tribe == null)
                return;
            tribeResearch = tribe.startingResearchTags != null ? new List<ResearchProjectTagDef>(tribe.startingResearchTags) : null;
            tribeTechprints = tribe.startingTechprintsResearchTags != null ? new List<ResearchProjectTagDef>(tribe.startingTechprintsResearchTags) : null;
        }

        /// <summary>The new game has its research by now: give the tribe back what it starts other games with.</summary>
        public static void RestoreTribe()
        {
            if (tribe == null)
                return;
            tribe.startingResearchTags = tribeResearch;
            tribe.startingTechprintsResearchTags = tribeTechprints;
            tribe = null;
        }

        public static void SomeFaction(ref Faction __result, bool enemiesOnly)
        {
            if (__result != null)
                return;
            __result = enemiesOnly ? Faction.OfAncientsHostile : Faction.OfAncients;
            if (__result == null)
                __result = Find.FactionManager.RandomEnemyFaction(false, false, true, TechLevel.Undefined);
        }

        public static void PrisonersNext()
        {
            prisonBlock = true;
        }

        public static void PrisonersDone()
        {
            prisonBlock = false;
        }

        public static void NamePrisoner(Pawn __result)
        {
            if (!prisonBlock || __result == null)
                return;
            PawnKindDef prisoner = DefDatabase<PawnKindDef>.GetNamedSilentFail("CrashLand_Prisoner");
            if (prisoner != null)
                __result.kindDef = prisoner;
        }

        public static bool StillThere(Thing __instance)
        {
            return __instance.Spawned;
        }

        public static void OnePulse(object __instance)
        {
            int counter = (int)reactorCounter.GetValue(__instance);
            float shielding = (float)reactorShielding.GetValue(__instance);
            if (counter >= 300f * (1f + shielding / 25f))
                reactorCounter.SetValue(__instance, 0);
        }

        public static void OwnLine(ref string __result)
        {
            int i = __result != null ? __result.IndexOf("Radiation shielding:", StringComparison.Ordinal) : -1;
            if (i > 0 && __result[i - 1] != '\n')
                __result = __result.Insert(i, "\n");
        }
    }
}
