using Unity.Mathematics;

namespace WarStrategy
{
    public partial struct ThinkJob
    {
        /// <summary>
        /// A unit may be shot by weapon w of faction f if it is alive, an enemy, visible to f (fog of war, W-16 / W-29)
        /// and of a target class the weapon is allowed to hit (W-20).
        /// </summary>
        bool TargetOk(int t, ushort generation, in WeaponStats w, int f)
        {
            if (t < 0 || w.enabled == 0) return false;
            if (alive[t] == 0 || gen[t] != generation || faction[t] == f) return false;
            if ((visMask[t] & (1 << f)) == 0) return false;
            return (w.targets & (1 << stats[type[t]].targetClass)) != 0;
        }

        /// <summary>Distance to the edge of the target (buildings and ships are big).</summary>
        float TargetDistance(float2 p, int t)
        {
            return math.max(0f, math.distance(p, pos[t]) - stats[type[t]].radius);
        }

        /// <summary>
        /// Best target for weapon w within `range` according to W-29:
        ///   1. enemies that can attack me   (+1000)
        ///   2. enemies I have a damage bonus against   (+500)
        ///   3. closer enemies   (up to -200 across the range)
        ///   4. lower HP   (up to -10, only decides between equally distant targets)
        /// Anti-air weapons add the aircraft priority (Bomber > Fighter > Air Recon); splash artillery ranks by the
        /// number of enemies inside its splash radius first. The search walks the enemy target grid ring by ring from
        /// the unit outwards and stops after a bounded number of candidates, so cost stays flat in huge battles.
        /// </summary>
        int Acquire(int self, float2 p, in UnitStats S, in WeaponStats w, float range, int f)
        {
            if (range <= 0f || w.enabled == 0) return -1;
            int enemy = 1 - f;
            int gridBase = enemy * tgtStride, itemBase = enemy * capacity;
            float reach = range + 20f;                                  // biggest target radius
            int cx = math.clamp((int)(p.x * tgtInv), 0, tgtRes - 1), cz = math.clamp((int)(p.y * tgtInv), 0, tgtRes - 1);
            int rings = (int)math.ceil(reach * tgtInv);
            bool antiAir = w.targets == (byte)TargetMask.Air;
            bool cluster = w.kind == (byte)ShotKind.Arc && w.splash > 0f;
            int myClassBit = 1 << S.targetClass;
            float invRange = 1f / range;

            int best = -1; float bestScore = float.MinValue; int examined = 0;
            for (int ring = 0; ring <= rings; ring++)
            {
                // Enough candidates from nearer rings: farther rings could only win on rules 1-2, which the cap accepts.
                if (examined >= Config.AcquireMaxCandidates) break;
                int z0 = cz - ring, z1 = cz + ring, x0 = cx - ring, x1 = cx + ring;
                for (int z = z0; z <= z1; z++)
                {
                    if (z < 0 || z >= tgtRes) continue;
                    bool edgeRow = z == z0 || z == z1;
                    int stepX = edgeRow ? 1 : math.max(1, x1 - x0);     // inner rows: only the two end cells
                    for (int x = x0; x <= x1; x += stepX)
                    {
                        if (x < 0 || x >= tgtRes) continue;
                        int c = gridBase + z * tgtRes + x;
                        int end = tgtStart[c + 1];
                        for (int k = tgtStart[c]; k < end; k++)
                        {
                            int t = tgtItems[itemBase + k];
                            if ((visMask[t] & (1 << f)) == 0) continue;
                            UnitStats T = stats[type[t]];
                            if ((w.targets & (1 << T.targetClass)) == 0) continue;
                            float d = math.max(0f, math.distance(p, pos[t]) - T.radius);
                            if (d > range || d < w.minRange) continue;
                            examined++;
                            float score = -200f * d * invRange - 10f * (hp[t] / T.hp);
                            if ((T.attackMask & myClassBit) != 0) score += 1000f;
                            if (dmgTable[w.damageType * Config.ArmorTypeCount + T.armor] >= Config.CounterBonusThreshold) score += 500f;
                            if (antiAir) score += 300f * T.airPriority;
                            if (cluster) score += 2000f * EnemiesNear(pos[t], w.splash, enemy);
                            if (score > bestScore) { bestScore = score; best = t; }
                        }
                    }
                }
            }
            return best;
        }

        /// <summary>Number of surface units of one faction within `radius` of a point (collision grid lookup).</summary>
        int EnemiesNear(float2 c, float radius, int fac)
        {
            int cx = (int)(c.x * colInv), cz = (int)(c.y * colInv);
            int r = (int)math.ceil(radius * colInv);
            float r2 = radius * radius;
            int n = 0;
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
                        if (faction[j] == fac && math.distancesq(pos[j], c) <= r2) n++;
                    }
                }
            }
            return n;
        }
    }
}
