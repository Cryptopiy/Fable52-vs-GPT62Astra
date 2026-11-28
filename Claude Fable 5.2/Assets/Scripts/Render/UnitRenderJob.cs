using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// "Rendering prep" for all units and buildings in one Burst pass: fog visibility, frustum culling, level of
    /// detail by size on screen (detailed mesh / simple mesh / icon), interpolation between the last two simulation
    /// ticks, then a counting sort into one instance array grouped by (type, LOD) so every group is a single
    /// instanced draw call (W-32, W-82, V-11). The same pass keeps the small animation state of the visible units
    /// (turret angle, distance travelled, walking, recoil: V-09) and emits the contact shadows, selection rings,
    /// health bars, aircraft shadows and far-zoom icons as sprites (W-25, W-27, V-02, V-16).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct UnitRenderJob : IJob
    {
        [ReadOnly] public NativeArray<UnitStats> stats;
        [ReadOnly] public NativeArray<byte> alive, type, faction, visMask, flags, selected, shot, working;
        [ReadOnly] public NativeArray<float2> pos, prevPos;
        [ReadOnly] public NativeArray<float> yaw, prevYaw, height, prevHeight, hp, aux, heights;
        [ReadOnly] public NativeArray<int> lastHitTick, target, targetB;
        [ReadOnly] public NativeArray<float4> planes;
        public NativeArray<UnitInstance> instances;
        public NativeArray<int> bucketStart, bucketCount;
        public NativeArray<byte> bucketOf;
        public NativeArray<float4> anim;          // per unit: turret yaw (buildings: seconds of work), metres travelled, walking 0..1, recoil 0..1
        public NativeArray<float2> lastPos;       // where the unit was drawn the last time
        public NativeArray<SpriteInstance> ground, overlay;
        public NativeArray<int> outCounts;       // [0] instances, [1] ground sprites, [2] overlay sprites, [3] icons
        public int count, tick, hRes, groundCount, overlayCount;
        public float alpha, pixelScale, iconPixels, detailPixels, buildingDetailPixels, iconScale, invCell, time, dt;
        public float3 camPos, camRight, camUp;
        public uint colPlayer, colEnemy;
        public float4 spritePlayer, spriteEnemy;
        public bool showBars, showRings;

        const byte Hidden = 255, IconOnly = 254;
        const float TurretRate = 2.8f;           // radians per second
        const float TwoPi = math.PI * 2f;

        public void Execute()
        {
            int buckets = bucketCount.Length;
            for (int b = 0; b < buckets; b++) bucketCount[b] = 0;

            // ---- pass 1: classify
            for (int i = 0; i < count; i++)
            {
                bucketOf[i] = Hidden;
                if (alive[i] == 0) continue;
                if (faction[i] != Types.Player && (visMask[i] & 1) == 0) continue;      // hidden by the fog of war (W-16)
                int t = type[i];
                UnitStats S = stats[t];
                float3 c = new float3(pos[i].x, height[i] + S.radius * 0.5f, pos[i].y);
                float r = S.radius * 1.6f + 4f;
                bool inside = true;
                for (int p = 0; p < 6 && inside; p++)
                    if (math.dot(planes[p].xyz, c) + planes[p].w < -r) inside = false;
                if (!inside) continue;
                float dist = math.max(math.distance(c, camPos), 0.1f);
                float px = S.radius * 2f * pixelScale / dist;
                if (px < iconPixels) { bucketOf[i] = IconOnly; continue; }
                int lod = px >= (S.isBuilding != 0 ? buildingDetailPixels : detailPixels) ? 0 : 1;
                byte b = (byte)(t * 2 + lod);
                bucketOf[i] = b;
                bucketCount[b]++;
            }
            int total = 0;
            for (int b = 0; b < buckets; b++) { bucketStart[b] = total; total += bucketCount[b]; bucketCount[b] = 0; }

            // ---- pass 2: emit
            int g = groundCount, o = overlayCount, icons = 0;
            for (int i = 0; i < count; i++)
            {
                byte b = bucketOf[i];
                if (b == Hidden) continue;
                int t = type[i];
                UnitStats S = stats[t];
                float2 p2 = math.lerp(prevPos[i], pos[i], alpha);
                float y = math.lerp(prevHeight[i], height[i], alpha);
                float dyaw = yaw[i] - prevYaw[i];
                dyaw -= math.round(dyaw / TwoPi) * TwoPi;
                float heading = prevYaw[i] + dyaw * alpha;
                float3 p = new float3(p2.x, y, p2.y);
                bool own = faction[i] == Types.Player;
                float hpShare = math.saturate(hp[i] / S.hp);
                bool building = S.isBuilding != 0;

                if (b != IconOnly)
                {
                    float4 an = anim[i];
                    float pitch = 0f, roll = 0f, turret, move = 0f, recoil, travel = 0f;
                    if (building)
                    {
                        bool busy = working[i] != 0;
                        an.x += busy ? dt : 0f;
                        if (an.x > 20000f) an.x -= 20000f;
                        turret = an.x;
                        recoil = busy ? 1f : 0f;
                        roll = (flags[i] & UF.Construction) != 0 ? aux[i] : 2f;      // construction progress (2 = finished)
                    }
                    else
                    {
                        // metres travelled along the heading (wheels, tracks, legs)
                        float2 delta = p2 - lastPos[i];
                        float2 fwd = new float2(math.cos(heading), math.sin(heading));
                        if (math.lengthsq(delta) < 900f) an.y += math.dot(delta, fwd);
                        if (math.abs(an.y) > 50000f) an.y = 0f;
                        lastPos[i] = p2;
                        float speed = math.length(pos[i] - prevPos[i]) / Config.SimDt;
                        an.z = math.lerp(an.z, math.saturate(speed / math.max(S.speed * 0.25f, 0.5f)), math.saturate(dt * 8f));
                        // the turret follows the current target, or looks ahead
                        float want = 0f;
                        int tg = target[i] >= 0 ? target[i] : targetB[i];
                        if (tg >= 0 && tg < count && alive[tg] != 0)
                        {
                            float2 to = pos[tg] - pos[i];
                            want = math.atan2(to.y, to.x) - heading;
                        }
                        float diff = want - an.x;
                        diff -= math.round(diff / TwoPi) * TwoPi;
                        float step = TurretRate * dt;
                        an.x += math.clamp(diff, -step, step);
                        an.x -= math.round(an.x / TwoPi) * TwoPi;
                        an.w = math.max(an.w - dt * 3.5f, (shot[i] & 1) != 0 ? 1f : 0f);
                        turret = an.x; travel = an.y; move = an.z; recoil = an.w;

                        if (S.moveClass == (byte)MoveClass.Air) roll = math.clamp(-dyaw * 9f, -0.75f, 0.75f);   // bank into the turn
                        else if (S.moveClass == (byte)MoveClass.Naval)
                        {
                            // ships roll and pitch in the swell, a little more while they steam ahead
                            float sea = 0.6f + 0.4f * an.z;
                            roll = math.sin(time * 0.9f + i * 1.7f) * 0.04f * sea;
                            pitch = math.sin(time * 0.7f + i * 0.9f) * 0.022f * sea;
                            p.y += math.sin(time * 0.8f + i * 2.3f) * 0.12f;
                        }
                    }
                    anim[i] = an;
                    // A short white flash when the unit was hit keeps fights readable.
                    float bright = tick - lastHitTick[i] <= 1 ? 1.75f : 1f;
                    uint col = own ? colPlayer : colEnemy;
                    col = (col & 0x00FFFFFFu) | ((uint)math.clamp(bright * 128f, 0f, 255f) << 24);
                    int slot = bucketStart[b] + bucketCount[b]++;
                    instances[slot] = new UnitInstance
                    {
                        pos = p, yaw = heading, pitch = pitch, roll = roll, scale = 1f, color = col,
                        turret = turret, move = move, recoil = recoil, travel = travel,
                        // soot spreads with the damage; a building site has few hit points but is not damaged
                        damage = building && (flags[i] & UF.Construction) != 0 ? 0f : math.saturate((0.6f - hpShare) / 0.6f)
                    };

                    if (g < ground.Length)
                    {
                        if (S.moveClass == (byte)MoveClass.Air)
                        {
                            // W-25: a soft shadow on the ground shows where the aircraft is and how high it flies.
                            ground[g++] = new SpriteInstance
                            {
                                pos = new float3(p.x, 0f, p.z), sx = S.radius * 2.4f, sy = S.radius * 2.4f,
                                color = new float4(0f, 0f, 0f, 0.38f), misc = new float4(SpriteShape.Glow, 0f, SpriteMode.Ground, 0f)
                            };
                        }
                        else
                        {
                            // V-02: contact darkening under everything that stands on the ground or floats
                            float w, l, shape = SpriteShape.Glow, a = 0.46f;
                            if (building) { w = l = S.radius * 2.45f; shape = SpriteShape.SoftRect; a = 0.55f; }
                            else if (S.moveClass == (byte)MoveClass.Naval) { w = S.radius * 1.15f; l = S.radius * 4.4f; a = 0.34f; }
                            else if (t == (int)UnitType.Infantry || t == (int)UnitType.MainRobot) { w = l = S.radius * 2.3f; }
                            else { w = S.radius * 1.75f; l = S.radius * 2.7f; }
                            ground[g++] = new SpriteInstance
                            {
                                pos = new float3(p.x, 0f, p.z), sx = w, sy = l,
                                color = new float4(0f, 0f, 0f, a), misc = new float4(shape, 0f, SpriteMode.Ground, building ? 0f : heading - math.PI * 0.5f)
                            };
                            if (S.moveClass == (byte)MoveClass.Naval && an.z > 0.08f && g < ground.Length)
                            {
                                // V-06: a foaming wake that widens behind the moving ship
                                float len = S.radius * 6.5f;
                                float2 astern = p2 - new float2(math.cos(heading), math.sin(heading)) * (len * 0.5f - S.radius * 1.3f);
                                ground[g++] = new SpriteInstance
                                {
                                    pos = new float3(astern.x, 0f, astern.y), sx = S.radius * 2.7f, sy = len,
                                    color = new float4(0.92f, 0.96f, 1f, 0.62f * an.z), misc = new float4(SpriteShape.Wake, i * 0.37f, SpriteMode.Ground, heading - math.PI * 0.5f)
                                };
                            }
                        }
                    }
                }
                else if (o < overlay.Length)
                {
                    // Too small for a mesh: a team-coloured icon of constant size on screen (W-32).
                    float shape, size;
                    if (building) { shape = SpriteShape.IconBuilding; size = 12f; }
                    else if (t == (int)UnitType.MainRobot) { shape = SpriteShape.IconCross; size = 13f; }
                    else if (S.moveClass == (byte)MoveClass.Air) { shape = SpriteShape.IconTriangle; size = 10f; }
                    else if (S.moveClass == (byte)MoveClass.Naval) { shape = SpriteShape.IconShip; size = t == (int)UnitType.Battleship ? 15f : 12f; }
                    else if (t == (int)UnitType.Infantry || t == (int)UnitType.Scout) { shape = SpriteShape.IconDot; size = 6.5f; }
                    else { shape = SpriteShape.IconSquare; size = 8f; }
                    // Aircraft and ships point where they are heading, as seen on screen.
                    float rot = 0f;
                    if (S.moveClass == (byte)MoveClass.Air || S.moveClass == (byte)MoveClass.Naval)
                    {
                        float3 fwd = new float3(math.cos(heading), 0f, math.sin(heading));
                        rot = math.atan2(math.dot(fwd, camUp), math.dot(fwd, camRight)) - math.PI * 0.5f;
                    }
                    size *= iconScale;
                    overlay[o++] = new SpriteInstance
                    {
                        pos = p, sx = size, sy = size, color = own ? spritePlayer : spriteEnemy, misc = new float4(shape, 0f, SpriteMode.Pixel, rot)
                    };
                    icons++;
                }

                bool sel = selected[i] != 0;
                if (sel && showRings && g < ground.Length)
                {
                    // V-16: the ring lies on the terrain (the sprite shader drapes it) and turns slowly
                    float size = building ? S.radius * 2.75f : S.radius * 2.7f + 1.2f;
                    ground[g++] = new SpriteInstance
                    {
                        pos = new float3(p.x, 0f, p.z), sx = size, sy = size,
                        color = own ? new float4(0.30f, 1f, 0.45f, 0.95f) : new float4(1f, 0.32f, 0.26f, 0.95f),
                        misc = new float4(building ? SpriteShape.SelectBox : SpriteShape.SelectRing, 0.16f, SpriteMode.Ground, building ? 0f : time * 0.5f + i)
                    };
                }
                // W-27: bars only for damaged or selected units, and only while the camera is close enough.
                if (showBars && (sel || hpShare < 0.999f) && o < overlay.Length && b != IconOnly)
                {
                    float dist = math.max(math.distance(p, camPos), 0.1f);
                    float px = S.radius * 2f * pixelScale / dist;
                    float lift = building ? S.radius * 0.9f + 4f : (t == (int)UnitType.MainRobot ? 12.5f : S.radius * 1.15f + 1.6f);
                    float4 col = hpShare > 0.6f ? new float4(0.25f, 0.95f, 0.3f, 1f) : (hpShare > 0.3f ? new float4(1f, 0.85f, 0.2f, 1f) : new float4(1f, 0.25f, 0.2f, 1f));
                    overlay[o++] = new SpriteInstance
                    {
                        pos = p + new float3(0f, lift, 0f), sx = math.clamp(px * 1.1f, 30f, 120f) * iconScale, sy = 7f * iconScale,
                        color = col, misc = new float4(SpriteShape.Bar, hpShare, SpriteMode.Pixel, 0f)
                    };
                }
            }
            outCounts[0] = total; outCounts[1] = g; outCounts[2] = o; outCounts[3] = icons;
        }
    }
}
