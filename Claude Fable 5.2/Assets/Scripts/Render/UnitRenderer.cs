using System;
using System.Collections.Generic;
using System.Diagnostics;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>What the player remembers of enemy buildings standing in explored but currently hidden terrain (W-16).</summary>
    public sealed class PlayerKnowledge
    {
        public struct Ghost { public int unit; public ushort gen; public byte type; public float2 pos; public float height, progress; }
        public readonly Dictionary<int, Ghost> ghosts = new Dictionary<int, Ghost>();
        readonly List<int> remove = new List<int>();

        public void Update(World w)
        {
            UnitStore u = w.units;
            List<Building> list = w.buildings.list;
            for (int i = 0; i < list.Count; i++)
            {
                Building b = list[i];
                if (b.faction == Types.Player || (u.visMask[b.unit] & 1) == 0) continue;
                ghosts[b.unit] = new Ghost { unit = b.unit, gen = b.gen, type = (byte)b.type, pos = b.centre, height = u.height[b.unit], progress = b.complete ? 1f : b.progress };
            }
            // A remembered building disappears only when the player looks at the place again and it is gone.
            remove.Clear();
            foreach (var kv in ghosts)
            {
                Ghost g = kv.Value;
                bool alive = u.IsValid(g.unit, g.gen) && u.faction[g.unit] != Types.Player;
                if (!alive && w.fog.IsVisible(Types.Player, g.pos)) remove.Add(kv.Key);
            }
            for (int i = 0; i < remove.Count; i++) ghosts.Remove(remove[i]);
        }

        /// <summary>Remembered building under a point, for clicks on ghosts (-1 if none).</summary>
        public bool GhostAt(float2 p, out Ghost ghost)
        {
            foreach (var kv in ghosts)
            {
                ghost = kv.Value;
                if (math.distance(ghost.pos, p) <= Config.Units[ghost.type].radius) return true;
            }
            ghost = default;
            return false;
        }
    }

    /// <summary>
    /// Draws every unit, building, wreck and marker with GPU instancing: one GraphicsBuffer upload per frame and one
    /// Graphics.RenderMeshPrimitives call per (type, LOD) group, about 40 draw calls for any number of units (W-82).
    /// Buildings under construction get their scaffolding, wrecks are charred and sink into the ground (V-10, V-13).
    /// </summary>
    public sealed class UnitRenderer : IDisposable
    {
        const int Buckets = Types.Count * 2;
        const int Extras = 64;
        readonly World world;
        NativeArray<UnitInstance> instances;
        NativeArray<int> bucketStart, bucketCount, outCounts;
        NativeArray<byte> bucketOf, working;
        NativeArray<float4> planes, anim;
        NativeArray<float2> lastPos;
        readonly FrameBuffer frameBuffer;
        GraphicsBuffer buffer;                       // this frame's instance buffer (the FrameBuffer may replace it when it grows)
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[Buckets + Extras];
        static readonly int IdModelHeight = Shader.PropertyToID("_ModelHeight");
        readonly Plane[] frustum = new Plane[6];
        readonly int capacity;
        int blockCursor;
        public float prepMs;
        public float clock;                          // animation time of this frame (set by the view)
        public int drawnInstances, iconCount, drawCalls, detailInstances;

        /// <summary>Optional building preview (placement ghost, W-37): type, position, valid.</summary>
        public bool previewActive, previewValid;
        public UnitType previewType;
        public float3 previewPos;

        public UnitRenderer(World world)
        {
            this.world = world;
            capacity = world.units.capacity + 1024;
            instances = new NativeArray<UnitInstance>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            bucketStart = new NativeArray<int>(Buckets, Allocator.Persistent);
            bucketCount = new NativeArray<int>(Buckets, Allocator.Persistent);
            outCounts = new NativeArray<int>(8, Allocator.Persistent);
            bucketOf = new NativeArray<byte>(world.units.capacity, Allocator.Persistent);
            planes = new NativeArray<float4>(6, Allocator.Persistent);
            working = new NativeArray<byte>(world.units.capacity, Allocator.Persistent);
            anim = new NativeArray<float4>(world.units.capacity, Allocator.Persistent);
            lastPos = new NativeArray<float2>(world.units.capacity, Allocator.Persistent);
            frameBuffer = new FrameBuffer(capacity, UnitInstance.Stride);
            for (int i = 0; i < blocks.Length; i++) blocks[i] = new MaterialPropertyBlock();
        }

        void Submit(Mesh mesh, Material material, int start, int count, bool shadows, float modelHeight = 12f)
        {
            if (count <= 0 || blockCursor >= blocks.Length) return;
            MaterialPropertyBlock b = blocks[blockCursor++];
            b.SetBuffer(RenderAssets.IdInstances, buffer);
            b.SetInt(RenderAssets.IdInstanceBase, start);
            b.SetFloat(IdModelHeight, modelHeight);
            var rp = new RenderParams(material)
            {
                worldBounds = RenderAssets.Everywhere, matProps = b, receiveShadows = true,
                shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off
            };
            Graphics.RenderMeshPrimitives(rp, mesh, 0, count);
            drawCalls++;
            RenderStats.submitted++;
        }

        /// <summary>
        /// The culling / level-of-detail pass alone (also used by the self-tests, which have no window): fills the
        /// instance array and the sprite batches and returns the number of unit and building instances.
        /// </summary>
        public int Prepare(Camera cam, bool uiVisible, float dt, SpriteBatch ground, SpriteBatch overlay, out float camHeight)
        {
            UnitStore u = world.units;
            MapData map = world.map;
            GeometryUtility.CalculateFrustumPlanes(cam, frustum);
            for (int p = 0; p < 6; p++) planes[p] = new float4(frustum[p].normal.x, frustum[p].normal.y, frustum[p].normal.z, frustum[p].distance);
            Transform ct = cam.transform;
            camHeight = ct.position.y - math.max(map.Height(new float2(ct.position.x, ct.position.z)), 0f);
            float uiScale = cam.pixelHeight / 1080f;       // the camera may render into a texture of another size (screenshot mode)
            Config.GraphicsPreset q = Quality.Current;

            // which buildings are at work right now (fans turn, lamps blink, the crane travels): V-10
            List<Building> all = world.buildings.list;
            for (int k = 0; k < all.Count; k++)
            {
                Building bd = all[k];
                working[bd.unit] = (byte)(bd.complete && (bd.type == UnitType.Extractor || (bd.queue.Count > 0 && !bd.waitingResources && !bd.waitingCap)) ? 1 : 0);
            }

            new UnitRenderJob
            {
                stats = world.tables.stats, alive = u.alive, type = u.type, faction = u.faction, visMask = u.visMask, flags = u.flags, selected = u.selected,
                pos = u.pos, prevPos = u.prevPos, yaw = u.yaw, prevYaw = u.prevYaw, height = u.height, prevHeight = u.prevHeight, hp = u.hp, aux = u.airTimer,
                heights = map.heights, lastHitTick = u.lastHitTick, planes = planes, shot = u.shot, working = working, target = u.target, targetB = u.targetB,
                instances = instances, bucketStart = bucketStart, bucketCount = bucketCount, bucketOf = bucketOf, anim = anim, lastPos = lastPos, dt = dt,
                ground = ground.data, overlay = overlay.data, outCounts = outCounts,
                count = u.highWater, tick = world.tick, hRes = map.hRes, groundCount = ground.count, overlayCount = overlay.count,
                alpha = world.Interpolation, pixelScale = cam.pixelHeight / (2f * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad)),
                iconPixels = Config.IconPixelThreshold * uiScale, detailPixels = q.unitDetailPixels * uiScale, buildingDetailPixels = q.unitDetailPixels * 2.6f * uiScale,
                iconScale = math.max(uiScale, 0.75f),
                invCell = map.invCell, time = clock, camPos = ct.position, camRight = ct.right, camUp = ct.up,
                colPlayer = RenderAssets.Pack(Config.PlayerColor, 1f), colEnemy = RenderAssets.Pack(Config.EnemyColor, 1f),
                spritePlayer = new float4(Config.PlayerColor.r, Config.PlayerColor.g, Config.PlayerColor.b, 1f),
                spriteEnemy = new float4(Config.EnemyColor.r, Config.EnemyColor.g, Config.EnemyColor.b, 1f),
                showBars = uiVisible && camHeight < Config.HealthBarMaxCameraHeight, showRings = uiVisible
            }.Run();
            ground.count = outCounts[1];
            overlay.count = outCounts[2];
            iconCount = outCounts[3];
            return outCounts[0];
        }

        /// <summary>How many visible units and buildings got the detailed model, the simple one, or only an icon (after Prepare).</summary>
        public void CountLods(out int detail, out int simple, out int icons)
        {
            detail = 0; simple = 0;
            for (int b = 0; b < Buckets; b++) { if (b % 2 == 0) detail += bucketCount[b]; else simple += bucketCount[b]; }
            icons = iconCount;
        }

        public void Draw(Camera cam, bool shadows, bool uiVisible, float dt, EffectsSystem fx, PlayerKnowledge knowledge, SpriteBatch ground, SpriteBatch overlay)
        {
            long t0 = Stopwatch.GetTimestamp();
            float camHeight;
            int total = Prepare(cam, uiVisible, dt, ground, overlay, out camHeight);
            UnitStore u = world.units;
            MapData map = world.map;
            List<Building> all = world.buildings.list;

            blockCursor = 0;
            drawCalls = 0;
            detailInstances = 0;
            int cursor = total;
            bool closeView = camHeight < Config.WreckDetailCameraHeight;      // charred wrecks keep their full model when seen from close

            // ---- extras appended on the main thread (small counts): wrecks, remembered buildings, field markers, preview
            List<Wreck> wrecks = fx.wrecks;
            int[] typeFirst = wreckTypeStart;
            for (int t = 0; t < Types.Count; t++)
            {
                typeFirst[t] = cursor;
                for (int k = 0; k < wrecks.Count && cursor < capacity; k++)
                {
                    Wreck w = wrecks[k];
                    if (w.type != t) continue;
                    bool building = Types.IsBuilding(t);
                    float fade = math.saturate(w.age / math.max(w.life, 0.1f));
                    // charred, and in the last third of its time the wreck sinks into the ground
                    float sink = math.smoothstep(0.66f, 1f, fade) * (building ? WorldMeshes.buildingHeight[t - Types.FirstBuilding] : Config.Units[t].radius * 1.2f);
                    float3 wp = w.pos;
                    if (!w.falling) wp.y -= sink;
                    instances[cursor++] = new UnitInstance
                    {
                        pos = wp, yaw = w.yaw, pitch = w.pitch, roll = building ? 2f : w.roll, scale = 1f,
                        color = RenderAssets.Pack(Config.FactionColor(w.faction), w.falling ? 0.9f : 0.75f), damage = w.falling ? 0.75f : 1f, turret = w.turret
                    };
                }
            }
            typeFirst[Types.Count] = cursor;

            int[] ghostFirst = ghostTypeStart;
            for (int t = 0; t < Types.BuildingCount; t++)
            {
                ghostFirst[t] = cursor;
                foreach (var kv in knowledge.ghosts)
                {
                    PlayerKnowledge.Ghost g = kv.Value;
                    if (g.type != Types.FirstBuilding + t || cursor >= capacity) continue;
                    if (u.IsValid(g.unit, g.gen) && (u.visMask[g.unit] & 1) != 0) continue;      // visible right now: drawn as a normal unit
                    instances[cursor++] = new UnitInstance { pos = new float3(g.pos.x, g.height, g.pos.y), yaw = 0f, roll = g.progress >= 1f ? 2f : g.progress, scale = 1f, color = RenderAssets.Pack(Config.EnemyColor, 1f) };
                }
            }
            ghostFirst[Types.BuildingCount] = cursor;

            int fieldStart = cursor;
            FieldSystem.Field[] fields = world.fields.all;
            for (int i = 0; i < fields.Length && cursor < capacity; i++)
            {
                if (!fields[i].discovered[Types.Player] && !world.fog.revealPlayer) continue;     // W-05: visible after being discovered
                float2 fp = fields[i].pos;
                instances[cursor++] = new UnitInstance { pos = new float3(fp.x, map.Height(fp), fp.y), yaw = i * 0.7f, scale = 1f, color = RenderAssets.Pack(new Color(0.5f, 0.5f, 0.5f), 1f) };
            }
            int fieldCount = cursor - fieldStart;

            // scaffolding around the building sites the player can see
            int[] scaffoldFirst = scaffoldTypeStart;
            for (int t = 0; t < Types.BuildingCount; t++)
            {
                scaffoldFirst[t] = cursor;
                for (int k = 0; k < all.Count && cursor < capacity; k++)
                {
                    Building bd = all[k];
                    if (bd.complete || (int)bd.type != Types.FirstBuilding + t) continue;
                    if (bd.faction != Types.Player && (u.visMask[bd.unit] & 1) == 0) continue;
                    instances[cursor++] = new UnitInstance { pos = new float3(bd.centre.x, u.height[bd.unit], bd.centre.y), scale = 1f, color = RenderAssets.Pack(Config.FactionColor(bd.faction), 1f) };
                }
            }
            scaffoldFirst[Types.BuildingCount] = cursor;

            int previewStart = cursor;
            if (previewActive && cursor < capacity)
                instances[cursor++] = new UnitInstance { pos = previewPos, yaw = 0f, roll = 0f, scale = 1f, color = RenderAssets.Pack(previewValid ? new Color(0.2f, 1f, 0.3f) : new Color(1f, 0.15f, 0.1f), 1.6f) };

            buffer = frameBuffer.Upload(instances, cursor);
            drawnInstances = cursor;

            for (int b = 0; b < Buckets; b++)
            {
                int n = bucketCount[b];
                if (n == 0) continue;
                int t = b / 2, lod = b % 2;
                if (Types.IsBuilding(t))
                {
                    int bi = t - Types.FirstBuilding;
                    Submit(lod == 0 ? WorldMeshes.buildings[bi] : WorldMeshes.buildingsFar[bi], RenderAssets.buildings, bucketStart[b], n, shadows, WorldMeshes.buildingHeight[bi]);
                }
                else Submit(lod == 0 ? UnitMeshes.detail[t] : UnitMeshes.simple[t], RenderAssets.units, bucketStart[b], n, shadows);
                if (lod == 0) detailInstances += n;
            }
            for (int t = 0; t < Types.Count; t++)
            {
                int n = typeFirst[t + 1] - typeFirst[t];
                if (n == 0) continue;
                if (Types.IsBuilding(t)) Submit(closeView ? WorldMeshes.buildings[t - Types.FirstBuilding] : WorldMeshes.buildingsFar[t - Types.FirstBuilding], RenderAssets.buildings, typeFirst[t], n, false, 100f);
                else Submit(closeView ? UnitMeshes.detail[t] : UnitMeshes.simple[t], RenderAssets.units, typeFirst[t], n, shadows);
            }
            for (int t = 0; t < Types.BuildingCount; t++)
            {
                Submit(WorldMeshes.buildings[t], RenderAssets.ghosts, ghostFirst[t], ghostFirst[t + 1] - ghostFirst[t], false, WorldMeshes.buildingHeight[t]);
                Submit(WorldMeshes.scaffolds[t], RenderAssets.units, scaffoldFirst[t], scaffoldFirst[t + 1] - scaffoldFirst[t], shadows);
            }
            Submit(WorldMeshes.fieldMarker, RenderAssets.props, fieldStart, fieldCount, shadows);
            if (previewActive)
            {
                int bi = (int)previewType - Types.FirstBuilding;
                Submit(WorldMeshes.buildings[bi], RenderAssets.buildings, previewStart, 1, false, WorldMeshes.buildingHeight[bi]);
            }

            prepMs = (float)((Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency);
        }

        readonly int[] wreckTypeStart = new int[Types.Count + 1];
        readonly int[] ghostTypeStart = new int[Types.BuildingCount + 1];
        readonly int[] scaffoldTypeStart = new int[Types.BuildingCount + 1];

        public void Dispose()
        {
            instances.Dispose(); bucketStart.Dispose(); bucketCount.Dispose(); outCounts.Dispose(); bucketOf.Dispose(); planes.Dispose();
            working.Dispose(); anim.Dispose(); lastPos.Dispose();
            frameBuffer.Dispose();
        }
    }
}
