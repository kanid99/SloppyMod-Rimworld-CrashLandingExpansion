using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public enum PassengerMode { Mixed, Families, Strangers }
    public enum XenotypeMode { Usual, Baseliners, Random }
    /// <summary>What sort of people were aboard. Every ship of ours says so itself; only a blueprint ship has to be told.</summary>
    public enum PassengerType { Auto, Colonists, Travellers, Liner, Commercial, Military, Pirates }

    /// <summary>
    /// Before choosing colonists: which ship it was (any of them, or one in particular) and who was aboard
    /// (families or strangers, baseliners or any xenotype).
    /// </summary>
    public class Page_ShipSetup : Page
    {
        readonly ScenPart_CrashLanding part;
        Vector2 scroll;
        List<KeyValuePair<string, string>> ships;

        public Page_ShipSetup(ScenPart_CrashLanding part)
        {
            this.part = part;
        }

        public override string PageTitle
        {
            get { return "CLE_SetupTitle".Translate(); }
        }

        List<KeyValuePair<string, string>> Ships()
        {
            if (ships != null)
                return ships;
            ships = new List<KeyValuePair<string, string>>();
            // The ships this scenario can have (Shot Down: civilian ones).
            foreach (string name in part.designs)
            {
                ShipDesignDef d = ShipDesignDef.Named(name);
                if (d != null && !d.enemy)
                    ships.Add(new KeyValuePair<string, string>(d.defName, d.LabelCap + ": " + d.description));
            }
            if (BlueprintShip.Active && part.designs.Contains(BlueprintShip.Token))
                foreach (BlueprintShip b in BlueprintShip.All)
                    ships.Add(new KeyValuePair<string, string>("BTD:" + b.id, b.label.CapitalizeFirst() + " " + "CLE_SetupBlueprint".Translate()
                        + (b.description.NullOrEmpty() ? "" : ": " + b.description)));
            return ships;
        }

        public override void DoWindowContents(Rect rect)
        {
            DrawPageTitle(rect);
            Rect full = GetMainRect(rect);
            // Three sliders along the bottom: how full, what the cargo's worth, how hard it hit.
            Rect sliders = new Rect(full.x, full.yMax - 66f, full.width, 66f);
            Rect main = new Rect(full.x, full.y, full.width, full.height - 80f);
            Rect left = new Rect(main.x, main.y, main.width * 0.58f, main.height);
            Rect right = new Rect(left.xMax + 24f, main.y, main.width - left.width - 24f, main.height);

            // Which ship.
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(left.x, left.y, left.width, 32f), "CLE_SetupShip".Translate());
            Text.Font = GameFont.Small;
            List<KeyValuePair<string, string>> list = Ships();
            Rect outer = new Rect(left.x, left.y + 36f, left.width, left.height - 36f);
            // Each ship's row is as tall as its description needs.
            float wide = outer.width - 18f;
            string any = "CLE_SetupRandom".Translate() + ": " + "CLE_SetupRandomDesc".Translate();
            float tall = RowHeight(any, wide);
            for (int i = 0; i < list.Count; i++)
                tall += RowHeight(list[i].Value, wide);
            Widgets.BeginScrollView(outer, ref scroll, new Rect(0f, 0f, wide, tall));
            float ry = RowHeight(any, wide);
            Row(new Rect(0f, 0f, wide, ry), "", any);
            for (int i = 0; i < list.Count; i++)
            {
                float h = RowHeight(list[i].Value, wide);
                Row(new Rect(0f, ry, wide, h), list[i].Key, list[i].Value);
                ry += h;
            }
            Widgets.EndScrollView();

            // Who was aboard.
            float y = right.y;
            Rect head = new Rect(right.x, y, right.width, 32f);
            y = Heading(right, y, "CLE_SetupPassengers");
            TooltipHandler.TipRegion(head, "CLE_SetupNote".Translate());
            y = Radio(right, y, "CLE_SetupFamilies".Translate(), part.passengers == PassengerMode.Families, PassengerMode.Families);
            y = Radio(right, y, "CLE_SetupStrangers".Translate(), part.passengers == PassengerMode.Strangers, PassengerMode.Strangers);
            y = Radio(right, y, "CLE_SetupMixed".Translate(), part.passengers == PassengerMode.Mixed, PassengerMode.Mixed);
            if (!part.chosenShip.NullOrEmpty() && part.chosenShip.StartsWith("BTD:"))
            {
                // A blueprint is only a hull: it doesn't say who flew it.
                PassengerType now = part.passengerType == PassengerType.Auto ? PassengerType.Travellers : part.passengerType;
                if (Widgets.ButtonText(new Rect(right.x, y, right.width, 26f), "CLE_SetupCrewType".Translate(("CLE_Passengers_" + now).Translate())))
                {
                    List<FloatMenuOption> sorts = new List<FloatMenuOption>();
                    foreach (PassengerType t in Enum.GetValues(typeof(PassengerType)))
                    {
                        PassengerType local = t;
                        if (t != PassengerType.Auto)
                            sorts.Add(new FloatMenuOption(("CLE_Passengers_" + t).Translate(), delegate { part.passengerType = local; }));
                    }
                    Find.WindowStack.Add(new FloatMenu(sorts));
                }
                y += 28f;
            }
            y += 10f;
            if (ModsConfig.BiotechActive)
            {
                y = Heading(right, y, "CLE_SetupXenotypes");
                y = XenoRadio(right, y, "CLE_SetupBaseliners".Translate(), XenotypeMode.Baseliners);
                y = XenoRadio(right, y, "CLE_SetupRandomXeno".Translate(), XenotypeMode.Random);
                y = XenoRadio(right, y, "CLE_SetupUsualXeno".Translate(), XenotypeMode.Usual);
                y += 10f;
            }

            // Why it came down, or (Shot Down) who shot it down.
            bool shotDown = part.enemyDesigns.Count > 0;
            y = Heading(right, y, shotDown ? "CLE_SetupAttacker" : "CLE_SetupReason");
            if (shotDown)
            {
                y = EnemyRadio(right, y, "", "CLE_SetupAnyAttacker".Translate());
                foreach (string name in part.enemyDesigns)
                {
                    ShipDesignDef d = ShipDesignDef.Named(name);
                    if (d != null)
                        y = EnemyRadio(right, y, name, d.LabelCap);
                }
            }
            else
            {
                foreach (CrashReason r in Enum.GetValues(typeof(CrashReason)))
                {
                    if (!CrashReasons.Available(r))
                        continue;
                    if (Widgets.RadioButtonLabeled(new Rect(right.x, y, right.width, 24f), ("CLE_Reason_" + r).Translate(), part.crashReason == r))
                        part.crashReason = r;
                    y += Step;
                }
            }

            Widgets.DrawLineHorizontal(sliders.x, sliders.y - 8f, sliders.width);
            float w = (sliders.width - 48f) / 3f;
            Rect a = new Rect(sliders.x, sliders.y, w, sliders.height);
            Rect b = new Rect(a.xMax + 24f, sliders.y, w, sliders.height);
            Rect c = new Rect(b.xMax + 24f, sliders.y, w, sliders.height);

            // People aboard, as a number: up to what the chosen ship (or the biggest) holds.
            int cap = Capacity();
            int people = part.passengerCount < 0 ? cap : Math.Min(part.passengerCount, cap);
            Widgets.Label(new Rect(a.x, a.y, a.width, 24f), part.passengerCount < 0
                ? "CLE_SetupFillFull".Translate(cap) : "CLE_SetupFillCount".Translate(people));
            TooltipHandler.TipRegion(a, "CLE_SetupFillTip".Translate());
            float v = Widgets.HorizontalSlider(new Rect(a.x, a.y + 26f, a.width, 20f), people, 0f, cap, false, null, null, null, 1f);
            int nv = Mathf.RoundToInt(v);
            part.passengerCount = nv >= cap ? -1 : nv;
            Ends(a, "0", cap.ToString());

            // Cargo worth, in silver: a range up to twice what the chosen ship (or the richest) carries.
            float usual = Usual();
            float top = Mathf.Max(1000f, Mathf.Round(usual * 2f / 500f) * 500f);
            if (part.cargoSilver.max <= 0f)
                part.cargoSilver = new FloatRange(Mathf.Round(usual * 0.8f / 100f) * 100f, Mathf.Round(usual * 1.2f / 100f) * 100f);
            FloatRange worth = part.cargoSilver;
            Widgets.Label(new Rect(b.x, b.y, b.width, 24f), "CLE_SetupCargoSilver".Translate(worth.min.ToStringMoney(), worth.max.ToStringMoney()));
            Widgets.FloatRange(new Rect(b.x, b.y + 22f, b.width, 28f), 8820431, ref worth, 0f, top, null, ToStringStyle.Integer, 0f, GameFont.Tiny, Color.clear, 100f);
            part.cargoSilver = worth;
            Ends(b, 0f.ToStringMoney(), top.ToStringMoney());

            // How hard it hit.
            Widgets.Label(new Rect(c.x, c.y, c.width, 24f), "CLE_SetupDamage".Translate(Mathf.RoundToInt(part.damage * 100f)));
            part.damage = Widgets.HorizontalSlider(new Rect(c.x, c.y + 26f, c.width, 20f), part.damage, 0f, 1f, false, null, null, null, 0.05f);
            Ends(c, "CLE_SetupIntact".Translate(), "CLE_SetupWrecked".Translate());

            DoBottomButtons(rect);
        }

        /// <summary>The ends of a slider, small, under it.</summary>
        static void Ends(Rect r, string lo, string hi)
        {
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            Widgets.Label(new Rect(r.x, r.y + 48f, r.width / 2f, 18f), lo);
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(r.x + r.width / 2f, r.y + 48f, r.width / 2f, 18f), hi);
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        /// <summary>Plans for the ship picked (or every ship this scenario can have, if left to chance).</summary>
        List<ShipPlan> Plans()
        {
            List<ShipPlan> plans = new List<ShipPlan>();
            List<string> names = part.chosenShip.NullOrEmpty() ? part.designs : new List<string> { part.chosenShip };
            foreach (string n in names)
            {
                if (n.StartsWith("BTD:"))
                {
                    if (n == BlueprintShip.Token)
                        continue;
                    BlueprintShip bs = BlueprintShip.Named(n.Substring(4));
                    if (bs != null)
                        plans.Add(ShipPlan.Of(bs));
                    continue;
                }
                ShipDesignDef d = ShipDesignDef.Named(n);
                if (d != null && !d.enemy)
                    plans.Add(d.MakePlan());
            }
            return plans;
        }

        string plansFor;
        int capacity;
        float usualCargo;

        void Measure()
        {
            if (plansFor == part.chosenShip)
                return;
            bool back = plansFor == null;   // the page just opened: keep what was set on it before
            plansFor = part.chosenShip;
            capacity = 1;
            usualCargo = 0f;
            List<ShipPlan> plans = Plans();
            foreach (ShipPlan p in plans)
            {
                capacity = Math.Max(capacity, p.Capacity());
                usualCargo = Math.Max(usualCargo, p.CargoValue());
            }
            if (usualCargo <= 0f)
                usualCargo = 5000f;
            // A different ship: the cargo range starts over at what it usually carries.
            if (!back)
                part.cargoSilver = new FloatRange(0f, 0f);
        }

        int Capacity()
        {
            Measure();
            return capacity;
        }

        float Usual()
        {
            Measure();
            return usualCargo;
        }

        const float Step = 26f;

        static float Heading(Rect area, float y, string key)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(area.x, y, area.width, 32f), key.Translate());
            Text.Font = GameFont.Small;
            return y + 34f;
        }

        static float RowHeight(string text, float width)
        {
            return Mathf.Max(32f, Text.CalcHeight(text, width - 36f) + 10f);
        }

        void Row(Rect r, string key, string text)
        {
            bool on = part.chosenShip == key;
            if (on)
                Widgets.DrawHighlightSelected(r);
            else if (Mouse.IsOver(r))
                Widgets.DrawHighlight(r);
            Rect inner = r.ContractedBy(4f);
            Widgets.Label(new Rect(inner.x + 28f, inner.y, inner.width - 28f, inner.height), text);
            Widgets.RadioButton(new Vector2(inner.x, inner.y + 2f), on);
            if (Widgets.ButtonInvisible(r))
                part.chosenShip = key;
        }

        float Radio(Rect area, float y, string label, bool on, PassengerMode mode)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 24f), label, on))
                part.passengers = mode;
            return y + Step;
        }

        float EnemyRadio(Rect area, float y, string key, string label)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 24f), label, part.chosenEnemy == key))
                part.chosenEnemy = key;
            return y + Step;
        }

        float XenoRadio(Rect area, float y, string label, XenotypeMode mode)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 24f), label, part.xenotypes == mode))
                part.xenotypes = mode;
            return y + Step;
        }
    }
}
