using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Where effects come from: the simulation's events of this frame (shots, hits, deaths), the wrecks, and the
    /// continuous sources (damaged buildings smoke and burn, chimneys of working factories, dust behind vehicles,
    /// trails of missiles and shells). Nothing here feeds back into the simulation.
    /// </summary>
    public sealed partial class EffectsSystem
    {
        static float4 TeamTracer(int faction, float gain)
        {
            return faction == Types.Player ? new float4(0.55f * gain, 0.85f * gain, 1.25f * gain, 1f) : new float4(1.25f * gain, 0.62f * gain, 0.26f * gain, 1f);
        }

        /// <summary>Turns this frame's simulation events into pooled effects.</summary>
        public void Consume(World w)
        {
            NativeList<FxEvent> fx = w.fx;
            for (int i = 0; i < fx.Length; i++)
            {
                FxEvent e = fx[i];
                switch (e.kind)
                {
                    case FxKind.Tracer:
                    {
                        // machine guns and anti-aircraft guns: a burst of tracer rounds, sparks or flak where they arrive
                        if (Degraded && (tracerSkip++ % 3) != 0) break;       // W-33: fewer tracers under load
                        bool flak = e.size == (byte)DamageType.AntiAir;
                        float3 dir = math.normalizesafe(e.b - e.a, new float3(0f, 0f, 1f));
                        float3 spread = RandDir() * (flak ? 1.6f : 0.6f);
                        float time = TracerRound(e.a, e.b + spread, TeamTracer(e.faction, 1.25f), flak ? 0.34f : 0.24f, Config.TracerSpeed, flak ? 7f : 10f);
                        if (Detail(e.a) > 0) Glow(e.a + dir * 0.6f, 0.9f, 1.7f, 0.05f, FlashWhite, FireOrange);
                        if (flak) { if (Rand() < 0.5f) FlakBurst(e.b + spread, time); }
                        else if (Rand() < 0.6f) HitSparks(e.b + spread, 3, time);
                        break;
                    }
                    case FxKind.Muzzle:
                        MuzzleFlash(e.a, math.normalizesafe(e.b - e.a, new float3(0f, 0f, 1f)), 0.9f + e.size * 0.32f, e.size >= 3);
                        break;
                    case FxKind.Impact:
                        HitSparks(e.a, 7);
                        if (e.a.y < 1.5f + math.max(w.map.Height(e.a.xz), 0f)) DustHit(e.a, 1.4f);
                        break;
                    case FxKind.Explosion:
                        Explosion(e.a, math.max(2.5f, e.size * 0.8f), false);
                        break;
                    case FxKind.Splash:
                        Explosion(e.a, math.max(2.5f, e.size * 0.8f), true);
                        break;
                }
            }
            List<DeathEvent> deaths = w.deathEvents;
            for (int i = 0; i < deaths.Count; i++)
            {
                DeathEvent d = deaths[i];
                UnitDef def = Config.Units[d.type];
                bool air = def.move == MoveClass.Air, naval = def.move == MoveClass.Naval, building = def.move == MoveClass.Static;
                bool onWater = !air && w.map.Height(d.pos.xz) < Config.WaterLevel - 0.3f;
                float3 at = d.pos + new float3(0f, air ? 0f : def.radius * 0.4f, 0f);
                Explosion(at, def.radius * (building ? 1.1f : (air ? 1.0f : 1.5f)), false);
                if (naval || onWater) WaterSplash(new float3(d.pos.x, 0f, d.pos.z), def.radius * 0.9f);
                if (building || d.type == (byte)UnitType.MainRobot)
                {
                    // big things go up in a chain of blasts
                    int extra = Detail(at) == 2 ? 5 : 2;
                    for (int k = 0; k < extra; k++)
                    {
                        float3 off = new float3(Rand(-1f, 1f), Rand(0f, 0.6f), Rand(-1f, 1f)) * def.radius * 0.7f;
                        Explosion(d.pos + off, def.radius * Rand(0.35f, 0.6f), false, 0.12f + k * Rand(0.12f, 0.2f));
                    }
                }
                if (wrecks.Count >= MaxWrecks || (Degraded && !building && d.type != (byte)UnitType.MainRobot)) continue;
                wrecks.Add(new Wreck
                {
                    type = d.type, faction = d.faction, pos = d.pos, yaw = d.yaw, age = 0f,
                    life = naval ? 6f : (air ? 12f : Config.WreckSeconds),
                    vel = air ? new float3(d.vel.x, -4f, d.vel.y) : float3.zero, falling = air
                });
            }
        }

        void UpdateWrecks(float dt, MapData map)
        {
            for (int i = wrecks.Count - 1; i >= 0; i--)
            {
                Wreck k = wrecks[i];
                k.age += dt;
                UnitDef def = Config.Units[k.type];
                int detail = Detail(k.pos);
                if (k.falling)
                {
                    // Shot-down aircraft fall along their flight path, burning, and explode on the ground.
                    k.vel.y -= 22f * dt;
                    k.pos += k.vel * dt;
                    k.roll += dt * 2.6f; k.pitch = math.max(k.pitch - dt * 0.6f, -1.1f);
                    float ground = math.max(map.Height(k.pos.xz), Config.WaterLevel);
                    if (k.pos.y <= ground + 1f)
                    {
                        Explosion(new float3(k.pos.x, ground, k.pos.z), def.radius * 1.6f, map.Height(k.pos.xz) < Config.WaterLevel);
                        wrecks.RemoveAt(i);
                        continue;
                    }
                    k.smokeTimer -= dt;
                    if (k.smokeTimer <= 0f && detail > 0)
                    {
                        k.smokeTimer = 0.06f;
                        Puff(k.pos, new float3(0f, 1f, 0f), def.radius * 0.5f, def.radius * 1.5f, 1.3f, new float4(0.10f, 0.095f, 0.09f, 0.7f), SmokeDark);
                        if (detail == 2) Flame(k.pos, def.radius * 0.9f, 0.3f);
                    }
                }
                else
                {
                    bool naval = def.move == MoveClass.Naval;
                    if (naval)
                    {
                        // Ships sink slowly and roll over.
                        k.pos.y -= dt * (0.5f + k.age * 0.35f);
                        k.roll = math.min(k.roll + dt * 0.12f, 0.6f); k.pitch = math.min(k.pitch + dt * 0.05f, 0.25f);
                    }
                    k.smokeTimer -= dt;
                    float fade = k.age / math.max(k.life, 0.1f);
                    if (k.smokeTimer <= 0f && detail > 0 && fade < 0.8f)
                    {
                        // the wreck burns: flames low, dark smoke rising from it
                        k.smokeTimer = detail == 2 ? 0.16f : 0.4f;
                        float3 top = k.pos + new float3(Rand(-0.5f, 0.5f) * def.radius, def.radius * 0.5f, Rand(-0.5f, 0.5f) * def.radius);
                        Puff(top, new float3(Rand(-0.6f, 0.6f), Rand(3f, 5f), Rand(-0.6f, 0.6f)), def.radius * 0.5f, def.radius * 1.7f, Rand(1.6f, 2.6f), new float4(0.09f, 0.085f, 0.08f, 0.7f), SmokeDark, 0f, -0.4f, 0.5f);
                        if (detail == 2 && !(naval && k.pos.y < -1.5f)) Flame(top - new float3(0f, def.radius * 0.2f, 0f), def.radius * Rand(0.6f, 1.0f), Rand(0.35f, 0.6f));
                    }
                    if (k.age >= k.life) { wrecks.RemoveAt(i); continue; }
                }
                wrecks[i] = k;
            }
        }

        float sourceTimer;
        int dustCursor;

        /// <summary>Continuous sources: damaged and working buildings, dust behind vehicles.</summary>
        void Sources(float dt, World w)
        {
            UnitStore u = w.units;
            sourceTimer -= dt;
            if (sourceTimer <= 0f)
            {
                sourceTimer = Config.BuildingSmokeInterval;
                List<Building> list = w.buildings.list;
                for (int i = 0; i < list.Count; i++)
                {
                    Building b = list[i];
                    if (b.faction != Types.Player && (u.visMask[b.unit] & 1) == 0) continue;      // hidden by the fog of war
                    float3 basePos = new float3(b.centre.x, u.height[b.unit], b.centre.y);
                    int detail = Detail(basePos);
                    if (detail == 0) continue;
                    UnitDef def = Config.Def(b.type);
                    int bi = (int)b.type - Types.FirstBuilding;
                    float hp = u.hp[b.unit] / def.hp;
                    // V-10: smoke at medium health, fire at low health; the places are fixed per building and lie
                    // on its roof. A building site has few hit points but is not on fire.
                    if (hp < Config.DamageSmokeBelow && b.complete)
                    {
                        int spots = hp < Config.DamageFireBelow ? 3 : 2;
                        for (int s = 0; s < spots; s++)
                        {
                            uint h = (uint)(b.unit * 7919 + s * 104729);
                            float fx = ((h >> 4) & 255) / 255f - 0.5f, fz = ((h >> 12) & 255) / 255f - 0.5f;
                            // just above the roof: inside the hall the smoke would be hidden
                            float3 at = basePos + new float3(fx * def.radius * 0.8f, WorldMeshes.buildingHeight[bi] + 1.5f + 2f * (((h >> 20) & 255) / 255f), fz * def.radius * 0.8f);
                            Puff(at, new float3(Rand(-0.5f, 0.5f), Rand(3.5f, 5.5f), Rand(-0.5f, 0.5f)), 2.8f, 8.5f, Rand(2.4f, 3.6f), new float4(0.09f, 0.085f, 0.08f, 0.9f), SmokeDark, 0f, -0.3f, 0.4f);
                            if (hp < Config.DamageFireBelow && detail == 2)
                            {
                                Flame(at + new float3(0f, 0.4f, 0f), Rand(4.0f, 5.6f), Rand(0.4f, 0.7f));
                                Flame(at + new float3(Rand(-1.8f, 1.8f), 0f, Rand(-1.8f, 1.8f)), Rand(2.6f, 3.8f), Rand(0.3f, 0.6f), 0.1f);
                            }
                        }
                    }
                    // working factories and extractors: pale smoke from the chimneys
                    bool working = b.complete && (b.type == UnitType.Extractor || (b.queue.Count > 0 && !b.waitingResources && !b.waitingCap));
                    if (working && detail == 2)
                    {
                        Vector3Array points = new Vector3Array(WorldMeshes.smokePoints[bi]);
                        for (int s = 0; s < points.Length; s++)
                            Puff(basePos + ModelToWorld(points[s]), new float3(Rand(0.2f, 0.8f), Rand(2.5f, 4f), Rand(0.1f, 0.5f)), 1.6f, 6.5f, Rand(2.6f, 3.8f), new float4(0.66f, 0.64f, 0.62f, 0.7f), new float4(0.7f, 0.7f, 0.7f, 0f), 0f, -0.2f, 0.35f);
                    }
                }
            }

            // dust behind fast ground vehicles near the camera: a few random units are looked at each frame
            if (Degraded) return;
            int n = u.highWater;
            if (n == 0) return;
            for (int k = 0; k < Config.DustSamplesPerFrame; k++)
            {
                dustCursor = (dustCursor + 7919) % n;
                int i = dustCursor;
                if (u.alive[i] == 0) continue;
                UnitDef def = Config.Units[u.type[i]];
                if (def.move != MoveClass.Ground || def.radius < 2.5f) continue;
                if (u.faction[i] != Types.Player && (u.visMask[i] & 1) == 0) continue;
                float2 v = u.vel[i];
                float speed = math.length(v);
                if (speed < 6f) continue;
                float3 p = new float3(u.pos[i].x, u.height[i] + 0.4f, u.pos[i].y);
                if (math.distance(p, camPos) > Config.DustMaxDistance) continue;
                float2 back = -v / speed;
                Puff(p + new float3(back.x, 0f, back.y) * def.radius * 0.9f, new float3(back.x * 2f, Rand(0.6f, 1.6f), back.y * 2f), def.radius * 0.35f, def.radius * 1.3f, Rand(0.7f, 1.3f),
                     new float4(Dust.xyz, 0.34f), new float4(Dust.xyz, 0f), 0f, 0f, 1.6f);
            }
        }

        /// <summary>A point of a building model (x = right, z = front) in world axes: buildings stand with their front towards +X.</summary>
        static float3 ModelToWorld(float3 p) { return new float3(p.z, p.y, -p.x); }

        /// <summary>Tiny wrapper so the smoke points (UnityEngine vectors) can be added to float3 positions.</summary>
        readonly struct Vector3Array
        {
            readonly UnityEngine.Vector3[] items;
            public Vector3Array(UnityEngine.Vector3[] items) { this.items = items; }
            public int Length { get { return items == null ? 0 : items.Length; } }
            public float3 this[int i] { get { return items[i]; } }
        }

        /// <summary>The projectiles in flight: glowing shells, arcing artillery rounds and missiles with smoke trails, falling bombs.</summary>
        void EmitProjectiles(World w, SpriteBatch additive, SpriteBatch smoke, float alpha)
        {
            NativeArray<Projectile> proj = w.projectiles;
            int n = w.projectileCount[0];
            float ahead = alpha * Config.SimDt;
            bool trails = !Degraded && !w.paused;
            for (int k = 0; k < n; k++)
            {
                Projectile P = proj[k];
                float4 team = TeamTracer(P.faction, 1.25f);
                if (P.kind == (byte)ShotKind.Bomb)
                {
                    float u = math.saturate((P.t + ahead) / P.duration), u0 = math.max(0f, u - 0.035f);
                    float3 pos = new float3(math.lerp(P.start.x, P.targetPos.x, u), math.lerp(P.start.y, P.targetPos.y, u * u), math.lerp(P.start.z, P.targetPos.z, u));
                    float3 prev = new float3(math.lerp(P.start.x, P.targetPos.x, u0), math.lerp(P.start.y, P.targetPos.y, u0 * u0), math.lerp(P.start.z, P.targetPos.z, u0));
                    float3 dir = math.normalizesafe(pos - prev, new float3(0f, -1f, 0f));
                    smoke.Add(pos, 0.9f, 0f, new UnityEngine.Color(0.10f, 0.11f, 0.12f, 1f), SpriteShape.Beam, 0f, SpriteMode.Beam, 0f, pos - dir * 2.6f);
                    smoke.Add(pos - dir * 2.3f, 1.1f, 1.1f, new UnityEngine.Color(0.10f, 0.11f, 0.12f, 1f), SpriteShape.IconDiamond, 0f, SpriteMode.World);
                }
                else if (P.kind == (byte)ShotKind.Arc)
                {
                    float u = math.saturate((P.t + ahead) / P.duration), u0 = math.max(0f, u - 0.02f);
                    float span = math.distance(P.start, P.targetPos) * 0.22f * 4f;
                    float3 a = math.lerp(P.start, P.targetPos, u); a.y += span * u * (1f - u);
                    float3 b = math.lerp(P.start, P.targetPos, u0); b.y += span * u0 * (1f - u0);
                    additive.Add(a, 0.55f, 0f, new UnityEngine.Color(team.x, team.y, team.z, 1f), SpriteShape.Beam, 0f, SpriteMode.Beam, 0f, b);
                    additive.Add(a, 1.8f, 1.8f, new UnityEngine.Color(1.4f, 1.2f, 0.8f, 0.9f), SpriteShape.Glow, 0f, SpriteMode.World);
                    if (trails && Rand() < 0.5f && Detail(a) == 2)
                        Puff(a, new float3(0f, 0.3f, 0f), 0.5f, 1.8f, 1.1f, new float4(0.6f, 0.6f, 0.6f, 0.3f), new float4(0.6f, 0.6f, 0.6f, 0f));
                }
                else
                {
                    float3 to = P.targetPos - P.pos;
                    float d = math.length(to);
                    float3 dir = d > 0.01f ? to / d : new float3(0f, 0f, 1f);
                    float3 a = P.pos + dir * math.min(d, P.speed * ahead);
                    if (P.kind == (byte)ShotKind.Missile)
                    {
                        additive.Add(a, 0.5f, 0f, new UnityEngine.Color(0.9f, 0.9f, 0.9f, 1f), SpriteShape.Beam, 0f, SpriteMode.Beam, 0f, a - dir * 4.5f);
                        additive.Add(a - dir * 4.6f, 3.0f, 3.0f, new UnityEngine.Color(1.5f, 1.0f, 0.5f, 0.95f), SpriteShape.Glow, 0f, SpriteMode.World);
                        if (trails && Detail(a) > 0)
                            Puff(a - dir * 5.5f, -dir * 3f + new float3(Rand(-0.6f, 0.6f), Rand(0f, 0.8f), Rand(-0.6f, 0.6f)), 0.9f, 3.4f, Rand(1.6f, 2.4f), new float4(0.78f, 0.77f, 0.75f, 0.5f), new float4(0.6f, 0.6f, 0.6f, 0f));
                    }
                    else
                    {
                        additive.Add(a, 0.42f, 0f, new UnityEngine.Color(team.x, team.y, team.z, 1f), SpriteShape.Beam, 0f, SpriteMode.Beam, 0f, a - dir * 7f);
                        additive.Add(a, 1.0f, 1.0f, new UnityEngine.Color(1.4f, 1.25f, 0.9f, 0.8f), SpriteShape.Glow, 0f, SpriteMode.World);
                    }
                }
            }
        }
    }
}
