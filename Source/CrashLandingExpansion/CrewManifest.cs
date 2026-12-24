using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The passenger list. With a number chosen on the setup page, exactly that many people are aboard: some of them
    /// reach the lifeboat, the rest are shared out among the ship's rooms, piece by piece, before anything falls.
    /// A piece that finds nowhere to land passes its people on to the next one with room for them.
    /// </summary>
    public static class CrewManifest
    {
        /// <summary>How many people a room carries (0: nobody lives or works in it).</summary>
        public static int RoomSize(IncidentDef module)
        {
            ModuleCrashExtension ext = module != null ? module.GetModExtension<ModuleCrashExtension>() : null;
            if (ext == null)
                return 0;
            switch (ext.contents)
            {
                case ModuleContents.Cryptosleep: return Mathf.RoundToInt(ext.crew.Average);
                case ModuleContents.Habitat: return 4;
                case ModuleContents.Bridge: return 3;
                case ModuleContents.Medical: return 2;
                default: return 0;
            }
        }

        public static bool IsBay(IncidentDef module)
        {
            ModuleCrashExtension ext = module != null ? module.GetModExtension<ModuleCrashExtension>() : null;
            return ext != null && ext.contents == ModuleContents.Cryptosleep;
        }

        static bool IsBridge(IncidentDef module)
        {
            ModuleCrashExtension ext = module != null ? module.GetModExtension<ModuleCrashExtension>() : null;
            return ext != null && ext.contents == ModuleContents.Bridge;
        }

        public static bool HasBridge(SliceSpec s)
        {
            if (!s.blueprint.NullOrEmpty())
            {
                BlueprintShip ship = BlueprintShip.Named(s.blueprint);
                return ship != null && ship.HasPilotSeat(s.bpFrom, s.bpTo);
            }
            foreach (IncidentDef m in s.modules)
                if (IsBridge(m))
                    return true;
            return false;
        }

        /// <summary>Each room's size in a piece, in the order of its modules (a blueprint's piece is one room).
        /// The colonists' own bay, the first one in the piece they ride down in, isn't for passengers.</summary>
        static List<int> Rooms(SliceSpec s, bool colonistsAboard)
        {
            List<int> rooms = new List<int>();
            if (!s.blueprint.NullOrEmpty())
            {
                BlueprintShip ship = BlueprintShip.Named(s.blueprint);
                rooms.Add(ship != null ? ship.Berths(s.bpFrom, s.bpTo) : 0);
                return rooms;
            }
            bool taken = !colonistsAboard;
            foreach (IncidentDef m in s.modules)
            {
                if (!taken && IsBay(m))
                {
                    taken = true;
                    rooms.Add(0);
                    continue;
                }
                rooms.Add(RoomSize(m));
            }
            return rooms;
        }

        /// <summary>Shares <paramref name="people"/> out among the pieces. Returns how many are in the lifeboat.</summary>
        public static int Assign(int people, SliceSpec main, List<SliceSpec> rest, bool lifeboat)
        {
            List<SliceSpec> slices = new List<SliceSpec>();
            if (main != null)
                slices.Add(main);
            slices.AddRange(rest);
            List<int> sizes = new List<int>(), sliceOf = new List<int>(), roomOf = new List<int>();
            int berths = 0;
            for (int i = 0; i < slices.Count; i++)
            {
                List<int> rooms = Rooms(slices[i], slices[i] == main);
                slices[i].crew = new List<int>();
                for (int k = 0; k < rooms.Count; k++)
                {
                    slices[i].crew.Add(0);
                    if (rooms[k] <= 0)
                        continue;
                    sizes.Add(rooms[k]);
                    sliceOf.Add(i);
                    roomOf.Add(k);
                    berths += rooms[k];
                }
            }
            int boat = 0;
            if (lifeboat)
                boat = berths == 0 ? Math.Min(people, Lifeboat.MaxAboard)
                    : Math.Min(Rand.RangeInclusive(0, Lifeboat.MaxAboard), Mathf.CeilToInt(people / 2f));
            if (berths == 0)
            {
                // A ship with no quarters at all: everyone else was somewhere in the first piece.
                if (people > boat && slices.Count > 0)
                    slices[0].spare = people - boat;
                return boat;
            }
            int[] aboard = new int[sizes.Count];
            for (int p = boat; p < people; p++)
            {
                float total = 0f;
                for (int i = 0; i < sizes.Count; i++)
                    total += Mathf.Max(0.05f, sizes[i] - aboard[i]);
                float r = Rand.Value * total;
                int pick = sizes.Count - 1;
                for (int i = 0; i < sizes.Count; i++)
                {
                    r -= Mathf.Max(0.05f, sizes[i] - aboard[i]);
                    if (r <= 0f)
                    {
                        pick = i;
                        break;
                    }
                }
                aboard[pick]++;
            }
            for (int i = 0; i < sizes.Count; i++)
                slices[sliceOf[i]].crew[roomOf[i]] = aboard[i];
            return boat;
        }

        /// <summary>A piece that carries nobody (the one that came down elsewhere: they are long gone).</summary>
        public static void Empty(SliceSpec s)
        {
            s.crew = new List<int>();
            int n = s.blueprint.NullOrEmpty() ? s.modules.Count : 1;
            for (int i = 0; i < n; i++)
                s.crew.Add(0);
        }

        /// <summary>People whose piece (or lifeboat) was lost go in this one, if it has a room for them.</summary>
        public static void TakeStranded(SliceSpec s, bool colonistsAboard)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w == null || w.stranded <= 0 || s == null || s == w.missing || s.enemy || s.passengers >= 0 || s.crew == null)
                return;
            List<int> rooms = Rooms(s, colonistsAboard);
            for (int i = 0; i < rooms.Count && i < s.crew.Count; i++)
            {
                if (rooms[i] <= 0)
                    continue;
                s.crew[i] += w.stranded;
                w.stranded = 0;
                return;
            }
        }

        /// <summary>Nowhere to land: its people are still to come down.</summary>
        public static void Strand(int people)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            if (w != null && people > 0)
                w.stranded += people;
        }

        /// <summary>The room about to be filled: how many people it gets. Call <see cref="End"/> after.</summary>
        public static void Begin(SliceSpec s, int room)
        {
            CrewMaker.Quota = s != null && s.crew != null && room < s.crew.Count ? (int?)s.crew[room] : null;
        }

        public static void End()
        {
            // Nobody asked for them (the room was wrecked): they turn up with the next piece.
            if (CrewMaker.Quota.HasValue)
                Strand(CrewMaker.Quota.Value);
            CrewMaker.Quota = null;
        }
    }
}
