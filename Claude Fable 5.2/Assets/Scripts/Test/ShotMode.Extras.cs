using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Extra views of the screenshot mode (12 .. 18), captured only when they are asked for with -shotonly:
    /// a building site, a burning building, the ground units, aircraft and ships from close by, the placement
    /// ghost and the base from the usual playing height. They are not part of the before / after comparison
    /// (the old build did not have them).
    /// </summary>
    public static partial class ShotMode
    {
        static IEnumerator Extras()
        {
            MapData map = w.map;
            UnitStore u = w.units;
            float2 start = map.starts[Types.Player];
            float2 dir = math.normalize(map.Center - start), right = new float2(dir.y, -dir.x);
            float home = YawDeg(dir);
            float2 yard = start + dir * 150f;
            string why;
            w.fog.revealPlayer = true;

            if (Wanted(12))
            {
                ClearField();
                Footprint fp;
                Building a = null, b = null;
                if (w.buildings.CanPlace(UnitType.AirFactory, Types.Player, yard, false, out fp, out why)) a = w.buildings.Create(UnitType.AirFactory, Types.Player, fp, false);
                if (w.buildings.CanPlace(UnitType.Storage, Types.Player, yard + right * 46f + dir * 6f, false, out fp, out why)) b = w.buildings.Create(UnitType.Storage, Types.Player, fp, false);
                for (int f = 0; f < 60; f++)
                {
                    if (a != null) { a.progress = 0.56f; u.airTimer[a.unit] = 0.56f; }
                    if (b != null) { b.progress = 0.22f; u.airTimer[b.unit] = 0.22f; }
                    yield return null;
                }
                Ui(false);
                Look(yard + right * 14f, 118f, home + 28f);
                yield return Frames(30);
                if (a != null) { a.progress = 0.56f; u.airTimer[a.unit] = 0.56f; }
                yield return Capture(12, "construction_site");
                if (a != null) w.buildings.Cancel(a);
                if (b != null) w.buildings.Cancel(b);
            }

            if (Wanted(13))
            {
                ClearField();
                Building a = w.buildings.SpawnNear(UnitType.GroundFactory, Types.Player, yard + dir * 120f, out why);
                Building b = w.buildings.SpawnNear(UnitType.Storage, Types.Player, yard + dir * 120f + right * 46f, out why);
                if (a != null) { u.hp[a.unit] = Config.Def(a.type).hp * 0.22f; w.buildings.Enqueue(a, UnitType.Tank); }
                if (b != null) u.hp[b.unit] = Config.Def(b.type).hp * 0.5f;
                Ui(true);
                Look(yard + dir * 120f + right * 16f, 112f, home + 205f);
                yield return Seconds(4f);
                yield return Capture(13, "damaged_buildings");
            }

            if (Wanted(14))
            {
                ClearField();
                var line = new List<int>();
                float2 at = yard - dir * 60f;
                UnitType[] types = { UnitType.Tank, UnitType.Artillery, UnitType.Apc, UnitType.MobileAA, UnitType.Scout, UnitType.Infantry };
                for (int k = 0; k < types.Length; k++) Spawn(types[k], Types.Player, at + right * (k - 2.5f) * 9.5f, types[k] == UnitType.Infantry ? 3 : 1, line, Turn(-dir, 35f));
                Ui(false);
                Look(at + right * 1f, 30f, home + 10f);
                yield return Seconds(1.5f);
                yield return Capture(14, "ground_units_close");
            }

            if (Wanted(15))
            {
                ClearField();
                float2 at = yard - dir * 60f;
                var list = new List<int>();
                Spawn(UnitType.Tank, Types.Player, at, 3, list, dir);
                Spawn(UnitType.Tank, Types.Enemy, at + right * 26f, 2, list, -dir);
                w.enemyPassive = true;
                view.units.previewActive = true;
                view.units.previewValid = true;
                view.units.previewType = UnitType.GroundFactory;
                view.units.previewPos = new float3(at.x + dir.x * 70f, map.Height(at + dir * 70f), at.y + dir.y * 70f);
                Ui(true);
                view.selection.Clear();
                foreach (int i in list) if (u.faction[i] == Types.Player) view.selection.Add(i);
                Look(at + dir * 26f, 86f, home - 18f);
                yield return Seconds(1.2f);
                view.units.previewActive = true;
                yield return Capture(15, "ghost_and_selection");
                view.units.previewActive = false;
                w.enemyPassive = false;
            }

            if (Wanted(16))
            {
                ClearField();
                float2 at = yard + right * 260f;
                var planes = new List<int>();
                Spawn(UnitType.Bomber, Types.Player, at, 2, planes, dir);
                Spawn(UnitType.Fighter, Types.Player, at + right * 40f, 3, planes, dir);
                Spawn(UnitType.AirRecon, Types.Player, at - right * 40f, 2, planes, dir);
                w.orders.Move(planes, at + dir * 900f, false, OrderType.Move);
                Ui(false);
                yield return Seconds(2.5f);
                float2 c = float2.zero;
                foreach (int i in planes) c += u.pos[i];
                c /= planes.Count;
                Look(c + dir * 60f, 210f, home + 150f);
                yield return Frames(6);
                yield return Capture(16, "aircraft_close");
            }

            if (Wanted(17))
            {
                ClearField();
                int cell = w.nav.NearestPassableCell(NavSystem.Naval, start, 0);
                float2 sea = map.CellCenter(cell);
                float2 outward = math.normalizesafe(sea - start, -dir);
                float2 along = new float2(outward.y, -outward.x);
                var fleet = new List<int>();
                float2 at = sea + outward * 120f;
                Spawn(UnitType.Battleship, Types.Player, at, 1, fleet, along);
                Spawn(UnitType.Cruiser, Types.Player, at + outward * 45f, 1, fleet, along);
                Spawn(UnitType.Destroyer, Types.Player, at - outward * 40f, 2, fleet, along);
                w.orders.Move(fleet, at + along * 400f, false, OrderType.Move);
                Ui(false);
                yield return Seconds(5f);
                float2 c = float2.zero;
                foreach (int i in fleet) c += u.pos[i];
                c /= fleet.Count;
                Look(c, 150f, YawDeg(Turn(-outward, 40f)));
                yield return Frames(6);
                yield return Capture(17, "ships_close");
            }

            if (Wanted(18))
            {
                // the base and the meadows around it from the usual playing height: the far scale of the ground
                // texture must not show its repetition here
                ClearField();
                Ui(false);
                Look(start + dir * 60f, 430f, home + 45f);
                yield return Frames(30);
                yield return Capture(18, "base_mid_zoom");
            }
        }
    }
}
