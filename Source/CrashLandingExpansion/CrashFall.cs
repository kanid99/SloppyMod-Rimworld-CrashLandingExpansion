using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// How a falling piece of ship looks: a slab of burning hull the size of what will land, coming in at an angle
    /// and tumbling, wrapped in the glow of re-entry and trailing smoke and sparks, its shadow growing on the ground
    /// beneath; then the impact, dust and flame thrown up along the whole footprint.
    /// </summary>
    [StaticConstructorOnStartup]
    public static class CrashFall
    {
        /// <summary>The painted pieces of falling ship, and each one's width:height (from Source/Art/import_falling.py).</summary>
        public enum Art { Ship, Bridge, Habitat, Engine, Cargo }
        static readonly Material[] Arts =
        {
            MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingHull", ShaderDatabase.Transparent),
            MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingBridge", ShaderDatabase.Transparent),
            MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingHabitat", ShaderDatabase.Transparent),
            MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingEngine", ShaderDatabase.Transparent),
            MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingCargo", ShaderDatabase.Transparent)
        };
        static readonly float[] Aspects = { 2.516f, 1.703f, 1.362f, 1.681f, 1.401f };

        /// <summary>Which painting a module falls as.</summary>
        public static Art ArtFor(IncidentDef module)
        {
            ModuleCrashExtension ext = module != null ? module.GetModExtension<ModuleCrashExtension>() : null;
            string name = module != null ? module.defName : "";
            if (ext != null && ext.contents == ModuleContents.Bridge)
                return Art.Bridge;
            if (ext != null && (ext.contents == ModuleContents.Cryptosleep || ext.contents == ModuleContents.Habitat
                || ext.contents == ModuleContents.Medical || ext.contents == ModuleContents.Dining
                || ext.contents == ModuleContents.PrisonBlock || ext.contents == ModuleContents.PrisonCryptosleep))
                return Art.Habitat;
            if (name.Contains("Engine") || name.Contains("Reactor") || name.Contains("Fuel") || name.Contains("Power"))
                return Art.Engine;
            return Art.Cargo;
        }
        static readonly Material Glow = MaterialPool.MatFrom("Things/Skyfaller/CLE_FallingHullGlow", ShaderDatabase.MoteGlow);
        static readonly Material Shadow = MaterialPool.MatFrom("Things/Skyfaller/SkyfallerShadowRectangle", ShaderDatabase.Transparent);

        /// <param name="progress">0 as it appears, 1 at impact.</param>
        public static void Draw(Vector3 at, IntVec3 ground, IntVec2 footprint, float angle, float progress, int seed)
        {
            Draw(at, ground, footprint, angle, progress, seed, Art.Ship);
        }

        public static void Draw(Vector3 at, IntVec3 ground, IntVec2 footprint, float angle, float progress, int seed, Art art)
        {
            // The painting keeps its proportions, its long side along the footprint's, covering it.
            float aspect = Aspects[(int)art];
            float longSide = Mathf.Max(footprint.x, footprint.z) * 1.1f, shortSide = Mathf.Min(footprint.x, footprint.z);
            float pw = longSide, ph = longSide / aspect;
            if (ph < shortSide)
            {
                ph = shortSide;
                pw = ph * aspect;
            }
            bool upright = footprint.z > footprint.x;
            float w = pw, h = ph;
            // Tumbling slowly as it falls, settling flat just before it hits.
            float tumble = (1f - progress) * 25f * Mathf.Sin(progress * 6f + seed % 7);
            Quaternion rot = Quaternion.AngleAxis(angle * 0.4f + tumble + (upright ? 90f : 0f), Vector3.up);
            Vector3 pos = at;
            pos.y = AltitudeLayer.Skyfaller.AltitudeFor();
            // The glow of re-entry, flickering, fading as it slows near the ground.
            float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(Time.realtimeSinceStartup * 8f, seed);
            float glowScale = (1.35f + 0.25f * (1f - progress)) * flicker;
            Vector3 glowPos = pos;
            glowPos.y -= 0.01f;
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(glowPos, rot, new Vector3(w * glowScale, 1f, h * glowScale)), Glow, 0);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(pos, rot, new Vector3(w, 1f, h)), Arts[(int)art], 0);
            // Its shadow on the ground, growing and darkening as it comes down.
            Vector3 shadowPos = ground.ToVector3Shifted();
            shadowPos.y = AltitudeLayer.Shadows.AltitudeFor();
            float s = Mathf.Lerp(0.35f, 1.05f, progress);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(shadowPos, Quaternion.identity, new Vector3(footprint.x * s, 1f, footprint.z * s)), Shadow, 0);
        }

        static readonly Material Flame = MaterialPool.MatFrom("Things/Skyfaller/CLE_LifeboatFlame", ShaderDatabase.MoteGlow);

        /// <summary>The lifeboat, coming down level under its own engines.</summary>
        public static void DrawBoat(ThingDef def, Vector3 at, IntVec3 ground, Rot4 boatRot, float progress, int seed)
        {
            if (def == null)
                return;
            Vector3 pos = at;
            pos.y = AltitudeLayer.Skyfaller.AltitudeFor();
            Graphic g = def.graphicData.Graphic;
            Graphics.DrawMesh(g.MeshAt(boatRot), pos + def.graphicData.drawOffset, Quaternion.identity, g.MatAt(boatRot), 0);
            LifeboatHullExtension hull = def.GetModExtension<LifeboatHullExtension>() ?? new LifeboatHullExtension();
            // Its two engines, burning harder the nearer the ground.
            Quaternion turned = Quaternion.AngleAxis(boatRot.AsAngle, Vector3.up);
            for (int side = -1; side <= 1; side += 2)
            {
                float flicker = 0.8f + 0.4f * Mathf.PerlinNoise(Time.realtimeSinceStartup * 14f, seed % 100 + side * 5f);
                float length = Mathf.Lerp(2.2f, 3.6f, progress) * flicker;
                Vector3 f = pos + turned * new Vector3(side * hull.flameSide, 0f, -(hull.flameBack + length / 2f)) + new Vector3(0f, 0f, hull.flameLift);
                f.y -= 0.01f;
                Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(f, turned, new Vector3(hull.flameWidth, 1f, length)), Flame, 0);
            }
            Vector3 shadowPos = ground.ToVector3Shifted();
            shadowPos.y = AltitudeLayer.Shadows.AltitudeFor();
            float s = Mathf.Lerp(2.5f, 6.5f, progress);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(shadowPos, Quaternion.identity, new Vector3(s, 1f, s)), Shadow, 0);
        }

        /// <summary>Smoke, fire and sparks streaming behind it.</summary>
        public static void Trail(Vector3 at, Map map, IntVec2 footprint, int age)
        {
            if (map == null)
                return;
            float size = Mathf.Clamp(Mathf.Max(footprint.x, footprint.z) * 0.25f, 1.5f, 6f);
            if (age % 2 == 0)
            {
                Vector3 p = at + new Vector3(Rand.Range(-footprint.x, footprint.x) * 0.3f, 0f, Rand.Range(-footprint.z, footprint.z) * 0.3f);
                FleckMaker.ThrowSmoke(p, map, size * Rand.Range(0.8f, 1.4f));
                FleckMaker.ThrowFireGlow(p, map, size * 0.8f);
            }
            if (age % 3 == 0)
                FleckMaker.ThrowMicroSparks(at, map);
        }

        /// <summary>The impact: flashes, flame and dust all along where it hit.</summary>
        public static void Impact(Map map, CellRect area)
        {
            if (map == null)
                return;
            CellRect r = area.ClipInsideMap(map);
            int bursts = Mathf.Clamp(r.Area / 12, 4, 40);
            for (int i = 0; i < bursts; i++)
            {
                IntVec3 c = r.RandomCell;
                Vector3 v = c.ToVector3Shifted();
                FleckMaker.ThrowDustPuffThick(v, map, Rand.Range(2f, 4.5f), new Color(0.55f, 0.48f, 0.4f, 1f));
                FleckMaker.ThrowSmoke(v, map, Rand.Range(2f, 4f));
                if (Rand.Chance(0.4f))
                    FleckMaker.ThrowFireGlow(v, map, Rand.Range(2f, 3.5f));
                if (Rand.Chance(0.3f))
                    FleckMaker.ThrowLightningGlow(v, map, Rand.Range(3f, 6f));
            }
            // A gouge of churned earth round the edge.
            foreach (IntVec3 c in r.ExpandedBy(1).EdgeCells)
            {
                if (c.InBounds(map) && Rand.Chance(0.35f))
                    FilthMaker.TryMakeFilth(c, map, ThingDefOf.Filth_Dirt, 1);
            }
            Find.CameraDriver.shaker.DoShake(Mathf.Clamp(r.Area / 60f, 1f, 8f));
        }
    }
}

