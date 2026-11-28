using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    public static partial class ShotMode
    {
        static readonly List<int> blue = new List<int>(2048), red = new List<int>(2048);
        static Building factory;

        /// <summary>The ten in-game views, always in the same order on the same map (view 1 is the main menu).</summary>
        static IEnumerator Views()
        {
            MapData map = w.map;
            float2 start = map.starts[Types.Player];
            float2 dir = math.normalize(map.Center - start), right = new float2(dir.y, -dir.x);
            float home = YawDeg(dir);
            w.fog.revealPlayer = true;
            int robot = w.mainRobot[Types.Player];
            string why;

            // ---- 2: player base with the Main Robot, close up
            factory = w.buildings.SpawnNear(UnitType.GroundFactory, Types.Player, start - dir * 78f - right * 84f, out why);
            w.buildings.SpawnNear(UnitType.AirFactory, Types.Player, start - dir * 78f + right * 84f, out why);
            w.buildings.SpawnNear(UnitType.Storage, Types.Player, start - dir * 150f - right * 10f, out why);
            w.buildings.SpawnNear(UnitType.Storage, Types.Player, start - dir * 150f + right * 34f, out why);
            if (Wanted(2))
            {
                blue.Clear();
                Spawn(UnitType.Tank, Types.Player, start + dir * 52f - right * 34f, 4, blue, dir);
                Spawn(UnitType.Apc, Types.Player, start + dir * 56f + right * 30f, 3, blue, dir);
                Spawn(UnitType.Infantry, Types.Player, start + dir * 30f + right * 44f, 8, blue, dir);
                Spawn(UnitType.MobileAA, Types.Player, start - dir * 6f - right * 58f, 2, blue, dir);
                Spawn(UnitType.Scout, Types.Player, start + dir * 22f - right * 52f, 2, blue, dir);
                Spawn(UnitType.Artillery, Types.Player, start - dir * 24f + right * 62f, 2, blue, dir);
                Ui(true);
                view.selection.Set(robot);
                Look(start - dir * 44f, 205f, home + 162f);
                yield return Seconds(2.0f);
                yield return Capture(2, "base_main_robot");
            }

            // ---- 3: mixed ground battle, close up
            if (Wanted(3))
            {
                ClearField();
                blue.Clear(); red.Clear();
                float2 a = start + dir * 122f, b = start + dir * 244f;
                Spawn(UnitType.Tank, Types.Player, a - right * 30f, 6, blue, dir);
                Spawn(UnitType.Apc, Types.Player, a + right * 34f, 4, blue, dir);
                Spawn(UnitType.Infantry, Types.Player, a + dir * 22f, 10, blue, dir);
                Spawn(UnitType.Artillery, Types.Player, a - dir * 46f, 2, blue, dir);
                Spawn(UnitType.MobileAA, Types.Player, a - dir * 30f + right * 50f, 2, blue, dir);
                Spawn(UnitType.Tank, Types.Enemy, b + right * 28f, 6, red, -dir);
                Spawn(UnitType.Apc, Types.Enemy, b - right * 36f, 5, red, -dir);
                Spawn(UnitType.Infantry, Types.Enemy, b - dir * 20f, 12, red, -dir);
                Spawn(UnitType.Artillery, Types.Enemy, b + dir * 44f, 2, red, -dir);
                w.orders.Move(blue, b, false, OrderType.AttackMove);
                w.orders.Move(red, a, false, OrderType.AttackMove);
                Ui(true);
                for (int k = 0; k < 6 && k < blue.Count; k++) view.selection.Add(blue[k]);
                Look((a + b) * 0.5f, 96f, home + 62f);
                yield return Seconds(3.6f);
                yield return Capture(3, "ground_battle");
            }

            // ---- 4: air battle
            if (Wanted(4))
            {
                ClearField();
                blue.Clear(); red.Clear();
                float2 a = start + dir * 210f + right * 300f;
                Spawn(UnitType.MobileAA, Types.Player, a + dir * 60f, 6, blue, dir);
                Spawn(UnitType.Tank, Types.Player, a + dir * 20f - right * 40f, 4, blue, dir);
                var fighters = new List<int>();
                Spawn(UnitType.Fighter, Types.Player, a - dir * 60f, 10, fighters, dir);
                Spawn(UnitType.Bomber, Types.Enemy, a + dir * 300f, 8, red, -dir);
                var escorts = new List<int>();
                Spawn(UnitType.Fighter, Types.Enemy, a + dir * 340f + right * 60f, 6, escorts, -dir);
                w.orders.Move(red, a + dir * 40f, false, OrderType.AttackMove);
                w.orders.Move(escorts, a, false, OrderType.AttackMove);
                w.orders.Move(fighters, a + dir * 300f, false, OrderType.AttackMove);
                Ui(false);
                Look(a + dir * 120f, 270f, home - 38f);
                yield return Seconds(3.4f);
                yield return Capture(4, "air_battle");
            }

            // ---- 5: naval battle near the coast
            int seaCell = w.nav.NearestPassableCell(NavSystem.Naval, start, 0);
            float2 sea = map.CellCenter(seaCell);
            float2 outward = math.normalizesafe(sea - start, -dir), along = new float2(outward.y, -outward.x);
            if (Wanted(5))
            {
                ClearField();
                blue.Clear(); red.Clear();
                float2 a = sea + outward * 150f - along * 105f, b = sea + outward * 165f + along * 105f;
                Spawn(UnitType.Cruiser, Types.Player, a - along * 60f, 2, blue, along);
                Spawn(UnitType.Destroyer, Types.Player, a + outward * 50f, 3, blue, along);
                Spawn(UnitType.Battleship, Types.Player, a - outward * 30f, 1, blue, along);
                Spawn(UnitType.Destroyer, Types.Enemy, b + outward * 40f, 3, red, -along);
                Spawn(UnitType.Battleship, Types.Enemy, b, 1, red, -along);
                Spawn(UnitType.Cruiser, Types.Enemy, b + along * 70f, 1, red, -along);
                w.orders.Move(blue, b, false, OrderType.AttackMove);
                w.orders.Move(red, a, false, OrderType.AttackMove);
                Ui(false);
                Look(sea + outward * 135f, 285f, YawDeg(Turn(-outward, 28f)));
                yield return Seconds(4.2f);
                yield return Capture(5, "naval_battle");
            }

            // ---- 6: forest, rocks and terrain detail, close up
            if (Wanted(6))
            {
                ClearField();
                Ui(false);
                Look(RichestDecorSpot(map, start), 74f, home + 15f);
                yield return Seconds(1.0f);
                yield return Capture(6, "forest_rocks_terrain");
            }

            // ---- 7: coast and water, close up
            if (Wanted(7))
            {
                ClearField();
                Ui(false);
                float2 shore = sea - outward * 28f;
                Look(shore, 105f, YawDeg(Turn(outward, 62f)));
                yield return Seconds(1.0f);
                yield return Capture(7, "coast_water");
            }

            // ---- 8: a large army (1 200 units) at mid zoom, then 9: the whole map with that army on it
            float2 field = start + dir * 1500f;
            if (Wanted(8) || Wanted(9) || Wanted(10))
            {
                ClearField();
                blue.Clear(); red.Clear();
                float2 a = field, b = field + dir * 540f;
                Spawn(UnitType.Tank, Types.Player, a, 300, blue, dir);
                Spawn(UnitType.Apc, Types.Player, a + right * 150f, 150, blue, dir);
                Spawn(UnitType.Infantry, Types.Player, a - right * 150f, 220, blue, dir);
                Spawn(UnitType.Artillery, Types.Player, a - dir * 110f, 40, blue, dir);
                Spawn(UnitType.MobileAA, Types.Player, a - dir * 70f + right * 90f, 40, blue, dir);
                Spawn(UnitType.Fighter, Types.Player, a - dir * 120f, 30, blue, dir);
                Spawn(UnitType.Bomber, Types.Player, a - dir * 200f, 20, blue, dir);
                Spawn(UnitType.Tank, Types.Enemy, b, 150, red, -dir);
                Spawn(UnitType.Apc, Types.Enemy, b + right * 120f, 100, red, -dir);
                Spawn(UnitType.Infantry, Types.Enemy, b - right * 120f, 120, red, -dir);
                Spawn(UnitType.Fighter, Types.Enemy, b + dir * 100f, 30, red, -dir);
                w.orders.Move(blue, b, false, OrderType.AttackMove);
                w.orders.Move(red, a, false, OrderType.AttackMove);
                Ui(true);
                Look(field + dir * 250f, 800f, home);
                yield return Seconds(5.0f);
                if (Wanted(8)) yield return Capture(8, "large_army");
            }
            if (Wanted(9))
            {
                Ui(false);
                Look(map.Center, 1e7f, home);
                yield return Seconds(0.5f);
                yield return Capture(9, "whole_map");
            }

            // ---- 10: a fog-of-war edge: visible now / explored / unexplored side by side
            if (Wanted(10))
            {
                ClearField();
                blue.Clear();
                w.fog.revealPlayer = false;
                Spawn(UnitType.Tank, Types.Player, field + right * 330f, 6, blue, dir);
                Spawn(UnitType.Scout, Types.Player, field + right * 350f + dir * 30f, 2, blue, dir);
                Ui(false);
                Look(field + right * 560f + dir * 160f, 1050f, home - 20f);
                yield return Seconds(2.5f);
                yield return Capture(10, "fog_edge");
            }

            // ---- 11: HUD with a factory selected and the test panel open
            if (Wanted(11) && factory != null)
            {
                ClearField();
                w.fog.revealPlayer = false;
                blue.Clear();
                Spawn(UnitType.Tank, Types.Player, start + dir * 40f, 3, blue, dir);
                Spawn(UnitType.Infantry, Types.Player, start + dir * 30f + right * 40f, 5, blue, dir);
                w.buildings.SetRally(factory, factory.centre + dir * 90f + right * 30f);
                UnitType[] queue = { UnitType.Tank, UnitType.Apc, UnitType.Infantry, UnitType.Artillery, UnitType.MobileAA, UnitType.Scout, UnitType.Tank };
                foreach (UnitType t in queue) w.buildings.Enqueue(factory, t);
                Ui(true);
                view.selection.Set(factory.unit);
                if (!view.testPanel.Visible) view.testPanel.Toggle();
                Look(factory.centre + dir * 30f + right * 30f, 190f, home + 18f);
                yield return Seconds(4.0f);
                yield return Capture(11, "hud_factory_test_panel");
            }
        }

        /// <summary>The 64 m map square with the most trees and rocks within 2.5 km of a point: the same spot in every run.</summary>
        static float2 RichestDecorSpot(MapData map, float2 near)
        {
            const float cell = 96f;
            int n = Mathf.CeilToInt(map.size / cell);
            var trees = new int[n * n];
            var rocks = new int[n * n];
            for (int i = 0; i < map.trees.Length; i++) trees[math.min(n - 1, (int)(map.trees[i].pos.z / cell)) * n + math.min(n - 1, (int)(map.trees[i].pos.x / cell))]++;
            for (int i = 0; i < map.rocks.Length; i++) rocks[math.min(n - 1, (int)(map.rocks[i].pos.z / cell)) * n + math.min(n - 1, (int)(map.rocks[i].pos.x / cell))]++;
            int best = 0; float bestScore = -1f;
            for (int c = 0; c < n * n; c++)
            {
                float2 centre = new float2((c % n + 0.5f) * cell, (c / n + 0.5f) * cell);
                float d = math.distance(centre, near);
                if (d > 2500f || d < 350f) continue;
                if (trees[c] < 10) continue;
                float score = math.min(trees[c], 36) + 12f * math.min(rocks[c], 3) - d * 0.002f;
                if (score > bestScore) { bestScore = score; best = c; }
            }
            return new float2((best % n + 0.5f) * cell, (best / n + 0.5f) * cell);
        }
    }
}
