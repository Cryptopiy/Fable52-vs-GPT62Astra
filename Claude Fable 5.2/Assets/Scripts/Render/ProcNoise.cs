using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Tileable noise for the procedural textures (V-05, V-06): every function repeats exactly after `period`
    /// cells, so textures built from them tile without a seam. Burst friendly (static, no allocations).
    /// </summary>
    public static class ProcNoise
    {
        static int Mod(int a, int m) { int r = a % m; return r < 0 ? r + m : r; }

        public static float Hash(int x, int y, int seed)
        {
            uint h = (uint)(x * 374761393) ^ (uint)(y * 668265263) ^ (uint)(seed * 1274126177);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777216f;
        }

        /// <summary>Smooth value noise with separate periods along x and y (p is in cells).</summary>
        public static float Value(float2 p, int periodX, int periodY, int seed)
        {
            float2 fl = math.floor(p);
            int ix = (int)fl.x, iy = (int)fl.y;
            float2 f = p - fl;
            f = f * f * (3f - 2f * f);
            int x0 = Mod(ix, periodX), x1 = Mod(ix + 1, periodX), y0 = Mod(iy, periodY), y1 = Mod(iy + 1, periodY);
            return math.lerp(math.lerp(Hash(x0, y0, seed), Hash(x1, y0, seed), f.x), math.lerp(Hash(x0, y1, seed), Hash(x1, y1, seed), f.x), f.y);
        }

        /// <summary>Fractal noise over the unit square: `basePeriod` cells in the first octave, doubling each octave.</summary>
        public static float Fbm(float2 uv, int basePeriod, int octaves, int seed)
        {
            float amp = 0.5f, sum = 0f, norm = 0f;
            int period = basePeriod;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(uv * period, period, period, seed + o * 17);
                norm += amp;
                amp *= 0.5f;
                period *= 2;
            }
            return sum / norm;
        }

        /// <summary>Cellular noise: distance to the nearest (f1) and second nearest (f2) feature point, in cells.</summary>
        public static void Cells(float2 uv, int period, int seed, out float f1, out float f2, out float id)
        {
            float2 p = uv * period;
            float2 fl = math.floor(p);
            int ix = (int)fl.x, iy = (int)fl.y;
            f1 = 9f; f2 = 9f; id = 0f;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int cx = Mod(ix + dx, period), cy = Mod(iy + dy, period);
                    float2 point = new float2(ix + dx + Hash(cx, cy, seed), iy + dy + Hash(cx, cy, seed + 7));
                    float d = math.distance(p, point);
                    if (d < f1) { f2 = f1; f1 = d; id = Hash(cx, cy, seed + 13); }
                    else if (d < f2) f2 = d;
                }
        }

        /// <summary>
        /// Thin strokes in four directions (grass blades, needles). The diagonal families use the lattice
        /// (u + v, u - v), which keeps them tileable.
        /// </summary>
        public static float Strokes(float2 uv, int seed)
        {
            float a = Value(new float2(uv.x * 128f, uv.y * 16f), 128, 16, seed);
            float b = Value(new float2(uv.x * 16f, uv.y * 128f), 16, 128, seed + 3);
            float c = Value(new float2((uv.x + uv.y) * 64f, (uv.x - uv.y) * 8f), 64, 8, seed + 5);
            float d = Value(new float2((uv.x - uv.y) * 64f, (uv.x + uv.y) * 8f), 64, 8, seed + 9);
            return math.max(math.max(a, b), math.max(c, d));
        }
    }
}
