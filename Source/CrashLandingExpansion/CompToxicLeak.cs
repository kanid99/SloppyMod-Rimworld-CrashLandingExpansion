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
        /// <summary>Ground polluted per day while leaking, nearest first (replaces vanilla's CompPolluteOverTime).</summary>
        public float cellsToPollutePerDay = 8f;
        /// <summary>Repaired to this share of its hit points, the reactor is sealed and stops leaking.</summary>
        public float sealedAtHealth = 0.95f;

        public CompProperties_ToxicLeak()
        {
            compClass = typeof(CompToxicLeak);
        }
    }

    /// <summary>
    /// A cracked reactor leaking the game's own toxic gas into a random cell around it. The gas gives toxic
    /// buildup and lung rot by the game's own rules, so gas masks, tox resistance and genes protect as usual.
    /// The fuller the reactor, the further the gas reaches. While it leaks it also pollutes the ground around it.
    /// Repair it (nearly) fully and it is sealed: no gas, no pollution, just power. Needs Biotech.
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

        public bool Sealed
        {
            get { return parent.def.useHitPoints && parent.HitPoints >= parent.MaxHitPoints * Props.sealedAtHealth; }
        }

        // Crash Landing sets its reactor down at full health; a crashed reactor is always cracked when it lands.
        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad && Sealed)
                parent.HitPoints = Mathf.Max(1, Mathf.RoundToInt(parent.MaxHitPoints * Rand.Range(0.4f, 0.7f)));
        }

        int PolluteInterval
        {
            get { return Props.cellsToPollutePerDay > 0f ? Mathf.Max(60, Mathf.RoundToInt(GenDate.TicksPerDay / Props.cellsToPollutePerDay)) : -1; }
        }

        public override void CompTick()
        {
            if (!ModsConfig.BiotechActive || !parent.Spawned || Sealed)
                return;
            int pollute = PolluteInterval;
            if (pollute > 0 && parent.IsHashIntervalTick(pollute))
                Pollute();
            if (!parent.IsHashIntervalTick(Props.intervalTicks))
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

        void Pollute()
        {
            Map map = parent.Map;
            int cells = GenRadial.NumCellsInRadius(GenRadial.MaxRadialPatternRadius - 1f);
            for (int i = 0; i < cells; i++)
            {
                IntVec3 c = parent.Position + GenRadial.RadialPattern[i];
                if (c.InBounds(map) && !c.IsPolluted(map) && c.CanPollute(map))
                {
                    c.Pollute(map);
                    return;
                }
            }
        }

        public override void PostDrawExtraSelectionOverlays()
        {
            if (ModsConfig.BiotechActive && !Sealed)
                GenDraw.DrawRadiusRing(parent.Position, Radius);
        }

        public override string CompInspectStringExtra()
        {
            if (!ModsConfig.BiotechActive)
                return null;
            if (Sealed)
                return "CLE_ReactorSealed".Translate();
            return "CLE_LeakingToxGas".Translate(Radius.ToString("0")) + "\n" + "CLE_RepairToSeal".Translate(Props.sealedAtHealth.ToStringPercent());
        }
    }
}
