using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public class WreckOverlayExtension : DefModExtension
    {
        /// <summary>Optional: printed over the wreck's own graphic.</summary>
        public GraphicData overlay;
        /// <summary>Optional: a lit-up layer (a screen, a warning light) that flickers while the wreck still has power.</summary>
        public GraphicData glow;
        /// <summary>How long after landing it still sparks, smokes and flickers, in days.</summary>
        public FloatRange liveDays = new FloatRange(2f, 6f);
        /// <summary>Share of wrecks that land with some charge left in them at all.</summary>
        public float liveChance = 0.75f;
    }

    /// <summary>
    /// A piece of wreckage that is not quite dead: for a few days after it lands it throws the odd spark and
    /// wisp of smoke, and its screen or warning light flickers, until whatever charge it had runs out.
    /// </summary>
    public class Building_Wreck : Building
    {
        int liveUntilTick = -1;

        WreckOverlayExtension Ext
        {
            get { return def.GetModExtension<WreckOverlayExtension>(); }
        }

        bool Live
        {
            get { return liveUntilTick > Find.TickManager.TicksGame; }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            WreckOverlayExtension ext = Ext;
            if (!respawningAfterLoad && ext != null && Rand.Chance(ext.liveChance))
                liveUntilTick = Find.TickManager.TicksGame + Mathf.RoundToInt(ext.liveDays.RandomInRange * GenDate.TicksPerDay);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref liveUntilTick, "liveUntilTick", -1);
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || !this.IsHashIntervalTick(60) || !Live || Position.Fogged(Map))
                return;
            // Fewer sparks as the charge runs down.
            float left = Mathf.Clamp01((liveUntilTick - Find.TickManager.TicksGame) / (float)GenDate.TicksPerDay);
            Vector3 at = DrawPos + new Vector3(Rand.Range(-0.35f, 0.35f), 0f, Rand.Range(-0.7f, 0.7f));
            if (Rand.Chance(0.12f + 0.25f * left))
                FleckMaker.ThrowMicroSparks(at, Map);
            if (Rand.Chance(0.1f))
                FleckMaker.ThrowSmoke(at, Map, Rand.Range(0.4f, 0.8f));
        }

        public override void Print(SectionLayer layer)
        {
            base.Print(layer);
            WreckOverlayExtension ext = Ext;
            if (ext != null && ext.overlay != null && ext.overlay.Graphic != null)
                ext.overlay.Graphic.Print(layer, this, 0f);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            WreckOverlayExtension ext = Ext;
            if (ext == null || ext.glow == null || !Live || !FlickerOn())
                return;
            ext.glow.Graphic.Draw(drawLoc + new Vector3(0f, 0.05f, 0f), Rotation, this);
        }

        /// <summary>On most of the time, dropping out in uneven stutters, each wreck on its own rhythm.</summary>
        bool FlickerOn()
        {
            int t = Find.TickManager.TicksGame;
            float slow = Mathf.PerlinNoise(t * 0.02f, thingIDNumber * 0.37f);
            if (slow < 0.35f)
                return false;   // a dead spell
            int stutter = (t / 3 + thingIDNumber * 7) % 11;
            return stutter != 0 && stutter != 4;
        }
    }
}
