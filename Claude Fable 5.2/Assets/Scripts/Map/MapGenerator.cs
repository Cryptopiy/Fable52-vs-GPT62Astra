using System.Collections;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace WarStrategy
{
    /// <summary>
    /// Deterministic procedural map pipeline (W-01 .. W-06). Runs as a coroutine-style enumerator so the loading screen
    /// can show progress between the steps; every heavy step is a Burst job.
    /// </summary>
    public sealed class MapGenerator
    {
        public float Progress { get; private set; }
        public string Stage { get; private set; } = "";
        public MapData Result { get; private set; }

        /// <summary>Convenience for tests and headless runs: generate without yielding to a frame loop.</summary>
        public static MapData GenerateNow(Config.MapPreset preset, int seed)
        {
            var g = new MapGenerator();
            IEnumerator e = g.Generate(preset, seed);
            while (e.MoveNext()) { }
            return g.Result;
        }

        void Step(string stage, float progress) { Stage = stage; Progress = progress; }

        public IEnumerator Generate(Config.MapPreset preset, int seed)
        {
            var sw = Stopwatch.StartNew();
            var map = new MapData
            {
                preset = preset, seed = seed, size = preset.size, navRes = preset.navRes,
                cell = preset.size / preset.navRes, invCell = preset.navRes / preset.size, hRes = preset.navRes + 1
            };
            int N = map.navRes, cells = N * N;
            // Scramble the seed so that neighbouring seeds give unrelated maps.
            var rng = new Random(MapMath.Hash((uint)seed) | 1u);

            Step("Shaping terrain", 0.03f);
            yield return null;
            TerrainParams P = MapFeatures.BuildParams(preset, ref rng);
            NativeArray<LakeDef> lakes = MapFeatures.PlaceLakes(preset, P, ref rng, Allocator.Persistent);
            map.starts[0] = P.startA; map.starts[1] = P.startB;
            map.heights = new NativeArray<float>(map.hRes * map.hRes, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            new HeightRowJob { p = P, lakes = lakes, hRes = map.hRes, cell = map.cell, heights = map.heights }
                .Schedule(map.hRes, 4).Complete();
            lakes.Dispose();

            Step("Filling the sea", 0.34f);
            yield return null;
            var shift = new NativeArray<float>(1, Allocator.Persistent);
            new HeightShiftJob { heights = map.heights, targetFraction = Config.WaterFractionTarget, minShift = -2.0f, maxShift = 1.2f, result = shift }.Run();
            shift.Dispose();

            Step("Analysing terrain", 0.46f);
            yield return null;
            map.navGround = new NativeArray<byte>(cells, Allocator.Persistent);
            map.navNaval = new NativeArray<byte>(cells, Allocator.Persistent);
            map.coastDist = new NativeArray<byte>(cells, Allocator.Persistent);
            map.waterComp = new NativeArray<int>(cells, Allocator.Persistent);
            var navalRaw = new NativeArray<byte>(cells, Allocator.Persistent);
            var mask = new NativeArray<byte>(cells, Allocator.Persistent);
            var labels = new NativeArray<int>(cells, Allocator.Persistent);
            var sizes = new NativeList<int>(64, Allocator.Persistent);
            var border = new NativeList<byte>(64, Allocator.Persistent);

            new CellFlagsJob
            {
                heights = map.heights, hRes = map.hRes, navRes = N, cell = map.cell,
                maxSlopeTan = math.tan(math.radians(Config.MaxSlopeDegrees)), wadeDepth = Config.GroundWadeDepth, draft = Config.ShipDraft,
                navGround = map.navGround, navalRaw = navalRaw, waterMask = mask
            }.Schedule(N, 16).Complete();

            // Water bodies: the biggest one touching the border is the sea (id 1), the rest are lakes (id 2..).
            new LabelJob { member = mask, labels = labels, sizes = sizes, border = border, res = N }.Run();
            int seaId = 0, waterCells = 0;
            for (int id = 1; id < sizes.Length; id++)
            {
                waterCells += sizes[id];
                if (border[id] != 0 && (seaId == 0 || sizes[id] > sizes[seaId])) seaId = id;
            }
            int minLakeCells = (int)(8000f / (map.cell * map.cell));
            map.lakeCount = 0;
            for (int id = 1; id < sizes.Length; id++)
                if (id != seaId && border[id] == 0 && sizes[id] >= minLakeCells) map.lakeCount++;
            for (int i = 0; i < cells; i++)
            {
                int id = labels[i];
                map.waterComp[i] = id == 0 ? 0 : (id == seaId ? 1 : (id < seaId ? id + 1 : id));
            }
            map.waterFraction = waterCells / (float)cells;
            map.seaTouchesBorder = seaId != 0;

            Step("Measuring coastline", 0.60f);
            yield return null;
            new GridDistanceJob { comp = map.waterComp, sourceId = 1, dist = map.coastDist, res = N, cap = 90 }.Run();

            Step("Placing resource fields", 0.68f);
            yield return null;
            map.fields = MapFeatures.PlaceFields(map, P, ref rng);

            Step("Growing forests", 0.76f);
            yield return null;
            MapDecor.Place(map, P, ref rng);

            Step("Sealing pockets", 0.90f);
            yield return null;
            // Tiny enclosed ground pockets (between trees / rocks / cliffs) are closed so nothing can be trapped inside.
            new PassableMaskJob { flags = map.navGround, member = mask }.Run();
            new LabelJob { member = mask, labels = labels, sizes = sizes, border = border, res = N }.Run();
            new SealPocketsJob { labels = labels, sizes = sizes, flags = map.navGround, minCells = Config.MinPocketCells }.Run();
            int la = labels[map.CellAt(map.starts[0])], lb = labels[map.CellAt(map.starts[1])];
            map.startsConnected = la != 0 && la == lb;

            // Ships need hull clearance from the coast; small navigable puddles are closed as well.
            new DilateBlockedJob { src = navalRaw, tmp = mask, dst = map.navNaval, res = N, radius = 2 }.Run();
            for (int i = 0; i < cells; i++) mask[i] = (byte)(map.navNaval[i] == 0 ? 1 : 0);
            new LabelJob { member = mask, labels = labels, sizes = sizes, border = border, res = N }.Run();
            for (int i = 0; i < cells; i++)
                if (labels[i] != 0 && sizes[labels[i]] < 160) map.navNaval[i] = 1;

            navalRaw.Dispose(); mask.Dispose(); labels.Dispose(); sizes.Dispose(); border.Dispose();

            for (int k = 0; k < 2; k++)
            {
                map.startCoastDistance[k] = MapFeatures.SeaDistance(map, map.starts[k], 1000f);
                int home = 0;
                for (int i = 0; i < map.fields.Length; i++)
                    if (math.distance(map.fields[i].pos, map.starts[k]) <= Config.HomeFieldMaxDistance) home++;
                map.startHomeFields[k] = home;
            }

            map.generationSeconds = (float)sw.Elapsed.TotalSeconds;
            Result = map;
            Step("Map ready", 1f);
            int coastFields = 0;
            for (int i = 0; i < map.fields.Length; i++) if (map.fields[i].isCoast) coastFields++;
            Log.Info("Map " + preset.name + " seed " + seed + " generated in " + map.generationSeconds.ToString("F2") + " s: water " +
                     (map.waterFraction * 100f).ToString("F1") + " %, lakes " + map.lakeCount + ", sea at border " + map.seaTouchesBorder +
                     ", trees " + map.trees.Length + ", rocks " + map.rocks.Length + ", fields " + map.fields.Length + " (" + coastFields +
                     " on the shore), start-coast " + map.startCoastDistance[0].ToString("F0") + "/" + map.startCoastDistance[1].ToString("F0") +
                     " m, home fields " + map.startHomeFields[0] + "/" + map.startHomeFields[1] + ", starts connected " + map.startsConnected);
        }
    }
}
