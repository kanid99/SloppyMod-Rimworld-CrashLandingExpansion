using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI.Group;

namespace CrashLandingExpansion
{
    /// <summary>
    /// When something got loose aboard, each piece of the ship comes down with one or two of its guards still in it,
    /// armed as that sort of ship arms them. They are on the colony's side: they hold their piece and fight. Once the
    /// ship is all down and nothing hostile is left, they ask to join.
    /// </summary>
    public static class ShipGuards
    {
        /// <summary>What each sort of ship issues its guards with, and keeps in its armory.</summary>
        static readonly Dictionary<PassengerType, string[]> Issue = new Dictionary<PassengerType, string[]>
        {
            { PassengerType.Colonists, new[] { "Gun_BoltActionRifle", "Gun_BoltActionRifle", "Gun_PumpShotgun", "Gun_PumpShotgun", "Gun_Revolver", "Gun_Autopistol" } },
            { PassengerType.Travellers, new[] { "Gun_Autopistol", "Gun_Autopistol", "Gun_Revolver", "Gun_PumpShotgun", "Gun_MachinePistol" } },
            { PassengerType.Liner, new[] { "Gun_MachinePistol", "Gun_MachinePistol", "Gun_Autopistol", "Gun_HeavySMG", "Gun_ChainShotgun" } },
            { PassengerType.Commercial, new[] { "Gun_PumpShotgun", "Gun_PumpShotgun", "Gun_HeavySMG", "Gun_MachinePistol", "Gun_BoltActionRifle" } },
            { PassengerType.Military, new[] { "Gun_AssaultRifle", "Gun_AssaultRifle", "Gun_AssaultRifle", "Gun_LMG", "Gun_SniperRifle", "Gun_ChargeRifle" } },
            { PassengerType.Pirates, new[] { "Gun_HeavySMG", "Gun_HeavySMG", "Gun_ChainShotgun", "Gun_LMG", "Gun_AssaultRifle", "Gun_MachinePistol" } },
        };

        /// <summary>In the armory only: nothing to let off in a corridor.</summary>
        static readonly Dictionary<PassengerType, string[]> Racked = new Dictionary<PassengerType, string[]>
        {
            { PassengerType.Military, new[] { "Weapon_GrenadeFrag", "Gun_ChargeRifle", "Gun_ChargeLance" } },
            { PassengerType.Pirates, new[] { "Weapon_GrenadeFrag", "Weapon_GrenadeMolotov" } },
        };

        public static PassengerType ShipType
        {
            get
            {
                GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
                return w != null && Issue.ContainsKey(w.passengers) ? w.passengers : PassengerType.Travellers;
            }
        }

        static List<ThingDef> Find_(string[] names)
        {
            List<ThingDef> found = new List<ThingDef>();
            foreach (string n in names)
            {
                ThingDef d = DefDatabase<ThingDef>.GetNamedSilentFail(n);
                if (d != null)
                    found.Add(d);
            }
            return found;
        }

        /// <summary>What such a ship hands out to its people.</summary>
        public static List<ThingDef> Issued(PassengerType type)
        {
            return Find_(Issue[type]);
        }

        /// <summary>Everything such a ship keeps in its armory.</summary>
        public static List<ThingDef> Arms(PassengerType type)
        {
            List<ThingDef> all = Find_(Issue[type]);
            string[] more;
            if (Racked.TryGetValue(type, out more))
                all.AddRange(Find_(more));
            return all;
        }

        /// <summary>A few vests and helmets hang beside the guns.</summary>
        public static void StockArmor(Map map, List<IntVec3> spots)
        {
            List<ThingDef> armor = Find_(new[] { "Apparel_FlakVest", ShipType == PassengerType.Military ? "Apparel_AdvancedHelmet" : "Apparel_SimpleHelmet" });
            armor.AddRange(Find_(new[] { "CLE_GuardUniform", "CLE_GuardHelmet" }));
            foreach (ThingDef d in armor)
            {
                int n = d.defName.StartsWith("CLE_") ? 1 : Rand.RangeInclusive(1, 3);
                for (int i = 0; i < n; i++)
                {
                    Thing piece = Make(d);
                    if (d.defName.StartsWith("CLE_"))
                        Dress(piece, ShipType);
                    Thing placed;
                    if (GenPlace.TryPlaceThing(piece, spots.RandomElement(), map, ThingPlaceMode.Near, out placed))
                        placed.SetForbidden(true, false);
                }
            }
        }

        static Thing Make(ThingDef def)
        {
            Thing t = ThingMaker.MakeThing(def, def.MadeFromStuff ? GenStuff.DefaultStuffFor(def) : null);
            CompQuality q = t.TryGetComp<CompQuality>();
            if (q != null)
                q.SetQuality(QualityCategory.Normal, ArtGenerationContext.Outsider);
            return t;
        }

