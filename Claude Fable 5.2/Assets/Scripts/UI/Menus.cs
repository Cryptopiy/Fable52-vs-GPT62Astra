using UnityEngine;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>
    /// Screens the game cannot continue without, so they stay visible when F8 hides the HUD: main menu (W-84) over
    /// the living battlefield, with the choice of map, enemy AI and graphics preset (V-19); loading screen with
    /// progress (W-01); pause menu (Esc) and the Victory / Defeat screen (W-15). All in the theme of UiTheme (V-17).
    /// </summary>
    public sealed class Menus
    {
        readonly GameApp app;
        public readonly Canvas canvas;
        RectTransform mainMenu, loading, pause, end;
        Text loadingStage, endTitle, endBody, mapLabel, qualityLabel;
        RectTransform loadingFill;
        Image endBand;
        Button map5, map10, qualityHigh, qualityPerformance;
        Toggle aiToggle;
        int chosenMap = 5;
        bool chosenAi = true;
        public bool PauseOpen { get { return pause.gameObject.activeSelf; } }
        public bool AnyOpen { get { return mainMenu.gameObject.activeSelf || loading.gameObject.activeSelf || pause.gameObject.activeSelf || end.gameObject.activeSelf; } }

        static Text Header(Transform parent, string text, float x, float y, float w)
        {
            Text t = UiKit.LabelAt(parent, text, 14, x, y, w, 20f);
            t.color = UiTheme.Accent;
            t.fontStyle = FontStyle.Bold;
            RectTransform line = UiKit.Panel(parent, "Line", new Color(UiTheme.Accent.r, UiTheme.Accent.g, UiTheme.Accent.b, 0.35f), false);
            UiKit.At(line, x, y + 22f, w, 1.5f);
            return t;
        }

        static void Primary(Button b)
        {
            b.image.color = UiTheme.Accent;
            UiKit.Caption(b).fontStyle = FontStyle.Bold;
        }

        public Menus(GameApp app)
        {
            this.app = app;
            canvas = UiKit.CreateCanvas("Menus", 50);
            Transform root = canvas.transform;

            // ---- main menu: a panel at the left, the battlefield stays visible behind it
            mainMenu = UiKit.Panel(root, "MainMenu", new Color(0.01f, 0.02f, 0.04f, 0.12f));
            UiKit.Stretch(mainMenu);
            RectTransform shade = UiKit.Panel(mainMenu, "Shade", new Color(0.01f, 0.02f, 0.05f, 0.78f), false);
            shade.anchorMin = new Vector2(0f, 0f); shade.anchorMax = new Vector2(0f, 1f); shade.pivot = new Vector2(0f, 0.5f);
            shade.anchoredPosition = Vector2.zero; shade.sizeDelta = new Vector2(1250f, 0f);
            shade.GetComponent<Image>().sprite = UiTheme.fadeRight;
            RectTransform box = UiKit.Panel(mainMenu, "Box", UiKit.PanelColor);
            UiKit.Place(box, new Vector2(0f, 0.5f), 96f, 0f, 640f, 760f);
            Text title = UiKit.LabelAt(box, "WAR STRATEGY", 60, 48f, 40f, 560f, 76f);
            title.fontStyle = FontStyle.Bold;
            RectTransform bar = UiKit.Panel(box, "TitleBar", UiTheme.Accent, false);
            UiKit.At(bar, 50f, 122f, 150f, 4f);
            UiKit.LabelAt(box, "Land, air and sea against an adaptive enemy", 18, 50f, 136f, 540f, 26f).color = UiKit.DimText;

            Header(box, "MAP", 50f, 190f, 540f);
            map5 = UiKit.Button(box, Config.Map5.name, 50f, 224f, 264f, 58f, () => ChooseMap(5), "5 x 5 km map, 14 resource fields.  [1]", 21);
            map10 = UiKit.Button(box, Config.Map10.name, 326f, 224f, 264f, 58f, () => ChooseMap(10), "10 x 10 km map, 40 resource fields.  [2]", 21);
            mapLabel = UiKit.LabelAt(box, "", 14, 50f, 288f, 540f, 22f);
            mapLabel.color = UiKit.DimText;
            aiToggle = UiKit.Checkbox(box, "Enemy AI on at start", 50f, 320f, 400f, 38f, true, v => chosenAi = v, "Start with the enemy AI switched on. F3 toggles it at any time during the match.");

            Header(box, "GRAPHICS", 50f, 378f, 540f);
            qualityHigh = UiKit.Button(box, "High", 50f, 412f, 264f, 50f, () => ChooseQuality(Config.PresetHigh),
                "The full look: 4x anti-aliasing, soft shadows in four cascades, detailed terrain, ground scatter, all effects.", 19);
            qualityPerformance = UiKit.Button(box, "Performance", 326f, 412f, 264f, 50f, () => ChooseQuality(Config.PresetPerformance),
                "Cheaper: 2x anti-aliasing, short hard shadows, simpler terrain and water, fewer effects, no ground scatter.", 19);
            qualityLabel = UiKit.LabelAt(box, "", 14, 50f, 468f, 540f, 22f);
            qualityLabel.color = UiKit.DimText;

            Button start = UiKit.Button(box, "START", 50f, 520f, 540f, 76f, () => app.StartMatch(Config.MapById(chosenMap), chosenAi), "Generate the map and start the match.  [Enter]", 30);
            Primary(start);
            UiKit.Button(box, "Quit", 50f, 610f, 540f, 48f, () => app.Quit(0), "Leave the game.  [Esc]", 18);
            UiKit.LabelAt(box, "F1 debug overlay    F2 test panel    F3 enemy AI    F8 hide UI    F12 screenshot", 14, 0f, 700f, 640f, 24f, TextAnchor.MiddleCenter).color = UiKit.DimText;
            ChooseMap(5);
            SyncQuality();

            // ---- loading
            loading = UiKit.Panel(root, "Loading", new Color(0.02f, 0.03f, 0.05f, 1f));
            UiKit.Stretch(loading);
            RectTransform lf = UiKit.Panel(loading, "Box", UiKit.PanelColor);
            UiKit.Place(lf, new Vector2(0.5f, 0.5f), 0f, 0f, 860f, 230f);
            Text lt = UiKit.LabelAt(lf, "Generating the battlefield", 34, 0f, 38f, 860f, 50f, TextAnchor.MiddleCenter);
            lt.fontStyle = FontStyle.Bold;
            loadingFill = UiKit.Bar(lf, 80f, 112f, 700f, 22f, UiKit.AccentColor);
            loadingStage = UiKit.LabelAt(lf, "", 18, 0f, 150f, 860f, 30f, TextAnchor.MiddleCenter);
            loadingStage.color = UiKit.DimText;

            // ---- pause menu
            pause = UiKit.Panel(root, "Pause", new Color(0f, 0.01f, 0.03f, 0.6f));
            UiKit.Stretch(pause);
            RectTransform pb = UiKit.Panel(pause, "Box", UiKit.PanelColor);
            UiKit.Place(pb, new Vector2(0.5f, 0.5f), 0f, 0f, 460f, 380f);
            UiKit.LabelAt(pb, "PAUSED", 36, 0f, 30f, 460f, 48f, TextAnchor.MiddleCenter).fontStyle = FontStyle.Bold;
            RectTransform pl = UiKit.Panel(pb, "TitleBar", UiTheme.Accent, false);
            UiKit.At(pl, 180f, 86f, 100f, 3f);
            Primary(UiKit.Button(pb, "Resume", 60f, 116f, 340f, 60f, () => app.SetPauseMenu(false), "Back to the match.  [Esc]", 21));
            UiKit.Button(pb, "Restart", 60f, 190f, 340f, 56f, () => app.Restart(), "Start the same map again.", 20);
            UiKit.Button(pb, "Quit to main menu", 60f, 258f, 340f, 56f, () => app.ToMainMenu(), "Leave the match.", 20);

            // ---- victory / defeat
            end = UiKit.Panel(root, "End", new Color(0f, 0.01f, 0.03f, 0.66f));
            UiKit.Stretch(end);
            RectTransform eb = UiKit.Panel(end, "Box", UiKit.PanelColor);
            UiKit.Place(eb, new Vector2(0.5f, 0.5f), 0f, 0f, 640f, 470f);
            RectTransform band = UiKit.Panel(eb, "Band", UiTheme.Accent, false);
            UiKit.At(band, 60f, 124f, 520f, 4f);
            endBand = band.GetComponent<Image>();
            endTitle = UiKit.LabelAt(eb, "", 64, 0f, 34f, 640f, 80f, TextAnchor.MiddleCenter);
            endTitle.fontStyle = FontStyle.Bold;
            endBody = UiKit.LabelAt(eb, "", 20, 100f, 150f, 440f, 150f, TextAnchor.UpperLeft);
            endBody.lineSpacing = 1.3f;
            Primary(UiKit.Button(eb, "Restart", 60f, 350f, 250f, 64f, () => app.Restart(), "Play the same map again.", 21));
            UiKit.Button(eb, "Main menu", 330f, 350f, 250f, 64f, () => app.ToMainMenu(), "Back to the main menu.", 21);

            Show(GameApp.State.Menu);
        }

        void ChooseMap(int id)
        {
            chosenMap = id;
            map5.image.color = id == 5 ? UiKit.AccentColor : UiKit.ButtonColor;
            map10.image.color = id == 10 ? UiKit.AccentColor : UiKit.ButtonColor;
            Config.MapPreset p = Config.MapById(id);
            mapLabel.text = p.name + ": seed " + p.seed + ", " + p.fields + " resource fields, " + p.trees + " trees, sea, lakes and hills";
        }

        void ChooseQuality(Config.GraphicsPreset preset)
        {
            Quality.Set(preset);
            SyncQuality();
        }

        /// <summary>Marks the active graphics preset (it may have been set with -quality).</summary>
        public void SyncQuality()
        {
            bool perf = Quality.IsPerformance;
            qualityHigh.image.color = perf ? UiKit.ButtonColor : UiKit.AccentColor;
            qualityPerformance.image.color = perf ? UiKit.AccentColor : UiKit.ButtonColor;
            Config.GraphicsPreset q = Quality.Current;
            qualityLabel.text = q.name + ": " + q.msaa + "x MSAA, shadow map " + q.shadowResolution + " with " + q.shadowCascades + " cascades, up to " + q.maxParticles + " particles";
        }

        /// <summary>Shows the screen that belongs to the application state.</summary>
        public void Show(GameApp.State state)
        {
            mainMenu.gameObject.SetActive(state == GameApp.State.Menu);
            loading.gameObject.SetActive(state == GameApp.State.Loading);
            end.gameObject.SetActive(state == GameApp.State.Ended);
            if (state != GameApp.State.Playing) pause.gameObject.SetActive(false);
            if (state == GameApp.State.Menu) SyncQuality();
        }

        public void SetPause(bool open) { pause.gameObject.SetActive(open); }

        public void SetLoading(float progress, string stage)
        {
            UiKit.SetBar(loadingFill, progress);
            if (loadingStage.text != stage) loadingStage.text = stage;
        }

        public void ShowEnd(World w)
        {
            bool won = w.winner == Types.Player;
            endTitle.text = won ? "VICTORY" : "DEFEAT";
            endTitle.color = won ? UiTheme.Good : UiTheme.Danger;
            endBand.color = won ? UiTheme.Good : UiTheme.Danger;
            endBody.text = "Match time        " + UiKit.Time(w.Time) +
                           "\nUnits built        " + w.stats.built[Types.Player] + "      (enemy " + w.stats.built[Types.Enemy] + ")" +
                           "\nUnits lost          " + w.stats.lost[Types.Player] + "      (enemy " + w.stats.lost[Types.Enemy] + ")" +
                           "\nBuildings lost   " + w.stats.buildingsLost[Types.Player] + "      (enemy " + w.stats.buildingsLost[Types.Enemy] + ")";
        }

        /// <summary>Keyboard shortcuts of the main menu.</summary>
        public void MenuKeys()
        {
            if (!mainMenu.gameObject.activeSelf) return;
            if (GameInput.Down(UnityEngine.InputSystem.Key.Digit1)) ChooseMap(5);
            if (GameInput.Down(UnityEngine.InputSystem.Key.Digit2)) ChooseMap(10);
            if (GameInput.Down(UnityEngine.InputSystem.Key.Enter)) app.StartMatch(Config.MapById(chosenMap), chosenAi);
            if (GameInput.Down(UnityEngine.InputSystem.Key.Escape)) app.Quit(0);
        }
    }
}
