using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>
    /// Small ground scatter near the camera (V-07): grass tufts that give the terrain a silhouette at close zoom.
    /// One instanced draw call; the shader places every tuft itself (see WSScatter.shader), so there is no data
    /// per tuft and nothing to update. Only on the High preset, and only while the camera is close.
    /// </summary>
    public sealed class ScatterRenderer : IDisposable
    {
        readonly Mesh tuft;
        readonly Material material;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        static readonly int IdGrid = Shader.PropertyToID("_ScatterGrid");
        static readonly int IdFade = Shader.PropertyToID("_ScatterFade");
        public int drawn;

        public ScatterRenderer()
        {
            Shader s = Resources.Load<Shader>("Shaders/WSScatter");
            if (s == null) throw new InvalidOperationException("Shader missing: WSScatter");
            material = new Material(s) { hideFlags = HideFlags.HideAndDontSave };
            tuft = BuildTuft();
        }

        /// <summary>One tuft: seven blades leaning outwards, each a bent, tapering strip (about 1 m tall before scaling).</summary>
        static Mesh BuildTuft()
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var rnd = new System.Random(12345);
            const int blades = 7;
            for (int b = 0; b < blades; b++)
            {
                float a = b * Mathf.PI * 2f / blades + (float)rnd.NextDouble() * 0.6f;
                float lean = 0.25f + (float)rnd.NextDouble() * 0.45f, height = 0.7f + (float)rnd.NextDouble() * 0.5f, width = 0.07f + (float)rnd.NextDouble() * 0.03f;
                Vector3 outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)), side = new Vector3(-outward.z, 0f, outward.x);
                Vector3 root = outward * 0.06f;
                int first = verts.Count;
                const int segments = 3;
                for (int k = 0; k <= segments; k++)
                {
                    float t = k / (float)segments;
                    Vector3 centre = root + outward * (lean * t * t * height) + Vector3.up * (t * height);
                    float w = width * (1f - t * 0.85f);
                    verts.Add(centre - side * w); uvs.Add(new Vector2(b / (float)blades, t));
                    verts.Add(centre + side * w); uvs.Add(new Vector2(b / (float)blades, t));
                }
                for (int k = 0; k < segments; k++)
                {
                    int i = first + k * 2;
                    tris.Add(i); tris.Add(i + 2); tris.Add(i + 1);
                    tris.Add(i + 1); tris.Add(i + 2); tris.Add(i + 3);
                }
            }
            var m = new Mesh { name = "GrassTuft", hideFlags = HideFlags.HideAndDontSave };
            m.SetVertices(verts);
            m.SetUVs(0, uvs);
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>Draws the tufts around `centre` (the point the camera looks at); `cameraDistance` fades them out with the zoom.</summary>
        public void Draw(float2 centre, float cameraDistance)
        {
            drawn = 0;
            Config.GraphicsPreset q = Quality.Current;
            if (!q.scatter || cameraDistance >= Config.ScatterMaxCameraDistance) return;
            float zoom = math.saturate((Config.ScatterMaxCameraDistance - cameraDistance) / (Config.ScatterMaxCameraDistance * 0.35f));
            float radius = math.min(q.scatterDistance, cameraDistance * 1.6f + 30f);
            float cell = Config.ScatterSpacing;
            int n = math.min(Config.ScatterMaxSide, (int)math.ceil(radius * 2f / cell));
            float2 origin = centre - n * cell * 0.5f;
            block.SetVector(IdGrid, new Vector4(origin.x, origin.y, cell, n));
            block.SetVector(IdFade, new Vector4(centre.x, centre.y, n * cell * 0.5f, zoom * Config.ScatterSize));
            var rp = new RenderParams(material)
            {
                worldBounds = RenderAssets.Everywhere, matProps = block, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true
            };
            Graphics.RenderMeshPrimitives(rp, tuft, 0, n * n);
            RenderStats.submitted++;
            drawn = n * n;
        }

        public void Dispose()
        {
            if (tuft != null) UnityEngine.Object.Destroy(tuft);
            if (material != null) UnityEngine.Object.Destroy(material);
        }
    }
}
