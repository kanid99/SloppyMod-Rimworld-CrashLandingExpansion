using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public class WreckOverlayExtension : DefModExtension
    {
        /// <summary>Optional: printed over the wreck's own graphic.</summary>
        public GraphicData overlay;
        /// <summary>Optional: a lit-up layer (a broken screen, a warning light) that flickers.</summary>
        public GraphicData glow;
    }

    /// <summary>
    /// A piece of wreckage that is not quite dead: it throws the odd spark and wisp of smoke, and its broken
    /// screen or warning light flickers, for as long as it stands. Only wrecks do this; working buildings don't.
    /// </summary>
    public class Building_Wreck : Building
    {
        WreckOverlayExtension Ext
        {
            get { return def.GetModExtension<WreckOverlayExtension>(); }
        }

        protected override void Tick()
        {
            base.Tick();
            if (!Spawned || !this.IsHashIntervalTick(60) || Position.Fogged(Map))
                return;
            Vector3 at = DrawPos + new Vector3(Rand.Range(-0.35f, 0.35f), 0f, Rand.Range(-0.7f, 0.7f));
            if (Rand.Chance(0.25f))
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
            if (ext == null || ext.glow == null || !FlickerOn())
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
