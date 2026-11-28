using UnityEngine;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>
    /// Test panel (W-57 .. W-61, W-63), opened only with F2. Spawn tool for every buildable unit and building,
    /// enemy-AI switches, fog reveal, resources, kill buttons, pause, game speed, free camera, benchmark and the AI
    /// debug view. Every button does something real, and every state change is written to the log.
    /// </summary>
    public sealed class TestPanel
    {
        readonly GameView view;
        readonly RectTransform panel, aiPanel;
        readonly Text status, aiText;
        Toggle aiToggle, passiveToggle, revealToggle, freeToggle, pauseToggle, robotsToggle, aiDebugToggle;
        InputField countField;
        readonly Button[] typeButtons = new Button[Types.Count];
        Button factionPlayer, factionEnemy;
        readonly Button[] speedButtons = new Button[Config.GameSpeeds.Length];
        int count = 100, faction = Types.Enemy, selectedType = -1;
        bool includeRobots, syncing;
        float aiTimer;
        World world { get { return view.world; } }
        public bool Visible { get { return panel.gameObject.activeSelf; } }

        public TestPanel(GameView view, Transform hudRoot)
        {
            this.view = view;
            panel = UiKit.Panel(hudRoot, "TestPanel", UiKit.PanelColor);
            UiKit.Place(panel, new Vector2(1f, 1f), -12f, -58f, 444f, 722f);
            Text title = UiKit.LabelAt(panel, "TEST PANEL  (F2)", 20, 16f, 10f, 300f, 28f);
            title.fontStyle = FontStyle.Bold;
            title.color = UiTheme.Gold;
            float y = 46f;

            aiToggle = UiKit.Checkbox(panel, "Enemy AI  (F3)", 14f, y, 200f, 30f, true, v => { if (!syncing) view.SetAi(v); },
                "Switch the enemy AI on / off.  [F3]\nOff: no production, no building, no orders, no captures.");
            passiveToggle = UiKit.Checkbox(panel, "Enemy units passive", 224f, y, 206f, 30f, false, v => { if (!syncing) SetPassive(v); },
                "Enemy units never shoot or chase (otherwise they still defend themselves when the AI is off).");
            y += 36f;

            // ---- spawn tool
            UiKit.LabelAt(panel, "SPAWN", 15, 14f, y, 80f, 24f).color = UiKit.DimText;
            factionPlayer = UiKit.Button(panel, "for Player", 100f, y - 2f, 160f, 28f, () => SetFaction(Types.Player), "Spawn for the player (blue).");
            factionEnemy = UiKit.Button(panel, "for Enemy", 266f, y - 2f, 160f, 28f, () => SetFaction(Types.Enemy), "Spawn for the enemy (red). These units obey the AI when it is on.");
            y += 32f;
            for (int t = 1; t < Types.Count; t++)
            {
                int type = t;
                int k = t - 1;
                bool building = Types.IsBuilding(t);
                int idx = building ? t - Types.FirstBuilding : k;
                float bx = building ? 14f + (idx % 3) * 139f : 14f + (idx % 4) * 104f;
                float by = building ? y + 96f + (idx / 3) * 30f : y + (idx / 4) * 30f;
                typeButtons[t] = UiKit.Button(panel, Config.Units[t].name, bx, by, building ? 135f : 100f, 27f, () => SelectType(type),
                    "Select " + Config.Units[t].name + " for the spawn cursor, then left click on the map.", building ? 12 : 11);
                UiKit.SetButtonPortrait(typeButtons[t], (UnitType)t, true);
            }
            y += 162f;
            UiKit.LabelAt(panel, "Count", 15, 14f, y, 60f, 30f);
            UiKit.Button(panel, "-", 76f, y, 34f, 30f, () => SetCount(count - (GameInput.Shift ? 10 : 1)), "One unit less (Shift: 10).", 18);
            countField = UiKit.NumberField(panel, 114f, y, 86f, 30f, count.ToString(), v => { if (!syncing) ParseCount(v); });
            UiKit.Button(panel, "+", 204f, y, 34f, 30f, () => SetCount(count + (GameInput.Shift ? 10 : 1)), "One unit more (Shift: 10).", 18);
            UiKit.Button(panel, "x10", 246f, y, 56f, 30f, () => SetCount(count * 10), "Multiply the count by 10 (maximum " + Config.SpawnMaxPerClick + ").", 14);
            UiKit.Button(panel, "x100", 306f, y, 58f, 30f, () => SetCount(count * 100), "Multiply the count by 100.", 14);
            UiKit.Button(panel, "x1000", 368f, y, 60f, 30f, () => SetCount(count * 1000), "Multiply the count by 1000.", 14);
            y += 34f;
            UiKit.Button(panel, "1", 14f, y, 58f, 26f, () => SetCount(1), "Set the count to 1.", 14);
            UiKit.Button(panel, "100", 76f, y, 58f, 26f, () => SetCount(100), "Set the count to 100.", 14);
            UiKit.Button(panel, "1000", 138f, y, 62f, 26f, () => SetCount(1000), "Set the count to 1000.", 14);
            UiKit.Button(panel, "5000", 204f, y, 62f, 26f, () => SetCount(5000), "Set the count to 5000.", 14);
            UiKit.Button(panel, "10000", 270f, y, 70f, 26f, () => SetCount(10000), "Set the count to 10 000 (the maximum per click).", 14);
            UiKit.Button(panel, "Cancel", 344f, y, 84f, 26f, () => { view.controller.CancelMode(); SelectType(-1); }, "Leave the spawn mode.  [Esc or right click]", 14);
            y += 32f;
            status = UiKit.LabelAt(panel, "", 14, 14f, y, 414f, 40f, TextAnchor.UpperLeft);
            status.color = new Color(1f, 0.9f, 0.5f);
            y += 46f;

            // ---- world switches
            revealToggle = UiKit.Checkbox(panel, "Reveal map", 14f, y, 200f, 30f, false, v => { if (!syncing) SetReveal(v); },
                "Turn the player's fog of war off / on. The enemy AI keeps its own fog.");
            freeToggle = UiKit.Checkbox(panel, "Free camera", 224f, y, 206f, 30f, false, v => { if (!syncing) SetFree(v); },
                "Fly camera without zoom / angle limits (still inside the map borders).\nWASD move, wheel forward / back, middle mouse drag looks around, Q / E turn.");
            y += 34f;
            pauseToggle = UiKit.Checkbox(panel, "Pause simulation", 14f, y, 200f, 30f, false, v => { if (!syncing) SetPaused(v); },
                "Freeze the simulation; the camera and the panel keep working.");
            aiDebugToggle = UiKit.Checkbox(panel, "Show AI debug", 224f, y, 206f, 30f, false, v => aiPanel.gameObject.SetActive(v),
                "Show what the enemy AI thinks: plan, known enemy army, threats, production target, groups, economy.");
            y += 38f;
            UiKit.LabelAt(panel, "Game speed", 15, 14f, y, 100f, 28f);
            for (int k = 0; k < Config.GameSpeeds.Length; k++)
            {
                float s = Config.GameSpeeds[k];
                speedButtons[k] = UiKit.Button(panel, "x" + s.ToString("0.##"), 118f + k * 62f, y, 58f, 28f, () => SetSpeed(s), "Run the simulation at " + s.ToString("0.##") + " x speed.", 14);
            }
            y += 38f;
            UiKit.LabelAt(panel, "Add 10 000 resources", 15, 14f, y, 190f, 28f);
            UiKit.Button(panel, "Player", 210f, y, 106f, 28f, () => AddResources(Types.Player), "Give the player " + Config.TestPanelResources + " resources.");
            UiKit.Button(panel, "Enemy", 322f, y, 106f, 28f, () => AddResources(Types.Enemy), "Give the enemy " + Config.TestPanelResources + " resources.");
            y += 36f;
            UiKit.LabelAt(panel, "Kill all units", 15, 14f, y, 110f, 28f);
            UiKit.Button(panel, "Player", 128f, y, 96f, 28f, () => KillAll(1), "Destroy all units of the player.");
            UiKit.Button(panel, "Enemy", 230f, y, 96f, 28f, () => KillAll(2), "Destroy all units of the enemy.");
            UiKit.Button(panel, "Both", 332f, y, 96f, 28f, () => KillAll(3), "Destroy all units of both factions.");
            y += 32f;
            robotsToggle = UiKit.Checkbox(panel, "also the Main Robots (this ends the match)", 14f, y, 414f, 28f, false, v => includeRobots = v,
                "Off: the kill buttons spare both Main Robots so testing can go on. On: they die too and the match is decided.");
            y += 40f;
            UiKit.Button(panel, "Run benchmark", 14f, y, 414f, 40f, () => view.app.RunBenchmark(),
                "Stress test: 100 to 40 000 units in steps, with combat and pathfinding. Results are written to the Benchmarks folder.", 17);

            // ---- AI debug view (W-76)
            aiPanel = UiKit.Panel(hudRoot, "AiDebug", UiKit.PanelColor, false);
            UiKit.Place(aiPanel, new Vector2(0f, 0f), 456f, 12f, 770f, 330f);
            aiText = UiKit.Label(aiPanel, "", 14, TextAnchor.UpperLeft, new Color(1f, 0.86f, 0.78f));
            UiKit.Stretch(aiText.rectTransform, 10f, 8f, 10f, 8f);
            aiPanel.gameObject.SetActive(false);

            panel.gameObject.SetActive(false);
            SetFaction(Types.Enemy);
            RefreshStatus();
        }

        public void Toggle()
        {
            bool on = !panel.gameObject.activeSelf;
            panel.gameObject.SetActive(on);
            if (on) Sync();
            Log.Info("Test panel " + (on ? "opened" : "closed"));
        }

        /// <summary>Brings the check boxes in line with the real state (which F3 or a new match may have changed).</summary>
        public void Sync()
        {
            if (world == null) return;
            syncing = true;
            aiToggle.isOn = world.aiEnabled;
            passiveToggle.isOn = world.enemyPassive;
            revealToggle.isOn = world.fog.revealPlayer;
            freeToggle.isOn = view.rig.freeMode;
            pauseToggle.isOn = world.paused;
            syncing = false;
            for (int k = 0; k < speedButtons.Length; k++)
                speedButtons[k].image.color = Mathf.Abs(Config.GameSpeeds[k] - world.gameSpeed) < 0.01f ? UiKit.AccentColor : UiKit.ButtonColor;
        }

        void SetPassive(bool v) { world.enemyPassive = v; Log.Info("Test panel: enemy units passive = " + v); }
        void SetReveal(bool v) { world.fog.revealPlayer = v; Log.Info("Test panel: reveal map = " + v); }
        void SetFree(bool v) { view.rig.SetFree(v); Log.Info("Test panel: free camera = " + v); }
        void SetPaused(bool v) { world.paused = v; Log.Info("Test panel: pause simulation = " + v); }

        void SetSpeed(float s)
        {
            world.gameSpeed = s;
            Log.Info("Test panel: game speed x" + s.ToString("0.##"));
            Sync();
        }

        void AddResources(int f)
        {
            world.economy.Grant(f, Config.TestPanelResources);
            Log.Info("Test panel: +" + Config.TestPanelResources + " resources for " + (f == Types.Player ? "Player" : "Enemy"));
            view.hud.ShowMessage("+" + Config.TestPanelResources + " resources for the " + (f == Types.Player ? "player" : "enemy"));
        }

        void KillAll(int mask)
        {
            int n = world.ClearUnits(mask, includeRobots, true);
            string who = mask == 3 ? "both factions" : (mask == 1 ? "Player" : "Enemy");
            Log.Info("Test panel: killed " + n + " units of " + who + (includeRobots ? " (including Main Robots)" : ""));
            view.hud.ShowMessage(n + " units destroyed");
        }

        void SetFaction(int f)
        {
            faction = f;
            factionPlayer.image.color = f == Types.Player ? Config.PlayerColor * 0.8f : UiKit.ButtonColor;
            factionEnemy.image.color = f == Types.Enemy ? Config.EnemyColor * 0.8f : UiKit.ButtonColor;
            ApplySpawnMode();
        }

        void SelectType(int type)
        {
            selectedType = type;
            for (int t = 1; t < Types.Count; t++) typeButtons[t].image.color = t == type ? UiKit.AccentColor : UiKit.ButtonColor;
            if (type < 0) { RefreshStatus(); return; }
            Log.Info("Test panel: spawn type " + Config.Units[type].name);
            ApplySpawnMode();
        }

        void ParseCount(string v)
        {
            int n;
            if (int.TryParse(v, out n)) { count = Mathf.Clamp(n, 1, Config.SpawnMaxPerClick); ApplySpawnMode(); }
        }

        void SetCount(int n)
        {
            count = Mathf.Clamp(n, 1, Config.SpawnMaxPerClick);
            syncing = true;
            countField.text = count.ToString();
            syncing = false;
            ApplySpawnMode();
        }

        void ApplySpawnMode()
        {
            if (selectedType > 0 && view.controller != null) view.controller.BeginSpawn((UnitType)selectedType, faction, count);
            RefreshStatus();
        }

        void RefreshStatus()
        {
            if (selectedType <= 0) { status.text = "Choose a unit or building type, then left click on the map."; return; }
            bool building = Types.IsBuilding(selectedType);
            status.text = "Spawn cursor: " + (building ? "1" : count.ToString()) + " x " + Config.Units[selectedType].name + " for the " +
                          (faction == Types.Player ? "PLAYER" : "ENEMY") + ". Left click on the map (repeat as often as you like). Esc / right click cancels.";
        }

        public void Update(float dt)
        {
            if (world == null) return;
            // When the spawn cursor was cancelled with Esc / right click, the type button is released too.
            if (selectedType > 0 && view.controller != null && view.controller.mode != InputMode.Spawn) SelectType(-1);
            if (!aiPanel.gameObject.activeSelf) return;
            aiTimer -= dt;
            if (aiTimer > 0f) return;
            aiTimer = 0.5f;
            aiText.text = world.ai.DebugText();
        }

        public void OnMatchChanged()
        {
            SelectType(-1);
            Sync();
        }
    }
}
