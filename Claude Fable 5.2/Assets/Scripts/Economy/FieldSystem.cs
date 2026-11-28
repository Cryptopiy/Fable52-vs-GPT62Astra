using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Resource fields and their capture (W-40). A surface unit of one faction standing within CaptureRadius for
    /// CaptureTime seconds captures a neutral or enemy field; units of both factions nearby stall the progress.
    /// An Extractor standing on a re-captured field changes owner together with the field (documented choice).
    /// </summary>
    public sealed class FieldSystem
    {
        public sealed class Field
        {
            public float2 pos;
            public bool isCoast;
            public int owner = -1;          // -1 = neutral
            public int capturer = -1;       // faction currently making progress
            public float progress;          // seconds accumulated by the capturer
            public bool contested;
            public int extractor = -1;      // entity index of the Extractor on this field
            public ushort extractorGen;
            // Fog-of-war memory per faction: what each side believes about this field (W-16, W-19).
            public readonly bool[] discovered = new bool[Types.FactionCount];
            public readonly int[] knownOwner = { -1, -1 };
            public readonly bool[] knownExtractor = new bool[Types.FactionCount];
            public readonly int[] present = new int[Types.FactionCount];   // capturing units of each faction right now
        }

        readonly World world;
        public readonly Field[] all;

        public FieldSystem(World world)
        {
            this.world = world;
            FieldSite[] sites = world.map.fields;
            all = new Field[sites.Length];
            for (int i = 0; i < sites.Length; i++) all[i] = new Field { pos = sites[i].pos, isCoast = sites[i].isCoast };
        }

        public int OwnedBy(int faction)
        {
            int n = 0;
            for (int i = 0; i < all.Length; i++) if (all[i].owner == faction) n++;
            return n;
        }

        /// <summary>Index of the field whose marker covers p, or -1.</summary>
        public int FieldAt(float2 p, float radius)
        {
            for (int i = 0; i < all.Length; i++)
                if (math.distancesq(all[i].pos, p) <= radius * radius) return i;
            return -1;
        }

        public bool HasLiveExtractor(Field f)
        {
            return f.extractor >= 0 && world.units.IsValid(f.extractor, f.extractorGen);
        }

        /// <summary>Counts the capturing units of both factions around a field through the target grids.</summary>
        void CountPresence(Field f)
        {
            UnitStore u = world.units;
            SpatialGrids g = world.grids;
            float r = Config.CaptureRadius;
            int x0 = math.clamp((int)((f.pos.x - r) * g.tgtInv), 0, g.tgtRes - 1), x1 = math.clamp((int)((f.pos.x + r) * g.tgtInv), 0, g.tgtRes - 1);
            int z0 = math.clamp((int)((f.pos.y - r) * g.tgtInv), 0, g.tgtRes - 1), z1 = math.clamp((int)((f.pos.y + r) * g.tgtInv), 0, g.tgtRes - 1);
            for (int fac = 0; fac < Types.FactionCount; fac++)
            {
                int n = 0;
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int c = fac * g.tgtStride + z * g.tgtRes + x;
                        int end = g.tgtStart[c + 1];
                        for (int k = g.tgtStart[c]; k < end; k++)
                        {
                            int i = g.tgtItems[fac * g.capacity + k];
                            if (u.alive[i] == 0) continue;
                            UnitDef d = Config.Units[u.type[i]];
                            // Only surface units "stand" on a field: no buildings, no aircraft.
                            if (d.move == MoveClass.Static || d.move == MoveClass.Air) continue;
                            if (math.distancesq(u.pos[i], f.pos) <= r * r) n++;
                        }
                    }
                f.present[fac] = n;
            }
        }

        public void Tick()
        {
            // The grids are rebuilt every tick but presence changes slowly: evaluating at 10 Hz is exact enough.
            if (world.tick % 2 != 0) return;
            float dt = Config.SimDt * 2f;
            for (int i = 0; i < all.Length; i++)
            {
                Field f = all[i];
                CountPresence(f);
                int a = f.present[0], b = f.present[1];
                f.contested = a > 0 && b > 0;
                int claimant = (a > 0 && b == 0) ? 0 : ((b > 0 && a == 0) ? 1 : -1);

                if (f.contested)
                {
                    // Both factions present: progress stalls (neither grows nor resets).
                }
                else if (claimant >= 0 && claimant != f.owner)
                {
                    if (f.capturer != claimant) { f.capturer = claimant; f.progress = 0f; }
                    f.progress += dt;
                    if (f.progress >= Config.CaptureTime) Capture(f, claimant);
                }
                else
                {
                    // Nobody is capturing (empty, or only the owner is here): pending progress is lost.
                    f.capturer = -1;
                    f.progress = 0f;
                }

                for (int fac = 0; fac < Types.FactionCount; fac++)
                {
                    if (world.fog.IsExplored(fac, f.pos)) f.discovered[fac] = true;
                    if (world.fog.IsVisible(fac, f.pos))
                    {
                        f.knownOwner[fac] = f.owner;
                        f.knownExtractor[fac] = HasLiveExtractor(f);
                    }
                }
            }
        }

        void Capture(Field f, int faction)
        {
            int previous = f.owner;
            f.owner = faction;
            f.capturer = -1;
            f.progress = 0f;
            if (HasLiveExtractor(f))
            {
                // The Extractor goes to the new owner of the field.
                world.buildings.Transfer(f.extractor, faction);
            }
            Log.Info("Field at (" + f.pos.x.ToString("F0") + ", " + f.pos.y.ToString("F0") + ") captured by " +
                     (faction == Types.Player ? "Player" : "Enemy") + (previous >= 0 ? " (re-captured)" : ""));
        }
    }
}
