using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>Self-tests of the player-side tools that work without a window: selection (W-44) and the spawn tool (W-59).</summary>
    public static partial class SelfTests
    {
        public static IEnumerator SelectionPerformance(TestContext c)
        {
            yield return null;
            MapData m = c.Map5;
            World w = c.EmptyWorld(m);
            var mine = new List<int>();
            TestContext.SpawnBlob(w, UnitType.Infantry, Types.Player, m.starts[0], 4000, mine);
            TestContext.SpawnBlob(w, UnitType.Fighter, Types.Player, m.starts[0], 990, mine);
            TestContext.SpawnBlob(w, UnitType.Scout, Types.Player, m.starts[0] + new float2(260f, 0f), 10, mine);
            TestContext.SpawnBlob(w, UnitType.Tank, Types.Enemy, m.starts[0] + new float2(0f, 260f), 200, null);
            TestContext.Step(w, 2);
            float2 centre = float2.zero;
            foreach (int i in mine) centre += w.units.pos[i];
            centre /= mine.Count;

            // A camera that never renders: the selection only needs its matrices (the same code path as in the game).
            var go = new GameObject("SelfTestCamera");
            var cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.fieldOfView = Config.CameraFov; cam.aspect = Screen.width / (float)math.max(1, Screen.height);
            cam.nearClipPlane = 5f; cam.farClipPlane = 20000f;
            go.transform.SetPositionAndRotation(new Vector3(centre.x, 2600f, centre.y), Quaternion.Euler(90f, 0f, 0f));
            var sel = new Selection(w);
            var whole = new Vector2(Screen.width, Screen.height);
            sel.SelectInRect(cam, Vector2.zero, Vector2.one, false, -1, false, false);            // first call (job warm-up)

            long t0 = Stopwatch.GetTimestamp();
            sel.SelectInRect(cam, Vector2.zero, whole, false, -1, false, false);                   // box over the whole screen
            float boxMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            int boxed = sel.Count;
            bool onlyOwn = true;
            foreach (int i in sel.units) if (w.units.faction[i] != Types.Player) onlyOwn = false;

            t0 = Stopwatch.GetTimestamp();
            sel.SelectInRect(cam, Vector2.zero, Vector2.zero, false, -1, true, true);              // Ctrl+A: all combat units
            float allMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
            int combat = sel.Count;

            sel.SelectInRect(cam, Vector2.zero, whole, false, (int)UnitType.Scout, false, false);  // double click: one type on screen
            int scouts = sel.Count;

            c.Report("selecting 5 000 units in one frame (W-44)", boxed == 5000 && onlyOwn && combat == 5000 && scouts == 10 && boxMs < 60f && allMs < 60f,
                "box over 5 000 own units (ground + air) and 200 enemies: " + boxed + " selected, only own units: " + onlyOwn + ", " + boxMs.ToString("F2") +
                " ms; Ctrl+A: " + combat + " combat units in " + allMs.ToString("F2") + " ms; same-type selection: " + scouts + " Scouts (limit 60 ms per frame)");
            sel.Dispose();
            Object.DestroyImmediate(go);
            w.Dispose();
        }

        public static IEnumerator SpawnToolRules(TestContext c)
        {
            yield return null;
            MapData m = c.Map5;
            World w = c.EmptyWorld(m);
            var tool = new SpawnTool(w);
            float2 land = m.starts[0];
            int seaCell = w.nav.NearestPassableCell(NavSystem.Naval, land, 0);
            float2 sea = m.CellCenter(seaCell);
            string msg;

            // ships on land: nothing spawns, a message explains it
            bool shipOnLand = tool.Request(UnitType.Destroyer, Types.Player, 5, land, out msg);
            string shipMsg = msg;
            // ground units clicked on open water: the nearest land is used
            bool tanksOnSea = tool.Request(UnitType.Tank, Types.Player, 50, sea, out msg);
            // ships on water, aircraft anywhere, a building
            bool shipsOnSea = tool.Request(UnitType.Destroyer, Types.Enemy, 20, sea, out msg);
            bool planes = tool.Request(UnitType.Bomber, Types.Enemy, 100, sea, out msg);
            bool storage = tool.Request(UnitType.Storage, Types.Player, 1, land + math.normalize(m.Center - land) * 340f, out msg);
            TestContext.Step(w, 1);                                                // the building's footprint enters the nav grid
            // 10 000 in one click, created over several frames
            bool many = tool.Request(UnitType.Infantry, Types.Player, 10000, land, out msg);
            float worstMs = 0f; int frames = 0;
            while (tool.Busy && frames < 200)
            {
                long t0 = Stopwatch.GetTimestamp();
                tool.Update();
                w.BeginFrame(); w.Tick();
                worstMs = math.max(worstMs, (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency));
                frames++;
                if (frames % 3 == 0) yield return null;
            }

            UnitStore u = w.units;
            int tanksInWater = 0, shipsOnGround = 0, overlapping = 0;
            for (int i = 0; i < u.highWater; i++)
            {
                if (u.alive[i] == 0) continue;
                int cell = m.CellAt(u.pos[i]);
                if (u.type[i] == (byte)UnitType.Tank && !w.nav.ground.Passable(cell)) tanksInWater++;
                if (u.type[i] == (byte)UnitType.Destroyer && !w.nav.naval.Passable(cell)) shipsOnGround++;
            }
            // no two infantry robots start on top of each other: sample pairs of neighbours in spawn order
            int first = -1;
            for (int i = 0; i < u.highWater; i++)
            {
                if (u.alive[i] == 0 || u.type[i] != (byte)UnitType.Infantry) continue;
                if (first >= 0 && math.distance(u.pos[i], u.pos[first]) < Config.Def(UnitType.Infantry).radius) overlapping++;
                first = i;
            }
            int infantry = w.typeCount[0, (int)UnitType.Infantry];
            c.Report("spawn tool placement rules (W-59)",
                !shipOnLand && shipMsg.Contains("water") && tanksOnSea && w.typeCount[0, (int)UnitType.Tank] == 50 && tanksInWater == 0 &&
                shipsOnSea && w.typeCount[1, (int)UnitType.Destroyer] == 20 && shipsOnGround == 0 && planes && w.typeCount[1, (int)UnitType.Bomber] == 100 &&
                storage && w.buildingCount[0] == 1 && many && infantry == 10000 && overlapping == 0 && worstMs < 250f,
                "Destroyers clicked on land: refused (\"" + shipMsg + "\"); 50 Tanks clicked on the sea: " + w.typeCount[0, (int)UnitType.Tank] + " spawned, in water " + tanksInWater +
                "; 20 Destroyers on water: " + w.typeCount[1, (int)UnitType.Destroyer] + ", aground " + shipsOnGround + "; 100 Bombers over the sea: " + w.typeCount[1, (int)UnitType.Bomber] +
                "; Storage spawned: " + storage + "; 10 000 Infantry Robots in one click: " + infantry + " over " + frames + " frames, slowest frame " + worstMs.ToString("F1") +
                " ms (limit 250), stacked pairs " + overlapping);

            // the unit cap stops the tool with a message (W-35)
            tool.Request(UnitType.Infantry, Types.Player, 10000, land, out msg);
            tool.Request(UnitType.Infantry, Types.Player, 10000, land, out msg);
            string capMsg = msg;
            for (int k = 0; k < 40 && tool.Busy; k++) tool.Update();
            bool refused = !tool.Request(UnitType.Scout, Types.Player, 10, land, out msg);
            c.Report("spawn tool respects the unit cap (W-35, W-59)", w.unitCount[0] == Config.MaxUnitsPerFaction && refused && msg.Contains("cap") && capMsg.Contains("cap"),
                "player units " + w.unitCount[0] + " of " + Config.MaxUnitsPerFaction + "; third click: \"" + capMsg + "\"; next click refused: \"" + msg + "\"");
            w.Dispose();
        }
    }
}
