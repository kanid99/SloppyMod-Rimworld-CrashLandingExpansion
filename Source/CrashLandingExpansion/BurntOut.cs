using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Machines an EMP burnt out for good: they can't be repaired, fixed or switched back on, only deconstructed
    /// for the usual share of their materials. Kept by thing id so it survives saving and reinstalling.
    /// </summary>
    public class GameComponent_BurntOut : GameComponent
    {
        public static HashSet<int> Ids = new HashSet<int>();
        private List<int> saved;

        public GameComponent_BurntOut(Game game)
        {
            Ids = new HashSet<int>();
        }

        public override void ExposeData()
        {
            if (Scribe.mode == LoadSaveMode.Saving)
                saved = Ids.ToList();
            Scribe_Collections.Look(ref saved, "burntOut", LookMode.Value);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
                Ids = saved != null ? new HashSet<int>(saved) : new HashSet<int>();
        }
    }

    public static class BurntOut
    {
        public static bool Is(Thing t)
        {
            return t != null && GameComponent_BurntOut.Ids.Count > 0 && GameComponent_BurntOut.Ids.Contains(t.thingIDNumber);
        }

        public static void Burn(Building b)
        {
            GameComponent_BurntOut.Ids.Add(b.thingIDNumber);
            CompFlickable flick = b.TryGetComp<CompFlickable>();
            if (flick != null)
            {
                flick.SwitchIsOn = false;
                Traverse.Create(flick).Field("wantSwitchOn").SetValue(false);
            }
            // Some machines have no switch and can't break down (batteries, some generators): off all the same.
            CompPowerTrader power = b.TryGetComp<CompPowerTrader>();
            if (power != null)
            {
                power.PowerOn = false;
                power.PowerOutput = 0f;
            }
            if (b.Map != null)
            {
                b.Map.designationManager.RemoveAllDesignationsOn(b);
                b.Map.listerBuildingsRepairable.Notify_BuildingRepaired(b);
            }
            BurntOutMark.Mark(b);
        }

        public static void Apply(Harmony harmony)
        {
            HarmonyMethod no = new HarmonyMethod(typeof(BurntOut), "NoJob");
            harmony.Patch(AccessTools.Method(typeof(WorkGiver_Repair), "HasJobOnThing"), postfix: no);
            harmony.Patch(AccessTools.Method(typeof(WorkGiver_Repair), "HasJobOnThing"), postfix: new HarmonyMethod(typeof(BurntOut), "NotYet"));
            harmony.Patch(AccessTools.Method(typeof(WorkGiver_FixBrokenDownBuilding), "HasJobOnThing"), postfix: no);
            // The game asks this before it charges a battery, runs a generator or powers a machine.
            harmony.Patch(AccessTools.Method(typeof(BreakdownableUtility), "IsBrokenDown"), postfix: new HarmonyMethod(typeof(BurntOut), "Broken"));
            harmony.Patch(AccessTools.PropertySetter(typeof(CompPowerTrader), "PowerOn"), prefix: new HarmonyMethod(typeof(BurntOut), "NoPower"));
            harmony.Patch(AccessTools.PropertySetter(typeof(CompFlickable), "SwitchIsOn"), prefix: new HarmonyMethod(typeof(BurntOut), "StayOff"));
            harmony.Patch(AccessTools.Method(typeof(CompFlickable), "WantsFlick"), postfix: new HarmonyMethod(typeof(BurntOut), "NoFlick"));
            harmony.Patch(AccessTools.Method(typeof(CompFlickable), "CompGetGizmosExtra"), postfix: new HarmonyMethod(typeof(BurntOut), "NoSwitch"));
            harmony.Patch(AccessTools.Method(typeof(ThingWithComps), "GetInspectString"), postfix: new HarmonyMethod(typeof(BurntOut), "Inspect"));
            harmony.Patch(AccessTools.Method(typeof(Building), "SpawnSetup"), postfix: new HarmonyMethod(typeof(BurntOut), "Respawned"));
        }

        static void NoJob(Thing t, ref bool __result)
        {
            if (__result && Is(t))
                __result = false;
        }

        /// <summary>
        /// The caskets a ship came down with are the colony's, so that they can be opened. For the first days nobody
        /// leaves the wounded to patch them up, unless told to.
        /// </summary>
        static void NotYet(Thing t, bool forced, ref bool __result)
        {
            if (__result && !forced && t is Building_CryptosleepCasket && Find.TickManager.TicksGame - t.TickSpawned < 5 * GenDate.TicksPerDay
                && HullFittings.OnDeck(t.Map, t.Position))
                __result = false;
        }

        static void Broken(Thing t, ref bool __result)
        {
            if (!__result && Is(t))
                __result = true;
        }

        static bool NoPower(CompPowerTrader __instance, bool value)
        {
            return !(value && Is(__instance.parent));
        }

        static bool StayOff(CompFlickable __instance, bool value)
        {
            return !(value && Is(__instance.parent));
        }

        static void NoFlick(CompFlickable __instance, ref bool __result)
        {
            if (__result && Is(__instance.parent))
                __result = false;
        }

        static IEnumerable<Gizmo> NoSwitch(IEnumerable<Gizmo> __result, CompFlickable __instance)
        {
            if (Is(__instance.parent))
                return Enumerable.Empty<Gizmo>();
            return __result;
        }

        static void Inspect(ThingWithComps __instance, ref string __result)
        {
            if (!Is(__instance))
                return;
            string line = "CLE_BurntOutInspect".Translate();
            __result = string.IsNullOrEmpty(__result) ? line : __result + "\n" + line;
        }

        static void Respawned(Building __instance, Map map, bool respawningAfterLoad)
        {
            // Reinstalled after being moved: put its burn marks back. (After a load the marks load with the map.)
            if (respawningAfterLoad || !Is(__instance))
                return;
            List<Thing> here = map.thingGrid.ThingsListAt(__instance.Position);
            for (int i = 0; i < here.Count; i++)
            {
                BurntOutMark m = here[i] as BurntOutMark;
                if (m != null && m.Target == __instance)
                    return;
            }
            BurntOutMark.Mark(__instance);
        }
    }

    /// <summary>
    /// Scorch, soot and heat cracks laid over a machine an EMP burnt out, sized to its footprint. It is part of the
    /// map mesh (printed once, nothing drawn per frame) and goes with the machine: gone when it is destroyed, and
    /// put back if it is moved and reinstalled. Works for any machine from any mod, since it draws over its own art.
    /// </summary>
    [StaticConstructorOnStartup]
    public class BurntOutMark : Thing
    {
        private Building target;
        private int variant;
        private bool flip;
        private static Material[] mats;

        public Building Target { get { return target; } }

        public static void Mark(Building b)
        {
            if (b == null || !b.Spawned)
                return;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_BurntOutMark");
            if (def == null)
                return;
            BurntOutMark mark = (BurntOutMark)ThingMaker.MakeThing(def);
            mark.target = b;
            mark.variant = Rand.Range(0, 3);
            mark.flip = Rand.Bool;
            GenSpawn.Spawn(mark, b.Position, b.Map);
        }

        private static Material Mat(int v)
        {
            if (mats == null)
            {
                mats = new Material[3];
                for (int i = 0; i < 3; i++)
                    mats[i] = MaterialPool.MatFrom("Things/Overlay/CLE_BurntOut_" + (char)('a' + i), ShaderDatabase.Transparent);
            }
            return mats[Mathf.Clamp(v, 0, 2)];
        }

        private bool Gone()
        {
            return target == null || target.Destroyed || !target.Spawned || target.Map != Map || target.Position != Position;
        }

        public override void Print(SectionLayer layer)
        {
            if (target == null || !target.Spawned)
                return;
            IntVec2 size = target.RotatedSize;
            Vector3 c = target.TrueCenter();
            c.y = AltitudeLayer.BuildingOnTop.AltitudeFor() + 0.01f;
            Printer_Plane.PrintPlane(layer, c, new Vector2(size.x * 1.08f, size.z * 1.08f), Mat(variant), flip ? 180f : 0f);
        }

        public override void TickRare()
        {
            // Not base.TickRare(): for a plain Thing the game only throws there.
            if (Spawned && Gone())
            {
                // Destroyed for good: forget it. Moved (uninstalled): keep it burnt out; the marks come back with it.
                if (target != null && target.Destroyed)
                    GameComponent_BurntOut.Ids.Remove(target.thingIDNumber);
                Destroy(DestroyMode.Vanish);
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (respawningAfterLoad && target == null)
                LongEventHandler.ExecuteWhenFinished(delegate { if (Spawned && Gone()) Destroy(DestroyMode.Vanish); });
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref target, "target");
            Scribe_Values.Look(ref variant, "variant", 0);
            Scribe_Values.Look(ref flip, "flip", false);
        }
    }
}
