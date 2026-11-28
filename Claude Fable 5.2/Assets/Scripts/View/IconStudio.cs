using System;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WarStrategy
{
    /// <summary>
    /// Portraits for the interface (V-17): every unit and building model is rendered once, in the real game shader
    /// and light, into one atlas texture by a small orthographic camera high above the map. The HUD shows cells of
    /// that atlas on its buttons, so the icons always match the models, with no image files in the project.
    /// </summary>
    public sealed class IconStudio : IDisposable
    {
        public const int Cell = 192, Columns = 6, Rows = 3;
        const float CellWorld = 24f;
        const float Height = 6000f;             // far above the terrain, the clouds' shadows and the baked light
        const int StudioLayer = 31;
        public readonly RenderTexture atlas;
        readonly Camera cam;
        readonly GraphicsBuffer buffer;
        readonly MaterialPropertyBlock[] blocks = new MaterialPropertyBlock[Types.Count];
        int framesLeft = 4;
        public bool Ready { get { return framesLeft <= 0; } }

        /// <summary>Texture coordinates of a type's cell in the atlas.</summary>
        public static Rect Uv(UnitType t)
        {
            int i = (int)t, c = i % Columns, r = i / Columns;
            return new Rect(c / (float)Columns, 1f - (r + 1) / (float)Rows, 1f / Columns, 1f / Rows);
        }

        public IconStudio()
        {
            atlas = new RenderTexture(Cell * Columns, Cell * Rows, 24, RenderTextureFormat.ARGB32)
            { name = "WSIcons", antiAliasing = 4, useMipMap = true, autoGenerateMips = true, filterMode = FilterMode.Trilinear, hideFlags = HideFlags.HideAndDontSave };
            atlas.Create();

            var go = new GameObject("IconStudio");
            UnityEngine.Object.DontDestroyOnLoad(go);
            cam = go.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = Rows * CellWorld * 0.5f;
            cam.aspect = Columns / (float)Rows;
            cam.nearClipPlane = 1f; cam.farClipPlane = 220f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.allowHDR = false;
            cam.depth = -10;
            cam.targetTexture = atlas;
            cam.cullingMask = 1 << StudioLayer;                   // only what is submitted for this camera explicitly
            UniversalAdditionalCameraData extra = cam.GetUniversalAdditionalCameraData();
            extra.renderPostProcessing = false;
            extra.renderShadows = false;
            Quaternion rot = Quaternion.Euler(32f, 0f, 0f);
            Vector3 origin = new Vector3(-3000f, Height, -3000f);
            go.transform.SetPositionAndRotation(origin - rot * Vector3.forward * 70f, rot);

            // one instance per type, laid out on the camera's image plane, turned three quarters towards the viewer
            var data = new NativeArray<UnitInstance>(Types.Count, Allocator.Temp);
            float yaw = math.radians(232f);
            Vector3 fwd = new Vector3(math.cos(yaw), 0f, math.sin(yaw)), right = new Vector3(math.sin(yaw), 0f, -math.cos(yaw));
            for (int t = 0; t < Types.Count; t++)
            {
                Mesh mesh = MeshOf(t);
                Bounds b = mesh.bounds;
                float scale = CellWorld * 0.46f / math.max(b.extents.magnitude, 0.1f);
                int c = t % Columns, r = t / Columns;
                Vector3 cell = origin + rot * new Vector3((c - (Columns - 1) * 0.5f) * CellWorld, ((Rows - 1) * 0.5f - r) * CellWorld, 0f);
                Vector3 centre = (right * b.center.x + Vector3.up * b.center.y + fwd * b.center.z) * scale;
                data[t] = new UnitInstance
                {
                    pos = cell - centre, yaw = yaw, scale = scale, roll = Types.IsBuilding(t) ? 2f : 0f,
                    color = RenderAssets.Pack(Config.PlayerColor, 1f), turret = t == (int)UnitType.Tank || t == (int)UnitType.MainRobot ? -0.35f : 0f
                };
                blocks[t] = new MaterialPropertyBlock();
            }
            buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, Types.Count, UnitInstance.Stride);
            buffer.SetData(data);
            data.Dispose();
        }

        static Mesh MeshOf(int t)
        {
            return Types.IsBuilding(t) ? WorldMeshes.buildings[t - Types.FirstBuilding] : UnitMeshes.detail[t];
        }

        /// <summary>Called every frame; submits the models for the first few frames, then switches the camera off.</summary>
        public void Tick()
        {
            if (framesLeft <= 0) return;
            framesLeft--;
            if (framesLeft == 0) { cam.enabled = false; return; }
            for (int t = 0; t < Types.Count; t++)
            {
                bool building = Types.IsBuilding(t);
                MaterialPropertyBlock b = blocks[t];
                b.SetBuffer(RenderAssets.IdInstances, buffer);
                b.SetInt(RenderAssets.IdInstanceBase, t);
                b.SetFloat("_ModelHeight", 1000f);
                var rp = new RenderParams(building ? RenderAssets.buildings : RenderAssets.units)
                {
                    camera = cam, layer = StudioLayer, worldBounds = new Bounds(cam.transform.position, Vector3.one * 2000f), matProps = b,
                    shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false
                };
                Graphics.RenderMeshPrimitives(rp, MeshOf(t), 0, 1);
            }
        }

        public void Dispose()
        {
            if (cam != null) UnityEngine.Object.Destroy(cam.gameObject);
            if (atlas != null) { atlas.Release(); UnityEngine.Object.Destroy(atlas); }
            buffer.Dispose();
        }
    }
}
