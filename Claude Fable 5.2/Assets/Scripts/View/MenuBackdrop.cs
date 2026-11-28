using System.Collections;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// The living background of the main menu (V-17): a small real match without players. Two armies with tanks,
    /// infantry, aircraft and ships keep meeting on the 5 x 5 km map while the camera circles low over the
    /// battlefield, so the menu shows the actual game: terrain, water, sky, units and effects. The armies are
    /// renewed every now and then; nothing here is ever saved or counted.
    /// </summary>
    public sealed class MenuBackdrop
    {
        readonly GameApp app;
        public bool active, loading;
        float2 stage, dir, right;
        float respawnIn, angle;
        readonly List<int> blue = new List<int>(128), red = new List<int>(128), tmp = new List<int>(64);

        public MenuBackdrop(GameApp app) { this.app = app; }

        /// <summary>Generates the map and starts the show; the menu stays usable meanwhile.</summary>
        public IEnumerator Load()
        {
            if (loading || active || app.view == null) yield break;
            loading = true;
            var generator = new MapGenerator();
            IEnumerator gen = generator.Generate(Config.Map5, Config.MenuBackdropSeed);
            while (gen.MoveNext()) yield return null;
            if (app.state != GameApp.State.Menu || app.world != null)
            {
                // a match was started in the meantime: the map is not needed any more
                generator.Result.Dispose();
                loading = false;
                yield break;
            }
            var world = new World(generator.Result, false);
            world.victoryEnabled = false;
            world.fog.revealPlayer = true;
            world.economy.Grant(Types.Player, 50000);
            world.economy.Grant(Types.Enemy, 50000);
            app.world = world;
            World.Current = world;
            app.view.OnMatchLoaded(world);
            app.view.hud.SetVisible(false);
            app.view.uiVisible = false;

            MapData map = world.map;
            float2 start = map.starts[Types.Player];
            dir = math.normalize(map.Center - start);
            right = new float2(dir.y, -dir.x);
            stage = start + dir * 110f;             // on the flat plateau of the blue base
            // a small base behind the blue lines gives the flight something to pass
            string reason;
            world.buildings.SpawnNear(UnitType.GroundFactory, Types.Player, start - right * 70f, out reason);
            world.buildings.SpawnNear(UnitType.AirFactory, Types.Player, start + right * 80f, out reason);
            world.buildings.SpawnNear(UnitType.Storage, Types.Player, start - dir * 70f, out reason);
            Respawn(world);
            angle = 0.6f;
            active = true;
            loading = false;
            Log.Info("Main menu backdrop ready (5 x 5 km, seed " + Config.MenuBackdropSeed + ")");
        }

        void Group(World w, UnitType type, int faction, float2 at, int count, List<int> into, float2 facing)
        {
            tmp.Clear();
            TestContext.SpawnBlob(w, type, faction, at, count, tmp, math.atan2(facing.y, facing.x));
            into.AddRange(tmp);
        }

        void Respawn(World w)
        {
            w.ClearUnits(3, false, false);
            blue.Clear(); red.Clear();
            float2 a = stage - dir * 120f, b = stage + dir * 170f;
            Group(w, UnitType.Tank, Types.Player, a, 8, blue, dir);
            Group(w, UnitType.Apc, Types.Player, a - right * 40f, 5, blue, dir);
            Group(w, UnitType.Infantry, Types.Player, a + right * 40f, 12, blue, dir);
            Group(w, UnitType.Artillery, Types.Player, a - dir * 60f, 3, blue, dir);
            Group(w, UnitType.MobileAA, Types.Player, a - dir * 40f + right * 30f, 3, blue, dir);
            Group(w, UnitType.Fighter, Types.Player, a - dir * 200f, 5, blue, dir);
            Group(w, UnitType.Tank, Types.Enemy, b, 8, red, -dir);
            Group(w, UnitType.Apc, Types.Enemy, b + right * 40f, 5, red, -dir);
            Group(w, UnitType.Infantry, Types.Enemy, b - right * 40f, 12, red, -dir);
            Group(w, UnitType.Artillery, Types.Enemy, b + dir * 60f, 3, red, -dir);
            Group(w, UnitType.Bomber, Types.Enemy, b + dir * 260f, 4, red, -dir);
            Group(w, UnitType.Fighter, Types.Enemy, b + dir * 220f + right * 50f, 3, red, -dir);
            w.orders.Move(blue, b, false, OrderType.AttackMove);
            w.orders.Move(red, a, false, OrderType.AttackMove);
            respawnIn = Config.MenuBackdropRespawnSeconds;
        }

        /// <summary>Every frame while the menu is open: the camera flight and the renewal of the armies.</summary>
        public void Update(float dt)
        {
            World w = app.world;
            if (!active || w == null) return;
            respawnIn -= dt;
            if (respawnIn <= 0f) Respawn(w);
            angle += dt * math.radians(Config.MenuBackdropOrbitDegrees);
            float radius = Config.MenuBackdropOrbitRadius;
            float2 eye = stage + new float2(math.cos(angle), math.sin(angle)) * radius;
            float ground = math.max(w.map.Height(eye), 0f);
            Vector3 pos = new Vector3(eye.x, ground + Config.MenuBackdropHeight, eye.y);
            Vector3 target = new Vector3(stage.x, math.max(w.map.Height(stage), 0f) + 4f, stage.y);
            app.view.rig.distance = radius;
            Camera cam = app.view.cam;
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(target - pos, Vector3.up));
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 40000f;
        }

        public void Stop()
        {
            active = false;
            blue.Clear(); red.Clear();
        }
    }
}
