using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    public enum PassengerMode { Mixed, Families, Strangers }
    public enum XenotypeMode { Usual, Baseliners, Random }
    /// <summary>What sort of ship it was, and so what sort of people were aboard it.</summary>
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
            Rect sliders = new Rect(full.x, full.yMax - 64f, full.width, 64f);
            Rect main = new Rect(full.x, full.y, full.width, full.height - 76f);
            Rect left = new Rect(main.x, main.y, main.width * 0.58f, main.height);
            Rect right = new Rect(left.xMax + 24f, main.y, main.width - left.width - 24f, main.height);

            // Which ship.
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(left.x, left.y, left.width, 32f), "CLE_SetupShip".Translate());
            Text.Font = GameFont.Small;
            List<KeyValuePair<string, string>> list = Ships();
            bool shotDown = part.enemyDesigns.Count > 0;
            float below = shotDown ? 36f + 28f * (part.enemyDesigns.Count + 1) + 12f : 36f + 28f * Enum.GetValues(typeof(CrashReason)).Length + 12f;
            Rect outer = new Rect(left.x, left.y + 36f, left.width, left.height - 36f - below);
            float rowH = 54f;
            Rect view = new Rect(0f, 0f, outer.width - 18f, rowH * (list.Count + 1));
            Widgets.BeginScrollView(outer, ref scroll, view);
            Row(new Rect(0f, 0f, view.width, rowH), "", "CLE_SetupRandom".Translate() + ": " + "CLE_SetupRandomDesc".Translate());
            for (int i = 0; i < list.Count; i++)
                Row(new Rect(0f, rowH * (i + 1), view.width, rowH), list[i].Key, list[i].Value);
            Widgets.EndScrollView();

            // Why it came down, or (Shot Down) who shot it down.
            float ly = outer.yMax + 12f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(left.x, ly, left.width, 32f), (shotDown ? "CLE_SetupAttacker" : "CLE_SetupReason").Translate());
            Text.Font = GameFont.Small;
            ly += 36f;
            if (shotDown)
            {
                ly = EnemyRadio(left, ly, "", "CLE_SetupAnyAttacker".Translate());
                foreach (string name in part.enemyDesigns)
                {
                    ShipDesignDef d = ShipDesignDef.Named(name);
                    if (d != null)
                        ly = EnemyRadio(left, ly, name, d.LabelCap);
                }
            }
            else
            {
                foreach (CrashReason r in Enum.GetValues(typeof(CrashReason)))
                {
                    if (!CrashReasons.Available(r))
                        continue;
                    if (Widgets.RadioButtonLabeled(new Rect(left.x, ly, left.width, 26f), ("CLE_Reason_" + r).Translate(), part.crashReason == r))
                        part.crashReason = r;
                    ly += 28f;
                }
            }

            // Who was aboard.
            float y = right.y;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(right.x, y, right.width, 32f), "CLE_SetupPassengers".Translate());
            Text.Font = GameFont.Small;
            y += 36f;
            y = Radio(right, y, "CLE_SetupFamilies".Translate(), part.passengers == PassengerMode.Families, PassengerMode.Families);
            y = Radio(right, y, "CLE_SetupStrangers".Translate(), part.passengers == PassengerMode.Strangers, PassengerMode.Strangers);
            y = Radio(right, y, "CLE_SetupMixed".Translate(), part.passengers == PassengerMode.Mixed, PassengerMode.Mixed);
            y += 14f;
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(right.x, y, right.width, 32f), "CLE_SetupType".Translate());
            Text.Font = GameFont.Small;
            y += 34f;
            foreach (PassengerType t in Enum.GetValues(typeof(PassengerType)))
                y = TypeRadio(right, y, ("CLE_Passengers_" + t).Translate(), t);
            if (ModsConfig.BiotechActive)
            {
                y += 14f;
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(right.x, y, right.width, 32f), "CLE_SetupXenotypes".Translate());
                Text.Font = GameFont.Small;
                y += 36f;
                y = XenoRadio(right, y, "CLE_SetupBaseliners".Translate(), XenotypeMode.Baseliners);
                y = XenoRadio(right, y, "CLE_SetupRandomXeno".Translate(), XenotypeMode.Random);
                y = XenoRadio(right, y, "CLE_SetupUsualXeno".Translate(), XenotypeMode.Usual);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.6f);
            Widgets.Label(new Rect(right.x, y + 16f, right.width, 80f), "CLE_SetupNote".Translate());
            GUI.color = Color.white;

            Widgets.DrawLineHorizontal(sliders.x, sliders.y - 6f, sliders.width);
            float w = (sliders.width - 48f) / 3f;
            Rect a = new Rect(sliders.x, sliders.y, w, sliders.height);
            Rect b = new Rect(a.xMax + 24f, sliders.y, w, sliders.height);
            Rect c = new Rect(b.xMax + 24f, sliders.y, w, sliders.height);
            Widgets.Label(new Rect(a.x, a.y, a.width, 24f), "CLE_SetupFill".Translate(Mathf.RoundToInt(part.fill * 100f)));
            part.fill = Widgets.HorizontalSlider(new Rect(a.x, a.y + 28f, a.width, 24f), part.fill, 0f, 1f, false, null, "CLE_SetupEmpty".Translate(), "CLE_SetupFull".Translate(), 0.05f);
            Widgets.Label(new Rect(b.x, b.y, b.width, 24f), "CLE_SetupCargo".Translate(Mathf.RoundToInt(part.cargo.min * 100f), Mathf.RoundToInt(part.cargo.max * 100f)));
            Widgets.FloatRange(new Rect(b.x, b.y + 26f, b.width, 32f), 8820431, ref part.cargo, 0.1f, 2f, null, ToStringStyle.PercentZero, 0f, GameFont.Small, null, 0.05f);
            Widgets.Label(new Rect(c.x, c.y, c.width, 24f), "CLE_SetupDamage".Translate(Mathf.RoundToInt(part.damage * 100f)));
            part.damage = Widgets.HorizontalSlider(new Rect(c.x, c.y + 28f, c.width, 24f), part.damage, 0f, 1f, false, null, "CLE_SetupIntact".Translate(), "CLE_SetupWrecked".Translate(), 0.05f);

            DoBottomButtons(rect);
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
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 26f), label, on))
                part.passengers = mode;
            return y + 28f;
        }

        float EnemyRadio(Rect area, float y, string key, string label)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 26f), label, part.chosenEnemy == key))
                part.chosenEnemy = key;
            return y + 28f;
        }

        float TypeRadio(Rect area, float y, string label, PassengerType type)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 26f), label, part.passengerType == type))
                part.passengerType = type;
            return y + 28f;
        }

        float XenoRadio(Rect area, float y, string label, XenotypeMode mode)
        {
            if (Widgets.RadioButtonLabeled(new Rect(area.x, y, area.width, 26f), label, part.xenotypes == mode))
                part.xenotypes = mode;
            return y + 28f;
        }
    }
}
