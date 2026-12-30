using System.Xml;
using UnityEngine;
using Verse;

namespace CrashLandingExpansion
{
    /// <summary>
    /// Which Crash Landing this is: the original with its faults fixed, or Deluxe, with everything this mod adds.
    /// Read while the game loads (the XML patches depend on it), so a change takes a restart.
    /// </summary>
    public class CrashLandingExpansionSettings : ModSettings
    {
        public bool deluxe = true, pollution = true;

        /// <summary>Later crashes: how often (1: as Crash Landing has it), the chance one falls on the colony, whether a
        /// whole ship may, and the chance its survivors ask to join.</summary>
        public float crashFrequency = 1f, hitChance = 0.05f, joinChance = 0.35f;
        public bool wholeShips = true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref deluxe, "deluxe", true);
            Scribe_Values.Look(ref pollution, "pollution", true);
            Scribe_Values.Look(ref crashFrequency, "crashFrequency", 1f);
            Scribe_Values.Look(ref hitChance, "hitChance", 0.05f);
            Scribe_Values.Look(ref joinChance, "joinChance", 0.35f);
            Scribe_Values.Look(ref wholeShips, "wholeShips", true);
        }
    }

    public class CrashLandingExpansionMod : Mod
    {
        static CrashLandingExpansionSettings settings;
        static bool loadedDeluxe = true, loadedPollution = true;

        public static CrashLandingExpansionSettings Settings
        {
            get { return settings ?? (settings = new CrashLandingExpansionSettings()); }
        }

        /// <summary>What this session was loaded as, whatever has been ticked since.</summary>
        public static bool Deluxe
        {
            get { return loadedDeluxe; }
        }

        /// <summary>Pollution and toxic gas in place of the reactor's radiation (Biotech).</summary>
        public static bool Pollution
        {
            get { return loadedPollution && ModsConfig.BiotechActive; }
        }

        public CrashLandingExpansionMod(ModContentPack content) : base(content)
        {
            settings = GetSettings<CrashLandingExpansionSettings>();
            loadedDeluxe = settings.deluxe;
            loadedPollution = settings.pollution;
        }

        static bool Changed
        {
            get { return settings.deluxe != loadedDeluxe || settings.pollution != loadedPollution; }
        }

        public override string SettingsCategory()
        {
            return "Crash Landing Expansion";
        }

        public override void DoSettingsWindowContents(Rect inRect)
        {
            float h = tall > 0f ? tall : inRect.height;
            Rect view = new Rect(0f, 0f, inRect.width - (h > inRect.height ? 18f : 0f), h);
            Widgets.BeginScrollView(inRect, ref scroll, view);
            tall = Contents(view);
            Widgets.EndScrollView();
        }

        static Vector2 scroll;
        static float tall;

        /// <summary>A slider with its value in words over it.</summary>
        static float Slider(Rect inRect, ref float y, string label, string tip, float value, float max, float step)
        {
            Rect row = new Rect(inRect.x, y, inRect.width, 24f);
            Widgets.Label(row, label);
            TooltipHandler.TipRegion(row, tip);
            float v = Widgets.HorizontalSlider(new Rect(inRect.x, y + 24f, inRect.width * 0.6f, 20f), value, 0f, max);
            y += 48f;
            return Mathf.Round(v / step) * step;
        }

        static string Percent(float f)
        {
            return Mathf.RoundToInt(f * 100f) + "%";
        }

        static float Contents(Rect inRect)
        {
            float y = inRect.y;
            y = Choice(new Rect(inRect.x, y, inRect.width, 0f), "CLE_ModeVanilla", !settings.deluxe, delegate { settings.deluxe = false; });
            y = Choice(new Rect(inRect.x, y + 10f, inRect.width, 0f), "CLE_ModeDeluxe", settings.deluxe, delegate { settings.deluxe = true; });
            y += 18f;
            Rect row = new Rect(inRect.x, y, inRect.width, 28f);
            bool biotech = ModsConfig.BiotechActive;
            Widgets.CheckboxLabeled(row, "CLE_ModePollution".Translate(), ref settings.pollution, !biotech);
            y += 30f;
            string note = (biotech ? "CLE_ModePollutionTip" : "CLE_ModePollutionNoBiotech").Translate();
            GUI.color = Color.gray;
            Text.Font = GameFont.Small;
            float h = Text.CalcHeight(note, inRect.width - 20f);
            Widgets.Label(new Rect(inRect.x + 10f, y, inRect.width - 20f, h), note);
            GUI.color = Color.white;
            y += h + 16f;
            float f = settings.crashFrequency;
            settings.crashFrequency = Slider(inRect, ref y, f <= 0f ? "CLE_LaterNever".Translate() : "CLE_LaterFrequency".Translate(f.ToString("0.##")), "CLE_LaterFrequencyTip".Translate(), f, 4f, 0.25f);
            if (settings.deluxe)
            {
                settings.hitChance = Slider(inRect, ref y, "CLE_LaterHitChance".Translate(Percent(settings.hitChance)), "CLE_LaterHitChanceTip".Translate(), settings.hitChance, 0.5f, 0.01f);
                settings.joinChance = Slider(inRect, ref y, "CLE_LaterJoinChance".Translate(Percent(settings.joinChance)), "CLE_LaterJoinChanceTip".Translate(), settings.joinChance, 1f, 0.05f);
                row = new Rect(inRect.x, y, inRect.width, 28f);
                Widgets.CheckboxLabeled(row, "CLE_LaterWholeShips".Translate(), ref settings.wholeShips);
                y += 40f;
            }
            string saves = "CLE_ModeSaves".Translate();
            h = Text.CalcHeight(saves, inRect.width);
            Widgets.Label(new Rect(inRect.x, y, inRect.width, h), saves);
            y += h + 8f;
            if (Changed)
            {
                GUI.color = new Color(1f, 0.85f, 0.35f);
                Widgets.Label(new Rect(inRect.x, y, inRect.width, 30f), "CLE_ModeRestart".Translate());
                GUI.color = Color.white;
                y += 34f;
            }
            return y;
        }

        /// <summary>One of the two, as a box that can be clicked anywhere. Returns where it ends.</summary>
        static float Choice(Rect at, string key, bool on, System.Action pick)
        {
            const float pad = 12f;
            string title = key.Translate(), text = (key + "Text").Translate();
            Text.Font = GameFont.Small;
            float h = Text.CalcHeight(text, at.width - 2f * pad - 34f);
            Rect box = new Rect(at.x, at.y, at.width, h + 34f + 2f * pad);
            Widgets.DrawMenuSection(box);
            if (on)
                Widgets.DrawHighlightSelected(box);
            else
                Widgets.DrawHighlightIfMouseover(box);
            Widgets.RadioButton(new Vector2(box.x + pad, box.y + pad + 2f), on);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(box.x + pad + 34f, box.y + pad - 2f, box.width - 2f * pad - 34f, 32f), title);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(box.x + pad + 34f, box.y + pad + 32f, box.width - 2f * pad - 34f, h + 4f), text);
            if (Widgets.ButtonInvisible(box) && !on)
                pick();
            return box.yMax;
        }

        public override void WriteSettings()
        {
            base.WriteSettings();
            LaterCrash.Frequency();
            if (Changed && Find.WindowStack != null)
                Find.WindowStack.Add(new Dialog_MessageBox("CLE_ModeRestartAsk".Translate(), "CLE_ModeRestartNow".Translate(), GenCommandLine.Restart, "CLE_ModeRestartLater".Translate()));
        }
    }

    /// <summary>
    /// An XML patch for one way of running the mod: &lt;when&gt; is Deluxe or Pollution. Applies match if the mod was
    /// loaded that way, else nomatch.
    /// </summary>
    public class PatchOperationWhen : PatchOperation
    {
        string when;
        PatchOperation match, nomatch;

        protected override bool ApplyWorker(XmlDocument xml)
        {
            bool yes = when == "Pollution" ? CrashLandingExpansionMod.Pollution : CrashLandingExpansionMod.Deluxe;
            PatchOperation run = yes ? match : nomatch;
            return run == null || run.Apply(xml);
        }
    }
}
