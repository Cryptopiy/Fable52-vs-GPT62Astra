using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    public struct LakeDef
    {
        public float2 center;
        public float radius;
        public float aspect;   // z radius = radius * aspect
        public float angle;    // radians
        public float depth;    // metres below the water level
    }

    /// <summary>Blittable parameter block of the terrain height function.</summary>
    public struct TerrainParams
    {
        public float size;
        public float2 startA, startB;
        public float2 o1, o2, o3, o4, o5, o6, o7, o8;   // noise offsets derived from the seed
        public float cornerRadius;                      // rounded-rectangle continent
        public float coastBase, coastVar, coastStart;   // sea ring width (metres): mean, noise amplitude, value near the starts
        public float plateauHeight, plateauRadius;      // flat start areas
        public float corridorWidth;                     // mountains fade out inside this distance of the guaranteed land route
        public float2 c0, c1, c2, c3;                   // guaranteed land route A -> B (its mirror image is applied too)
        public float mountainHeight;
    }

    /// <summary>
    /// The terrain is a pure function of (params, position). It is symmetric under a 180 degree rotation about the map
    /// centre: every noise layer is evaluated at p and at (size - p) and summed, so H(p) == H(size - p) exactly.
    /// That makes both start positions provably equivalent (W-06).
    /// </summary>
    public static class TerrainShape
    {
        static float Sym(float2 p, float2 m, float2 offset, float invWavelength)
        {
            // 0.7071 keeps the variance of a single simplex layer.
            return (noise.snoise(p * invWavelength + offset) + noise.snoise(m * invWavelength + offset)) * 0.70710678f;
        }

        static float SegmentDistance(float2 p, float2 a, float2 b)
        {
            float2 ab = b - a;
            float t = math.saturate(math.dot(p - a, ab) / math.max(math.dot(ab, ab), 1e-6f));
            return math.distance(p, a + ab * t);
        }

        public static float CorridorDistance(in TerrainParams P, float2 p)
        {
            float d = SegmentDistance(p, P.c0, P.c1);
            d = math.min(d, SegmentDistance(p, P.c1, P.c2));
            d = math.min(d, SegmentDistance(p, P.c2, P.c3));
            return d;
        }

        /// <summary>Distance to the continent outline before noise (positive inside).</summary>
        public static float ContinentDistance(in TerrainParams P, float2 p)
        {
            float half = P.size * 0.5f;
            float2 q = math.abs(p - half) - (half - P.cornerRadius);
            return P.cornerRadius - (math.length(math.max(q, 0f)) + math.min(math.max(q.x, q.y), 0f));
        }

        public static float Height(in TerrainParams P, in NativeArray<LakeDef> lakes, float2 p)
        {
            float S = P.size;
            float2 m = S - p;

            // --- coast: distance into the continent minus a noisy sea-ring width
            float d = ContinentDistance(P, p);
            float n1 = Sym(p, m, P.o1, 1f / (0.20f * S));
            float n1b = Sym(p, m, P.o2, 1f / (0.065f * S));
            float w = P.coastBase + P.coastVar * (0.75f * n1 + 0.35f * n1b);
            float ds = math.min(math.distance(p, P.startA), math.distance(p, P.startB));
            w = math.lerp(w, P.coastStart, math.smoothstep(0.27f * S, 0.12f * S, ds));
            float e = d - w;                               // metres inland of the coast (negative = sea)

            float h;
            if (e < 0f)
            {
                h = math.max(-55f, e * 0.10f);            // sea bed: 10 % slope down to -55 m
            }
            else
            {
                float baseH = e < 30f ? e * 0.10f : 3f + 14f * (1f - math.exp(-(e - 30f) / 380f));
                float inland = math.smoothstep(20f, 450f, e);
                float n2 = Sym(p, m, P.o3, 1f / 1700f);
                float n3 = Sym(p, m, P.o4, 1f / 560f);
                float n4 = Sym(p, m, P.o5, 1f / 140f);
                h = baseH + inland * (20f * n2 + 8f * n3 + 2.2f * n4 + 4f);
                h = math.max(h, math.min(e * 0.10f, 1.6f));   // no accidental ponds: all water is designed

                // lakes keep mountains away from their shores
                float lakeNear = 10f;
                for (int i = 0; i < lakes.Length; i++)
                    lakeNear = math.min(lakeNear, LakeDistance(lakes[i], p, 0f));

                // mountains: ridged noise inside a low-frequency mask, never on the guaranteed route or at the starts
                float corr = math.min(CorridorDistance(P, p), CorridorDistance(P, m));
                float mask = math.smoothstep(0.02f, 0.48f, Sym(p, m, P.o6, 1f / 2400f))
                             * math.smoothstep(250f, 750f, e)
                             * math.smoothstep(P.corridorWidth * 0.45f, P.corridorWidth, corr)
                             * math.smoothstep(P.plateauRadius * 1.1f, P.plateauRadius * 1.9f, ds)
                             * math.smoothstep(1.4f, 2.3f, lakeNear);
                if (mask > 0f)
                {
                    float ridge = 1f - math.abs(Sym(p, m, P.o7, 1f / 800f));
                    float detail = Sym(p, m, P.o8, 1f / 230f);
                    h += mask * (ridge * ridge * ridge * P.mountainHeight + ridge * 12f + detail * 5f);
                }

                // lakes: elliptical bowls with a noisy outline and a walkable shelf around them
                for (int i = 0; i < lakes.Length; i++)
                {
                    float en = LakeDistance(lakes[i], p, n3);
                    if (en > 2.0f) continue;
                    float shelf = math.smoothstep(1.9f, 1.25f, en);
                    h = math.lerp(h, math.min(h, 2.6f), shelf);
                    h = math.lerp(h, -lakes[i].depth, math.smoothstep(1.22f, 0.80f, en));
                }
            }

            // flat buildable plateau at both starts (overrides sea, lakes and hills)
            h = math.lerp(h, P.plateauHeight, math.smoothstep(P.plateauRadius, P.plateauRadius * 0.55f, ds));
            return h;
        }

        /// <summary>Normalised elliptical distance to a lake (1 = nominal shoreline).</summary>
        static float LakeDistance(in LakeDef L, float2 p, float wobble)
        {
            float2 l = p - L.center;
            math.sincos(L.angle, out float sn, out float cs);
            float2 local = new float2(l.x * cs + l.y * sn, -l.x * sn + l.y * cs);
            float en = math.length(local / new float2(L.radius, L.radius * L.aspect));
            return en * (1f + 0.16f * wobble);
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct HeightRowJob : IJobParallelFor
    {
        public TerrainParams p;
        [ReadOnly] public NativeArray<LakeDef> lakes;
        public int hRes;
        public float cell;
        [NativeDisableParallelForRestriction] public NativeArray<float> heights;

        public void Execute(int z)
        {
            int row = z * hRes;
            for (int x = 0; x < hRes; x++)
                heights[row + x] = TerrainShape.Height(p, lakes, new float2(x * cell, z * cell));
        }
    }

    /// <summary>Histogram of heights around the water level, used to normalise the water fraction (W-02).</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct HeightShiftJob : IJob
    {
        public NativeArray<float> heights;
        public float targetFraction;
        public float minShift, maxShift;
        public NativeArray<float> result;   // [0] = applied shift

        public void Execute()
        {
            // Find delta so that fraction(h < delta) == target, search inside [minShift, maxShift] by bisection.
            float lo = minShift, hi = maxShift;
            for (int it = 0; it < 18; it++)
            {
                float mid = (lo + hi) * 0.5f;
                int below = 0;
                for (int i = 0; i < heights.Length; i++) below += heights[i] < mid ? 1 : 0;
                if (below / (float)heights.Length < targetFraction) lo = mid; else hi = mid;
            }
            float delta = (lo + hi) * 0.5f;
            for (int i = 0; i < heights.Length; i++) heights[i] -= delta;
            result[0] = delta;
        }
    }
}
