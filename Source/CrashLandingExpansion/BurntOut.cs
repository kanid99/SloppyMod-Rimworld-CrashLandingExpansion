using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Scorch, soot and heat cracks laid over a machine an EMP burnt out, sized to its footprint. It is part of the
    /// map mesh (printed once, nothing drawn per frame) and goes away when the machine is repaired to full health,
    /// destroyed, moved or minified. Works for any machine from any mod, since it draws over the machine's own art.
    /// </summary>
    public class BurntOutMark : Thing
    {
        private Building target;
        private int variant;
        private bool flip;
        private static Material[] mats;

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
            return target == null || target.Destroyed || !target.Spawned || target.Map != Map || target.Position != Position
                || (target.def.useHitPoints && target.HitPoints >= target.MaxHitPoints);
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
            base.TickRare();
            if (Spawned && Gone())
                Destroy(DestroyMode.Vanish);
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
