using Verse;

namespace CrashLandingExpansion
{
    /// <summary>A damage overlay printed over a wreck's own graphic.</summary>
    public class WreckOverlayExtension : DefModExtension
    {
        public GraphicData overlay;
    }

    /// <summary>
    /// A building drawn from the game's own texture (a vanilla or Save Our Ship 2 casket, say), darkened, with
    /// this mod's damage overlay printed on top. The original art stays where it is; only the overlay ships here.
    /// </summary>
    public class Building_Wreck : Building
    {
        public override void Print(SectionLayer layer)
        {
            base.Print(layer);
            WreckOverlayExtension ext = def.GetModExtension<WreckOverlayExtension>();
            if (ext != null && ext.overlay != null && ext.overlay.Graphic != null)
                ext.overlay.Graphic.Print(layer, this, 0f);
        }
    }
}
