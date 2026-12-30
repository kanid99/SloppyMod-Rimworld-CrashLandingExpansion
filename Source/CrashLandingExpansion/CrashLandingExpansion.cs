using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Patches Crash Landing (by name and reflection, so this mod doesn't need its assembly to build):
    ///
    /// - Always: removes Crash Landing's prefix on Bullet.Impact, which skipped the impact of every bullet in the
    ///   game fired without a launcher (traps, events, other mods). Crash Landing's own debris projectiles replace
    ///   Impact entirely and never reached it.
    /// - With Biotech, unless the mod options say otherwise: switches off the crashed reactor's radiation (its tick work, the shielding gizmo, the
    ///   40-cell danger ring and the shielding line in its inspect pane). The reactor's pollution and toxic gas come
    ///   from comps added in Patches/CrashLandingExpansion.xml.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class CrashLandingExpansion
    {
        const string Tag = "[Crash Landing Expansion] ";
        const string CrashLandingHarmonyId = "GwinnBleidd.Crashlanding";

        static Type fixShieldingCommand;

        static CrashLandingExpansion()
        {
            Harmony harmony = new Harmony("sloppymod.crashlandingexpansion");
            RemoveBulletPatch(harmony);
            CrashSequenceTargeting.Apply(harmony);
            OriginalFixes.Apply(harmony);
            LaterCrash.Apply(harmony);
            BurntOut.Apply(harmony);
            if (CrashLandingExpansionMod.Pollution)
                ReplaceRadiation(harmony);
            else
                Log.Message(Tag + "The crashed reactor keeps Crash Landing's own radiation.");
            Log.Message(Tag + "Running as " + (CrashLandingExpansionMod.Deluxe ? "Crash Landing DELUXE." : "Vanilla Crash Landing, with fixes."));
        }

        static void RemoveBulletPatch(Harmony harmony)
        {
            try
            {
                MethodInfo impact = AccessTools.Method(typeof(Bullet), "Impact");
                Patches patches = impact != null ? Harmony.GetPatchInfo(impact) : null;
                bool found = false;
                if (patches != null)
                {
                    foreach (Patch p in patches.Prefixes)
                    {
                        if (p.owner == CrashLandingHarmonyId)
                            found = true;
                    }
                }
                if (!found)
                    return;
                harmony.Unpatch(impact, HarmonyPatchType.Prefix, CrashLandingHarmonyId);
                Log.Message(Tag + "Removed Crash Landing's bullet patch: bullets fired without a shooter (traps, events, other mods) hit again.");
            }
            catch (Exception e) { Log.Warning(Tag + "Couldn't remove Crash Landing's bullet patch: " + e.GetType().Name + ": " + e.Message); }
        }

        static void ReplaceRadiation(Harmony harmony)
        {
            try
            {
                Type reactor = AccessTools.TypeByName("CrashLanding.Building_CrashedShipReactor");
                if (reactor == null)
                {
                    Log.Warning(Tag + "Crash Landing's reactor class wasn't found; its radiation is left as it is.");
                    return;
                }
                fixShieldingCommand = AccessTools.TypeByName("CrashLanding.FixRadiationShieldingCommand");
                MethodInfo tickWork = AccessTools.Method(reactor, "DoTickerWork");
                MethodInfo gizmos = AccessTools.Method(reactor, "GetGizmos");
                MethodInfo overlays = AccessTools.Method(reactor, "DrawExtraSelectionOverlays");
                MethodInfo inspect = AccessTools.Method(reactor, "GetInspectStringLowPriority");
                if (tickWork == null)
                {
                    Log.Warning(Tag + "Crash Landing's reactor code has changed; its radiation is left as it is.");
                    return;
                }
                harmony.Patch(tickWork, prefix: new HarmonyMethod(typeof(CrashLandingExpansion), nameof(SkipRadiation)));
                if (gizmos != null)
                    harmony.Patch(gizmos, postfix: new HarmonyMethod(typeof(CrashLandingExpansion), nameof(DropRadiationGizmos)));
                if (overlays != null)
                    harmony.Patch(overlays, prefix: new HarmonyMethod(typeof(CrashLandingExpansion), nameof(SkipRadiationRing)));
                if (inspect != null)
                    harmony.Patch(inspect, postfix: new HarmonyMethod(typeof(CrashLandingExpansion), nameof(DropShieldingLine)));
                Log.Message(Tag + "Crashed ship reactors now leak toxic gas and pollute the ground (Biotech) instead of Crash Landing's radiation.");
            }
            catch (Exception e) { Log.Warning(Tag + "Couldn't replace the reactor's radiation: " + e.GetType().Name + ": " + e.Message); }
        }

        /// <summary>Crash Landing's radiation pulse, plant and item decay and wasteland spread: all skipped.</summary>
        public static bool SkipRadiation()
        {
            return false;
        }

        /// <summary>Drops the "fix radiation shielding" button and the radiation danger-zone button.</summary>
        public static IEnumerable<Gizmo> DropRadiationGizmos(IEnumerable<Gizmo> __result)
        {
            foreach (Gizmo g in __result)
            {
                if (fixShieldingCommand != null && fixShieldingCommand.IsInstanceOfType(g))
                    continue;
                Command_Action action = g as Command_Action;
                if (action != null && action.groupKey == 9122357)   // Crash Landing's danger-zone button
                    continue;
                yield return g;
            }
        }

        /// <summary>
        /// Crash Landing draws a 40-cell radiation ring and never lets the reactor's comps draw theirs; draw the
        /// comps' overlays (the toxic leak's ring) instead.
        /// </summary>
        public static bool SkipRadiationRing(Thing __instance)
        {
            ThingWithComps building = __instance as ThingWithComps;
            if (building != null)
            {
                List<ThingComp> comps = building.AllComps;
                for (int i = 0; i < comps.Count; i++)
                    comps[i].PostDrawExtraSelectionOverlays();
            }
            return false;
        }

        public static void DropShieldingLine(ref string __result)
        {
            if (string.IsNullOrEmpty(__result))
                return;
            int i = __result.IndexOf("Radiation shielding:", StringComparison.Ordinal);
            if (i >= 0)
                __result = __result.Substring(0, i).TrimEnd();
        }
    }
}
