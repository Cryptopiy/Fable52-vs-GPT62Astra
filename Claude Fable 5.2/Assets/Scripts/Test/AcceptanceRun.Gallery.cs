using System.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    public static partial class AcceptanceRun
    {
        /// <summary>The n-th direct child with that name (the test panel has two "Player" and two "Enemy" buttons).</summary>
        static Transform Child(Transform root, string name, int nth = 0)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform c = root.GetChild(i);
                if (c.name == name && nth-- == 0) return c;
            }
            return null;
        }

        // ================================================================== part 5: every unit and building, close up
        /// <summary>
        /// Spawns one of each of the 12 unit types for both factions and the 5 buildings and takes close screenshots
        /// (silhouettes, team colours, aircraft shadows, ships on water, death effects): the visual part of W-13,
        /// W-25, W-31, W-32 and W-36 that numbers cannot prove.
        /// </summary>
        static IEnumerator Part5()
        {
            yield return app.LoadMatch(Config.Map5, false);
            World w = app.world; GameView v = app.view;
            w.enemyPassive = true; w.playerPassive = true;          // a parade, not a battle
            w.fog.revealPlayer = true;
            yield return Seconds(0.5f);
            float2 start = w.map.starts[Types.Player];
            float2 dir = math.normalize(w.map.Center - start), right = new float2(dir.y, -dir.x);
            string msg;

            UnitType[] ground = { UnitType.Tank, UnitType.Artillery, UnitType.Apc, UnitType.Infantry, UnitType.MobileAA, UnitType.Scout };
            for (int k = 0; k < ground.Length; k++)
            {
                v.spawnTool.Request(ground[k], Types.Player, 1, start + dir * 46f + right * ((k - 2.5f) * 12f), out msg);
                v.spawnTool.Request(ground[k], Types.Enemy, 1, start + dir * 66f + right * ((k - 2.5f) * 12f), out msg);
            }
            yield return Seconds(0.8f);
            yield return Frame(58f, start + dir * 50f);
            yield return Shot("gallery: Main Robot, Tank, Artillery, APC, Infantry Robot, Mobile AA, Ground Scout (blue row, red row behind)");
            yield return Frame(24f, start + dir * 46f + right * -24f);
            yield return Shot("gallery: Tank and Artillery close up");

            UnitType[] air = { UnitType.Fighter, UnitType.Bomber, UnitType.AirRecon };
            for (int k = 0; k < air.Length; k++)
            {
                v.spawnTool.Request(air[k], Types.Player, 1, start + dir * 170f + right * ((k - 1) * 60f), out msg);
                v.spawnTool.Request(air[k], Types.Enemy, 1, start + dir * 250f + right * ((k - 1) * 60f), out msg);
            }
            yield return Seconds(1.0f);
            yield return Frame(330f, start + dir * 210f);
            yield return Shot("gallery: Fighter, Bomber, Air Recon circling with their shadows");

            int seaCell = w.nav.NearestPassableCell(NavSystem.Naval, start, 0);
            float2 sea = w.map.CellCenter(seaCell);
            float2 out2 = math.normalizesafe(sea - start, -dir);
            UnitType[] ships = { UnitType.Cruiser, UnitType.Destroyer, UnitType.Battleship };
            for (int k = 0; k < ships.Length; k++)
            {
                v.spawnTool.Request(ships[k], Types.Player, 1, sea + out2 * (70f + k * 70f), out msg);
                v.spawnTool.Request(ships[k], Types.Enemy, 1, sea + out2 * (70f + k * 70f) + new float2(-out2.y, out2.x) * 90f, out msg);
            }
            yield return Seconds(1.0f);
            yield return Frame(300f, sea + out2 * 140f);
            yield return Shot("gallery: Cruiser, Destroyer, Battleship");

            // buildings of both colours around the start, a Shipyard on the shore, an Extractor on the nearest field
            v.spawnTool.Request(UnitType.GroundFactory, Types.Player, 1, start - dir * 70f + right * -70f, out msg);
            v.spawnTool.Request(UnitType.AirFactory, Types.Player, 1, start - dir * 70f + right * 70f, out msg);
            v.spawnTool.Request(UnitType.Storage, Types.Player, 1, start - dir * 130f, out msg);
            v.spawnTool.Request(UnitType.GroundFactory, Types.Enemy, 1, start + dir * 150f + right * -120f, out msg);
            v.spawnTool.Request(UnitType.Shipyard, Types.Player, 1, sea, out msg);
            int fi = 0;
            for (int i = 1; i < w.fields.all.Length; i++)
                if (math.distance(w.fields.all[i].pos, start) < math.distance(w.fields.all[fi].pos, start)) fi = i;
            v.spawnTool.Request(UnitType.Extractor, Types.Player, 1, w.fields.all[fi].pos, out msg);
            yield return Seconds(0.8f);
            yield return Frame(290f, start - dir * 40f);
            yield return Shot("gallery: Ground Factory, Air Factory, Storage (and an enemy Ground Factory)");
            Building yard = FirstBuilding(w, Types.Player, UnitType.Shipyard);
            if (yard != null)
            {
                yield return Frame(170f, yard.centre);
                yield return Shot("gallery: Shipyard on the shore");
            }
            yield return Frame(110f, w.fields.all[fi].pos);
            yield return Shot("gallery: Extractor on its captured field");

            int kinds = 0, buildings = 0;
            for (int t = 1; t < Types.UnitCount; t++) if (w.typeCount[0, t] >= 1 && w.typeCount[1, t] >= 1) kinds++;
            for (int t = Types.FirstBuilding; t < Types.Count; t++) if (w.typeCount[0, t] >= 1) buildings++;
            Report("all unit and building types spawned and drawn (W-20, W-32, W-36)", kinds == 12 && buildings == 5,
                kinds + " of 12 buildable unit types present for both factions, " + buildings + " of 5 building types for the player");

            // death effects: explosions and wrecks on land, falling aircraft, sinking ships
            yield return Frame(300f, sea + out2 * 140f);
            w.ClearUnits(3, false, true);
            yield return Seconds(1.2f);
            yield return Shot("gallery: ships sinking 1.2 s after they were destroyed");
            int effects = v.effects.ActiveCount + v.effects.wrecks.Count;
            Report("death effects are spawned from the pools (W-31)", effects > 0, "active effects and wrecks 1.2 s after destroying 24 units: " + effects);
        }
    }
}
