using System;
using System.Runtime.CompilerServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>Why a ground nav cell is blocked (0 = passable).</summary>
    public static class NavFlag
    {
        public const byte Water = 1;
        public const byte Slope = 2;
        public const byte Tree = 4;
        public const byte Rock = 8;
        public const byte Building = 16;
        public const byte Sealed = 32;   // tiny enclosed pocket, closed so nothing can be trapped in it
        public const byte Edge = 64;     // outermost ring of the map (W-08)
    }

    public struct DecorInstance
    {
        public float3 pos;
        public float scale;
        public float yaw;
        public int shape;     // 0,1 = tree shapes, 2,3 = rock shapes
    }

    public struct FieldSite
    {
        public float2 pos;
        public float coastDistance;   // metres to the nearest sea water
        public bool isCoast;          // within Config.FieldCoastMaxDistance of the sea
    }

    /// <summary>
    /// Everything the generator produced for one map. Heights live on nav-cell corners; the nav grids are per cell.
    /// Static after generation except the Building bit of navGround.
    /// </summary>
    public sealed class MapData : IDisposable
    {
        public Config.MapPreset preset;
        public int seed;
        public float size;          // metres
        public int navRes;          // cells per side
        public float cell;          // metres per nav cell
        public float invCell;
        public int hRes;            // navRes + 1 height samples per side

        public NativeArray<float> heights;     // hRes * hRes
        public NativeArray<byte> navGround;    // navRes * navRes, NavFlag bits
        public NativeArray<byte> navNaval;     // navRes * navRes, 0 = navigable
        public NativeArray<byte> coastDist;    // navRes * navRes, distance to sea water in cells (255 = far)
        public NativeArray<int> waterComp;     // navRes * navRes, water body id (0 = land, 1 = sea, 2.. = lakes)
        public NativeArray<DecorInstance> trees;
        public NativeArray<DecorInstance> rocks;
        public FieldSite[] fields;
        public float2[] starts = new float2[2];

        // Generation report (self-tests and README use these).
        public float waterFraction;
        public int lakeCount;
        public bool seaTouchesBorder;
        public float generationSeconds;
        public float[] startCoastDistance = new float[2];
        public int[] startHomeFields = new int[2];
        public bool startsConnected;

        public float2 Center { get { return new float2(size * 0.5f, size * 0.5f); } }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public int CellIndex(int cx, int cz) { return cz * navRes + cx; }

        public int CellX(float x) { return math.clamp((int)(x * invCell), 0, navRes - 1); }
        public int CellZ(float z) { return math.clamp((int)(z * invCell), 0, navRes - 1); }
        public int CellAt(float2 p) { return CellZ(p.y) * navRes + CellX(p.x); }
        public float2 CellCenter(int cx, int cz) { return new float2((cx + 0.5f) * cell, (cz + 0.5f) * cell); }
        public float2 CellCenter(int index) { return CellCenter(index % navRes, index / navRes); }

        public bool InMap(float2 p) { return p.x >= 0f && p.y >= 0f && p.x <= size && p.y <= size; }

        public float2 ClampToMap(float2 p, float margin)
        {
            return math.clamp(p, new float2(margin, margin), new float2(size - margin, size - margin));
        }

        /// <summary>Bilinear terrain height (can be below the water level).</summary>
        public float Height(float x, float z) { return MapMath.SampleHeight(heights, hRes, invCell, x, z); }
        public float Height(float2 p) { return MapMath.SampleHeight(heights, hRes, invCell, p.x, p.y); }

        /// <summary>Height a surface object rests on: terrain, or the water surface over water.</summary>
        public float SurfaceHeight(float2 p) { return math.max(Height(p), Config.WaterLevel); }

        public bool GroundPassable(float2 p) { return InMap(p) && navGround[CellAt(p)] == 0; }
        public bool NavalPassable(float2 p) { return InMap(p) && navNaval[CellAt(p)] == 0; }
        public bool IsWater(float2 p) { return Height(p) < Config.WaterLevel; }

        public Vector3 ToWorld(float2 p) { return new Vector3(p.x, Height(p), p.y); }

        public void Dispose()
        {
            if (heights.IsCreated) heights.Dispose();
            if (navGround.IsCreated) navGround.Dispose();
            if (navNaval.IsCreated) navNaval.Dispose();
            if (coastDist.IsCreated) coastDist.Dispose();
            if (waterComp.IsCreated) waterComp.Dispose();
            if (trees.IsCreated) trees.Dispose();
            if (rocks.IsCreated) rocks.Dispose();
        }
    }

    /// <summary>Burst-friendly static helpers shared by jobs and managed code.</summary>
    public static class MapMath
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float SampleHeight(in NativeArray<float> heights, int hRes, float invCell, float x, float z)
        {
            float fx = math.clamp(x * invCell, 0f, hRes - 1.001f);
            float fz = math.clamp(z * invCell, 0f, hRes - 1.001f);
            int ix = (int)fx, iz = (int)fz;
            float tx = fx - ix, tz = fz - iz;
            int i = iz * hRes + ix;
            float h0 = math.lerp(heights[i], heights[i + 1], tx);
            float h1 = math.lerp(heights[i + hRes], heights[i + hRes + 1], tx);
            return math.lerp(h0, h1, tz);
        }

        /// <summary>Deterministic 32-bit integer hash (used for per-index pseudo randomness in jobs).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352du; x ^= x >> 15; x *= 0x846ca68bu; x ^= x >> 16;
            return x;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float Hash01(uint x) { return (Hash(x) & 0xFFFFFF) / 16777216f; }
    }
}
