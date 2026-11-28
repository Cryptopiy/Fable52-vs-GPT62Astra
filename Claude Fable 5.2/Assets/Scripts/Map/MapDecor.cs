using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Seeded placement of trees (forests + scattered) and rocks (outcrops + scattered) in half A, mirrored to half B.
    /// Every tree blocks its nav cell, every rock the cells under it (W-03).
    /// </summary>
    public static class MapDecor
    {
        struct Forest { public float2 c; public float r; public int shape; }

        public static void Place(MapData map, in TerrainParams P, ref Random rng)
        {
            var trees = new List<DecorInstance>(map.preset.trees + 64);
            var rocks = new List<DecorInstance>(map.preset.rocks + 64);
            PlaceTrees(map, P, ref rng, trees);
            PlaceRocks(map, P, ref rng, rocks);
            map.trees = new NativeArray<DecorInstance>(trees.Count, Allocator.Persistent);
            for (int i = 0; i < trees.Count; i++) map.trees[i] = trees[i];
            map.rocks = new NativeArray<DecorInstance>(rocks.Count, Allocator.Persistent);
            for (int i = 0; i < rocks.Count; i++) map.rocks[i] = rocks[i];
        }

        static bool InHalfA(MapData map, float2 p) { return p.x + p.y < map.size - 1f; }

        /// <summary>Starts, fields and the core of the guaranteed route stay free of decoration.</summary>
        static bool InClearZone(MapData map, in TerrainParams P, float2 p)
        {
            if (math.distance(p, P.startA) < Config.StartClearRadius || math.distance(p, P.startB) < Config.StartClearRadius) return true;
            for (int i = 0; i < map.fields.Length; i++)
                if (math.distance(p, map.fields[i].pos) < Config.FieldClearRadius) return true;
            float corr = math.min(TerrainShape.CorridorDistance(P, p), TerrainShape.CorridorDistance(P, map.size - p));
            return corr < 45f;
        }

        static bool TryAddTree(MapData map, in TerrainParams P, ref Random rng, List<DecorInstance> trees, float2 p, int shape)
        {
            if (!map.InMap(p) || !InHalfA(map, p)) return false;
            int cx = map.CellX(p.x), cz = map.CellZ(p.y);
            int ci = cz * map.navRes + cx;
            if (map.navGround[ci] != 0) return false;                 // water, slope, edge or already occupied
            if (map.coastDist[ci] < 3) return false;                  // keep the beach free
            if (InClearZone(map, P, p)) return false;
            float2 pos = map.CellCenter(cx, cz) + rng.NextFloat2(-1.3f, 1.3f);
            float scale = (shape == 0 ? 1.0f : 0.9f) * rng.NextFloat(0.8f, 1.45f);
            float yaw = rng.NextFloat(0f, math.PI * 2f);
            trees.Add(new DecorInstance { pos = new float3(pos.x, map.Height(pos) - 0.15f, pos.y), scale = scale, yaw = yaw, shape = shape });
            float2 twin = map.size - pos;
            trees.Add(new DecorInstance { pos = new float3(twin.x, map.Height(twin) - 0.15f, twin.y), scale = scale, yaw = yaw + math.PI, shape = shape });
            map.navGround[ci] |= NavFlag.Tree;
            map.navGround[(map.navRes - 1 - cz) * map.navRes + (map.navRes - 1 - cx)] |= NavFlag.Tree;
            return true;
        }

        static void PlaceTrees(MapData map, in TerrainParams P, ref Random rng, List<DecorInstance> trees)
        {
            float S = map.size;
            int target = map.preset.trees / 2;          // per half; every success adds the tree and its twin
            int forestBudget = (int)(target * 0.88f);

            var forests = new List<Forest>();
            int forestCount = math.max(6, target / 150);
            float areaSum = 0f;
            for (int guard = 0; forests.Count < forestCount && guard < forestCount * 200; guard++)
            {
                float2 c = S * rng.NextFloat2(0.04f, 0.96f);
                if (!InHalfA(map, c) || map.navGround[map.CellAt(c)] != 0 || InClearZone(map, P, c)) continue;
                float u = rng.NextFloat();
                var f = new Forest { c = c, r = math.lerp(55f, 190f, u * u), shape = rng.NextFloat() < 0.5f ? 0 : 1 };
                forests.Add(f);
                areaSum += f.r * f.r;
            }

            int placed = 0;
            for (int fi = 0; fi < forests.Count; fi++)
            {
                Forest f = forests[fi];
                int want = (int)(forestBudget * (f.r * f.r) / math.max(areaSum, 1f));
                int got = 0;
                for (int attempt = 0; got < want && attempt < want * 14; attempt++)
                {
                    float ang = rng.NextFloat(0f, math.PI * 2f);
                    float rr = f.r * math.sqrt(rng.NextFloat());
                    float2 p = f.c + new float2(math.cos(ang), math.sin(ang)) * rr;
                    // Noisy outline: dense core, ragged edge with gaps units can pass through.
                    float edge = (rr / f.r) * (1f + 0.35f * noise.snoise(p / 55f));
                    if (rng.NextFloat() > math.smoothstep(1.0f, 0.45f, edge)) continue;
                    int shape = rng.NextFloat() < 0.85f ? f.shape : 1 - f.shape;
                    if (TryAddTree(map, P, ref rng, trees, p, shape)) got++;
                }
                placed += got;
            }
            // scattered single trees fill the rest of the budget
            for (int guard = 0; placed < target && guard < target * 60; guard++)
            {
                float2 p = S * rng.NextFloat2(0.02f, 0.98f);
                if (TryAddTree(map, P, ref rng, trees, p, rng.NextInt(2))) placed++;
            }
        }

        static bool TryAddRock(MapData map, in TerrainParams P, ref Random rng, List<DecorInstance> rocks, float2 p, float radius)
        {
            if (!map.InMap(p) || !InHalfA(map, p)) return false;
            if (p.x < 12f || p.y < 12f) return false;
            float h = map.Height(p);
            if (h < 0.6f) return false;                                // not in the water
            if (InClearZone(map, P, p)) return false;
            int cx = map.CellX(p.x), cz = map.CellZ(p.y);
            if ((map.navGround[cz * map.navRes + cx] & (NavFlag.Tree | NavFlag.Rock)) != 0) return false;

            int shape = 2 + rng.NextInt(2);
            float yaw = rng.NextFloat(0f, math.PI * 2f);
            float sink = radius * 0.25f;
            rocks.Add(new DecorInstance { pos = new float3(p.x, h - sink, p.y), scale = radius, yaw = yaw, shape = shape });
            float2 twin = map.size - p;
            rocks.Add(new DecorInstance { pos = new float3(twin.x, map.Height(twin) - sink, twin.y), scale = radius, yaw = yaw + math.PI, shape = shape });

            // Block the rock's own cell and every cell whose centre lies under it (and the mirrored cells).
            map.navGround[cz * map.navRes + cx] |= NavFlag.Rock;
            map.navGround[(map.navRes - 1 - cz) * map.navRes + (map.navRes - 1 - cx)] |= NavFlag.Rock;
            int r = (int)math.ceil((radius + 1f) * map.invCell);
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (x < 0 || z < 0 || x >= map.navRes || z >= map.navRes) continue;
                    if (math.distance(map.CellCenter(x, z), p) > radius + 0.8f) continue;
                    map.navGround[z * map.navRes + x] |= NavFlag.Rock;
                    map.navGround[(map.navRes - 1 - z) * map.navRes + (map.navRes - 1 - x)] |= NavFlag.Rock;
                }
            return true;
        }

        static void PlaceRocks(MapData map, in TerrainParams P, ref Random rng, List<DecorInstance> rocks)
        {
            float S = map.size;
            int target = map.preset.rocks / 2;

            // Outcrops sit at the feet of steep slopes: collect a sample of slope cells in half A.
            var slopeCells = new List<int>();
            int stride = math.max(1, map.navRes / 512);
            for (int z = 2; z < map.navRes - 2; z += stride)
                for (int x = 2; x < map.navRes - 2; x += stride)
                    if ((map.navGround[z * map.navRes + x] & NavFlag.Slope) != 0 && InHalfA(map, map.CellCenter(x, z)))
                        slopeCells.Add(z * map.navRes + x);

            int placed = 0;
            int outcropBudget = slopeCells.Count > 0 ? (int)(target * 0.6f) : 0;
            for (int guard = 0; placed < outcropBudget && guard < outcropBudget * 30; guard++)
            {
                float2 c = map.CellCenter(slopeCells[rng.NextInt(slopeCells.Count)]);
                int n = rng.NextInt(4, 10);
                for (int k = 0; k < n && placed < outcropBudget; k++)
                {
                    float2 p = c + rng.NextFloat2(-26f, 26f);
                    if (TryAddRock(map, P, ref rng, rocks, p, rng.NextFloat(1.8f, 6.0f))) placed++;
                }
            }
            for (int guard = 0; placed < target && guard < target * 80; guard++)
            {
                float2 p = S * rng.NextFloat2(0.02f, 0.98f);
                if (TryAddRock(map, P, ref rng, rocks, p, rng.NextFloat(1.6f, 4.8f))) placed++;
            }
        }
    }
}
