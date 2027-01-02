using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Save Our Ship 2, reached by reflection so it stays optional: lands one of its own ship designs as a wreck,
    /// the same way Save Our Ship 2 builds the downed ships it puts on map sites (wreck level 3-4, Ancients).
    /// </summary>
    public static class SaveOurShipBridge
    {
        const string Tag = "[Crash Landing Expansion] ";
        static bool init;
        static Type shipDefType;
        static MethodInfo generateShip;

        static void Init()
        {
            if (init)
                return;
            init = true;
            shipDefType = AccessTools.TypeByName("SaveOurShip2.ShipDef");
            Type mod = AccessTools.TypeByName("SaveOurShip2.ShipInteriorMod2");
            if (mod != null)
                generateShip = AccessTools.Method(mod, "GenerateShip");
            if (shipDefType != null && (generateShip == null || generateShip.GetParameters().Length != 14))
            {
                Log.Warning(Tag + "Save Our Ship 2's ship generator has changed; its ships won't crash.");
                generateShip = null;
            }
        }

        public static bool Active
        {
            get
            {
                Init();
                return shipDefType != null && generateShip != null;
            }
        }

        static T Field<T>(Def def, string name, T fallback)
        {
            FieldInfo f = AccessTools.Field(shipDefType, name);
            if (f == null)
                return fallback;
            object v = f.GetValue(def);
            return v is T ? (T)v : fallback;
        }

        public static IntVec2 Size(Def ship)
        {
            return new IntVec2(Field(ship, "sizeX", 0), Field(ship, "sizeZ", 0));
        }

        /// <summary>A ship design that makes a sensible wreck: not a fleet, site, start or special design, and fits.</summary>
        public static Def RandomShip(Map map, int maxSize)
        {
            if (!Active)
                return null;
            List<Def> ok = new List<Def>();
            foreach (Def d in GenDefDatabase.GetAllDefsInDatabaseForDef(shipDefType))
            {
                IList fleet = Field<IList>(d, "ships", null);
                if (fleet != null && fleet.Count > 0)
                    continue;
                if (Field(d, "saveSysVer", 1) != 2)
                    continue;   // older designs always spawn at the map centre, wherever we aim them
                if (Field(d, "neverRandom", false) || Field(d, "spaceSite", false) || Field(d, "neverWreck", false)
                    || Field(d, "startingShip", false) || Field(d, "startingDungeon", false) || Field(d, "rarityLevel", 1) > 2)
                    continue;
                IntVec2 s = Size(d);
                if (s.x < 8 || s.z < 8 || s.x > maxSize || s.z > maxSize || s.x > map.Size.x - 20 || s.z > map.Size.z - 20)
                    continue;
                ok.Add(d);
            }
            return ok.Count > 0 ? ok.RandomElement() : null;
        }

        public static bool Generate(Def ship, Map map, IntVec3 southWest, int wreckLevel)
        {
            if (!Active || ship == null)
                return false;
            try
            {
                object[] args = new object[] { ship, map, null, Faction.OfAncients, null, null, false, true, wreckLevel, southWest.x, southWest.z, null, Rand.Bool, false };
                generateShip.Invoke(null, args);
                return true;
            }
            catch (Exception e)
            {
                Log.Warning(Tag + "Save Our Ship 2 couldn't build the wreck of " + ship.defName + ": " + (e.InnerException ?? e));
                return false;
            }
        }

        /// <summary>A rect for the wreck clear of the colony: no player buildings, nothing fogged, little water.</summary>
        public static bool TryFindRect(Map map, IntVec3 near, IntVec2 size, out CellRect result)
        {
            for (int attempt = 0; attempt < 60; attempt++)
            {
                IntVec3 c;
                if (attempt < 30 && near.IsValid && near.InBounds(map))
                    c = CellFinder.RandomClosewalkCellNear(near, map, 40);
                else
                    c = CellFinder.RandomNotEdgeCell(size.x / 2 + 6, map);
                CellRect rect = new CellRect(c.x - size.x / 2, c.z - size.z / 2, size.x, size.z);
                if (Clear(map, rect))
                {
                    result = rect;
                    return true;
                }
            }
            result = default(CellRect);
            return false;
        }

        static bool Clear(Map map, CellRect rect)
        {
            if (!rect.ExpandedBy(3).InBounds(map))
                return false;
            int water = 0;
            foreach (IntVec3 c in rect.ExpandedBy(2))
            {
                if (c.Fogged(map))
                    return false;
                Building b = c.GetEdifice(map);
                if (b != null && b.Faction == Faction.OfPlayer)
                    return false;
                RoofDef roof = c.GetRoof(map);
                if (roof != null && roof.isThickRoof)
                    return false;
                if (!ModuleLanding.Holds(map, c))
                    water++;
            }
            return water < rect.Area / 10;
        }
    }

    /// <summary>A whole starship from Save Our Ship 2 coming down as a wreck. Needs Save Our Ship 2.</summary>
    public class IncidentWorker_StarshipCrash : IncidentWorker
    {
        protected override bool TryExecuteWorker(IncidentParms parms)
        {
            Map map = parms.target as Map;
            SectionCrashExtension ext = def.GetModExtension<SectionCrashExtension>();
            if (map == null || ext == null || !SaveOurShipBridge.Active || !ShipStyle.SosActive)
                return false;   // a whole Save Our Ship 2 starship only falls when that is the kind of ship this game
            Def ship = SaveOurShipBridge.RandomShip(map, 80);
            if (ship == null)
                return false;
            CellRect rect;
            if (!SaveOurShipBridge.TryFindRect(map, parms.spawnCenter, SaveOurShipBridge.Size(ship), out rect))
                return false;
            StarshipSkyfaller faller = (StarshipSkyfaller)SkyfallerMaker.MakeSkyfaller(ext.skyfaller, ThingDefOf.ShipChunk);
            faller.ship = ship.defName;
            faller.southWest = new IntVec3(rect.minX, 0, rect.minZ);
            GenSpawn.Spawn(faller, rect.CenterCell, map);
            return true;
        }
    }

    public class StarshipSkyfaller : Skyfaller
    {
        public string ship;
        public IntVec3 southWest;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref ship, "ship");
            Scribe_Values.Look(ref southWest, "southWest");
        }

        protected override void SpawnThings()
        {
            innerContainer.ClearAndDestroyContents();
        }

        protected override void Impact()
        {
            Map map = Map;
            base.Impact();
            if (map == null || ship.NullOrEmpty() || !SaveOurShipBridge.Active)
                return;
            Def def = null;
            foreach (Def d in GenDefDatabase.GetAllDefsInDatabaseForDef(AccessTools.TypeByName("SaveOurShip2.ShipDef")))
            {
                if (d.defName == ship)
                {
                    def = d;
                    break;
                }
            }
            int firstNew = Find.UniqueIDsManager.GetNextThingID();
            if (def == null)
                return;
            IntVec2 size = SaveOurShipBridge.Size(def);
            Crushed.Under(map, new CellRect(southWest.x, southWest.z, size.x, size.z));
            if (!SaveOurShipBridge.Generate(def, map, southWest, Rand.RangeInclusive(3, 4)))
                return;
            CellRect rect = new CellRect(southWest.x, southWest.z, size.x, size.z);
            for (int i = 0; i < 6; i++)
            {
                IntVec3 c = rect.RandomCell;
                if (c.InBounds(map))
                    FireUtility.TryStartFireIn(c, map, Rand.Range(0.3f, 0.8f), null);
            }
            // Its hull is laid as buildings, tile by tile: wherever something of it stands is the ship.
            List<IntVec3> deck = new List<IntVec3>();
            int roofed = 0;
            foreach (IntVec3 c in rect.ExpandedBy(2).ClipInsideMap(map))
            {
                foreach (Thing t in c.GetThingList(map))
                    if (t is Building && t.thingIDNumber >= firstNew)
                    {
                        deck.Add(c);
                        if (c.Roofed(map))
                            roofed++;
                        break;
                    }
            }
            HullFittings.Wire(map, deck, true);
            // Save Our Ship 2 may have roofed its wreck itself, holes included.
            if (roofed < deck.Count / 4)
                HullFittings.Roof(map, deck, true);
            Find.LetterStack.ReceiveLetter("CLE_StarshipLabel".Translate(def.LabelCap), "CLE_StarshipText".Translate(def.label),
                LetterDefOf.ThreatBig, new LookTargets(new TargetInfo(rect.CenterCell, map)));
        }
    }
}
