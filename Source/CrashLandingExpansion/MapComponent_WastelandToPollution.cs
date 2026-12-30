using System.Collections.Generic;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Turns Crash Landing's radioactive wasteland already on a map back into the ground it was, marked polluted,
    /// when the map loads. Biotech only. Nothing creates wasteland any more, so this only ever finds old saves'.
    /// </summary>
    public class MapComponent_WastelandToPollution : MapComponent
    {
        static readonly Dictionary<string, string> BaseTerrain = new Dictionary<string, string>
        {
            { "Crashland_Wasteland", "Soil" },
            { "Crashland_Wasteland_Sand", "Sand" },
            { "Crashland_Wasteland_Soil", "Soil" },
            { "Crashland_Wasteland_MarshyTerrain", "MarshyTerrain" },
            { "Crashland_Wasteland_SoilRich", "SoilRich" },
            { "Crashland_Wasteland_Marsh", "Marsh" },
            { "Crashland_Wasteland_Gravel", "Gravel" },
            { "Crashland_Wasteland_MossyTerrain", "MossyTerrain" },
            { "Crashland_Wasteland_Ice", "Ice" },
        };

        public MapComponent_WastelandToPollution(Map map) : base(map)
        {
        }

        public override void FinalizeInit()
        {
            base.FinalizeInit();
            if (!CrashLandingExpansionMod.Pollution)
                return;
            Dictionary<TerrainDef, TerrainDef> swap = new Dictionary<TerrainDef, TerrainDef>();
            foreach (KeyValuePair<string, string> pair in BaseTerrain)
            {
                TerrainDef from = DefDatabase<TerrainDef>.GetNamedSilentFail(pair.Key);
                TerrainDef to = DefDatabase<TerrainDef>.GetNamedSilentFail(pair.Value);
                if (from != null && to != null)
                    swap[from] = to;
            }
            if (swap.Count == 0)
                return;
            int converted = 0;
            foreach (IntVec3 c in map.AllCells)
            {
                TerrainDef terrain = c.GetTerrain(map);
                TerrainDef original;
                if (terrain == null || !swap.TryGetValue(terrain, out original))
                    continue;
                map.terrainGrid.SetTerrain(c, original);
                map.pollutionGrid.SetPolluted(c, true, true);
                converted++;
            }
            if (converted > 0)
                Log.Message("[Crash Landing Expansion] Turned " + converted + " cells of radioactive wasteland back into polluted ground.");
        }
    }
}
