using System.Collections.Generic;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// One or two weapons lockers in the whole wreck of our own ship, so whoever walks away from it has something to
    /// fight with. Which pieces they are in is drawn as the pieces land; one is certain by the last of them.
    /// </summary>
    public static class WeaponsLocker
    {
        /// <summary>A piece of our ship has just landed on <paramref name="area"/>.</summary>
        public static void Landed(Map map, CellRect area)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.lockers <= 0 || !Rand.Chance(w.lockers / (float)(w.ours.Count + 1)))
                return;
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail("CLE_WeaponsLocker");
            if (def == null)
                return;
            // Against a wall, with room in front to open it; failing that, anywhere on the deck.
            List<KeyValuePair<IntVec3, Rot4>> good = new List<KeyValuePair<IntVec3, Rot4>>(), any = new List<KeyValuePair<IntVec3, Rot4>>();
            foreach (IntVec3 c in area.ClipInsideMap(map))
            {
                if (!Free(map, c) || BesideDoor(map, c))
                    continue;
                for (int i = 0; i < 4; i++)
                {
                    Rot4 rot = new Rot4(i);
                    // Its doors are on the side it faces, and so is the interaction cell.
                    IntVec3 front = c + rot.FacingCell;
                    if (!front.InBounds(map) || !front.Standable(map) || front.GetEdifice(map) != null)
                        continue;
                    KeyValuePair<IntVec3, Rot4> spot = new KeyValuePair<IntVec3, Rot4>(c, rot);
                    any.Add(spot);
                    IntVec3 back = c - rot.FacingCell;
                    if (SectionHull.IsDeck(map, c) && back.InBounds(map) && SectionHull.IsHull(back.GetEdifice(map)) && !(back.GetEdifice(map) is Building_Door))
                        good.Add(spot);
                }
            }
            if (any.Count == 0)
                return;
            KeyValuePair<IntVec3, Rot4> at = good.Count > 0 ? good.RandomElement() : any.RandomElement();
            Building_WeaponsLocker locker = (Building_WeaponsLocker)ThingMaker.MakeThing(def);
            locker.Fill();
            GenSpawn.Spawn(locker, at.Key, map, at.Value, WipeMode.VanishOrMoveAside);
            w.lockers--;
            Messages.Message("CLE_LockerFound".Translate(), locker, MessageTypeDefOf.PositiveEvent);
        }

        static bool Free(Map map, IntVec3 c)
        {
            return c.Standable(map) && c.GetEdifice(map) == null && c.GetFirstItem(map) == null && c.GetFirstPawn(map) == null;
        }

        static bool BesideDoor(Map map, IntVec3 c)
        {
            foreach (IntVec3 d in GenAdj.CardinalDirections)
                if ((c + d).InBounds(map) && (c + d).GetDoor(map) != null)
                    return true;
            return false;
        }
    }

    /// <summary>The locker: shut until someone opens it, then left standing open and empty.</summary>
    public class Building_WeaponsLocker : Building_Crate
    {
        public override Graphic Graphic
        {
            get
            {
                LifeboatHullExtension ext = HasAnyContents ? null : def.GetModExtension<LifeboatHullExtension>();
                return ext != null && ext.openGraphic != null ? ext.openGraphic.Graphic : base.Graphic;
            }
        }

        /// <summary>Three to five guns of the sort the ship issued.</summary>
        public void Fill()
        {
            List<ThingDef> guns = ShipGuards.Issued(ShipGuards.ShipType);
            for (int i = Rand.RangeInclusive(3, 5); i > 0 && guns.Count > 0; i--)
            {
                ThingDef d = guns.RandomElement();
                Thing gun = ThingMaker.MakeThing(d, d.MadeFromStuff ? GenStuff.DefaultStuffFor(d) : null);
                CompQuality q = gun.TryGetComp<CompQuality>();
                if (q != null)
                    q.SetQuality(QualityUtility.GenerateQualityRandomEqualChance() < QualityCategory.Good ? QualityCategory.Normal : QualityCategory.Good, ArtGenerationContext.Outsider);
                innerContainer.TryAdd(gun, false);
            }
        }
    }
}
