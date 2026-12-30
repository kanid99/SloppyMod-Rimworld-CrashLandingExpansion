using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// The people aboard a crashed module: sometimes a whole family (a couple and their children, one surname, one
    /// xenotype, the children's genes inherited from both parents), otherwise unrelated crew. Survivors are
    /// factionless and join the colony when rescued, like refugee pod survivors; if Crash Landing puts the whole
    /// ship in the player's faction, they are the player's already.
    /// </summary>
    public static class CrewMaker
    {
        const float FamilyChance = 0.4f;

        static PassengerMode Passengers
        {
            get
            {
                ScenPart_CrashLanding s = ScenPart_CrashLanding.Current;
                return s != null ? s.passengers : PassengerMode.Mixed;
            }
        }

        static XenotypeMode Xenotypes
        {
            get
            {
                ScenPart_CrashLanding s = ScenPart_CrashLanding.Current;
                return s != null && ModsConfig.BiotechActive ? s.xenotypes : XenotypeMode.Usual;
            }
        }

        /// <summary>The xenotype the scenario asks for (null: as the generator would have it).</summary>
        public static XenotypeDef ForcedXenotype()
        {
            if (FromThePast)
                return ModsConfig.BiotechActive ? XenotypeDefOf.Baseliner : null;   // no gene work in 1650
            switch (Xenotypes)
            {
                case XenotypeMode.Baseliners:
                    return XenotypeDefOf.Baseliner;
                case XenotypeMode.Random:
                    List<XenotypeDef> all = DefDatabase<XenotypeDef>.AllDefsListForReading;
                    return all.Count > 0 ? all.RandomElement() : null;
                default:
                    return null;
            }
        }

        /// <summary>Kinds of people for each sort of ship, with weights.</summary>
        static readonly Dictionary<PassengerType, string[]> Kinds = new Dictionary<PassengerType, string[]>
        {
            { PassengerType.Colonists, new[] { "Colonist:6", "SpaceRefugee_Clothed:3", "Villager:1" } },
            { PassengerType.Travellers, new[] { "SpaceRefugee_Clothed:5", "Villager:3", "Drifter:2" } },
            { PassengerType.Liner, new[] { "Town_Councilman:4", "Town_Trader:3", "Villager:2", "SpaceRefugee_Clothed:1" } },
            { PassengerType.Commercial, new[] { "Town_Trader:4", "Villager:3", "Town_Guard:2", "SpaceRefugee_Clothed:1" } },
            { PassengerType.Military, new[] { "Mercenary_Gunner:5", "Mercenary_Sniper:2", "Mercenary_Heavy:2", "Mercenary_Slasher:2", "Town_Guard:2", "Mercenary_Elite:0.5" } },
            { PassengerType.Pirates, new[] { "Pirate:5", "Scavenger:3", "Thrasher:2", "Drifter:2", "Mercenary_Gunner:1", "Grenadier_Destructive:0.7", "PirateBoss:0.3" } },
        };

        /// <summary>While a piece of another ship lands: its people instead of this game's ship's.</summary>
        public static PassengerType? Override;

        /// <summary>After a temporal anomaly: everyone aboard is from the 17th century.</summary>
        public static bool FromThePast
        {
            get { return CrashReasons.Current == CrashReason.TemporalAnomaly && !Override.HasValue; }
        }

        static readonly string[] OldWeapons = { "MeleeWeapon_LongSword", "MeleeWeapon_Gladius", "MeleeWeapon_Mace", "MeleeWeapon_Knife", "MeleeWeapon_Spear", "Bow_Short", "Bow_Recurve", "Bow_Great" };

        /// <summary>Undyed wool and linen, and what bark, madder and woad make of them.</summary>
        static readonly Color[] OldDyes =
        {
            new Color(0.62f, 0.54f, 0.42f), new Color(0.47f, 0.37f, 0.27f), new Color(0.36f, 0.29f, 0.23f), new Color(0.72f, 0.67f, 0.56f),
            new Color(0.45f, 0.27f, 0.22f), new Color(0.33f, 0.38f, 0.30f), new Color(0.33f, 0.38f, 0.46f), new Color(0.40f, 0.39f, 0.37f),
        };

        static bool Wear(Pawn p, string name)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(name);
            if (def == null || p.apparel == null || !def.IsApparel || !def.apparel.developmentalStageFilter.Has(p.DevelopmentalStage)
                || !ApparelUtility.HasPartsToWear(p, def) || !p.apparel.CanWearWithoutDroppingAnything(def))
                return false;
            ThingDef stuff = null;
            if (def.MadeFromStuff)
            {
                stuff = ThingDefOf.Cloth;
                if (!GenStuff.AllowedStuffsFor(def).Contains(stuff))
                    stuff = GenStuff.DefaultStuffFor(def);
            }
            Apparel a = ThingMaker.MakeThing(def, stuff) as Apparel;
            if (a == null)
                return false;
            if (a.TryGetComp<CompColorable>() != null)
                a.SetColor(OldDyes.RandomElement(), false);
            p.apparel.Wear(a, false);
            return true;
        }

        /// <summary>A homespun tunic, often a robe or a cloak over it, now and then a hood.</summary>
        static void DressForThePast(Pawn p)
        {
            if (!Wear(p, "Apparel_TribalA"))
                Wear(p, "Apparel_KidTribal");
            if (Rand.Chance(0.75f))
                Wear(p, Rand.Chance(0.6f) ? "Apparel_Robe" : "Apparel_Cape");
            if (Rand.Chance(0.25f))
                Wear(p, "Apparel_HatHood");
        }

        /// <summary>
        /// Someone out of the 17th century: homespun clothes and a blade or a bow instead of their own gear, and
        /// a life of that time behind them (PastLives), little of science, nothing of guns.
        /// </summary>
        public static void Antiquate(Pawn p)
        {
            // No gene work in 1650.
            if (ModsConfig.BiotechActive && p.genes != null && p.genes.Xenotype != XenotypeDefOf.Baseliner)
                p.genes.SetXenotype(XenotypeDefOf.Baseliner);
            if (p.apparel != null)
                p.apparel.DestroyAll();
            if (p.equipment != null)
                p.equipment.DestroyAllEquipment();
            if (p.inventory != null)
                p.inventory.DestroyAll();
            DressForThePast(p);
            if (p.equipment != null && p.ageTracker.AgeBiologicalYears >= 16 && Rand.Chance(0.45f))
            {
                ThingDef w = DefDatabase<ThingDef>.GetNamedSilentFail(OldWeapons.RandomElement());
                if (w != null)
                    p.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(w, w.MadeFromStuff ? GenStuff.DefaultStuffFor(w) : null));
            }
            if (p.skills == null)
                return;
            PastLives.Give(p);
            // Little of science and nothing of guns, unless their trade was books or the bow.
            Cap(p, SkillDefOf.Intellectual, 4 + PastLives.Gain(p, SkillDefOf.Intellectual));
            Cap(p, SkillDefOf.Shooting, 3 + PastLives.Gain(p, SkillDefOf.Shooting));
        }

        static void Cap(Pawn p, SkillDef def, int max)
        {
            SkillRecord r = p.skills.GetSkill(def);
            if (r != null && !r.TotallyDisabled && r.Level > max)
                r.Level = max;
        }

        static PassengerType Type
        {
            get
            {
                if (Override.HasValue)
                    return Override.Value;
                GameComponent_ShipWreck w = GameComponent_ShipWreck.Get();
                return w != null ? w.passengers : PassengerType.Travellers;
            }
        }

        /// <summary>One of the kinds of people this ship carried (a space refugee if none is loaded).</summary>
        static PawnKindDef Kind()
        {
            if (FromThePast)
            {
                PawnKindDef v = DefDatabase<PawnKindDef>.GetNamedSilentFail("Villager");
                return v ?? PawnKindDefOf.SpaceRefugee;
            }
            string[] list;
            if (!Kinds.TryGetValue(Type, out list))
                return PawnKindDefOf.SpaceRefugee;
            List<PawnKindDef> kinds = new List<PawnKindDef>();
            List<float> weights = new List<float>();
            float total = 0f;
            foreach (string entry in list)
            {
                string[] kv = entry.Split(':');
                PawnKindDef k = DefDatabase<PawnKindDef>.GetNamedSilentFail(kv[0]);
                float w = 1f;
                if (kv.Length > 1)
                    float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out w);
                if (k == null || k.RaceProps == null || !k.RaceProps.Humanlike)
                    continue;
                kinds.Add(k);
                weights.Add(w);
                total += w;
            }
            if (kinds.Count == 0)
                return PawnKindDefOf.SpaceRefugee;
            float r = Rand.Value * total;
            for (int i = 0; i < kinds.Count; i++)
            {
                r -= weights[i];
                if (r <= 0f)
                    return kinds[i];
            }
            return kinds[kinds.Count - 1];
        }

        static Pawn Stranger()
        {
            PawnGenerationRequest r = new PawnGenerationRequest(Kind(), null);
            XenotypeDef x = ForcedXenotype();
            if (x != null)
                r.ForcedXenotype = x;
            return PawnGenerator.GeneratePawn(r);
        }

        /// <summary>Exactly how many people the room being filled gets, from the passenger list (null: as usual).</summary>
        public static int? Quota;

        /// <summary>While a piece lands: everyone generated for it.</summary>
        public static List<Pawn> Landed;

        public static List<Pawn> Generate(int crewMin, int crewMax, int maxPeople, Faction shipFaction)
        {
            if (Quota.HasValue)
            {
                crewMin = crewMax = maxPeople = Quota.Value;
                Quota = 0;
            }
            else
            {
                // As full as the ship was.
                crewMin = CrashSettings.People(crewMin);
                crewMax = Math.Max(crewMin, CrashSettings.People(crewMax));
                maxPeople = Math.Min(maxPeople, Math.Max(crewMax, 0));
            }
            if (maxPeople <= 0 || crewMax <= 0)
                return new List<Pawn>();
            List<Pawn> people = null;
            PassengerMode mode = Passengers;
            float familyChance = mode == PassengerMode.Families ? 1f : mode == PassengerMode.Strangers ? 0f : FamilyChance;
            if (maxPeople >= 2 && Rand.Chance(familyChance))
            {
                try
                {
                    people = Family(maxPeople);
                }
                catch (Exception e)
                {
                    Log.Warning("[Crash Landing Expansion] Couldn't generate a family, using unrelated crew: " + e.Message);
                    people = null;
                }
            }
            if (people == null)
            {
                people = new List<Pawn>();
                int n = Math.Min(maxPeople, Rand.RangeInclusive(crewMin, crewMax));
                for (int i = 0; i < n; i++)
                    people.Add(Stranger());
            }
            // A family smaller than the crew asked for travelled with others: more families, if that's who was aboard.
            int want = Math.Min(maxPeople, crewMin);
            while (people.Count < want)
            {
                List<Pawn> more = null;
                if (mode == PassengerMode.Families && want - people.Count >= 2)
                {
                    try
                    {
                        more = Family(Math.Min(maxPeople, want) - people.Count);
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[Crash Landing Expansion] Couldn't generate a family: " + e.Message);
                    }
                }
                if (more != null && more.Count > 0)
                    people.AddRange(more);
                else
                    people.Add(Stranger());
            }
            foreach (Pawn p in people)
            {
                if (FromThePast)
                    Antiquate(p);
                Prepare(p, shipFaction);
                // A metalhorror aboard: some of the survivors already carry it, the first of them for certain.
                GameComponent_ShipWreck wreck = GameComponent_ShipWreck.Get();
                if (ModsConfig.AnomalyActive && wreck != null && wreck.reason == CrashReason.AnomalyOutbreak && !Override.HasValue && shipFaction != Faction.OfPlayer   // never the crew who start with you
                    && wreck.Outbreak == OutbreakKind.Metalhorror && (!wreck.outbreakSeen || Rand.Chance(0.15f)))
                {
                    try
                    {
                        MetalhorrorUtility.Infect(p, null, "InsectImplant", null);
                        wreck.outbreakSeen = true;
                    }
                    catch (Exception e)
                    {
                        Log.Warning("[Crash Landing Expansion] Couldn't infect a passenger: " + e.Message);
                    }
                }
            }
            if (Landed != null)
                Landed.AddRange(people);
            return people;
        }

        static void Prepare(Pawn p, Faction shipFaction)
        {
            if (shipFaction == Faction.OfPlayer)
            {
                if (p.Faction != Faction.OfPlayer)
                    p.SetFaction(Faction.OfPlayer);
                return;
            }
            if (GameComponent_Survivors.Independent)
            {
                // Off a later ship: nobody's but their own, with a few days' food on them.
                Faction folk = GameComponent_Survivors.Folk();
                if (p.Faction != folk)
                    p.SetFaction(folk);
                if (p.guest != null)
                    p.guest.Recruitable = true;
                if (p.inventory != null)
                {
                    Thing meals = ThingMaker.MakeThing(ThingDefOf.MealSurvivalPack);
                    meals.stackCount = 3;
                    p.inventory.innerContainer.TryAdd(meals);
                }
                return;
            }
            if (p.Faction != null)
                p.SetFaction(null);
            if (p.guest != null)
                p.guest.Recruitable = true;
            if (p.mindState != null)
                p.mindState.WillJoinColonyIfRescued = true;
        }

        static PawnGenerationRequest Request(Gender gender, float age, string lastName)
        {
            // Grown-ups are the ship's sort of people; children are just children.
            PawnGenerationRequest r = new PawnGenerationRequest(age >= 18f ? Kind() : PawnKindDefOf.SpaceRefugee, null);
            r.CanGeneratePawnRelations = false;
            r.FixedGender = gender;
            r.FixedBiologicalAge = age;
            r.FixedChronologicalAge = age;
            if (lastName != null)
                r.FixedLastName = lastName;
            return r;
        }

        static string LastName(Pawn p)
        {
            NameTriple n = p.Name as NameTriple;
            return n != null ? n.Last : null;
        }

        static List<Pawn> Family(int maxPeople)
        {
            List<Pawn> family = new List<Pawn>();
            float fatherAge = Rand.Range(28f, 46f);
            PawnGenerationRequest fr = Request(Gender.Male, fatherAge, null);
            XenotypeDef forced = ForcedXenotype();
            if (forced != null)
                fr.ForcedXenotype = forced;   // the mother takes the father's, the children inherit
            Pawn father = PawnGenerator.GeneratePawn(fr);
            string surname = LastName(father);

            float motherAge = Mathf.Clamp(fatherAge + Rand.Range(-6f, 4f), 26f, 45f);
            PawnGenerationRequest mr = Request(Gender.Female, motherAge, surname);
            XenotypeDef xeno = ModsConfig.BiotechActive && father.genes != null ? father.genes.Xenotype : null;
            if (xeno != null)
                mr.ForcedXenotype = xeno;          // a couple of the same people
            Pawn mother = PawnGenerator.GeneratePawn(mr);
            father.relations.AddDirectRelation(PawnRelationDefOf.Spouse, mother);
            family.Add(father);
            family.Add(mother);

            // Without Biotech there are no children under 13, so only teenagers, and only for older parents.
            float youngerParent = Mathf.Min(fatherAge, motherAge);
            float minChild = ModsConfig.BiotechActive ? 3f : 13f;
            float maxChild = Mathf.Min(17.5f, youngerParent - 18f);
            int kids = maxChild > minChild ? Rand.RangeInclusive(1, 3) : 0;
            kids = Math.Min(kids, maxPeople - family.Count);
            for (int i = 0; i < kids; i++)
            {
                PawnGenerationRequest cr = Request(Rand.Bool ? Gender.Male : Gender.Female, Rand.Range(minChild, maxChild), surname);
                cr.AllowedDevelopmentalStages = DevelopmentalStage.Child | DevelopmentalStage.Adult;
                XenotypeDef childXeno = null;
                if (ModsConfig.BiotechActive && father.genes != null && mother.genes != null)
                {
                    // The children carry what their parents pass on: the xenotype itself when it breeds true,
                    // otherwise just the parents' inheritable genes (skin, hair and the like) on a baseliner.
                    XenotypeDef fx = father.genes.Xenotype;
                    XenotypeDef mx = mother.genes.Xenotype;
                    if (fx != null && fx == mx && fx.inheritable)
                        childXeno = fx;
                    cr.ForcedXenotype = childXeno ?? XenotypeDefOf.Baseliner;
                    if (childXeno == null)
                        cr.ForcedEndogenes = PregnancyUtility.GetInheritedGenes(father, mother);
                }
                Pawn child = PawnGenerator.GeneratePawn(cr);
                child.relations.AddDirectRelation(PawnRelationDefOf.Parent, father);
                child.relations.AddDirectRelation(PawnRelationDefOf.Parent, mother);
                family.Add(child);
            }
            return family;
        }

        static readonly DamageDef[] Hits = { DamageDefOf.Blunt, DamageDefOf.Blunt, DamageDefOf.Crush, DamageDefOf.Cut, DamageDefOf.Scratch };

        /// <summary>A few knocks: bruises, cuts, maybe a cracked bone.</summary>
        /// <summary>Knocked down in the crash, as hard as the ship hit: downed, or a few knocks if it came down soft.</summary>
        public static void Down(Pawn p, bool allowBleedingWounds)
        {
            if (Rand.Chance(CrashSettings.Damage))
                HealthUtility.DamageUntilDowned(p, allowBleedingWounds);
            else
                Hurt(p, 2, 6);
        }

        public static void Hurt(Pawn p, int hits, int maxDamage)
        {
            hits = CrashSettings.Count(hits);
            for (int i = 0; i < hits && !p.Dead; i++)
                p.TakeDamage(new DamageInfo(Hits.RandomElement(), Rand.RangeInclusive(2, maxDamage)));
        }

        /// <summary>
        /// The module's deck, while its contents are being placed: people and animals are set down on it, inside
        /// the walls, rather than anywhere near (which could be outside the hull).
        /// </summary>
        public static List<IntVec3> Floor;

        public static void Spawn(Pawn p, IntVec3 near, Map map)
        {
            IntVec3 best = IntVec3.Invalid;
            if (Floor != null)
            {
                float bestDist = float.MaxValue;
                foreach (IntVec3 c in Floor)
                {
                    if (!c.InBounds(map) || !c.Standable(map) || c.GetFirstPawn(map) != null)
                        continue;
                    float d = c.DistanceToSquared(near) + Rand.Value;
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = c;
                    }
                }
            }
            if (!best.IsValid)
                best = CellFinder.RandomClosewalkCellNear(near, map, 2);
            GenSpawn.Spawn(p, best, map);
        }

        /// <summary>Dead in the crash: the body is left where they fell.</summary>
        public static void SpawnDead(Pawn p, IntVec3 near, Map map, List<Thing> bodies)
        {
            Spawn(p, near, map);
            Hurt(p, 3, 12);
            if (!p.Dead)
                p.Kill(null);
            if (p.Corpse != null)
                bodies.Add(p.Corpse);
        }
    }
}
