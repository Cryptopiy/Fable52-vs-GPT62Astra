using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// World-space markers drawn as sprites (V-08, V-16): the glow, ownership flag and capture progress of the
    /// resource fields (W-40), animated order markers, rally flags, dashed waypoint lines of the selection (W-48),
    /// the holographic footprint under the placement ghost (W-37) and the spawn cursor (W-59). Everything except
    /// the field markers is hidden with F8. Ground sprites are draped over the terrain by the sprite shader.
    /// </summary>
    public sealed class WorldMarkers
    {
        struct PingMark { public float2 pos; public Color color; public float age; }
        readonly World world;
        readonly List<PingMark> pings = new List<PingMark>(16);

        public WorldMarkers(World world) { this.world = world; }

        public void Ping(float2 p, Color c)
        {
            if (pings.Count >= 32) pings.RemoveAt(0);
            pings.Add(new PingMark { pos = p, color = c });
        }

        float Ground(float2 p) { return math.max(world.map.Height(p), Config.WaterLevel) + 0.5f; }

        public void Emit(SpriteBatch ground, SpriteBatch overlay, GameView view, float dt, bool uiVisible)
        {
            float time = view.app.realTime;
            MapData map = world.map;
            UnitStore u = world.units;
            FogSystem fog = world.fog;

            // ---- resource fields: ring in the colour of the owner the player knows about, arc = capture progress
            FieldSystem.Field[] fields = world.fields.all;
            for (int i = 0; i < fields.Length; i++)
            {
                FieldSystem.Field f = fields[i];
                bool reveal = fog.revealPlayer;
                if (!f.discovered[Types.Player] && !reveal) continue;
                int owner = reveal ? f.owner : f.knownOwner[Types.Player];             // W-19: enemy markers are hidden by the fog
                Color c = Config.FactionColor(owner);
                c.a = owner < 0 ? 0.55f : 0.9f;
                float3 p = new float3(f.pos.x, Ground(f.pos), f.pos.y);
                // the ore lights the ground around it; a slowly turning ring in the colour of the owner
                ground.Add(p, 30f, 30f, new Color(1f, 0.72f, 0.25f, 0.20f + 0.05f * math.sin(time * 2.2f + i)), SpriteShape.Glow, 0f, SpriteMode.Ground);
                ground.Add(p, 23f, 23f, c, SpriteShape.SelectRing, 0.1f, SpriteMode.Ground, time * 0.25f + i);
                if (owner >= 0)
                {
                    // ownership is visible from afar: a flag in the owner's colour above the field
                    Color fc = Config.FactionColor(owner); fc.a = 0.95f;
                    overlay.Add(p + new float3(0f, 13f, 0f), 12f, 12f, fc, SpriteShape.Flag, 0f, SpriteMode.World);
                }
                bool seen = reveal || fog.IsVisible(Types.Player, f.pos);
                if (seen && f.capturer >= 0 && f.progress > 0f)
                {
                    Color pc = Config.FactionColor(f.capturer);
                    ground.Add(p + new float3(0f, 0.1f, 0f), Config.CaptureRadius * 2f, Config.CaptureRadius * 2f, pc, SpriteShape.Arc, f.progress / Config.CaptureTime, SpriteMode.Ground);
                }
                else if (seen && f.contested)
                    ground.Add(p + new float3(0f, 0.1f, 0f), Config.CaptureRadius * 2f, Config.CaptureRadius * 2f, new Color(1f, 1f, 1f, 0.5f), SpriteShape.Ring, 0.04f, SpriteMode.Ground);
            }

            // ---- order pings shrink and fade
            for (int i = pings.Count - 1; i >= 0; i--)
            {
                PingMark pm = pings[i];
                pm.age += dt;
                if (pm.age > 0.6f) { pings.RemoveAt(i); continue; }
                pings[i] = pm;
                if (!uiVisible) continue;
                float t = pm.age / 0.6f;
                Color c = pm.color; c.a = 1f - t * t;
                float size = math.lerp(30f, 9f, t);
                float3 at = new float3(pm.pos.x, Ground(pm.pos) + 0.2f, pm.pos.y);
                // a ring closing on the spot and three chevrons dropping onto it
                ground.Add(at, size, size, c, SpriteShape.SelectRing, 0.22f, SpriteMode.Ground, t * 2.5f);
                ground.Add(at, 4f, 4f, c, SpriteShape.Disc, 0f, SpriteMode.Ground);
                for (int k = 0; k < 3; k++)
                {
                    float drop = math.saturate(1f - t * 1.4f + k * 0.15f);
                    Color cc = c; cc.a *= math.saturate(1.2f - k * 0.3f);
                    overlay.Add(at + new float3(0f, 2.5f + drop * 9f + k * 3.2f, 0f), 7f, 7f, cc, SpriteShape.Chevron, 0f, SpriteMode.World, math.PI);
                }
            }
            if (!uiVisible) return;

            Selection sel = view.selection;
            PlayerController pc2 = view.controller;

            // ---- rally point of the selected factory
            Building b = sel.SingleBuilding;
            if (b != null && b.faction == Types.Player && b.IsFactory && b.hasRally)
            {
                float3 from = new float3(b.centre.x, Ground(b.centre) + 2f, b.centre.y), to = new float3(b.rally.x, Ground(b.rally), b.rally.y);
                overlay.Add(from, 3f, 0f, new Color(1f, 0.95f, 0.4f, 0.85f), SpriteShape.Dash, 0f, SpriteMode.Line, 0f, to);
                ground.Add(to, 11f, 11f, new Color(1f, 0.95f, 0.4f, 0.9f), SpriteShape.SelectRing, 0.25f, SpriteMode.Ground, time * 0.8f);
                overlay.Add(to + new float3(0f, 5.5f, 0f), 11f, 11f, new Color(1f, 0.9f, 0.3f, 1f), SpriteShape.Flag, 0f, SpriteMode.World);
            }

            // ---- waypoint lines of the selected units (current destination, then the Shift-queue)
            if (sel.Commandable)
            {
                int shown = 0;
                for (int k = 0; k < sel.units.Count && shown < Config.MaxSelectionLines; k++)
                {
                    int i = sel.units[k];
                    byte ord = u.order[i];
                    if (ord == (byte)OrderType.None || ord == (byte)OrderType.Hold) continue;
                    if (u.queueCount[i] == 0 && (u.flags[i] & UF.Arrived) != 0) continue;
                    Color c = ord == (byte)OrderType.AttackMove || ord == (byte)OrderType.Attack ? new Color(1f, 0.4f, 0.3f, 0.55f)
                            : (ord == (byte)OrderType.Patrol ? new Color(0.4f, 0.8f, 1f, 0.55f) : (ord == (byte)OrderType.Guard ? new Color(1f, 0.9f, 0.3f, 0.55f) : new Color(0.4f, 1f, 0.5f, 0.55f)));
                    float3 a = new float3(u.pos[i].x, u.height[i] + 1f, u.pos[i].y);
                    float2 s = u.slot[i];
                    if ((ord == (byte)OrderType.Guard || ord == (byte)OrderType.Attack) && u.IsAlive(u.orderUnit[i])) s = u.pos[u.orderUnit[i]];
                    float3 next = new float3(s.x, Ground(s), s.y);
                    overlay.Add(a, 2.4f, 0f, c, SpriteShape.Dash, 0f, SpriteMode.Line, 0f, next);
                    if (shown < 60) ground.Add(next, 5.5f, 5.5f, c, SpriteShape.SelectRing, 0f, SpriteMode.Ground, time);
                    int qc = u.queueCount[i];
                    for (int q = 0; q < qc; q++)
                    {
                        QueuedOrder qo = u.queue[i * UnitStore.QueueSize + q];
                        float3 to = new float3(qo.slot.x, Ground(qo.slot), qo.slot.y);
                        Color qcol = qo.type == (byte)OrderType.Patrol ? new Color(0.4f, 0.8f, 1f, 0.45f) : new Color(0.75f, 0.95f, 0.8f, 0.45f);
                        overlay.Add(next, 2.2f, 0f, qcol, SpriteShape.Dash, 0f, SpriteMode.Line, 0f, to);
                        if (shown < 40) ground.Add(to, 5f, 5f, qcol, SpriteShape.SelectRing, 0f, SpriteMode.Ground, time);
                        next = to;
                    }
                    shown++;
                }
            }

            // ---- cursors that live in the world
            if (pc2.hoverGroundValid)
            {
                float3 hp = pc2.hoverGround + new float3(0f, 0.6f, 0f);
                if (pc2.mode == InputMode.Place)
                {
                    UnitDef d = Config.Def(pc2.placeType);
                    float3 at = view.units.previewPos; at.y = Ground(at.xz) + 0.3f;
                    Color c = view.units.previewValid ? new Color(0.2f, 1f, 0.3f, 0.45f) : new Color(1f, 0.15f, 0.1f, 0.5f);
                    // the footprint the building will block
                    ground.Add(at, d.footX * map.cell, d.footZ * map.cell, c, SpriteShape.Rect, 0f, SpriteMode.Ground);
                    int robot = world.mainRobot[Types.Player];
                    if (robot >= 0) overlay.Add(new float3(u.pos[robot].x, u.height[robot] + 3f, u.pos[robot].y), 1.5f, 0f, c, SpriteShape.Beam, 0f, SpriteMode.Line, 0f, at);
                }
                else if (pc2.mode == InputMode.Spawn)
                {
                    // the disc grows with the number of units that will appear
                    UnitDef d = Config.Def(pc2.spawnType);
                    float spacing = Types.IsBuilding(pc2.spawnType) ? d.radius * 2f : d.radius * Config.SlotSpacingFactor;
                    float r = Types.IsBuilding(pc2.spawnType) ? d.radius : math.max(d.radius * 1.5f, math.sqrt(pc2.spawnCount / math.PI) * spacing);
                    Color c = Config.FactionColor(pc2.spawnFaction); c.a = 0.85f;
                    ground.Add(hp, r * 2f, r * 2f, c, SpriteShape.Ring, 0.06f, SpriteMode.Ground);
                    ground.Add(hp, 6f, 6f, c, SpriteShape.IconCross, 0f, SpriteMode.Ground);
                }
                else if (pc2.mode != InputMode.Normal)
                {
                    Color c = pc2.mode == InputMode.AttackMove ? new Color(1f, 0.4f, 0.3f, 0.9f) : (pc2.mode == InputMode.Patrol ? new Color(0.4f, 0.8f, 1f, 0.9f)
                            : (pc2.mode == InputMode.Guard ? new Color(1f, 0.9f, 0.3f, 0.9f) : new Color(0.4f, 1f, 0.5f, 0.9f)));
                    ground.Add(hp, 12f, 12f, c, SpriteShape.Ring, 0.2f, SpriteMode.Ground);
                    ground.Add(hp, 5f, 5f, c, SpriteShape.IconCross, 0f, SpriteMode.Ground);
                }
            }
        }
    }
}
