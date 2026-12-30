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

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref deluxe, "deluxe", true);
            Scribe_Values.Look(ref pollution, "pollution", true);
        }
    }

    public class CrashLandingExpansionMod : Mod
    {
        static CrashLandingExpansionSettings settings;
        static bool loadedDeluxe = true, loadedPollution = true;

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
            string saves = "CLE_ModeSaves".Translate();
            h = Text.CalcHeight(saves, inRect.width);
            Widgets.Label(new Rect(inRect.x, y, inRect.width, h), saves);
            y += h + 8f;
            if (Changed)
            {
                GUI.color = new Color(1f, 0.85f, 0.35f);
                Widgets.Label(new Rect(inRect.x, y, inRect.width, 30f), "CLE_ModeRestart".Translate());
                GUI.color = Color.white;
            }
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
