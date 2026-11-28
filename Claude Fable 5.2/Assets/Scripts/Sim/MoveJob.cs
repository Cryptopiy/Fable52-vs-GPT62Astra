using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Integrates one tick of movement for every unit in parallel. Reads the positions of the current tick and writes
    /// next* arrays (double buffering), so neighbours can be read safely from other threads.
    /// Ground / naval: turn-rate limited heading, soft separation (W-30), sliding along blocked nav cells (never
    /// through obstacles, W-54). Air: constant cruise speed, limited turn rate, kept inside the map (W-50).
    /// </summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct MoveJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<UnitStats> stats;
        [ReadOnly] public NativeArray<byte> alive, type, flags;
        [ReadOnly] public NativeArray<float2> pos, desiredVel;
        [ReadOnly] public NativeArray<float> yaw, height;
        [ReadOnly] public NativeArray<int> colStart, colItems, target;
        [ReadOnly] public NativeArray<byte> costGround, costNaval;
        [ReadOnly] public NativeArray<float> heights;
        [WriteOnly] public NativeArray<float2> nextPos;
        [WriteOnly] public NativeArray<float> nextYaw, nextHeight;
        public NativeArray<float2> vel;

        public float dt, mapSize, invCell, cell, colInv;
        public int navRes, hRes, colRes;

        static float WrapPi(float a)
        {
            a = math.fmod(a + math.PI, math.PI * 2f);
            if (a < 0f) a += math.PI * 2f;
            return a - math.PI;
        }

        int CellOf(float2 p)
        {
            int cx = math.clamp((int)(p.x * invCell), 0, navRes - 1), cz = math.clamp((int)(p.y * invCell), 0, navRes - 1);
            return cz * navRes + cx;
        }

        public void Execute(int i)
        {
            if (alive[i] == 0) return;
            UnitStats S = stats[type[i]];
            float2 p = pos[i];
            float y = yaw[i];

            if (S.moveClass == (byte)MoveClass.Static)
            {
                nextPos[i] = p; nextYaw[i] = y; nextHeight[i] = height[i];
                return;
            }

            float2 want = desiredVel[i];
            float wantSpeed = math.length(want);

            if (S.moveClass == (byte)MoveClass.Air)
            {
                float targetYaw = wantSpeed > 0.01f ? math.atan2(want.y, want.x) : y;
                // Map border (W-08): close to the edge the only allowed wish is back towards the centre.
                const float margin = 70f;
                if (p.x < margin || p.y < margin || p.x > mapSize - margin || p.y > mapSize - margin)
                {
                    float2 c = new float2(mapSize * 0.5f, mapSize * 0.5f) - p;
                    targetYaw = math.atan2(c.y, c.x);
                }
                float diff = WrapPi(targetYaw - y);
                float maxTurn = S.turnRate * dt;
                y += math.clamp(diff, -maxTurn, maxTurn);
                float2 np = p + new float2(math.cos(y), math.sin(y)) * (S.speed * dt);
                np = math.clamp(np, new float2(4f, 4f), new float2(mapSize - 4f, mapSize - 4f));
                float ground = math.max(MapMath.SampleHeight(heights, hRes, invCell, np.x, np.y), Config.WaterLevel);
                nextPos[i] = np;
                nextYaw[i] = y;
                nextHeight[i] = math.lerp(height[i], ground + S.altitude, math.min(1f, dt * 1.5f));
                vel[i] = (np - p) / dt;
                return;
            }

            bool naval = S.moveClass == (byte)MoveClass.Naval;
            NativeArray<byte> cost = naval ? costNaval : costGround;

            // --- heading and drive
            float2 drive = float2.zero;
            if (wantSpeed > 0.01f)
            {
                float targetYaw = math.atan2(want.y, want.x);
                float maxTurn = S.turnRate * dt;
                y += math.clamp(WrapPi(targetYaw - y), -maxTurn, maxTurn);
                float align = math.cos(WrapPi(targetYaw - y));
                // Vehicles pivot before they drive; ships keep some way on while turning.
                float factor = math.max(naval ? 0.35f : 0f, align);
                drive = new float2(math.cos(y), math.sin(y)) * (math.min(wantSpeed, S.speed) * factor);
            }
            else if (target[i] >= 0)
            {
                // Standing and shooting: turn the gun (the whole hull) towards the target.
                float2 to = pos[target[i]] - p;
                if (math.lengthsq(to) > 0.01f) y += math.clamp(WrapPi(math.atan2(to.y, to.x) - y), -S.turnRate * dt, S.turnRate * dt);
            }

            // --- soft collisions with neighbours of the same movement class
            bool iStill = (flags[i] & UF.Stationary) != 0;
            float2 push = float2.zero;
            // Only the cells the unit's collision disc can touch: 1 to 4 cells for ground units.
            float reach = (S.radius + (naval ? 15f : 4.5f)) * 1.05f;
            int x0 = math.clamp((int)((p.x - reach) * colInv), 0, colRes - 1), x1 = math.clamp((int)((p.x + reach) * colInv), 0, colRes - 1);
            int z0 = math.clamp((int)((p.y - reach) * colInv), 0, colRes - 1), z1 = math.clamp((int)((p.y + reach) * colInv), 0, colRes - 1);
            for (int z = z0; z <= z1; z++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    int c = z * colRes + x;
                    int end = colStart[c + 1];
                    for (int k = colStart[c]; k < end; k++)
                    {
                        int j = colItems[k];
                        if (j == i) continue;
                        UnitStats J = stats[type[j]];
                        if (J.moveClass != S.moveClass) continue;
                        float2 d = p - pos[j];
                        float rr = (S.radius + J.radius) * 1.05f;
                        float d2 = math.lengthsq(d);
                        if (d2 >= rr * rr) continue;
                        float dist = math.sqrt(d2);
                        float2 dir;
                        if (dist > 0.02f) dir = d / dist;
                        else
                        {
                            // Exactly stacked: a deterministic direction per pair separates them.
                            float a = MapMath.Hash01((uint)(i * 73856093 ^ j * 19349663)) * math.PI * 2f;
                            dir = new float2(math.cos(a), math.sin(a)) * (i < j ? 1f : -1f);
                        }
                        bool jStill = (flags[j] & UF.Stationary) != 0;
                        // A parked unit barely yields to traffic; traffic flows around it.
                        float w = (iStill && !jStill) ? 0.15f : ((!iStill && jStill) ? 1.0f : 0.5f);
                        push += dir * ((rr - dist) * w);
                    }
                }
            }
            float2 pushStep = push * (Config.SeparationStrength * dt);
            float maxPush = math.max(0.5f, S.speed * dt);
            float pushLen = math.length(pushStep);
            if (pushLen > maxPush) pushStep *= maxPush / pushLen;

            // --- integrate, then keep out of blocked cells
            float2 np2 = p + drive * dt + pushStep;
            float edge = cell * 1.5f;
            np2 = math.clamp(np2, new float2(edge, edge), new float2(mapSize - edge, mapSize - edge));
            int cur = CellOf(p), nxt = CellOf(np2);
            if (cost[cur] == 0)
            {
                // Standing inside an obstacle (spawned there, or a building appeared): walk to the nearest free cell.
                np2 = p + EscapeDirection(p, cost) * (math.max(S.speed, 8f) * dt);
            }
            else if (nxt != cur && !StepAllowed(cur, nxt, cost))
            {
                float2 a = new float2(np2.x, p.y), b = new float2(p.x, np2.y);
                int ca = CellOf(a), cb = CellOf(b);
                if (cost[ca] != 0) np2 = a;            // slide along the obstacle
                else if (cost[cb] != 0) np2 = b;
                else np2 = p;
            }

            nextPos[i] = np2;
            nextYaw[i] = y;
            nextHeight[i] = naval ? Config.WaterLevel : MapMath.SampleHeight(heights, hRes, invCell, np2.x, np2.y);
            vel[i] = (np2 - p) / dt;
        }

        /// <summary>Entering a cell is allowed if it is free; diagonal steps may not squeeze between two blocked cells.</summary>
        bool StepAllowed(int cur, int nxt, NativeArray<byte> cost)
        {
            if (cost[nxt] == 0) return false;
            int dx = (nxt % navRes) - (cur % navRes), dz = (nxt / navRes) - (cur / navRes);
            if (dx != 0 && dz != 0 && math.abs(dx) <= 1 && math.abs(dz) <= 1)
                return cost[cur + dx] != 0 || cost[cur + dz * navRes] != 0;
            return true;
        }

        float2 EscapeDirection(float2 p, NativeArray<byte> cost)
        {
            int cx = math.clamp((int)(p.x * invCell), 0, navRes - 1), cz = math.clamp((int)(p.y * invCell), 0, navRes - 1);
            float best = float.MaxValue; float2 bestDir = float2.zero;
            for (int r = 1; r <= 10 && best == float.MaxValue; r++)
                for (int z = cz - r; z <= cz + r; z++)
                {
                    if (z < 0 || z >= navRes) continue;
                    for (int x = cx - r; x <= cx + r; x++)
                    {
                        if (x < 0 || x >= navRes || cost[z * navRes + x] == 0) continue;
                        float2 c = new float2((x + 0.5f) * cell, (z + 0.5f) * cell);
                        float d = math.distancesq(c, p);
                        if (d < best) { best = d; bestDir = c - p; }
                    }
                }
            return best == float.MaxValue ? float2.zero : math.normalizesafe(bestDir);
        }
    }
}
