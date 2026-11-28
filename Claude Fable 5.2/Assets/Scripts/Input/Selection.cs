using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// The player's selection and control groups (W-44, W-45). Either any number of own units, or exactly one
    /// building, or one visible foreign entity (info only). Screen-space tests run as Burst jobs over the unit
    /// arrays, so boxing 5 000 units costs well under a millisecond.
    /// </summary>
    public sealed class Selection
    {
        readonly World world;
        public readonly List<int> units = new List<int>(512);
        readonly List<ushort> gens = new List<ushort>(512);
        public readonly int[] countByType = new int[Types.Count];
        public int version;                       // changes whenever the selection changes (UI refresh)
        readonly List<int>[] groups = new List<int>[10];
        readonly List<ushort>[] groupGens = new List<ushort>[10];
        NativeList<int> hits;

        public Selection(World world)
        {
            this.world = world;
            for (int g = 0; g < 10; g++) { groups[g] = new List<int>(); groupGens[g] = new List<ushort>(); }
            hits = new NativeList<int>(1024, Allocator.Persistent);
        }

        public void Dispose() { if (hits.IsCreated) hits.Dispose(); }

        public int Count { get { return units.Count; } }
        public bool IsOwn { get { return units.Count > 0 && world.units.faction[units[0]] == Types.Player; } }
        /// <summary>Own movable units are selected (orders make sense).</summary>
        public bool Commandable { get { return IsOwn && !Types.IsBuilding(world.units.type[units[0]]); } }
        public Building SingleBuilding { get { return units.Count == 1 && Types.IsBuilding(world.units.type[units[0]]) ? world.buildings.Get(units[0]) : null; } }
        public bool OnlyMainRobot { get { return units.Count == 1 && IsOwn && world.units.type[units[0]] == (byte)UnitType.MainRobot; } }
        public bool Contains(int i) { return i >= 0 && world.units.selected[i] != 0; }

        public void Clear()
        {
            UnitStore u = world.units;
            for (int k = 0; k < units.Count; k++) if (units[k] < u.highWater) u.selected[units[k]] = 0;
            units.Clear(); gens.Clear();
            for (int t = 0; t < Types.Count; t++) countByType[t] = 0;
            version++;
        }

        public void Add(int i)
        {
            UnitStore u = world.units;
            if (!u.IsAlive(i) || u.selected[i] != 0) return;
            u.selected[i] = 1;
            units.Add(i); gens.Add(u.gen[i]);
            countByType[u.type[i]]++;
            version++;
        }

        public void Remove(int i)
        {
            int k = units.IndexOf(i);
            if (k < 0) return;
            UnitStore u = world.units;
            u.selected[i] = 0;
            countByType[u.type[i]]--;
            units.RemoveAt(k); gens.RemoveAt(k);
            version++;
        }

        public void Set(int i) { Clear(); Add(i); }

        /// <summary>Drops units that died (or whose slot was reused) since the last frame.</summary>
        public void Validate()
        {
            UnitStore u = world.units;
            bool changed = false;
            for (int k = units.Count - 1; k >= 0; k--)
            {
                int i = units[k];
                if (u.alive[i] != 0 && u.gen[i] == gens[k]) continue;
                // Swap-remove: the order of a selection has no meaning.
                int last = units.Count - 1;
                units[k] = units[last]; gens[k] = gens[last];
                units.RemoveAt(last); gens.RemoveAt(last);
                changed = true;
            }
            if (!changed) return;
            for (int t = 0; t < Types.Count; t++) countByType[t] = 0;
            for (int k = 0; k < units.Count; k++) countByType[u.type[units[k]]]++;
            version++;
        }

        // ------------------------------------------------------------------ control groups (W-45)

        public void AssignGroup(int g)
        {
            groups[g].Clear(); groupGens[g].Clear();
            if (!IsOwn) return;
            groups[g].AddRange(units); groupGens[g].AddRange(gens);
        }

        public bool SelectGroup(int g, out float2 centre)
        {
            UnitStore u = world.units;
            centre = float2.zero;
            Clear();
            for (int k = 0; k < groups[g].Count; k++)
                if (u.IsValid(groups[g][k], groupGens[g][k])) { Add(groups[g][k]); centre += u.pos[groups[g][k]]; }
            if (units.Count == 0) return false;
            centre /= units.Count;
            return true;
        }

        // ------------------------------------------------------------------ screen-space queries

        /// <summary>
        /// Own movable units whose screen position lies inside the rectangle. typeFilter >= 0 keeps one unit type
        /// (double click = "all of this type on screen"); combatOnly keeps armed units without the Main Robot (Ctrl+A).
        /// </summary>
        public void SelectInRect(Camera cam, Vector2 a, Vector2 b, bool additive, int typeFilter, bool combatOnly, bool wholeMap)
        {
            UnitStore u = world.units;
            if (!additive) Clear();
            Matrix4x4 vp = cam.projectionMatrix * cam.worldToCameraMatrix;
            new RectSelectJob
            {
                alive = u.alive, type = u.type, faction = u.faction, pos = u.pos, height = u.height, stats = world.tables.stats,
                count = u.highWater, vp = vp, min = math.min(a, b), max = math.max(a, b), screen = new float2(Screen.width, Screen.height),
                typeFilter = typeFilter, combatOnly = combatOnly, wholeMap = wholeMap, hits = hits
            }.Run();
            for (int k = 0; k < hits.Length; k++) Add(hits[k]);
            if (hits.Length > 0) version++;
        }

        /// <summary>Entity under the cursor that the player can see, or -1. Units win over buildings.</summary>
        public int Pick(Camera cam, Vector2 mouse)
        {
            UnitStore u = world.units;
            var result = new NativeArray<int>(1, Allocator.TempJob);
            Matrix4x4 vp = cam.projectionMatrix * cam.worldToCameraMatrix;
            new PickJob
            {
                alive = u.alive, type = u.type, faction = u.faction, visMask = u.visMask, pos = u.pos, height = u.height, stats = world.tables.stats,
                count = u.highWater, vp = vp, mouse = mouse, screen = new float2(Screen.width, Screen.height),
                pixelScale = Screen.height / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)), camPos = cam.transform.position, result = result
            }.Run();
            int best = result[0];
            result.Dispose();
            return best;
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct RectSelectJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, type, faction;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float> height;
        [ReadOnly] public NativeArray<UnitStats> stats;
        public NativeList<int> hits;
        public float4x4 vp;
        public float2 min, max, screen;
        public int count, typeFilter;
        public bool combatOnly, wholeMap;

        public void Execute()
        {
            hits.Clear();
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0 || faction[i] != Types.Player) continue;
                int t = type[i];
                UnitStats S = stats[t];
                if (S.isBuilding != 0) continue;
                if (typeFilter >= 0 && t != typeFilter) continue;
                if (combatOnly && (t == (int)UnitType.MainRobot || S.a.enabled == 0)) continue;
                if (!wholeMap)
                {
                    float4 c = math.mul(vp, new float4(pos[i].x, height[i] + S.radius * 0.4f, pos[i].y, 1f));
                    if (c.w <= 0.01f) continue;
                    float2 s = (c.xy / c.w * 0.5f + 0.5f) * screen;
                    if (s.x < min.x || s.y < min.y || s.x > max.x || s.y > max.y) continue;
                }
                hits.Add(i);
            }
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    public struct PickJob : IJob
    {
        [ReadOnly] public NativeArray<byte> alive, type, faction, visMask;
        [ReadOnly] public NativeArray<float2> pos;
        [ReadOnly] public NativeArray<float> height;
        [ReadOnly] public NativeArray<UnitStats> stats;
        public NativeArray<int> result;
        public float4x4 vp;
        public float2 mouse, screen;
        public float3 camPos;
        public float pixelScale;
        public int count;

        public void Execute()
        {
            int best = -1; float bestScore = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                if (alive[i] == 0) continue;
                // W-16: hidden enemies cannot be clicked.
                if (faction[i] != Types.Player && (visMask[i] & 1) == 0) continue;
                UnitStats S = stats[type[i]];
                float3 centre = new float3(pos[i].x, height[i] + S.radius * 0.4f, pos[i].y);
                float4 c = math.mul(vp, new float4(centre, 1f));
                if (c.w <= 0.01f) continue;
                float2 s = (c.xy / c.w * 0.5f + 0.5f) * screen;
                float radiusPx = math.max(S.radius * pixelScale / math.max(math.distance(centre, camPos), 0.1f), 11f);
                float d = math.distance(s, mouse);
                if (d > radiusPx) continue;
                // Relative distance to the centre; buildings lose against units standing in front of them.
                float score = d / radiusPx + (S.isBuilding != 0 ? 1f : 0f);
                if (score < bestScore) { bestScore = score; best = i; }
            }
            result[0] = best;
        }
    }
}
