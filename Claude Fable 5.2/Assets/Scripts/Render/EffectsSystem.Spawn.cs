using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// The effect recipes (V-12, V-13): each one is a handful of pooled particles. Colours above 1 glow (bloom).
    /// `Detail(at)` scales every recipe down with the distance to the camera and with the load of the pool (V-14).
    /// </summary>
    public sealed partial class EffectsSystem
    {
        // display colours; above 1 they glow (1.5 is about 2.4 in linear light)
        static readonly float4 FlashWhite = new float4(1.5f, 1.4f, 1.2f, 1f);
        static readonly float4 FireOrange = new float4(1.35f, 0.85f, 0.35f, 1f);
        static readonly float4 FireRed = new float4(1.0f, 0.30f, 0.08f, 0f);
        static readonly float4 SmokeHot = new float4(0.42f, 0.26f, 0.14f, 0.85f);
        static readonly float4 SmokeDark = new float4(0.11f, 0.105f, 0.10f, 0.0f);
        static readonly float4 SmokeGrey = new float4(0.42f, 0.42f, 0.43f, 0.55f);
        static readonly float4 Dust = new float4(0.56f, 0.47f, 0.34f, 0.5f);
        static readonly float4 SparkHot = new float4(1.5f, 1.25f, 0.8f, 1f);
        static readonly float4 Water = new float4(0.86f, 0.93f, 1.0f, 0.8f);

        void Glow(float3 at, float size0, float size1, float life, float4 c0, float4 c1, float delay = 0f)
        {
            Add(new Particle { pos = at, life = life, maxLife = life, delay = delay, size0 = size0, size1 = size1, color0 = c0, color1 = c1, shape = SpriteShape.Glow, mode = SpriteMode.World });
        }

        void Puff(float3 at, float3 vel, float size0, float size1, float life, float4 c0, float4 c1, float delay = 0f, float gravity = 0f, float drag = 1.1f)
        {
            c1.w = math.max(c1.w, c0.w * 0.8f);          // the fade curve of the particle job thins the puff out, not the colour
            Add(new Particle
            {
                pos = at, vel = vel, life = life, maxLife = life, delay = delay, size0 = size0, size1 = size1, color0 = c0, color1 = c1, shape = SpriteShape.Smoke,
                param = Rand() * 23f, mode = SpriteMode.World, rot = Rand() * 6.28f, rotSpeed = Rand(-0.5f, 0.5f), gravity = gravity, drag = drag, layer = 1, fade = 1
            });
        }

        void Streak(float3 at, float3 vel, float life, float width, float length, float4 c0, float4 c1, float gravity, float drag, byte layer, float delay = 0f)
        {
            Add(new Particle
            {
                pos = at, vel = vel, life = life, maxLife = life, delay = delay, size0 = width, size1 = width * 0.5f, color0 = c0, color1 = c1,
                streak = length, gravity = gravity, drag = drag, layer = layer, mode = SpriteMode.Beam, shape = SpriteShape.Beam
            });
        }

        void GroundRing(float3 at, float size0, float size1, float life, float4 c, float thickness, byte layer = 0)
        {
            Add(new Particle
            {
                pos = at, life = life, maxLife = life, size0 = size0, size1 = size1, color0 = c, color1 = new float4(c.xyz, 0f), shape = SpriteShape.Shock,
                param = thickness, mode = SpriteMode.Ground, layer = layer
            });
        }

        void Flame(float3 at, float size, float life, float delay = 0f)
        {
            Add(new Particle
            {
                pos = at, vel = new float3(Rand(-0.4f, 0.4f), Rand(1.5f, 3.5f), Rand(-0.4f, 0.4f)), life = life, maxLife = life, delay = delay, size0 = size, size1 = size * 0.6f,
                color0 = new float4(1f, 1f, 1f, 1f), color1 = new float4(1f, 1f, 1f, 0.6f), shape = SpriteShape.Fire, param = Rand() * 9f, mode = SpriteMode.World, fade = 1
            });
        }

        /// <summary>Muzzle flash: a bright core, a tongue of fire along the barrel, a puff of smoke; heavy guns raise dust.</summary>
        public void MuzzleFlash(float3 at, float3 dir, float size, bool heavy)
        {
            int detail = Detail(at);
            Glow(at + dir * size * 0.4f, size * 1.6f, size * 2.6f, 0.07f, FlashWhite, FireOrange);
            if (detail == 0) return;
            Streak(at, dir * size * 30f, 0.06f, size * 0.9f, size * 2.6f, FlashWhite, FireOrange, 0f, 12f, 0);
            if (detail < 2) return;
            Puff(at + dir * size * 0.8f, dir * size * 3.5f + new float3(0f, 0.8f, 0f), size * 0.9f, size * 2.4f, heavy ? 1.1f : 0.6f, SmokeGrey, new float4(0.5f, 0.5f, 0.5f, 0f));
            if (!heavy) return;
            Puff(at + dir * size, dir * size * 6f, size * 1.2f, size * 3.2f, 0.9f, new float4(0.6f, 0.52f, 0.42f, 0.5f), new float4(0.5f, 0.45f, 0.4f, 0f));
            GroundRing(new float3(at.x, 0f, at.z), size * 2f, size * 7f, 0.5f, new float4(Dust.xyz, 0.35f), 0.45f, 2);
        }

        /// <summary>A glowing round that flies from a to b; returns the flight time.</summary>
        public float TracerRound(float3 a, float3 b, float4 color, float width, float speed, float length)
        {
            float dist = math.distance(a, b);
            if (dist < 0.5f) return 0f;
            float life = dist / speed;
            Add(new Particle
            {
                pos = a, vel = (b - a) / dist * speed, life = life, maxLife = life, size0 = width, size1 = width, color0 = color, color1 = color, streak = length,
                mode = SpriteMode.Beam, shape = SpriteShape.Beam, fade = 2
            });
            return life;
        }

        /// <summary>Sparks on metal: a small flash and a spray of glowing streaks.</summary>
        public void HitSparks(float3 at, int count, float delay = 0f)
        {
            int detail = Detail(at);
            Glow(at, 0.8f, 2.0f, 0.1f, SparkHot, FireOrange, delay);
            if (detail == 0) return;
            if (detail == 1) count = (count + 1) / 2;
            for (int k = 0; k < count; k++)
            {
                float3 v = RandDir() * Rand(6f, 16f);
                v.y = math.abs(v.y) + 2f;
                Streak(at, v, Rand(0.25f, 0.55f), 0.09f, 1.4f, SparkHot, new float4(1.2f, 0.5f, 0.1f, 0f), 22f, 1.5f, 0, delay);
            }
        }

        /// <summary>A shell without an explosive charge digging into the ground.</summary>
        public void DustHit(float3 at, float radius)
        {
            if (Detail(at) == 0) return;
            for (int k = 0; k < 3; k++)
                Puff(at, new float3(Rand(-2f, 2f), Rand(2f, 5f), Rand(-2f, 2f)), radius * 0.6f, radius * 1.8f, Rand(0.7f, 1.2f), Dust, new float4(Dust.xyz, 0f), 0f, 4f);
        }

        /// <summary>Anti-aircraft burst: a flash and a small dark cloud that hangs in the air.</summary>
        public void FlakBurst(float3 at, float delay)
        {
            if (Detail(at) == 0) return;
            Glow(at, 1.2f, 3.2f, 0.09f, FlashWhite, FireOrange, delay);
            Puff(at, new float3(Rand(-1f, 1f), Rand(-0.5f, 0.5f), Rand(-1f, 1f)), 1.4f, 4.2f, Rand(1.2f, 1.9f), new float4(0.10f, 0.10f, 0.11f, 0.75f), new float4(0.2f, 0.2f, 0.2f, 0f), delay);
        }

        /// <summary>Hit on the water: a column of spray, foam and a ring running outwards.</summary>
        public void WaterSplash(float3 at, float radius)
        {
            int detail = Detail(at);
            at.y = Config.WaterLevel;
            Puff(at + new float3(0f, radius * 0.4f, 0f), new float3(0f, radius * 2.2f, 0f), radius * 0.8f, radius * 1.9f, 0.9f, Water, new float4(Water.xyz, 0f), 0f, 9f, 0.6f);
            if (detail == 0) return;
            int n = detail == 2 ? 6 : 3;
            for (int k = 0; k < n; k++)
            {
                float3 v = new float3(Rand(-1f, 1f) * radius * 0.7f, Rand(1.6f, 3.4f) * radius, Rand(-1f, 1f) * radius * 0.7f);
                Puff(at, v, radius * 0.35f, radius * 1.1f, Rand(0.8f, 1.5f), Water, new float4(Water.xyz, 0f), 0f, 12f, 0.5f);
            }
            GroundRing(at, radius * 1.2f, radius * 5f, 1.1f, new float4(0.9f, 0.95f, 1f, 0.55f), 0.22f, 2);
            Add(new Particle
            {
                pos = at, life = 2.2f, maxLife = 2.2f, size0 = radius * 1.6f, size1 = radius * 3.4f, color0 = new float4(0.9f, 0.95f, 1f, 0.5f), color1 = new float4(0.9f, 0.95f, 1f, 0f),
                shape = SpriteShape.Glow, mode = SpriteMode.Ground, layer = 2
            });
        }

        /// <summary>
        /// Layered explosion (V-13): flash, fireball, sparks, debris, rising smoke, a shock ring on the ground and a
        /// scorch mark. `delay` postpones it (chain explosions of a dying building).
        /// </summary>
        public void Explosion(float3 at, float radius, bool onWater, float delay = 0f)
        {
            if (onWater) { WaterSplash(at, radius); return; }
            int detail = Detail(at);
            float3 centre = at + new float3(0f, radius * 0.3f, 0f);
            Glow(centre, radius * 1.4f, radius * 4.2f, 0.14f, FlashWhite, FireOrange, delay);
            Glow(centre, radius * 0.9f, radius * 2.4f, 0.42f, FireOrange, FireRed, delay);
            if (detail == 0) return;

            int balls = detail == 2 ? (radius > 7f ? 5 : 3) : 2;
            for (int k = 0; k < balls; k++)
            {
                float3 off = RandDir() * radius * 0.45f;
                off.y = math.abs(off.y);
                Add(new Particle
                {
                    pos = centre + off, vel = off * 1.6f + new float3(0f, Rand(1.5f, 4f), 0f), life = Rand(0.35f, 0.6f), maxLife = 0.6f, delay = delay + k * 0.02f,
                    size0 = radius * 0.7f, size1 = radius * 1.7f, color0 = new float4(1f, 1f, 1f, 1f), color1 = new float4(1f, 1f, 1f, 0f), shape = SpriteShape.Fire, param = Rand() * 9f,
                    mode = SpriteMode.World, rot = Rand() * 6.28f, drag = 2f
                });
            }
            int puffs = detail == 2 ? (radius > 7f ? 7 : 4) : 2;
            for (int k = 0; k < puffs; k++)
            {
                float3 v = new float3(Rand(-1f, 1f) * radius * 0.5f, Rand(2f, 5.5f), Rand(-1f, 1f) * radius * 0.5f);
                Puff(centre + v * 0.15f, v, radius * 0.9f, radius * Rand(2.0f, 2.9f), Rand(1.8f, 3.4f), SmokeHot, SmokeDark, delay + 0.05f, -0.6f, 0.9f);
            }
            GroundRing(new float3(at.x, 0f, at.z), radius * 0.8f, radius * 4.6f, 0.38f, new float4(1.2f, 1.1f, 0.9f, 0.4f), 0.14f);
            AddDecal(at, radius * Rand(1.7f, 2.3f));
            if (detail < 2) return;

            int sparks = radius > 7f ? 12 : 7;
            for (int k = 0; k < sparks; k++)
            {
                float3 v = RandDir() * Rand(0.9f, 2.2f) * (6f + radius);
                v.y = math.abs(v.y) + 3f;
                Streak(centre, v, Rand(0.5f, 1.1f), 0.12f, 2.2f, SparkHot, new float4(1.2f, 0.4f, 0.1f, 0f), 20f, 0.8f, 0, delay);
            }
            int chunks = radius > 7f ? 9 : 5;
            for (int k = 0; k < chunks; k++)
            {
                float3 v = RandDir() * Rand(0.8f, 1.6f) * (5f + radius);
                v.y = math.abs(v.y) + 5f;
                Streak(centre, v, Rand(0.9f, 1.6f), radius * 0.09f + 0.1f, 0.9f, new float4(0.05f, 0.045f, 0.04f, 1f), new float4(0.05f, 0.045f, 0.04f, 0.8f), 24f, 0.3f, 1, delay);
            }
            for (int k = 0; k < 4; k++)
            {
                float a = Rand() * 6.28f;
                Puff(at + new float3(0f, 0.5f, 0f), new float3(math.cos(a), 0.15f, math.sin(a)) * radius * 2.2f, radius * 0.6f, radius * 1.8f, Rand(0.9f, 1.5f), Dust, new float4(Dust.xyz, 0f), delay, 0f, 2.6f);
            }
            if (Quality.Current.cameraShake && radius >= Config.ShakeMinRadius)
                shake = math.max(shake, math.saturate(1f - math.distance(at, camPos) / Config.ShakeDistance) * math.saturate(radius / 14f));
        }
    }
}
