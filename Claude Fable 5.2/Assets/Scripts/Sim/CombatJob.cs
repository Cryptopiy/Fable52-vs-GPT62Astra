using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    public struct Projectile
    {
        public float3 start, pos, targetPos;
        public float t, duration, damage, splash, speed;
        public int target, owner;
        public ushort targetGen;
        public byte kind, damageType, faction;
    }

    /// <summary>Visual event produced by the simulation; the effects system turns it into pooled particles.</summary>
    public struct FxEvent
    {
        public byte kind, faction, size;
        public float3 a, b;
    }

    public static class FxKind
    {
        public const byte Tracer = 0;       // a -> b line
        public const byte Impact = 1;       // small hit spark at a
        public const byte Explosion = 2;    // blast at a, size = radius in metres
        public const byte Splash = 3;       // water column at a
        public const byte Muzzle = 4;       // muzzle flash at a
    }

    /// <summary>
    /// Single-threaded (deterministic) end of the tick: turns the "weapon fired" flags of the think job into hitscan
    /// damage or projectiles, advances all projectiles, applies splash damage to both factions (W-23), then lists
    /// the units that died and the units that raised an event for managed code.
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct CombatJob : IJob
    {
        [ReadOnly] public NativeArray<UnitStats> stats;
        [ReadOnly] public NativeArray<float> dmgTable;
        [ReadOnly] public NativeArray<byte> alive, type, faction, shot, events;
        [ReadOnly] public NativeArray<ushort> gen;
        [ReadOnly] public NativeArray<float2> pos, vel;
        [ReadOnly] public NativeArray<float> height, heights;
        [ReadOnly] public NativeArray<int> target, targetB;
        [ReadOnly] public NativeArray<int> colStart, colItems;
        public NativeArray<float> hp;
        public NativeArray<int> lastHitTick, lastAttacker;
        public NativeArray<Projectile> projectiles;
        public NativeArray<int> projectileCount;      // [0]
        public NativeList<FxEvent> fx;
        public NativeList<int> dead, eventUnits;
        public int count, tick, hRes, colRes, fxCap;
        public float dt, invCell, colInv;

        public void Execute()
        {
            ResolveShots();
            AdvanceProjectiles();
            dead.Clear(); eventUnits.Clear();
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0) continue;
                if (hp[i] <= 0f) dead.Add(i);
                else if (events[i] != 0) eventUnits.Add(i);
            }
        }

        float Mult(int damageType, int t) { return dmgTable[damageType * Config.ArmorTypeCount + stats[type[t]].armor]; }

        void Hit(int t, float damage, int owner)
        {
            hp[t] -= damage;
            lastHitTick[t] = tick;
            lastAttacker[t] = owner;
        }

        void AddFx(byte kind, int fac, float size, float3 a, float3 b)
        {
            if (fx.Length < fxCap) fx.Add(new FxEvent { kind = kind, faction = (byte)fac, size = (byte)math.clamp(size, 0f, 255f), a = a, b = b });
        }

        float3 Muzzle(int i) { return new float3(pos[i].x, height[i] + stats[type[i]].radius * 0.8f, pos[i].y); }
        float3 Center(int i) { return new float3(pos[i].x, height[i] + stats[type[i]].radius * 0.45f, pos[i].y); }

        void ResolveShots()
        {
            int n = projectileCount[0];
            for (int i = 0; i < count; i++)
            {
                byte s = shot[i];
                if (s == 0 || alive[i] == 0) continue;
                UnitStats S = stats[type[i]];
                for (int w = 0; w < 2; w++)
                {
                    if ((s & (1 << w)) == 0) continue;
                    WeaponStats W = w == 0 ? S.a : S.b;
                    int t = w == 0 ? target[i] : targetB[i];
                    if (t < 0 || alive[t] == 0) continue;
                    float3 from = Muzzle(i), to = Center(t);
                    if (W.kind == (byte)ShotKind.Hitscan)
                    {
                        Hit(t, W.damage * Mult(W.damageType, t), i);
                        AddFx(FxKind.Tracer, faction[i], W.damageType, from, to);       // size = weapon class, for the look of the tracer only
                        continue;
                    }
                    if (n >= projectiles.Length) continue;      // pool full: the shot is lost (never happens below the cap)
                    var P = new Projectile
                    {
                        start = from, pos = from, targetPos = to, t = 0f, damage = W.damage, splash = W.splash, speed = W.speed,
                        target = t, targetGen = gen[t], owner = i, kind = W.kind, damageType = W.damageType, faction = faction[i]
                    };
                    if (W.kind == (byte)ShotKind.Arc)
                    {
                        // Indirect fire lands where the target is expected to be; it does not home (W-20 table).
                        float flight = math.max(0.5f, math.distance(pos[i], pos[t]) / W.speed);
                        float2 aim = pos[t] + vel[t] * (flight * 0.9f);
                        float gy = math.max(MapMath.SampleHeight(heights, hRes, invCell, aim.x, aim.y), Config.WaterLevel);
                        P.targetPos = new float3(aim.x, gy, aim.y);
                        P.duration = flight; P.target = -1;
                    }
                    else if (W.kind == (byte)ShotKind.Bomb)
                    {
                        float2 land = pos[i] + vel[i] * Config.BombFallTime;
                        float gy = math.max(MapMath.SampleHeight(heights, hRes, invCell, land.x, land.y), Config.WaterLevel);
                        P.start = new float3(pos[i].x, height[i] - 1.5f, pos[i].y); P.pos = P.start;
                        P.targetPos = new float3(land.x, gy, land.y);
                        P.duration = Config.BombFallTime; P.target = -1;
                    }
                    AddFx(FxKind.Muzzle, faction[i], S.radius, from, to);
                    projectiles[n++] = P;
                }
            }
            projectileCount[0] = n;
        }

        void AdvanceProjectiles()
        {
            int n = projectileCount[0];
            for (int k = 0; k < n; k++)
            {
                Projectile P = projectiles[k];
                P.t += dt;
                bool hit = false;
                if (P.kind == (byte)ShotKind.Arc)
                {
                    float u = math.saturate(P.t / P.duration);
                    P.pos = math.lerp(P.start, P.targetPos, u);
                    P.pos.y += math.distance(P.start, P.targetPos) * 0.22f * 4f * u * (1f - u);
                    hit = u >= 1f;
                }
                else if (P.kind == (byte)ShotKind.Bomb)
                {
                    float u = math.saturate(P.t / P.duration);
                    P.pos = new float3(math.lerp(P.start.x, P.targetPos.x, u), math.lerp(P.start.y, P.targetPos.y, u * u), math.lerp(P.start.z, P.targetPos.z, u));
                    hit = u >= 1f;
                }
                else
                {
                    // Shells and missiles follow their target while it lives, otherwise fly to its last position.
                    bool live = P.target >= 0 && alive[P.target] != 0 && gen[P.target] == P.targetGen;
                    if (live) P.targetPos = Center(P.target);
                    float3 to = P.targetPos - P.pos;
                    float d = math.length(to), step = P.speed * dt;
                    if (d <= step || P.t > 12f) { P.pos = P.targetPos; hit = true; }
                    else P.pos += to / d * step;
                }

                if (!hit) { projectiles[k] = P; continue; }

                if (P.splash > 0f) SplashDamage(P);
                else
                {
                    if (P.target >= 0 && alive[P.target] != 0 && gen[P.target] == P.targetGen)
                        Hit(P.target, P.damage * Mult(P.damageType, P.target), P.owner);
                    AddFx(FxKind.Impact, P.faction, 1f, P.pos, P.pos);
                }
                projectiles[k] = projectiles[n - 1];      // swap-remove keeps the array dense
                n--; k--;
            }
            projectileCount[0] = n;
        }

        /// <summary>Area damage with linear falloff; hits every surface unit and building in the radius, friend or foe.</summary>
        void SplashDamage(in Projectile P)
        {
            float2 c = P.pos.xz;
            float reachR = P.splash + 19f;                 // biggest target radius (buildings)
            int cx = (int)(c.x * colInv), cz = (int)(c.y * colInv);
            int r = (int)math.ceil(reachR * colInv);
            for (int z = cz - r; z <= cz + r; z++)
            {
                if (z < 0 || z >= colRes) continue;
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || x >= colRes) continue;
                    int cell = z * colRes + x;
                    int end = colStart[cell + 1];
                    for (int k = colStart[cell]; k < end; k++)
                    {
                        int j = colItems[k];
                        if (alive[j] == 0) continue;
                        float eff = math.max(0f, math.distance(pos[j], c) - stats[type[j]].radius);
                        if (eff > P.splash) continue;
                        float falloff = math.lerp(1f, Config.SplashMinFactor, eff / P.splash);
                        Hit(j, P.damage * falloff * Mult(P.damageType, j), P.owner);
                    }
                }
            }
            bool water = MapMath.SampleHeight(heights, hRes, invCell, c.x, c.y) < Config.WaterLevel - 0.3f;
            AddFx(water ? FxKind.Splash : FxKind.Explosion, P.faction, P.splash, P.pos, P.pos);
        }
    }

    /// <summary>visMask: own faction bit always, enemy bit when the unit stands in a cell the enemy currently sees.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct VisibilityJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<byte> alive, faction;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<byte> visible;      // FogSystem.visible, both factions
        [WriteOnly] public NativeArray<byte> visMask;
        public int fogRes, fogCells;
        public float fogInv;
        public byte revealMask;                            // bit f: faction f sees everything ("Reveal map" for the player)

        public void Execute(int i)
        {
            if (alive[i] == 0) return;
            int f = faction[i], e = 1 - f;
            int cx = math.clamp((int)(pos[i].x * fogInv), 0, fogRes - 1), cz = math.clamp((int)(pos[i].y * fogInv), 0, fogRes - 1);
            byte m = (byte)(1 << f);
            if (visible[e * fogCells + cz * fogRes + cx] != 0 || (revealMask & (1 << e)) != 0) m |= (byte)(1 << e);
            visMask[i] = m;
        }
    }

    /// <summary>Marks every flow field that is still referenced by a living unit (for garbage collection).</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct MarkFieldUseJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive;
        [ReadOnly] public NativeArray<int> fieldId;
        public NativeArray<byte> used;
        public int count;

        public void Execute()
        {
            for (int k = 0; k < used.Length; k++) used[k] = 0;
            for (int i = 0; i < count; i++)
                if (alive[i] != 0 && fieldId[i] >= 0) used[fieldId[i]] = 1;
        }
    }
}
