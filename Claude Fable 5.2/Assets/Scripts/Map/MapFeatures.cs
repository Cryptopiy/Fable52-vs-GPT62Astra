using System.Collections.Generic;
using Unity.Collections;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>Seeded placement of the designed features: terrain parameters, lakes, resource fields.</summary>
    public static class MapFeatures
    {
        public static TerrainParams BuildParams(Config.MapPreset preset, ref Random rng)
        {
            float S = preset.size;
            var P = new TerrainParams();
            P.size = S;
            P.startA = new float2(preset.startInset, preset.startInset);
            P.startB = S - P.startA;
            P.o1 = rng.NextFloat2(-900f, 900f); P.o2 = rng.NextFloat2(-900f, 900f);
            P.o3 = rng.NextFloat2(-900f, 900f); P.o4 = rng.NextFloat2(-900f, 900f);
            P.o5 = rng.NextFloat2(-900f, 900f); P.o6 = rng.NextFloat2(-900f, 900f);
            P.o7 = rng.NextFloat2(-900f, 900f); P.o8 = rng.NextFloat2(-900f, 900f);
            P.cornerRadius = 0.24f * S;
            P.coastBase = 0.060f * S;
            P.coastVar = 0.034f * S;
            P.coastStart = 0.062f * S;
            P.plateauHeight = 9f;
            P.plateauRadius = Config.StartFlattenRadius;
            P.corridorWidth = 240f;
            P.mountainHeight = 115f;
            // Guaranteed land route A -> B around the central lake; the mirrored route closes a ring road.
            P.c0 = P.startA;
            P.c1 = S * new float2(0.24f + rng.NextFloat(-0.03f, 0.03f), 0.50f + rng.NextFloat(-0.04f, 0.04f));
            P.c2 = S * new float2(0.50f + rng.NextFloat(-0.04f, 0.04f), 0.76f + rng.NextFloat(-0.03f, 0.03f));
            P.c3 = P.startB;
            return P;
        }

        /// <summary>One central lake plus mirrored pairs, all inland and off the guaranteed route.</summary>
        public static NativeArray<LakeDef> PlaceLakes(Config.MapPreset preset, in TerrainParams P, ref Random rng, Allocator allocator)
        {
            float S = P.size;
            float2 centre = new float2(S * 0.5f, S * 0.5f);
            var lakes = new List<LakeDef>();
            float rc = 0.052f * S;
            lakes.Add(new LakeDef { center = centre, radius = rc, aspect = 0.78f + 0.2f * rng.NextFloat(), angle = rng.NextFloat(0f, math.PI), depth = 14f });

            for (int pair = 0; pair < preset.lakePairs; pair++)
            {
                for (int attempt = 0; attempt < 600; attempt++)
                {
                    float r = S * rng.NextFloat(0.030f, 0.044f);
                    float2 p = S * rng.NextFloat2(0.16f, 0.84f);
                    if (p.x + p.y > S - r * 2.6f) continue;                              // stay in half A, clear of the twin
                    if (math.distance(p, P.startA) < 0.21f * S + r) continue;            // not in the base area
                    if (TerrainShape.ContinentDistance(P, p) < P.coastBase + P.coastVar * 1.1f + r * 1.3f + 200f) continue; // inland
                    float corr = math.min(TerrainShape.CorridorDistance(P, p), TerrainShape.CorridorDistance(P, S - p));
                    if (corr < r * 1.4f + 70f) continue;                                 // never cut the guaranteed route
                    bool ok = true;
                    for (int i = 0; i < lakes.Count && ok; i++)
                        if (math.distance(p, lakes[i].center) < (r + lakes[i].radius) * 1.45f + 220f) ok = false;
                    if (!ok) continue;
                    var lake = new LakeDef { center = p, radius = r, aspect = 0.65f + 0.5f * rng.NextFloat(), angle = rng.NextFloat(0f, math.PI), depth = 9f + 5f * rng.NextFloat() };
                    lakes.Add(lake);
                    var twin = lake; twin.center = S - p;                                // 180 degree twin keeps the same angle
                    lakes.Add(twin);
                    break;
                }
            }
            var arr = new NativeArray<LakeDef>(lakes.Count, allocator);
            for (int i = 0; i < lakes.Count; i++) arr[i] = lakes[i];
            return arr;
        }

        /// <summary>True when the (2r+1)^2 block of cells around the point is passable and nearly level.</summary>
        static bool SiteOk(MapData map, float2 p, int r, float maxRise)
        {
            int cx = map.CellX(p.x), cz = map.CellZ(p.y);
            if (cx - r < 2 || cz - r < 2 || cx + r >= map.navRes - 2 || cz + r >= map.navRes - 2) return false;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int z = cz - r; z <= cz + r; z++)
                for (int x = cx - r; x <= cx + r; x++)
                {
                    if (map.navGround[z * map.navRes + x] != 0) return false;
                    float h = map.heights[z * map.hRes + x];
                    lo = math.min(lo, h); hi = math.max(hi, h);
                }
            return hi - lo <= maxRise;
        }

        /// <summary>Exact distance (metres) from p to the nearest sea cell inside the search radius, or float.MaxValue.</summary>
        public static float SeaDistance(MapData map, float2 p, float maxDist)
        {
            int cx = map.CellX(p.x), cz = map.CellZ(p.y);
            int r = (int)math.ceil(maxDist * map.invCell);
            float best = float.MaxValue;
            for (int z = math.max(0, cz - r); z <= math.min(map.navRes - 1, cz + r); z++)
                for (int x = math.max(0, cx - r); x <= math.min(map.navRes - 1, cx + r); x++)
                {
                    if (map.waterComp[z * map.navRes + x] != 1) continue;
                    float d = math.distance(p, map.CellCenter(x, z));
                    if (d < best) best = d;
                }
            return best <= maxDist ? best : float.MaxValue;
        }

        static float MinDistance(List<float2> pts, float2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < pts.Count; i++) best = math.min(best, math.distance(pts[i], p));
            return best;
        }

        /// <summary>
        /// Places the fields of half A (home, shore, inland) and mirrors them, so both factions get identical field layouts.
        /// </summary>
        public static FieldSite[] PlaceFields(MapData map, in TerrainParams P, ref Random rng)
        {
            float S = map.size;
            int perSide = map.preset.fields / 2;
            var placed = new List<float2>();    // half A only
            var all = new List<float2>();       // half A + twins, for spacing tests

            void Add(float2 p) { placed.Add(p); all.Add(p); all.Add(S - p); }
            bool InHalfA(float2 p) { return p.x + p.y < S - 220f; }

            // 1) home fields: inside 800 m of the start but outside the base area
            for (int k = 0; k < map.preset.homeFieldsPerSide; k++)
            {
                for (int attempt = 0; attempt < 4000; attempt++)
                {
                    float ang = rng.NextFloat(0f, math.PI * 2f);
                    float dist = rng.NextFloat(300f, Config.HomeFieldMaxDistance - 110f);
                    float2 p = P.startA + new float2(math.cos(ang), math.sin(ang)) * dist;
                    if (!map.InMap(p) || !InHalfA(p) || !SiteOk(map, p, 3, 2.5f)) continue;
                    if (MinDistance(all, p) < Config.FieldMinSpacing) continue;
                    Add(p); break;
                }
            }

            // 2) shore fields: 45..110 m from the sea, spread along the coast by farthest-point sampling
            var shore = new List<float2>();
            int step = map.navRes / 256;
            for (int z = 4; z < map.navRes - 4; z += step)
                for (int x = 4; x < map.navRes - 4; x += step)
                {
                    byte cd = map.coastDist[z * map.navRes + x];
                    if (cd < 10 || cd > 22) continue;
                    float2 p = map.CellCenter(x, z);
                    if (!InHalfA(p) || math.distance(p, P.startA) < 320f || !SiteOk(map, p, 3, 2.5f)) continue;
                    float sd = SeaDistance(map, p, 140f);
                    if (sd < 45f || sd > 120f) continue;
                    shore.Add(p);
                }
            for (int k = 0; k < map.preset.coastFieldsPerSide && shore.Count > 0; k++)
            {
                int bestIdx = -1; float bestScore = -1f;
                for (int tries = 0; tries < 60; tries++)
                {
                    int idx = rng.NextInt(shore.Count);
                    float score = MinDistance(all, shore[idx]);
                    if (score > bestScore) { bestScore = score; bestIdx = idx; }
                }
                if (bestIdx >= 0 && bestScore >= Config.FieldMinSpacing) Add(shore[bestIdx]);
            }

            // 3) inland fields: best-candidate sampling gives an even spread up to the contested middle
            for (int guard = 0; placed.Count < perSide && guard < 4000; guard++)
            {
                float2 best = default; float bestScore = -1f;
                for (int tries = 0; tries < 14; tries++)
                {
                    float2 p = S * rng.NextFloat2(0.06f, 0.94f);
                    if (!InHalfA(p) || !SiteOk(map, p, 3, 2.5f)) continue;
                    if (math.distance(p, P.startA) < 380f) continue;
                    if (SeaDistance(map, p, 220f) < 220f) continue;
                    float score = MinDistance(all, p);
                    if (score > bestScore) { bestScore = score; best = p; }
                }
                if (bestScore >= Config.FieldMinSpacing * 1.3f) Add(best);
            }

            var result = new FieldSite[placed.Count * 2];
            for (int i = 0; i < placed.Count; i++)
            {
                // Snap to the centre of a nav cell so the 3x3 Extractor footprint is centred on the marker.
                float2 p = map.CellCenter(map.CellX(placed[i].x), map.CellZ(placed[i].y));
                float sd = SeaDistance(map, p, Config.FieldCoastMaxDistance + 60f);
                result[i] = new FieldSite { pos = p, coastDistance = sd, isCoast = sd <= Config.FieldCoastMaxDistance };
                result[i + placed.Count] = new FieldSite { pos = S - p, coastDistance = sd, isCoast = sd <= Config.FieldCoastMaxDistance };
            }
            return result;
        }
    }
}
