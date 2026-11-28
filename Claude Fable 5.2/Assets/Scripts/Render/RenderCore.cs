using System;
using System.Runtime.InteropServices;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>
    /// Instanced draws the game itself submitted this frame (one Graphics.RenderMeshPrimitives call = one draw per
    /// render pass). Shown in the F1 overlay next to the engine's own draw-call counter (W-82).
    /// </summary>
    /// <summary>
    /// GPU buffer for data that is rewritten every frame. It is only as big as its content needs (it grows in
    /// powers of two and shrinks again after a while): the graphics driver copies a buffer whole on every partial
    /// update, and with big, mostly empty buffers at many hundred frames per second (benchmark, VSync off) those
    /// copies piled up to gigabytes of VRAM.
    /// </summary>
    public sealed class FrameBuffer : IDisposable
    {
        const int MinCount = 1024, ShrinkAfterFrames = 600;
        readonly int stride, maxCount;
        GraphicsBuffer buffer;
        int roomyFrames;

        public FrameBuffer(int maxCount, int stride) { this.maxCount = maxCount; this.stride = stride; }

        /// <summary>Uploads the first `count` elements and returns the buffer to bind for this frame's draws.</summary>
        public GraphicsBuffer Upload<T>(NativeArray<T> source, int count) where T : struct
        {
            int have = buffer != null ? buffer.count : 0;
            roomyFrames = count * 4 < have ? roomyFrames + 1 : 0;
            if (count > have || have == 0 || roomyFrames > ShrinkAfterFrames)
            {
                int size = MinCount;
                while (size < count) size *= 2;
                size = math.max(count, math.min(size, maxCount));
                if (buffer != null) buffer.Dispose();
                buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, size, stride);
                roomyFrames = 0;
            }
            if (count > 0) buffer.SetData(source, 0, 0, count);
            return buffer;
        }

        public void Dispose()
        {
            if (buffer != null) { buffer.Dispose(); buffer = null; }
        }
    }

    public static class RenderStats
    {
        public static int submitted, lastFrame;
        public static void BeginFrame() { lastFrame = submitted; submitted = 0; }
    }

    /// <summary>Per-instance data of the WarStrategy/Instanced shader (52 bytes, must match the HLSL struct).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct UnitInstance
    {
        public const int Stride = 52;
        public float3 pos;
        public float yaw, pitch, roll, scale;
        public uint color;       // RGB = team colour (a tint for trees and rocks), A = brightness (128 = normal)
        public float turret;     // turret yaw relative to the hull (radians); buildings: seconds of work so far
        public float move;       // 0..1: walking (legs swing); trees and rocks: a random number
        public float recoil;     // 0..1 right after a shot; buildings: 1 while producing
        public float damage;     // 0 = intact .. 1 = almost destroyed (soot spreads over the model)
        public float travel;     // metres driven so far (wheels, tracks, legs)
    }

    /// <summary>Per-instance data of the WarStrategy/Sprite shader (64 bytes, must match the HLSL struct).</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct SpriteInstance
    {
        public float3 pos;
        public float sx;
        public float3 b;
        public float sy;
        public float4 color;
        public float4 misc;      // x = shape, y = shape parameter, z = mode, w = rotation
    }

    public static class SpriteShape
    {
        public const float Glow = 0, Disc = 1, Ring = 2, Arc = 3, Bar = 4, Beam = 5, Smoke = 6;
        public const float IconSquare = 7, IconTriangle = 8, IconDiamond = 9, IconShip = 10, IconCross = 11, IconBuilding = 12, IconDot = 13, Rect = 14;
        public const float SoftRect = 15, SelectRing = 16, SelectBox = 17, Scorch = 18, Wake = 19, Spark = 20, Fire = 21, Shock = 22, Chevron = 23, Flag = 24, Dust = 25, Dash = 26;
    }

    public static class SpriteMode
    {
        public const float World = 0, Pixel = 1, Ground = 2, Beam = 3, Line = 4;
    }

    /// <summary>Shaders and materials, loaded from Resources so they are always part of the build.</summary>
    public static class RenderAssets
    {
        public static Material terrain, water, sky, units, buildings, ghosts, decor, props;
        public static Material spriteGround, spriteSmoke, spriteAdd, spriteOverlay;
        public static readonly int IdInstances = Shader.PropertyToID("_Instances");
        public static readonly int IdInstanceBase = Shader.PropertyToID("_InstanceBase");
        public static readonly int IdVisible = Shader.PropertyToID("_Visible");
        public static readonly int IdSprites = Shader.PropertyToID("_Sprites");
        public static readonly int IdSpriteBase = Shader.PropertyToID("_SpriteBase");
        public static readonly Bounds Everywhere = new Bounds(new Vector3(5000f, 0f, 5000f), new Vector3(60000f, 20000f, 60000f));
        static bool loaded;

        static Material Make(string shaderName)
        {
            Shader s = Resources.Load<Shader>("Shaders/" + shaderName);
            if (s == null) throw new InvalidOperationException("Shader missing: " + shaderName);
            return new Material(s) { hideFlags = HideFlags.HideAndDontSave };
        }

        static Material Sprite(BlendMode dst, CompareFunction ztest, float offset, int queue, bool lit = false, bool fogHide = false)
        {
            Material m = Make("WSSprite");
            m.SetFloat("_Lit", lit ? 1f : 0f);
            m.SetFloat("_FogHide", fogHide ? 1f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)dst);
            m.SetFloat("_ZTest", (float)ztest);
            m.SetFloat("_Offset", offset);
            m.renderQueue = queue;
            return m;
        }

        public static void Load()
        {
            if (loaded) return;
            loaded = true;
            terrain = Make("WSTerrain");
            water = Make("WSWater");
            sky = Make("WSSky");
            units = Make("WSInstanced");
            buildings = Make("WSInstanced");
            buildings.SetFloat("_RollIsProgress", 1f);
            ghosts = Make("WSInstanced");                 // remembered enemy buildings and field markers: darkened by the fog
            ghosts.SetFloat("_RollIsProgress", 1f);
            ghosts.SetFloat("_FogTint", 1f);
            decor = Make("WSInstanced");                  // static trees / rocks drawn through a visible-index list
            decor.SetFloat("_FogTint", 1f);
            decor.SetFloat("_TeamTint", 0f);
            decor.EnableKeyword("WS_INDEXED");
            props = Make("WSInstanced");                  // resource field crystals: tinted, not team-coloured, dimmed by the fog
            props.SetFloat("_FogTint", 1f);
            props.SetFloat("_TeamTint", 0f);
            // Draw order of the transparent layers: ground decals, smoke, glows, then the always-on-top overlay.
            spriteGround = Sprite(BlendMode.OneMinusSrcAlpha, CompareFunction.LessEqual, -1f, 3000);
            spriteSmoke = Sprite(BlendMode.OneMinusSrcAlpha, CompareFunction.LessEqual, 0f, 3010, true, true);
            spriteAdd = Sprite(BlendMode.One, CompareFunction.LessEqual, 0f, 3020, false, true);
            spriteOverlay = Sprite(BlendMode.OneMinusSrcAlpha, CompareFunction.Always, 0f, 3100);
        }

        public static uint Pack(Color c, float brightness)
        {
            uint r = (uint)math.clamp(c.r * 255f, 0f, 255f), g = (uint)math.clamp(c.g * 255f, 0f, 255f), b = (uint)math.clamp(c.b * 255f, 0f, 255f);
            uint a = (uint)math.clamp(brightness * 128f, 0f, 255f);
            return r | (g << 8) | (b << 16) | (a << 24);
        }
    }

    /// <summary>One draw call worth of procedural sprites: a CPU array that is uploaded once per frame.</summary>
    public sealed class SpriteBatch : IDisposable
    {
        public NativeArray<SpriteInstance> data;
        public int count;
        public readonly int capacity;
        readonly FrameBuffer buffer;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly Material material;
        readonly bool draped;

        /// <summary>`draped`: the quads get inner vertices so that ground sprites can follow the terrain.</summary>
        public SpriteBatch(Material material, int capacity, bool draped = false)
        {
            this.material = material;
            this.draped = draped;
            this.capacity = capacity;
            data = new NativeArray<SpriteInstance>(capacity, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);
            buffer = new FrameBuffer(capacity, 64);
        }

        public void Clear() { count = 0; }

        public void Add(float3 pos, float sx, float sy, Color color, float shape, float param, float mode, float rotation = 0f, float3 b = default)
        {
            if (count >= capacity) return;
            data[count++] = new SpriteInstance
            {
                pos = pos, sx = sx, sy = sy, b = b, color = new float4(color.r, color.g, color.b, color.a), misc = new float4(shape, param, mode, rotation)
            };
        }

        public void Draw()
        {
            if (count == 0) return;
            RenderStats.submitted++;
            block.SetBuffer(RenderAssets.IdSprites, buffer.Upload(data, count));
            block.SetInt(RenderAssets.IdSpriteBase, 0);
            var rp = new RenderParams(material)
            {
                worldBounds = RenderAssets.Everywhere, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
            };
            Graphics.RenderMeshPrimitives(rp, draped ? WorldMeshes.groundQuad : WorldMeshes.quad, 0, count);
        }

        public void Dispose()
        {
            if (data.IsCreated) data.Dispose();
            buffer.Dispose();
        }
    }
}
