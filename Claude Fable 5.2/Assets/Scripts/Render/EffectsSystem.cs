using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>A destroyed unit or building that is still shown for a few seconds (W-31).</summary>
    public struct Wreck
    {
        public byte type, faction;
        public float3 pos, vel;
        public float yaw, pitch, roll, age, life, smokeTimer, turret;
        public bool falling;        // aircraft on their way down
    }

    /// <summary>One pooled particle; advanced and turned into a sprite by ParticleJob.</summary>
    public struct Particle
    {
        public float3 pos, vel;
        public float life, maxLife, delay;      // delay: seconds until the particle appears
        public float size0, size1;              // size at birth and at death
        public float4 color0, color1;           // colour at birth and at death (above 1 = glowing, feeds the bloom)
        public float shape, param, mode, rot, rotSpeed, gravity, drag;
        public float streak;                    // > 0: drawn as a streak of this length along its velocity (tracers, sparks, debris)
        public byte layer;                      // 0 = additive, 1 = lit and alpha blended (smoke, dust), 2 = ground decal
        public byte fade;                       // 0 = fade out, 1 = fade in and out, 2 = full until the end
    }

    /// <summary>A burn mark left on the ground (V-13); the oldest one is replaced when the buffer is full.</summary>
    public struct Decal
    {
        public float3 pos;
        public float size, age, life, seed;
    }

    /// <summary>
    /// Visual effects (W-31, W-33, V-12 .. V-14): muzzle flashes, tracer rounds, shells, missiles with smoke trails,
    /// falling bombs, flak, impacts (dust, water, sparks), layered explosions, burning wrecks, smoke and fire on
    /// damaged buildings, chimney smoke, dust behind vehicles, scorch marks. Everything lives in fixed pools sized
    /// by the graphics preset and is drawn as instanced sprites. Far from the camera, or when the pool is filling
    /// up, effects are reduced to their core (a flash) instead of dropping frames.
    /// The recipes are in EffectsSystem.Spawn.cs, the per-frame sources in EffectsSystem.Sources.cs.
    /// </summary>
    public sealed partial class EffectsSystem : IDisposable
    {
        NativeArray<Particle> pool;
        NativeArray<int> counts;                 // [0] particles alive
        public readonly List<Wreck> wrecks = new List<Wreck>(256);
        readonly Decal[] decals = new Decal[Config.PresetHigh.maxDecals];
        int decalCount, decalNext;
        const int MaxWrecks = 600;
        uint seed = 0x9E3779B9u;
        int tracerSkip;
        float3 camPos;
        public float shake;                      // 0..1, decays quickly: subtle camera shake for big explosions close by
        public int spawnedThisFrame, rejected;   // statistics for the overlay and the self-tests

        public EffectsSystem()
        {
            pool = new NativeArray<Particle>(math.max(Config.PresetHigh.maxParticles, Config.PresetPerformance.maxParticles), Allocator.Persistent);
            counts = new NativeArray<int>(4, Allocator.Persistent);
        }

        public int ParticleCount { get { return counts[0]; } }
        public int DecalCount { get { return decalCount; } }
        public int ActiveCount { get { return counts[0] + wrecks.Count; } }
        public int Capacity { get { return math.min(Quality.Current.maxParticles, pool.Length); } }
        /// <summary>W-33 / V-14: above the soft cap only the core of an effect is spawned.</summary>
        public bool Degraded { get { return counts[0] > Quality.Current.softParticles; } }

        float Rand()
        {
            seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
            return (seed & 0xFFFFFF) / 16777216f;
        }

        float Rand(float a, float b) { return a + (b - a) * Rand(); }
        float3 RandDir()
        {
            float a = Rand() * math.PI * 2f, y = Rand(-1f, 1f), r = math.sqrt(math.max(0f, 1f - y * y));
            return new float3(math.cos(a) * r, y, math.sin(a) * r);
        }

        /// <summary>How much detail an effect at this place gets: 2 = full, 1 = reduced, 0 = only the flash.</summary>
        int Detail(float3 at)
        {
            if (Degraded) return 0;
            float d = math.distance(at, camPos), full = Quality.Current.effectDistance;
            return d < full ? 2 : (d < full * 2.5f ? 1 : 0);
        }

        bool Add(in Particle p)
        {
            int n = counts[0];
            if (n >= Capacity) { rejected++; return false; }
            pool[n] = p;
            counts[0] = n + 1;
            spawnedThisFrame++;
            return true;
        }

        void AddDecal(float3 pos, float size)
        {
            int cap = math.min(Quality.Current.maxDecals, decals.Length);
            if (cap <= 0) return;
            int slot;
            if (decalCount < cap) slot = decalCount++;
            else { decalNext = (decalNext + 1) % cap; slot = decalNext; }
            decals[slot] = new Decal { pos = pos, size = size, age = 0f, life = Config.ScorchSeconds, seed = Rand() * 37f };
        }

        /// <summary>Advances wrecks, decals and the continuous sources by `dt` seconds of game time.</summary>
        public void Update(float dt, World world, float3 cameraPosition, float realDt)
        {
            camPos = cameraPosition;
            shake = math.max(0f, shake - realDt * 5f);
            if (dt <= 0f) return;
            UpdateWrecks(dt, world.map);
            int cap = math.min(Quality.Current.maxDecals, decals.Length);
            if (decalCount > cap) decalCount = cap;
            for (int i = 0; i < decalCount; i++) decals[i].age += dt;
            Sources(dt, world);
        }

        /// <summary>The burn marks go into the ground batch first, so rings and markers are drawn on top of them.</summary>
        public void EmitDecals(SpriteBatch ground)
        {
            for (int i = 0; i < decalCount && ground.count < ground.capacity; i++)
            {
                Decal d = decals[i];
                float fade = math.saturate((d.life - d.age) / (d.life * 0.3f));
                if (fade <= 0f) continue;
                ground.data[ground.count++] = new SpriteInstance
                {
                    pos = d.pos, sx = d.size, sy = d.size, color = new float4(0.05f, 0.04f, 0.03f, 0.62f * fade),
                    misc = new float4(SpriteShape.Scorch, d.seed, SpriteMode.Ground, d.seed)
                };
            }
        }

        /// <summary>Moves the particles and writes them and the projectiles in flight into the sprite batches.</summary>
        public void Emit(World w, SpriteBatch additive, SpriteBatch smoke, SpriteBatch ground, float dt, float alpha)
        {
            counts[1] = additive.count; counts[2] = smoke.count; counts[3] = ground.count;
            new ParticleJob
            {
                pool = pool, counts = counts, add = additive.data, smoke = smoke.data, ground = ground.data, dt = dt
            }.Run();
            additive.count = counts[1]; smoke.count = counts[2]; ground.count = counts[3];
            EmitProjectiles(w, additive, smoke, alpha);
            spawnedThisFrame = 0;
        }

        /// <summary>Advances the particles without drawing them (self-tests, which run without a window).</summary>
        public void Simulate(float dt)
        {
            var a = new NativeArray<SpriteInstance>(0, Allocator.TempJob);
            var s = new NativeArray<SpriteInstance>(0, Allocator.TempJob);
            var g = new NativeArray<SpriteInstance>(0, Allocator.TempJob);
            counts[1] = 0; counts[2] = 0; counts[3] = 0;
            new ParticleJob { pool = pool, counts = counts, add = a, smoke = s, ground = g, dt = dt }.Run();
            a.Dispose(); s.Dispose(); g.Dispose();
        }

        /// <summary>Camera position used for the effect level of detail (set by Update; the self-tests set it directly).</summary>
        public void SetCamera(float3 position) { camPos = position; }

        public void Clear()
        {
            counts[0] = 0;
            wrecks.Clear();
            decalCount = 0; decalNext = 0;
            shake = 0f;
            rejected = 0;
        }

        public void Dispose()
        {
            if (pool.IsCreated) pool.Dispose();
            if (counts.IsCreated) counts.Dispose();
        }
    }

    /// <summary>Integrates all particles and emits one sprite per live particle.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct ParticleJob : IJob
    {
        public NativeArray<Particle> pool;
        public NativeArray<int> counts;          // [0] alive, [1] additive sprites, [2] smoke sprites, [3] ground sprites
        public NativeArray<SpriteInstance> add, smoke, ground;
        public float dt;

        public void Execute()
        {
            int n = counts[0], a = counts[1], s = counts[2], g = counts[3];
            for (int i = 0; i < n; i++)
            {
                Particle p = pool[i];
                if (p.delay > 0f) { p.delay -= dt; pool[i] = p; continue; }
                p.life -= dt;
                if (p.life <= 0f) { pool[i] = pool[--n]; i--; continue; }
                p.vel.y -= p.gravity * dt;
                p.vel *= 1f / (1f + p.drag * dt);
                p.pos += p.vel * dt;
                p.rot += p.rotSpeed * dt;
                pool[i] = p;

                float t = 1f - p.life / p.maxLife;
                float grow = 1f - (1f - t) * (1f - t);
                float size = math.lerp(p.size0, p.size1, grow);
                float4 c = math.lerp(p.color0, p.color1, t);
                c.w *= p.fade == 0 ? 1f - t * t : (p.fade == 1 ? math.saturate(t * 6f) * (1f - t) * (1f - t * 0.5f) * 1.6f : 1f);
                var sp = new SpriteInstance { pos = p.pos, sx = size, sy = size, color = c, misc = new float4(p.shape, p.param, p.mode, p.rot) };
                if (p.streak > 0f)
                {
                    float speed = math.length(p.vel);
                    float3 dir = speed > 0.001f ? p.vel / speed : new float3(0f, 1f, 0f);
                    sp.b = p.pos - dir * math.min(p.streak, speed * 0.12f + 0.3f);
                    sp.misc = new float4(SpriteShape.Beam, 0f, SpriteMode.Beam, 0f);
                }
                if (p.layer == 0) { if (a < add.Length) add[a++] = sp; }
                else if (p.layer == 1) { if (s < smoke.Length) smoke[s++] = sp; }
                else if (g < ground.Length) ground[g++] = sp;
            }
            counts[0] = n; counts[1] = a; counts[2] = s; counts[3] = g;
        }
    }
}
