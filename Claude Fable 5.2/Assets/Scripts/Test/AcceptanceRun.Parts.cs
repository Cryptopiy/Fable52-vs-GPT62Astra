using System.Collections;
using System.Collections.Generic;
using System.IO;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace WarStrategy
{
    public static partial class AcceptanceRun
    {
        static bool OnScreen(float2 p)
        {
            Vector2 s = ScreenOf(p);
            return s.x >= 0f && s.y >= 0f && s.x <= Screen.width && s.y <= Screen.height;
        }

        static int FirstUnit(World w, int faction, UnitType t)
        {
            for (int i = 0; i < w.units.highWater; i++)
                if (w.units.alive[i] != 0 && w.units.faction[i] == faction && w.units.type[i] == (byte)t) return i;
            return -1;
        }

        static Building FirstBuilding(World w, int faction, UnitType t)
        {
            foreach (Building b in w.buildings.list) if (b.faction == faction && b.type == t) return b;
            return null;
        }

        /// <summary>Selects the Main Robot with Home + click, opens the build menu with a hotkey and places a building.</summary>
        static IEnumerator BuildWithRobot(Key hotkey, float2 site, string name)
        {
            World w = app.world;
            int robot = w.mainRobot[Types.Player];
            yield return Tap(Key.Home);
            yield return Seconds(0.4f);
            yield return Click(ScreenOfUnit(robot));
            bool selected = app.view.selection.OnlyMainRobot;
            yield return Tap(hotkey);
            bool placing = app.view.controller.mode == InputMode.Place;
            yield return MoveMouse(ScreenOf(site));
            yield return Frames(4);
            bool green = app.view.units.previewValid;
            int before = w.buildingCount[Types.Player];
            yield return Click(ScreenOf(site));
            Report("place " + name, selected && placing && green && w.buildingCount[Types.Player] == before + 1,
                "robot selected " + selected + ", placement mode " + placing + ", ghost green " + green + ", site created " + (w.buildingCount[Types.Player] == before + 1));
        }

        // ================================================================== part 1: camera, building, production, orders
        /// <summary>Starts a match through the real main menu: map button, optional AI check box, START.</summary>
        static IEnumerator StartFromMenu(Config.MapPreset preset, bool aiOn)
        {
            Transform menu = app.view.menus.canvas.transform.Find("MainMenu/Box");
            yield return Seconds(0.6f);
            yield return Shot("main menu");
            yield return Click(ScreenOf(menu.Find("Button_" + preset.name)));
            if (!aiOn) yield return Click(ScreenOf(menu.Find("Toggle_Enemy AI on at start")));
            yield return Click(ScreenOf(menu.Find("Button_START")));
            float limit = Time.unscaledTime + 40f; bool sawLoading = false;
            while (app.state != GameApp.State.Playing && Time.unscaledTime < limit) { sawLoading |= app.state == GameApp.State.Loading; yield return null; }
            bool ok = app.state == GameApp.State.Playing && app.world != null && app.world.map.size == preset.size && app.world.aiEnabled == aiOn && sawLoading;
            Report("main menu: " + preset.name + ", AI " + (aiOn ? "on" : "off") + ", START (W-84, W-01)", ok,
                "state " + app.state + ", loading screen shown " + sawLoading + (app.world != null ? ", map side " + app.world.map.size + " m, seed " + app.currentSeed +
                ", generated in " + app.world.map.generationSeconds.ToString("F2") + " s, enemy AI " + (app.world.aiEnabled ? "ON" : "OFF") : ""));
        }

        static IEnumerator Part1()
        {
            // --- the graphics preset buttons of the main menu (V-19): Performance, then back to High
            Transform menuBox = app.view.menus.canvas.transform.Find("MainMenu/Box");
            yield return Seconds(0.6f);
            yield return Click(ScreenOf(menuBox.Find("Button_Performance")));
            yield return Frames(3);
            bool perfOn = Quality.IsPerformance && Quality.KeywordEnabled;
            yield return Click(ScreenOf(menuBox.Find("Button_High")));
            yield return Frames(3);
            Report("main menu: graphics preset buttons Performance / High (V-19)", perfOn && !Quality.IsPerformance && !Quality.KeywordEnabled,
                "after the Performance button: preset switched " + perfOn + "; after the High button: preset " + Quality.Current.name);

            yield return StartFromMenu(Config.Map5, true);
            World w = app.world; GameView v = app.view; UnitStore u = w.units;
            yield return Seconds(1.5f);
            yield return Shot("match start");

            // --- step 1: zoom closest -> farthest with the mouse wheel
            yield return MoveMouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            for (int k = 0; k < 40; k++) yield return Scroll(1f);
            yield return Seconds(1.2f);
            float low = v.rig.HeightAboveGround;
            yield return Shot("closest zoom");
            for (int k = 0; k < 60; k++) yield return Scroll(-1f);
            yield return Seconds(2.5f);
            float high = v.rig.HeightAboveGround;
            bool corners = OnScreen(new float2(0f, 0f)) && OnScreen(new float2(w.map.size, 0f)) && OnScreen(new float2(0f, w.map.size)) && OnScreen(new float2(w.map.size, w.map.size));
            yield return Shot("farthest zoom, whole map");
            Report("camera zoom closest to farthest (W-10)", low <= 6.01f && corners,
                "closest: " + low.ToString("F1") + " m above ground (limit 6); farthest: " + high.ToString("F0") + " m, all four map corners on screen: " + corners);
            for (int k = 0; k < 16; k++) yield return Scroll(1f);
            yield return Seconds(1.0f);
            yield return Tap(Key.Home);                                          // W-11: back to the Main Robot
            yield return Seconds(0.8f);
            bool home = math.distance(v.rig.focus, u.pos[w.mainRobot[Types.Player]]) < 30f;
            Report("Home centres the camera on the Main Robot (W-11)", home, "view centre " + math.distance(v.rig.focus, u.pos[w.mainRobot[Types.Player]]).ToString("F0") + " m from the robot");

            // --- pan / rotate with keys
            float2 f0 = v.rig.focus; float yaw0 = v.rig.yaw;
            yield return Hold(Key.W, 0.5f);
            yield return Hold(Key.E, 0.4f);
            Report("camera pan (W) and rotate (E) (W-09)", math.distance(f0, v.rig.focus) > 5f && math.abs(v.rig.yaw - yaw0) > 5f,
                "focus moved " + math.distance(f0, v.rig.focus).ToString("F0") + " m, yaw changed " + math.abs(v.rig.yaw - yaw0).ToString("F0") + " deg");
            v.rig.yaw = yaw0;

            // --- the other camera inputs: screen edge, middle-mouse drag, Shift = double speed, Q
            Vector2 mid = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            float2 e0 = v.rig.focus;
            yield return MoveMouse(new Vector2(Screen.width - 2f, mid.y));
            yield return Seconds(0.3f);
            float edge = math.distance(e0, v.rig.focus);
            yield return MoveMouse(mid);
            float2 d0 = v.rig.focus;
            yield return DragMiddle(mid, mid + new Vector2(-220f, 0f));
            float drag = math.distance(d0, v.rig.focus);
            float2 p0 = v.rig.focus;
            yield return Hold(Key.UpArrow, 0.4f);
            float plain = math.distance(p0, v.rig.focus);
            float2 p1 = v.rig.focus;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift, Key.UpArrow));
            yield return Seconds(0.4f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames(2);
            float fast = math.distance(p1, v.rig.focus);
            float yawQ = v.rig.yaw;
            yield return Hold(Key.Q, 0.3f);
            float turnedQ = yawQ - v.rig.yaw;
            Report("screen-edge scrolling, middle-mouse drag, arrows, Shift = double speed, Q (W-09)",
                edge > 5f && drag > 5f && plain > 5f && fast > plain * 1.6f && fast < plain * 2.4f && turnedQ > 5f,
                "edge scroll " + edge.ToString("F0") + " m in 0.3 s, middle drag of 220 px " + drag.ToString("F0") + " m, Up arrow 0.4 s " + plain.ToString("F0") +
                " m, with Shift " + fast.ToString("F0") + " m (x" + (fast / math.max(plain, 0.01f)).ToString("F2") + "), Q turned " + turnedQ.ToString("F0") + " deg");
            v.rig.yaw = yaw0;
            v.rig.targetDistance = 230f;

            // --- step 2: build a Ground Factory with the Main Robot
            int robot = w.mainRobot[Types.Player];
            float2 start = w.map.starts[Types.Player];
            float2 dir = math.normalize(w.map.Center - start);
            yield return BuildWithRobot(Key.Z, start + dir * 70f, "Ground Factory");
            w.gameSpeed = 8f;
            Building gf = FirstBuilding(w, Types.Player, UnitType.GroundFactory);
            float limit = Time.unscaledTime + 25f;
            while (gf != null && !gf.complete && Time.unscaledTime < limit) yield return null;
            Report("Ground Factory built by the Main Robot (W-36)", gf != null && gf.complete, "finished at game time " + w.Time.ToString("F0") + " s");
            yield return Shot("factory built");

            // --- produce 5 different units through the factory hotkeys
            float2 rallyAt = gf.centre + dir * 95f;
            yield return Frame(300f, gf.centre, rallyAt);
            yield return Click(ScreenOf(gf.centre, 6f));
            bool factorySelected = v.selection.SingleBuilding == gf;
            float2 rallyPoint = rallyAt;
            yield return Click(ScreenOf(rallyPoint), true);                       // rally point
            yield return Tap(Key.Z); yield return Tap(Key.X); yield return Tap(Key.C); yield return Tap(Key.V); yield return Tap(Key.N);
            int queued = gf.queue.Count;
            yield return Shot("production queue");
            limit = Time.unscaledTime + 30f;
            while (w.unitCount[Types.Player] < 6 && Time.unscaledTime < limit) yield return null;
            yield return WaitGame(14f, 6f);
            w.gameSpeed = 1f;
            Report("factory produces 5 different units (W-38)", factorySelected && queued == 5 && w.unitCount[Types.Player] == 6 && gf.hasRally,
                "factory selected " + factorySelected + ", queued " + queued + ", units now " + w.unitCount[Types.Player] + " (incl. Main Robot), bank " + (int)w.economy.bank[0]);

            // --- box-select them
            var mine = new List<int>();
            float2 centroid = float2.zero;
            for (int i = 0; i < u.highWater; i++)
                if (u.alive[i] != 0 && u.faction[i] == Types.Player && i != robot && !Types.IsBuilding(u.type[i])) { mine.Add(i); centroid += u.pos[i]; }
            centroid /= math.max(1, mine.Count);
            float2 target = centroid + dir * 160f;
            yield return Frame(520f, centroid, target, u.pos[robot]);            // units, order target and robot in view
            Vector2 min = new Vector2(1e9f, 1e9f), max = new Vector2(-1e9f, -1e9f);
            foreach (int i in mine) { Vector2 s = ScreenOfUnit(i); min = Vector2.Min(min, s); max = Vector2.Max(max, s); }
            yield return Drag(min - new Vector2(30f, 30f), max + new Vector2(30f, 30f));
            int boxed = v.selection.Count;
            yield return Shot("box selection");
            Report("box selection (W-44)", boxed >= 5 && v.selection.Commandable, boxed + " units in the box (5 produced" + (boxed > 5 ? " + Main Robot" : "") + ")");

            // --- orders: Move (right click), Attack-move (A), Guard (G on the robot), Patrol (P), Stop (S), Hold (H)
            yield return Click(ScreenOf(target), true);
            bool move = u.order[mine[0]] == (byte)OrderType.Move;
            yield return Seconds(1.0f);
            yield return Tap(Key.A);
            bool aMode = v.controller.mode == InputMode.AttackMove;
            yield return Click(ScreenOf(target + new float2(40f, -60f)));
            bool attackMove = u.order[mine[0]] == (byte)OrderType.AttackMove;
            yield return Seconds(0.6f);
            yield return Tap(Key.G);
            yield return Click(ScreenOfUnit(robot));
            int guards = 0;
            foreach (int i in mine) if (u.order[i] == (byte)OrderType.Guard && u.orderUnit[i] == robot) guards++;
            yield return Seconds(0.6f);
            yield return Tap(Key.P);
            yield return Click(ScreenOf(target));
            bool patrol = u.order[mine[0]] == (byte)OrderType.Patrol && u.queueCount[mine[0]] >= 1;
            yield return Seconds(1.0f);
            yield return Shot("patrol order with waypoint lines");
            yield return Tap(Key.S);
            bool stop = u.order[mine[0]] == (byte)OrderType.None;
            yield return Tap(Key.H);
            bool hold = u.order[mine[0]] == (byte)OrderType.Hold;
            Report("orders Move / Attack-move / Guard / Patrol / Stop / Hold (W-46, W-47)", move && aMode && attackMove && guards >= 4 && patrol && stop && hold,
                "move " + move + ", A-cursor " + aMode + ", attack-move " + attackMove + ", guarding the robot " + guards + ", patrol " + patrol + ", stop " + stop + ", hold " + hold);

            // --- control group and Shift-queue
            yield return Tap(Key.Digit1, Key.LeftCtrl);
            yield return Click(ScreenOf(centroid - dir * 60f));                  // click on empty ground clears the selection
            int afterClear = v.selection.Count;
            yield return Tap(Key.Digit1);
            int regroup = v.selection.Count;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
            yield return Frames(2);
            yield return ClickShift(ScreenOf(target), true);
            yield return ClickShift(ScreenOf(target + new float2(-80f, 60f)), true);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames(3);
            int queuedOrders = u.queueCount[mine[0]];
            yield return Shot("queued waypoints");
            Report("control group and Shift-queue (W-45, W-48)", afterClear == 0 && regroup == boxed && queuedOrders >= 1,
                "selection after clicking the ground " + afterClear + ", after pressing 1: " + regroup + ", queued orders on a unit " + queuedOrders);
        }

        /// <summary>Click while the Shift key of the scripted keyboard stays down.</summary>
        static IEnumerator ClickShift(Vector2 p, bool rightButton)
        {
            mousePos = p;
            SendMouse(false, false);
            yield return Frames(3);
            SendMouse(!rightButton, rightButton);
            yield return Frames(2);
            SendMouse(false, false);
            yield return Frames(3);
        }

        // ================================================================== part 2: field, extractor, 10 minutes of AI
        static IEnumerator Part2()
        {
            yield return app.LoadMatch(Config.Map5, true);
            World w = app.world; GameView v = app.view; UnitStore u = w.units;
            yield return Seconds(1.0f);
            float2 start = w.map.starts[Types.Player];
            float2 dir = math.normalize(w.map.Center - start);
            yield return BuildWithRobot(Key.Z, start + dir * 70f, "Ground Factory");
            w.gameSpeed = 8f;
            Building gf = FirstBuilding(w, Types.Player, UnitType.GroundFactory);
            float limit = Time.unscaledTime + 20f;
            while (gf != null && !gf.complete && Time.unscaledTime < limit) yield return null;
            v.rig.FocusOn(gf.centre);
            yield return Seconds(0.4f);
            yield return Click(ScreenOf(gf.centre, 6f));
            yield return Tap(Key.N);                                             // Ground Scout
            limit = Time.unscaledTime + 10f;
            int scout = -1;
            while (scout < 0 && Time.unscaledTime < limit) { scout = FirstUnit(w, Types.Player, UnitType.Scout); yield return null; }
            yield return WaitGame(6f, 3f);

            // --- step 3: capture the nearest field with the Scout
            int fi = -1; float best = float.MaxValue;
            for (int i = 0; i < w.fields.all.Length; i++) { float d = math.distance(w.fields.all[i].pos, start); if (d < best) { best = d; fi = i; } }
            FieldSystem.Field field = w.fields.all[fi];
            w.gameSpeed = 1f;
            v.rig.FocusOn(u.pos[scout]);
            yield return Seconds(0.5f);
            yield return Click(ScreenOfUnit(scout));
            bool scoutSelected = v.selection.Count == 1 && v.selection.units[0] == scout;
            v.rig.FocusOn((u.pos[scout] + field.pos) * 0.5f);
            v.rig.targetDistance = math.max(v.rig.targetDistance, math.distance(u.pos[scout], field.pos) * 1.6f);
            yield return Seconds(1.2f);
            yield return Click(ScreenOf(field.pos), true);
            w.gameSpeed = 8f;
            limit = Time.unscaledTime + 15f;
            while (field.owner != Types.Player && Time.unscaledTime < limit) yield return null;
            Report("capture a field with a Scout (W-40)", scoutSelected && field.owner == Types.Player, "field " + (int)best + " m from the base, owner now " + field.owner + " at game time " + w.Time.ToString("F0") + " s");
            w.gameSpeed = 1f;
            v.rig.FocusOn(field.pos);
            v.rig.targetDistance = 220f;
            yield return Seconds(1.0f);
            yield return Shot("captured field");

            // --- Extractor on the field, then look at the income
            int robot = w.mainRobot[Types.Player];
            v.rig.FocusOn((u.pos[robot] + field.pos) * 0.5f);
            v.rig.targetDistance = math.max(260f, math.distance(u.pos[robot], field.pos) * 1.7f);
            yield return Seconds(1.2f);
            yield return Click(ScreenOfUnit(robot));
            yield return Tap(Key.B);
            yield return MoveMouse(ScreenOf(field.pos));
            yield return Frames(4);
            yield return Click(ScreenOf(field.pos));
            Building ex = FirstBuilding(w, Types.Player, UnitType.Extractor);
            w.gameSpeed = 8f;
            limit = Time.unscaledTime + 22f;
            while (ex != null && !ex.complete && Time.unscaledTime < limit) yield return null;
            yield return WaitGame(3f, 2f);
            float income = w.economy.incomePerSecond[Types.Player];
            Report("Extractor built, income visible (W-41)", ex != null && ex.complete && income >= Config.ExtractorIncome + Config.MainRobotIncome - 0.01f,
                "extractor complete " + (ex != null && ex.complete) + ", income +" + income.ToString("F1") + "/s shown in the top bar");
            yield return Shot("extractor and income");

            // --- step 4: let the AI play until game minute 10 at 8x speed
            limit = Time.unscaledTime + 85f;
            while (w.Time < 600f && Time.unscaledTime < limit && app.state == GameApp.State.Playing) yield return null;
            int aiUnits = w.unitCount[Types.Enemy], aiBuildings = w.buildingCount[Types.Enemy], aiFields = w.fields.OwnedBy(Types.Enemy);
            w.gameSpeed = 1f;
            yield return Tap(Key.F2);
            Transform panel = v.hud.canvas.transform.Find("TestPanel");
            yield return Click(ScreenOf(panel.Find("Toggle_Show AI debug")));
            yield return Seconds(0.7f);
            Transform aiDebug = v.hud.canvas.transform.Find("AiDebug");
            bool debugShown = aiDebug != null && aiDebug.gameObject.activeSelf && aiDebug.GetComponentInChildren<UnityEngine.UI.Text>().text.Length > 200;
            yield return Shot("AI debug view after 10 minutes");
            Report("Show AI debug (W-60, W-76)", debugShown, "AI debug panel visible with " + (aiDebug != null ? aiDebug.GetComponentInChildren<UnityEngine.UI.Text>().text.Length : 0) + " characters of state");
            yield return Tap(Key.F2);
            w.fog.revealPlayer = true;
            v.rig.FocusOn(w.map.starts[Types.Enemy]);
            v.rig.targetDistance = 520f;
            yield return Seconds(1.6f);
            yield return Shot("enemy base after 10 minutes (map revealed for the picture)");
            v.rig.ZoomTo(1f);
            yield return Seconds(2.5f);
            yield return Shot("whole map after 10 minutes");
            w.fog.revealPlayer = false;
            Report("AI expands and attacks within 10 minutes (W-64, W-75)", w.Time >= 590f && aiBuildings >= 3 && aiFields >= 2 && aiUnits >= 5,
                "game time " + w.Time.ToString("F0") + " s: AI units " + aiUnits + ", buildings " + aiBuildings + ", fields " + aiFields + ", extractors " + w.economy.extractors[1] +
                ", attack waves " + w.ai.army.wavesLaunched + " (first at " + w.ai.army.firstWaveTime.ToString("F0") + " s), match state " + app.state);
        }

        // ================================================================== part 3: F3, test panel, mass spawns, F1
        static IEnumerator Part3()
        {
            yield return app.LoadMatch(Config.Map5, true);
            World w = app.world; GameView v = app.view; UnitStore u = w.units;
            yield return Seconds(1.0f);
            yield return Tap(Key.F3);
            bool aiOff = !w.aiEnabled;
            yield return Tap(Key.F2);
            bool panel = v.testPanel.Visible;
            yield return Shot("test panel, enemy AI off");
            Report("F3 toggles the enemy AI, F2 opens the test panel (W-57, W-58)", aiOff && panel, "AI enabled " + w.aiEnabled + ", panel visible " + panel);

            float2 start = w.map.starts[Types.Player];
            float2 dir = math.normalize(w.map.Center - start);
            v.rig.FocusOn(start + dir * 130f);
            v.rig.targetDistance = 380f;
            yield return Seconds(1.2f);
            Transform root = v.hud.canvas.transform.Find("TestPanel");

            // --- right click on a visible enemy = Attack that target; left click on it = info only
            int robot = w.mainRobot[Types.Player];
            yield return Click(ScreenOf(root.Find("Toggle_Enemy units passive")));
            yield return Click(ScreenOf(root.Find("Button_for Enemy")));
            yield return Click(ScreenOf(root.Find("Button_Tank")));
            yield return Click(ScreenOf(root.Find("Button_1")));
            yield return Click(ScreenOf(start + dir * 75f));
            yield return Tap(Key.Escape);
            yield return Seconds(0.4f);
            int foe = FirstUnit(w, Types.Enemy, UnitType.Tank);
            yield return Click(ScreenOfUnit(foe));
            bool infoOnly = v.selection.Count == 1 && !v.selection.IsOwn;
            yield return Click(ScreenOfUnit(robot));
            yield return Click(ScreenOfUnit(foe), true);
            bool attackOrder = u.order[robot] == (byte)OrderType.Attack && u.orderUnit[robot] == foe;
            yield return Seconds(2.5f);
            bool hurt = foe >= 0 && (u.alive[foe] == 0 || u.hp[foe] < Config.Def(UnitType.Tank).hp);
            yield return Click(ScreenOf(Child(root, "Button_Enemy", 1)));          // Kill all units: Enemy (its Main Robot is spared)
            yield return Frames(4);
            Report("right click on an enemy = Attack, left click = info, Kill all Enemy (W-46, W-60)", infoOnly && attackOrder && hurt && w.unitCount[Types.Enemy] == 1,
                "enemy tank selectable for info only " + infoOnly + ", Main Robot got the Attack order " + attackOrder + ", target damaged " + hurt +
                ", enemy units after Kill all Enemy: " + w.unitCount[Types.Enemy] + " (its Main Robot)");
            yield return Click(ScreenOf(root.Find("Toggle_Enemy units passive")));

            // --- test panel switches: add resources, pause (camera keeps working, W-12), game speed, free camera
            float bank0 = w.economy.bank[0];
            yield return Click(ScreenOf(Child(root, "Button_Player", 0)));
            bool rich = w.economy.bank[0] >= bank0 + Config.TestPanelResources - 1f;
            yield return Click(ScreenOf(root.Find("Toggle_Pause simulation")));
            float tPause = w.Time; float2 focusPause = v.rig.focus;
            yield return Hold(Key.D, 0.4f);
            bool pausedOk = w.paused && w.Time == tPause && math.distance(focusPause, v.rig.focus) > 5f;
            yield return Click(ScreenOf(root.Find("Toggle_Pause simulation")));
            yield return Click(ScreenOf(root.Find("Button_x4")));
            bool speed4 = w.gameSpeed == 4f;
            float t4 = w.Time; float real4 = Time.unscaledTime;
            yield return Seconds(1.0f);
            float rate = (w.Time - t4) / (Time.unscaledTime - real4);
            yield return Click(ScreenOf(root.Find("Button_x1")));
            yield return Click(ScreenOf(root.Find("Toggle_Free camera")));
            bool free = v.rig.freeMode;
            yield return Click(ScreenOf(root.Find("Toggle_Free camera")));
            Report("test panel: add resources, pause with a live camera, game speed, free camera (W-60, W-12)",
                rich && pausedOk && speed4 && rate > 3.4f && rate < 4.6f && free && !v.rig.freeMode && w.gameSpeed == 1f,
                "bank " + (int)bank0 + " -> " + (int)w.economy.bank[0] + "; paused: game time frozen and the view moved " + math.distance(focusPause, v.rig.focus).ToString("F0") +
                " m with the D key: " + pausedOk + "; x4 button: measured " + rate.ToString("F2") + " game seconds per second; free camera toggled on " + free + " and off " + !v.rig.freeMode);
            v.rig.FocusOn(start + dir * 130f);
            yield return Seconds(0.6f);

            // --- 100 Bombers for the Enemy, 50 Mobile AA for the Player, all through the panel's buttons
            yield return Click(ScreenOf(root.Find("Button_for Enemy")));
            yield return Click(ScreenOf(root.Find("Button_Bomber")));
            yield return Click(ScreenOf(root.Find("Button_100")));
            bool spawnMode = v.controller.mode == InputMode.Spawn;
            yield return Click(ScreenOf(start + dir * 230f));
            yield return Frames(6);
            int bombers0 = w.typeCount[Types.Enemy, (int)UnitType.Bomber];
            yield return Seconds(0.4f);
            yield return Click(ScreenOf(root.Find("Button_for Player")));
            yield return Click(ScreenOf(root.Find("Button_Mobile AA")));
            yield return Click(ScreenOf(root.Find("Button_1")));
            yield return Click(ScreenOf(root.Find("Button_x10")));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift));
            yield return Frames(2);
            for (int k = 0; k < 4; k++) yield return ClickShift(ScreenOf(root.Find("Button_+")), false);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return Frames(2);
            yield return Click(ScreenOf(start + dir * 110f));
            yield return Frames(6);
            int aa0 = w.typeCount[Types.Player, (int)UnitType.MobileAA];
            yield return Tap(Key.Escape);
            bool cancelled = v.controller.mode == InputMode.Normal;
            float hpRobot = u.hp[w.mainRobot[Types.Player]];
            yield return Seconds(6f);
            yield return Shot("Mobile AA against Bombers");
            yield return Seconds(8f);
            int bombers1 = w.typeCount[Types.Enemy, (int)UnitType.Bomber];
            Report("spawn tool: 100 Bombers (enemy) and 50 Mobile AA (player) (W-59)", spawnMode && bombers0 == 100 && aa0 == 50 && cancelled,
                "spawn cursor " + spawnMode + ", Bombers " + bombers0 + ", Mobile AA " + aa0 + ", Esc left the spawn mode " + cancelled);
            Report("targeting: AA shoots aircraft, bombers bomb the ground (W-20)", bombers1 < bombers0,
                "after 14 s: Bombers " + bombers0 + " -> " + bombers1 + ", Mobile AA " + aa0 + " -> " + w.typeCount[Types.Player, (int)UnitType.MobileAA] +
                ", Main Robot HP " + (int)hpRobot + " -> " + (int)u.hp[w.mainRobot[Types.Player]]);

            // --- 1 000 Tanks for each side, FPS from the F1 overlay
            yield return Click(ScreenOf(root.Find("Button_Both")));              // kill all (Main Robots are spared)
            yield return Seconds(0.5f);
            v.rig.FocusOn(w.map.Center + new float2(0f, 600f));
            v.rig.targetDistance = 1500f;
            yield return Seconds(1.5f);
            float2 a = w.map.Center + new float2(-330f, 620f), b = w.map.Center + new float2(330f, 620f);
            yield return Click(ScreenOf(root.Find("Button_Tank")));
            yield return Click(ScreenOf(root.Find("Button_1000")));
            yield return Click(ScreenOf(a));
            yield return Click(ScreenOf(root.Find("Button_for Enemy")));
            yield return Click(ScreenOf(b));
            yield return Seconds(1.0f);
            int spawnedTanks = w.typeCount[0, (int)UnitType.Tank] + w.typeCount[1, (int)UnitType.Tank];
            yield return Tap(Key.Escape);
            yield return Tap(Key.F1);
            // The AI is off, so the player has to start the battle: all combat units, attack-move into the enemy army.
            yield return Tap(Key.A, Key.LeftCtrl);
            int selectedTanks = v.selection.Count;
            yield return Tap(Key.A);
            yield return Click(ScreenOf(b));
            yield return Seconds(34f);
            v.perf.RefreshSummary();
            yield return Shot("1 000 tanks per side fighting, F1 overlay");
            int tanks = w.typeCount[0, (int)UnitType.Tank] + w.typeCount[1, (int)UnitType.Tank];
            Report("1 000 Tanks per side fight, FPS in the F1 overlay (W-85)", v.overlay.Visible && spawnedTanks == 2000 && selectedTanks == 1000 && tanks < 1900 && v.perf.fpsAvg5 > 30f,
                "spawned " + spawnedTanks + ", Ctrl+A selected " + selectedTanks + ", tanks alive after 34 s (approach and battle) " + tanks + "; average FPS over the last 5 s: " +
                v.perf.fpsAvg5.ToString("F1") + ", 1% low " + v.perf.fpsLow1.ToString("F1") + ", draw calls " + (v.perf.CountersValid ? v.perf.DrawCalls.ToString() : "n/a") +
                " (instanced draws by the game " + RenderStats.lastFrame + "), sim " + v.perf.simMs.ToString("F2") + " ms per frame, projectiles " + w.projectileCount[0] +
                ", effects " + v.effects.ActiveCount);
            yield return Tap(Key.F8);
            bool hidden = !v.hud.canvas.enabled;
            yield return Seconds(0.7f);                                          // screenshots are written at the end of a frame: let the last one land before counting
            int files = Directory.GetFiles(Paths.ScreenshotFolder, "*.png").Length;
            yield return Tap(Key.F12);
            yield return Seconds(0.8f);
            int files2 = Directory.GetFiles(Paths.ScreenshotFolder, "*.png").Length;
            yield return Tap(Key.F8);
            Report("F8 hides all UI, F12 saves a PNG (common rules 4)", hidden && files2 == files + 1, "HUD hidden " + hidden + ", PNG files " + files + " -> " + files2 + " in " + Paths.ScreenshotFolder);

            // --- victory screen: destroy everything of the enemy including its Main Robot
            yield return Tap(Key.F1);
            yield return Click(ScreenOf(root.Find("Toggle_also the Main Robots (this ends the match)")));
            yield return Click(ScreenOf(Child(root, "Button_Enemy", 1)));
            yield return Seconds(1.0f);
            bool ended = app.state == GameApp.State.Ended && w.winner == Types.Player;
            yield return Shot("victory screen");
            Transform endBox = v.menus.canvas.transform.Find("End/Box");
            yield return Click(ScreenOf(endBox.Find("Button_Main menu")));
            yield return Seconds(0.5f);
            Report("Victory screen with statistics, Main menu button (W-15, W-84)", ended && app.state == GameApp.State.Menu,
                "match ended with victory " + ended + ", state after the Main menu button: " + app.state);
        }

        // ================================================================== part 4: the 10x10 km map
        static IEnumerator Part4()
        {
            yield return StartFromMenu(Config.Map10, false);
            World w = app.world; GameView v = app.view; UnitStore u = w.units;
            yield return Seconds(1.0f);
            yield return MoveMouse(new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            for (int k = 0; k < 70; k++) yield return Scroll(-1f);
            yield return Seconds(3.0f);
            bool corners = OnScreen(new float2(0f, 0f)) && OnScreen(new float2(w.map.size, 0f)) && OnScreen(new float2(0f, w.map.size)) && OnScreen(new float2(w.map.size, w.map.size));
            yield return Seconds(3.0f);
            v.perf.RefreshSummary();
            float fpsWhole = v.perf.fpsAvg5;
            yield return Shot("whole 10x10 km map");
            Report("whole 10x10 km map in view (W-07, W-10)", corners && fpsWhole > 30f, "all corners on screen " + corners + ", average FPS " + fpsWhole.ToString("F1") +
                ", terrain nodes " + v.terrain.NodeCount + ", trees and rocks drawn " + v.decor.VisibleCount);

            // --- 200 ground units from one end to the other, ordered at whole-map zoom
            yield return Tap(Key.F2);
            Transform root = v.hud.canvas.transform.Find("TestPanel");
            yield return Click(ScreenOf(root.Find("Toggle_Reveal map")));
            yield return Click(ScreenOf(root.Find("Button_for Player")));
            yield return Click(ScreenOf(root.Find("Button_Tank")));
            yield return Click(ScreenOf(root.Find("Button_100")));
            float2 start = w.map.starts[Types.Player], goal = w.map.starts[Types.Enemy];
            float2 spawnAt = start + math.normalize(w.map.Center - start) * 250f;
            yield return Click(ScreenOf(spawnAt));
            yield return Click(ScreenOf(spawnAt));
            yield return Seconds(0.5f);
            yield return Tap(Key.Escape);
            yield return Tap(Key.F2);
            yield return Tap(Key.A, Key.LeftCtrl);
            int selected = v.selection.Count;
            w.orders.notice = null;
            yield return Click(ScreenOf(goal), true);
            yield return Seconds(1.0f);
            float d0 = 0f;
            foreach (int i in v.selection.units) d0 += math.distance(u.pos[i], goal);
            d0 /= math.max(1, selected);
            w.gameSpeed = 8f;
            yield return Shot("200 tanks ordered across the map");
            int blocked = 0; float limit = Time.unscaledTime + 62f;
            while (Time.unscaledTime < limit)
            {
                yield return Seconds(1f);
                foreach (int i in v.selection.units) if (!w.nav.ground.Passable(w.map.CellAt(u.pos[i]))) blocked++;
            }
            float d1 = 0f; int arrived = 0;
            foreach (int i in v.selection.units) { float d = math.distance(u.pos[i], goal); d1 += d; if (d < 250f) arrived++; }
            d1 /= math.max(1, v.selection.Count);
            w.gameSpeed = 1f;
            yield return Shot("the column on its way around the lakes");
            Report("200 ground units cross the 10x10 km map (W-54)", selected == 200 && d1 < d0 * 0.45f && blocked == 0,
                selected + " tanks selected with Ctrl+A; mean distance to the far start " + d0.ToString("F0") + " m -> " + d1.ToString("F0") + " m after " + w.Time.ToString("F0") +
                " s of game time, " + arrived + " already there; position samples inside obstacles: " + blocked);

            yield return Tap(Key.F8);
            bool hidden = !v.hud.canvas.enabled;
            yield return Seconds(0.7f);                                          // screenshots are written at the end of a frame: let the last one land before counting
            int files = Directory.GetFiles(Paths.ScreenshotFolder, "*.png").Length;
            yield return Tap(Key.F12);
            yield return Seconds(0.8f);
            int files2 = Directory.GetFiles(Paths.ScreenshotFolder, "*.png").Length;
            Report("F8 hides all UI, F12 takes a screenshot (step 8)", hidden && files2 == files + 1, "HUD hidden " + hidden + ", PNG files " + files + " -> " + files2);
            yield return Tap(Key.F8);

            // --- Esc: pause menu with Resume / Restart / Quit to main menu
            yield return Tap(Key.Escape);
            bool pauseOpen = v.menus.PauseOpen;
            float tPaused = w.Time;
            yield return Seconds(0.6f);
            bool frozen = w.Time == tPaused;
            yield return Shot("pause menu");
            Transform pauseBox = v.menus.canvas.transform.Find("Pause/Box");
            yield return Click(ScreenOf(pauseBox.Find("Button_Resume")));
            bool resumed = !v.menus.PauseOpen;
            yield return Tap(Key.Escape);
            yield return Click(ScreenOf(pauseBox.Find("Button_Quit to main menu")));
            yield return Seconds(0.5f);
            Report("Esc pause menu: Resume, Quit to main menu (common rules 4)", pauseOpen && frozen && resumed && app.state == GameApp.State.Menu,
                "pause menu opened " + pauseOpen + ", simulation frozen " + frozen + ", Resume closed it " + resumed + ", state after Quit to main menu: " + app.state);
        }
    }
}