        /// <summary>The line's colors. A ship of settlers keeps the navy it was made in.</summary>
        static void Dress(Thing uniform, PassengerType type)
        {
            Color c;
            switch (type)
            {
                case PassengerType.Commercial: c = new Color(0.69f, 0.36f, 0.16f); break;   // work orange
                case PassengerType.Liner: c = new Color(0.49f, 0.15f, 0.20f); break;        // burgundy
                case PassengerType.Military: c = new Color(0.36f, 0.38f, 0.26f); break;     // olive
                case PassengerType.Pirates: c = new Color(0.20f, 0.20f, 0.21f); break;      // black
                case PassengerType.Travellers: c = new Color(0.47f, 0.53f, 0.56f); break;   // pale blue-grey
                default: return;
            }
            CompColorable paint = uniform.TryGetComp<CompColorable>();
            if (paint != null)
                paint.SetColor(c);
        }

        static void Arm(Pawn p, PassengerType type)
        {
            // The ship's own uniform; a warship's guards always have the helmet on.
            string[] worn = type == PassengerType.Military || Rand.Chance(0.6f) ? new[] { "CLE_GuardUniform", "CLE_GuardHelmet" } : new[] { "CLE_GuardUniform" };
            foreach (ThingDef d in Find_(worn))
            {
                if (p.apparel == null || !ApparelUtility.HasPartsToWear(p, d))
                    continue;
                Apparel a = (Apparel)Make(d);
                Dress(a, type);
                p.apparel.Wear(a, false);
            }
            List<ThingDef> guns = Find_(Issue[type]);
            if (guns.Count == 0 || p.equipment == null)
                return;
            p.equipment.DestroyAllEquipment();
            p.equipment.AddEquipment((ThingWithComps)Make(guns.RandomElement()));
        }

        /// <summary>One or two of them in a piece that has just landed.</summary>
        public static void Land(Map map, CellRect area)
        {
            GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
            PawnKindDef kind = DefDatabase<PawnKindDef>.GetNamedSilentFail("CLE_ShipGuard");
            Faction security = ModsConfig.AnomalyActive ? Marines.Allies("CLE_ShipSecurity") : null;
            if (w == null || kind == null || security == null)
                return;
            PassengerType type = ShipType;
            List<Pawn> squad = new List<Pawn>();
            for (int i = Rand.RangeInclusive(1, 2); i > 0; i--)
            {
                IntVec3 at;
                if (!CellFinder.TryFindRandomCellInsideWith(area, delegate (IntVec3 c) { return c.Standable(map) && c.GetFirstPawn(map) == null && SectionHull.IsDeck(map, c); }, out at)
                    && !CellFinder.TryFindRandomCellInsideWith(area, delegate (IntVec3 c) { return c.Standable(map) && c.GetFirstPawn(map) == null; }, out at))
                    break;
                try
                {
                    PawnGenerationRequest r = new PawnGenerationRequest(kind, security, PawnGenerationContext.NonPlayer, null, true);
                    r.MustBeCapableOfViolence = true;
                    r.CanGeneratePawnRelations = false;
                    r.AllowDowned = false;
                    XenotypeDef x = CrewMaker.ForcedXenotype();
                    if (x != null)
                        r.ForcedXenotype = x;
                    Pawn p = PawnGenerator.GeneratePawn(r);
                    Arm(p, type);
                    // Knocked about in the crash, but on their feet.
                    if (Rand.Bool)
                        CrewMaker.Hurt(p, 1, 4);
                    if (p.Dead)
                        continue;
                    GenSpawn.Spawn(p, at, map);
                    squad.Add(p);
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate a ship's guard: " + e.Message);
                }
            }
            if (squad.Count == 0)
                return;
            LordMaker.MakeNewLord(security, new LordJob_DefendPoint(area.CenterCell, 8f, 26f, false, false), map, squad);
            w.guards.AddRange(squad);
        }

        /// <summary>After the last piece is down, how long it has to stay quiet before the guards stand down.</summary>
        const int Quiet = 10000;

        public static void Tick(GameComponent_ShipWreck w)
        {
            w.guards.RemoveAll(delegate (Pawn p)
            {
                return p == null || p.Dead || p.Destroyed || p.Faction == null || p.Faction == Faction.OfPlayer || p.IsPrisoner;
            });
            if (w.guards.Count == 0 || w.ours.Count > 0 || w.QuietFor < Quiet)
                return;
            foreach (Map map in Find.Maps)
            {
                List<Pawn> here = w.guards.FindAll(delegate (Pawn p) { return p.Spawned && p.Map == map; });
                if (here.Count == 0 || GenHostility.AnyHostileActiveThreatToPlayer(map))
                    continue;
                w.guards.RemoveAll(delegate (Pawn p) { return here.Contains(p); });
                Letter_LifeboatJoin letter = new Letter_LifeboatJoin(here, map);
                letter.Label = "CLE_GuardsJoinLabel".Translate();
                letter.Text = "CLE_GuardsJoinText".Translate(here.Count, w.shipLabel.NullOrEmpty() ? "ship" : w.shipLabel);
                Find.LetterStack.ReceiveLetter(letter);
                return;
            }
        }
    }
}
