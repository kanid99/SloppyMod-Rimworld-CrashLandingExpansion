using System;
using System.Collections.Generic;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The ship's flight recorder, in the wreck of its bridge. Read by a colonist, it says where the one piece of
    /// the ship that didn't come down here fell: a site on the world map, with that very piece on it.
    /// </summary>
    public class CompUseEffect_FlightRecorder : CompUseEffect
    {
        const int DaysLeft = 40;

        public override AcceptanceReport CanBeUsedBy(Pawn p)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.missing == null || w.missingFound)
                return "CLE_RecorderNothing".Translate().ToString();
            return true;
        }

        public override void DoEffect(Pawn usedBy)
        {
            base.DoEffect(usedBy);
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            SitePartDef part = DefDatabase<SitePartDef>.GetNamedSilentFail("CLE_LostPiece");
            if (w == null || w.missing == null || w.missingFound || part == null)
                return;
            Map map = usedBy.MapHeld;
            PlanetTile near = map != null ? map.Tile : PlanetTile.Invalid;
            PlanetTile tile;
            if (!TileFinder.TryFindNewSiteTile(out tile, near, 3, 9, false, null, 0f)
                && !TileFinder.TryFindNewSiteTile(out tile, near, 2, 25, false, null, 0f))
            {
                Messages.Message("CLE_RecorderNoFix".Translate(), usedBy, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Site site = SiteMaker.MakeSite(part, tile, null, true, 0f);
            string ship = w.shipLabel.NullOrEmpty() ? "ship" : w.shipLabel;
            site.customLabel = "CLE_LostPieceLabel".Translate(ship);
            TimeoutComp timeout = site.GetComponent<TimeoutComp>();
            if (timeout != null)
                timeout.StartTimeout(DaysLeft * GenDate.TicksPerDay);
            Find.WorldObjects.Add(site);
            w.missingFound = true;
            Find.LetterStack.ReceiveLetter("CLE_RecorderLabel".Translate(), "CLE_RecorderText".Translate(ship, usedBy.LabelShort, DaysLeft),
                LetterDefOf.PositiveEvent, new LookTargets(site));
            if (!parent.Destroyed)
                parent.Destroy(DestroyMode.Vanish);
        }

        /// <summary>Puts the recorder down in a piece that has just landed: by the pilot's seat, if it's there.</summary>
        public static void Place(Map map, CellRect area)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_FlightRecorder");
            if (def == null)
                return;
            area = area.ClipInsideMap(map);
            IntVec3 at = area.CenterCell;
            foreach (IntVec3 c in area)
            {
                Building b = c.GetEdifice(map);
                if (b != null && CrashReasons.IsPilotSeat(b.def))
                {
                    at = b.Position;
                    break;
                }
            }
            Thing placed;
            if (GenPlace.TryPlaceThing(ThingMaker.MakeThing(def), at, map, ThingPlaceMode.Near, out placed) && placed != null)
                Find.LetterStack.ReceiveLetter("CLE_RecorderFoundLabel".Translate(), "CLE_RecorderFoundText".Translate(), LetterDefOf.NeutralEvent, new LookTargets(placed));
        }
    }

    /// <summary>The lost piece itself, on its own map.</summary>
    public class GenStep_LostPiece : GenStep
    {
        public override int SeedPart
        {
            get { return 716203945; }
        }

        public override void Generate(Map map, GenStepParams parms)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            SliceSpec slice = w != null ? w.missing : null;
            if (slice == null || slice.Empty)
                return;
            IntVec3 at;
            bool turned;
            if (!ModuleLanding.TryFindSectionSite(map, map.Center, slice.Size(false), out at, out turned))
            {
                at = map.Center;
                turned = false;
            }
            try
            {
                if (!slice.blueprint.NullOrEmpty())
                    BlueprintLanding.Land(map, at, slice, turned, null, false);
                else
                    SectionLanding.Land(map, at, slice.label, slice, "CLE_SectionLarge", null, false, turned);
            }
            catch (Exception e)
            {
                Log.Error("[Crash Landing Expansion] Couldn't lay out the lost piece of the ship: " + e);
            }
        }
    }
}
