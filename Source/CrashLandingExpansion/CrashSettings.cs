using System;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The setup page's sliders, as the generators read them: how full the ship was, what its cargo was worth, and
    /// how hard it hit (0 = intact, 1 = as hard as this mod ever makes it).
    /// </summary>
    public static class CrashSettings
    {
        static ScenPart_CrashLanding Part
        {
            get { return Current.Game != null ? ScenPart_CrashLanding.Current : null; }
        }

        public static float Fill
        {
            get { ScenPart_CrashLanding p = Part; return p != null ? Mathf.Clamp01(p.fill) : 1f; }
        }

        public static float Damage
        {
            get { ScenPart_CrashLanding p = Part; return p != null ? Mathf.Clamp01(p.damage) : 1f; }
        }

        /// <summary>This lot of cargo's worth, as a multiple of the usual (picked within the chosen range).</summary>
        public static float Cargo
        {
            get { ScenPart_CrashLanding p = Part; return p != null ? Mathf.Max(0f, p.cargo.RandomInRange) : 1f; }
        }

        /// <summary>A count of people scaled by how full the ship was.</summary>
        public static int People(int n)
        {
            return Mathf.RoundToInt(n * Fill);
        }

        /// <summary>As below, but one-off things that don't stack (a persona core, a prosthetic) never multiply.</summary>
        public static int Goods(ThingDef def, int n)
        {
            int r = Goods(n);
            return def != null && def.stackLimit <= 1 ? Math.Min(r, n) : r;
        }

        /// <summary>A count of goods scaled by the cargo's worth (at least one, unless it scaled to nothing).</summary>
        public static int Goods(int n)
        {
            if (n <= 0)
                return n;
            float v = n * Cargo;
            int r = Mathf.FloorToInt(v) + (Rand.Chance(v - Mathf.Floor(v)) ? 1 : 0);
            return r;
        }

        /// <summary>A chance of damage scaled by how hard the ship hit.</summary>
        public static float Chance(float c)
        {
            return c * Damage;
        }

        public static int Count(int n)
        {
            float v = n * Damage;
            return Mathf.FloorToInt(v) + (Rand.Chance(v - Mathf.Floor(v)) ? 1 : 0);
        }
    }
}
