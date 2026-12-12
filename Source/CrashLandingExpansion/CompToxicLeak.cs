using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public class CompProperties_ToxicLeak : CompProperties
    {
        /// <summary>How far the gas reaches when the reactor is out of fuel and when it is full, in cells from its centre.</summary>
        public float minRadius = 5f;
        public float maxRadius = 10f;
        public int intervalTicks = 120;
        /// <summary>Gas density put into one cell per leak (0-255; the game spreads and thins it out).</summary>
        public int gasAmount = 90;

        public CompProperties_ToxicLeak()
        {
            compClass = typeof(CompToxicLeak);
        }
    }

    /// <summary>
    /// A cracked reactor leaking the game's own toxic gas into a random cell around it. The gas gives toxic
    /// buildup and lung rot by the game's own rules, so gas masks, tox resistance and genes protect as usual.
    /// The fuller the reactor, the further the gas reaches. Needs Biotech (toxic gas does nothing without it).
    /// </summary>
    public class CompToxicLeak : ThingComp
    {
        public CompProperties_ToxicLeak Props
        {
            get { return (CompProperties_ToxicLeak)props; }
        }

        public float Radius
        {
            get
            {
                CompRefuelable fuel = parent.GetComp<CompRefuelable>();
                float full = fuel != null ? fuel.FuelPercentOfMax : 1f;
                return Mathf.Lerp(Props.minRadius, Props.maxRadius, Mathf.Clamp01(full));
            }
        }

        public override void CompTick()
        {
            if (!ModsConfig.BiotechActive || !parent.Spawned || !parent.IsHashIntervalTick(Props.intervalTicks))
                return;
            Map map = parent.Map;
            CellRect body = parent.OccupiedRect();
            float radius = Radius;
            int cells = GenRadial.NumCellsInRadius(radius);
            for (int attempt = 0; attempt < 8; attempt++)
            {
                IntVec3 c = parent.Position + GenRadial.RadialPattern[Rand.Range(0, cells)];
                if (!c.InBounds(map) || body.Contains(c) || c.Impassable(map))
                    continue;
                GasUtility.AddGas(c, map, GasType.ToxGas, Props.gasAmount);
                return;
            }
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            if (ModsConfig.BiotechActive)
                GenDraw.DrawRadiusRing(parent.Position, Radius);
        }

        public override string CompInspectStringExtra()
        {
            if (!ModsConfig.BiotechActive)
                return null;
            return "CLE_LeakingToxGas".Translate(Radius.ToString("0"));
        }
    }
}