namespace CrashLandingExpansion
{
    /// <summary>
    /// The game's opening crash: the colonists' bay (or Colony Ship's whole main hull) falls in the first seconds
    /// of the game with the colonists and their gear aboard, and they land in it.
    /// </summary>
    public static class StartImpact
    {
        /// <summary>Takes the colonists and their gear out of the falling ship's hold, to land in its bay.</summary>
        public static ModuleContentsMaker.StartingCrew TakeCrew(ThingOwner held, int injury)
        {
            ModuleContentsMaker.StartingCrew crew = new ModuleContentsMaker.StartingCrew();
            crew.injury = injury;
            List<Thing> all = new List<Thing>(held);
            foreach (Thing t in all)
            {
                held.Remove(t);
                Pawn p = t as Pawn;
                if (p != null)
                    crew.colonists.Add(p);
                else
                    crew.items.Add(t);
            }
            return crew;
        }

        /// <summary>If no bay took them (it failed to land), the colonists and gear are set down where it hit.</summary>
        public static void SetDownLeftovers(Map map, IntVec3 cell)
        {
            ModuleContentsMaker.StartingCrew crew = ModuleContentsMaker.Starting;
            ModuleContentsMaker.Starting = null;
            if (crew == null || map == null)
                return;
            foreach (Pawn p in crew.colonists)
            {
                if (!p.Spawned && !p.Dead)
                    GenPlace.TryPlaceThing(p, cell, map, ThingPlaceMode.Near);
            }
            foreach (Thing t in crew.items)
            {
                if (!t.Spawned && !t.Destroyed)
                    GenPlace.TryPlaceThing(t, cell, map, ThingPlaceMode.Near);
            }
        }

        /// <summary>Puts the crew and gear aboard a falling ship.</summary>
        public static void Load(Skyfaller faller, ModuleContentsMaker.StartingCrew crew)
        {
            foreach (Pawn p in crew.colonists)
                faller.innerContainer.TryAdd(p, true);
            foreach (Thing t in crew.items)
                faller.innerContainer.TryAdd(t, true);
        }
    }
}
