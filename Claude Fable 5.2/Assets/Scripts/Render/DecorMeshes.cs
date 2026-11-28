using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Trees and rocks (W-03, V-07): three visual variants for each of the four map shapes (conifer, broadleaf,
    /// boulder, slabs), each with a cheap far version. Crowns sway in the wind (the weight grows with the height),
    /// leaves and stone are procedural materials of the instanced shader. The renderer picks the variant, the size,
    /// the rotation and a colour tint per instance.
    /// </summary>
    public static class DecorMeshes
    {
        public const int Variants = 3;
        public const int Shapes = 4 * Variants;
        public const float RockModelRadius = 3f;       // rock models have this radius; an instance is scaled by its own radius / this
        public const float TreeVisualScale = 1.18f;    // crowns are drawn a little larger than the trunk spacing: forests close up
        public static Mesh[] near, far;                // [mapShape * Variants + variant]

        static Vector3 V3(float x, float y, float z) { return new Vector3(x, y, z); }
        static Vector2 R(float radius, float height) { return new Vector2(radius, height); }

        static Mat Leaves(int r, int g, int b, float crownBase, float crownHeight)
        {
            return new Mat { color = new Color32((byte)r, (byte)g, (byte)b, 0), kind = SurfaceKind.Foliage, panel = crownBase, wear = crownHeight, roughness = 0.85f };
        }

        static readonly Mat Bark = Mats.Kind(SurfaceKind.Bark, 84, 62, 44);
        static readonly Mat PaleBark = Mats.Kind(SurfaceKind.Bark, 168, 160, 142);

        public static void Build()
        {
            if (near != null) return;
            near = new Mesh[Shapes];
            far = new Mesh[Shapes];
            var b = new MeshBuilder();
            Conifers(b);
            Broadleaves(b);
            Rocks(b);
        }

        static void Sway(MeshBuilder b, float height, float treeHeight)
        {
            float t = Mathf.Clamp01(height / treeHeight);
            b.Part(AnimKind.Sway, Vector3.zero, t * t);
        }

        /// <summary>One tier of a conifer: a skirt that droops at the rim.</summary>
        static void Tier(MeshBuilder b, float y, float radius, float height, int sides, Mat m, float treeHeight)
        {
            Sway(b, y + height * 0.5f, treeHeight);
            b.Lathe(V3(0f, y, 0f), new[] { R(radius * 0.25f, 0.25f), R(radius, 0f), R(radius * 0.5f, height * 0.42f), R(0f, height) }, sides, m, false, false);
        }

        static void Conifers(MeshBuilder b)
        {
            // 0: spruce, five tiers
            Mat a = Leaves(30, 74, 44, 1.5f, 8f), a2 = Leaves(40, 90, 50, 1.5f, 8f);
            Sway(b, 1f, 10f); b.Cylinder(Vector3.zero, 0.34f, 0.2f, 3.2f, 6, Bark);
            float[] ty = { 1.5f, 3.0f, 4.5f, 5.9f, 7.2f }, tr = { 2.9f, 2.5f, 2.05f, 1.55f, 1.0f };
            for (int k = 0; k < 5; k++) Tier(b, ty[k], tr[k], 2.9f - k * 0.2f, 8, k % 2 == 0 ? a : a2, 10f);
            near[0] = b.Build("Spruce");
            Sway(b, 5f, 10f); b.Lathe(V3(0f, 1.2f, 0f), new[] { R(2.7f, 0f), R(1.4f, 4f), R(0f, 8.2f) }, 6, a, false, false);
            far[0] = b.Build("SpruceFar");

            // 1: pine, bare trunk with clumps of needles
            Mat p = Leaves(44, 82, 46, 4.5f, 5f), p2 = Leaves(56, 96, 50, 4.5f, 5f);
            Sway(b, 2f, 10.5f); b.Cylinder(Vector3.zero, 0.36f, 0.22f, 6.4f, 6, Mats.Kind(SurfaceKind.Bark, 102, 78, 58));
            Sway(b, 5f, 10.5f); b.Rod(V3(0f, 4.6f, 0f), V3(1.5f, 5.6f, 0.5f), 0.1f, 4, Bark); b.Rod(V3(0f, 5.2f, 0f), V3(-1.3f, 6.3f, -0.6f), 0.1f, 4, Bark);
            Sway(b, 6.2f, 10.5f); b.Blob(V3(1.6f, 6.0f, 0.6f), V3(1.7f, 1.0f, 1.6f), 3, 7, 0.4f, 41, p, true);
            Sway(b, 7f, 10.5f); b.Blob(V3(-1.4f, 6.8f, -0.7f), V3(1.6f, 1.0f, 1.5f), 3, 7, 0.4f, 42, p2, true);
            Sway(b, 8.4f, 10.5f); b.Blob(V3(0.1f, 8.3f, 0.1f), V3(2.3f, 1.5f, 2.2f), 3, 8, 0.4f, 43, p, true);
            Sway(b, 9.6f, 10.5f); b.Blob(V3(0.2f, 9.5f, -0.1f), V3(1.3f, 0.9f, 1.3f), 3, 6, 0.3f, 44, p2, true);
            near[1] = b.Build("Pine");
            Sway(b, 7f, 10.5f); b.Blob(V3(0f, 7.6f, 0f), V3(2.6f, 2.6f, 2.5f), 3, 6, 0.3f, 45, p, true);
            Sway(b, 2f, 10.5f); b.Cylinder(Vector3.zero, 0.36f, 0.22f, 6.4f, 4, Bark);
            far[1] = b.Build("PineFar");

            // 2: young fir, light green
            Mat y = Leaves(52, 104, 54, 0.8f, 6f), y2 = Leaves(64, 118, 58, 0.8f, 6f);
            Sway(b, 0.6f, 7f); b.Cylinder(Vector3.zero, 0.24f, 0.14f, 2.0f, 5, Bark);
            float[] fy = { 0.8f, 2.2f, 3.6f, 4.8f }, fr = { 2.3f, 1.9f, 1.4f, 0.85f };
            for (int k = 0; k < 4; k++) Tier(b, fy[k], fr[k], 2.5f - k * 0.15f, 7, k % 2 == 0 ? y : y2, 7f);
            near[2] = b.Build("Fir");
            Sway(b, 3.5f, 7f); b.Lathe(V3(0f, 0.6f, 0f), new[] { R(2.1f, 0f), R(1.0f, 3f), R(0f, 6.4f) }, 6, y, false, false);
            far[2] = b.Build("FirFar");
        }

        static void Broadleaves(MeshBuilder b)
        {
            int s0 = Variants;
            // 0: oak, wide crown of several clumps
            Mat o = Leaves(64, 112, 44, 2.6f, 5.5f), o2 = Leaves(84, 128, 50, 2.6f, 5.5f), o3 = Leaves(52, 98, 40, 2.6f, 5.5f);
            Sway(b, 1f, 9f); b.Cylinder(Vector3.zero, 0.5f, 0.32f, 3.4f, 7, Bark);
            Sway(b, 3.6f, 9f); b.Rod(V3(0f, 2.8f, 0f), V3(1.6f, 4.4f, 0.4f), 0.16f, 5, Bark); b.Rod(V3(0f, 3.0f, 0f), V3(-1.2f, 4.6f, -0.9f), 0.16f, 5, Bark);
            Sway(b, 5.6f, 9f); b.Blob(V3(0f, 5.8f, 0f), V3(2.7f, 2.2f, 2.7f), 4, 8, 0.45f, 11, o, true);
            Sway(b, 4.8f, 9f); b.Blob(V3(1.9f, 4.7f, 0.6f), V3(1.8f, 1.5f, 1.8f), 3, 7, 0.4f, 12, o2, true);
            b.Blob(V3(-1.6f, 4.9f, -1.1f), V3(1.9f, 1.5f, 1.8f), 3, 7, 0.4f, 13, o3, true);
            Sway(b, 7.2f, 9f); b.Blob(V3(0.4f, 7.2f, -0.3f), V3(1.7f, 1.3f, 1.7f), 3, 7, 0.4f, 14, o2, true);
            near[s0] = b.Build("Oak");
            Sway(b, 5.5f, 9f); b.Blob(V3(0f, 5.4f, 0f), V3(3.0f, 2.9f, 3.0f), 3, 6, 0.3f, 15, o, true);
            Sway(b, 1f, 9f); b.Cylinder(Vector3.zero, 0.5f, 0.32f, 3.4f, 4, Bark);
            far[s0] = b.Build("OakFar");

            // 1: birch, tall and narrow with a pale trunk
            Mat bi = Leaves(98, 136, 52, 3.2f, 7f), bi2 = Leaves(118, 150, 58, 3.2f, 7f);
            Sway(b, 2f, 11f); b.Cylinder(Vector3.zero, 0.28f, 0.14f, 7.5f, 6, PaleBark);
            Sway(b, 4.6f, 11f); b.Blob(V3(0.2f, 4.6f, 0.1f), V3(1.6f, 1.6f, 1.6f), 3, 7, 0.45f, 21, bi, true);
            Sway(b, 6.6f, 11f); b.Blob(V3(-0.2f, 6.6f, 0f), V3(1.8f, 1.8f, 1.7f), 3, 7, 0.45f, 22, bi2, true);
            Sway(b, 8.6f, 11f); b.Blob(V3(0.1f, 8.6f, -0.1f), V3(1.4f, 1.7f, 1.4f), 3, 7, 0.4f, 23, bi, true);
            Sway(b, 10.2f, 11f); b.Blob(V3(0f, 10.1f, 0f), V3(0.8f, 1.0f, 0.8f), 3, 6, 0.3f, 24, bi2, true);
            near[s0 + 1] = b.Build("Birch");
            Sway(b, 7f, 11f); b.Blob(V3(0f, 7.2f, 0f), V3(1.9f, 4.0f, 1.9f), 3, 6, 0.3f, 25, bi, true);
            Sway(b, 2f, 11f); b.Cylinder(Vector3.zero, 0.28f, 0.14f, 4f, 4, PaleBark);
            far[s0 + 1] = b.Build("BirchFar");

            // 2: low, bushy tree
            Mat m = Leaves(72, 106, 40, 1.6f, 4.5f), m2 = Leaves(90, 120, 44, 1.6f, 4.5f);
            Sway(b, 0.8f, 6.5f); b.Cylinder(Vector3.zero, 0.38f, 0.26f, 2.2f, 6, Bark);
            Sway(b, 3.4f, 6.5f); b.Blob(V3(0f, 3.6f, 0f), V3(2.6f, 1.9f, 2.5f), 4, 8, 0.5f, 31, m, true);
            b.Blob(V3(1.5f, 3.0f, -0.9f), V3(1.6f, 1.3f, 1.6f), 3, 7, 0.4f, 32, m2, true);
            b.Blob(V3(-1.5f, 3.1f, 0.9f), V3(1.7f, 1.3f, 1.6f), 3, 7, 0.4f, 33, m2, true);
            Sway(b, 5.2f, 6.5f); b.Blob(V3(-0.2f, 5.0f, 0.2f), V3(1.6f, 1.2f, 1.6f), 3, 7, 0.4f, 34, m, true);
            near[s0 + 2] = b.Build("BushyTree");
            Sway(b, 3.5f, 6.5f); b.Blob(V3(0f, 3.6f, 0f), V3(2.8f, 2.4f, 2.8f), 3, 6, 0.3f, 35, m, true);
            far[s0 + 2] = b.Build("BushyTreeFar");
        }

        static void Rocks(MeshBuilder b)
        {
            Mat r1 = Mats.Kind(SurfaceKind.Rock, 114, 111, 107), r2 = Mats.Kind(SurfaceKind.Rock, 92, 90, 88), r3 = Mats.Kind(SurfaceKind.Rock, 130, 127, 121);
            int s2 = 2 * Variants, s3 = 3 * Variants;
            // boulders: faceted lumps with a companion stone
            b.Blob(V3(0f, 0.8f, 0f), V3(3.0f, 2.3f, 2.7f), 5, 8, 0.5f, 21, r1);
            b.Blob(V3(2.4f, 0.2f, 1.4f), V3(1.2f, 0.9f, 1.1f), 3, 6, 0.5f, 22, r2);
            near[s2] = b.Build("BoulderA");
            b.Blob(V3(0f, 0.8f, 0f), V3(3.0f, 2.3f, 2.7f), 3, 6, 0.4f, 21, r1);
            far[s2] = b.Build("BoulderAFar");

            b.Blob(V3(0f, 0.5f, 0f), V3(3.1f, 1.6f, 2.5f), 4, 8, 0.55f, 23, r3);
            b.Blob(V3(-1.8f, 0.9f, -1.5f), V3(1.6f, 1.5f, 1.4f), 4, 7, 0.5f, 24, r1);
            b.Blob(V3(2.2f, 0.1f, -1.8f), V3(0.9f, 0.7f, 0.9f), 3, 5, 0.5f, 25, r2);
            near[s2 + 1] = b.Build("BoulderB");
            b.Blob(V3(0f, 0.5f, 0f), V3(3.1f, 1.7f, 2.6f), 3, 6, 0.4f, 23, r3);
            far[s2 + 1] = b.Build("BoulderBFar");

            b.SetTransform(V3(-0.9f, 0.6f, 0f), V3(0f, 0f, 14f));
            b.Blob(Vector3.zero, V3(1.9f, 2.5f, 2.5f), 4, 7, 0.45f, 26, r2);
            b.SetTransform(V3(1.3f, 0.4f, 0.2f), V3(0f, 20f, -18f));
            b.Blob(Vector3.zero, V3(1.6f, 2.1f, 2.2f), 4, 7, 0.45f, 27, r1);
            b.ResetTransform();
            near[s2 + 2] = b.Build("BoulderSplit");
            b.Blob(V3(0f, 0.6f, 0f), V3(2.9f, 2.4f, 2.5f), 3, 6, 0.4f, 26, r2);
            far[s2 + 2] = b.Build("BoulderSplitFar");

            // slabs: angular blocks, strata, a leaning monolith
            b.Tapered(V3(0f, 2.4f, 0f), V3(3.4f, 5.7f, 3.0f), 0.5f, 0.6f, 0.3f, r1);
            b.Tapered(V3(1.8f, 1.5f, 1.0f), V3(2.5f, 3.9f, 2.4f), 0.6f, 0.5f, 0f, r2);
            b.Tapered(V3(-1.7f, 1.0f, -1.2f), V3(2.7f, 3.0f, 2.5f), 0.6f, 0.7f, 0f, r3);
            near[s3] = b.Build("SlabsA");
            b.Tapered(V3(0f, 2.2f, 0f), V3(5.2f, 5.4f, 4.6f), 0.45f, 0.5f, 0.2f, r1);
            far[s3] = b.Build("SlabsAFar");

            for (int k = 0; k < 4; k++)
            {
                b.SetTransform(V3(k * 0.35f - 0.5f, 0.2f + k * 1.0f, k * 0.25f), V3(4f - k * 3f, k * 23f, 3f));
                b.Tapered(Vector3.zero, V3(5.4f - k * 0.9f, 1.1f, 4.6f - k * 0.7f), 0.9f, 0.88f, 0.1f, k % 2 == 0 ? r3 : r1);
            }
            b.ResetTransform();
            near[s3 + 1] = b.Build("SlabsStrata");
            b.Tapered(V3(0f, 1.8f, 0.3f), V3(5.4f, 4.2f, 4.6f), 0.55f, 0.6f, 0.2f, r3);
            far[s3 + 1] = b.Build("SlabsStrataFar");

            b.SetTransform(V3(0f, 2.6f, 0f), V3(9f, 30f, -7f));
            b.Tapered(Vector3.zero, V3(2.6f, 6.6f, 2.2f), 0.55f, 0.6f, 0.2f, r2);
            b.ResetTransform();
            b.Tapered(V3(2.0f, 0.7f, -0.8f), V3(2.2f, 1.8f, 1.9f), 0.6f, 0.7f, 0f, r1);
            b.Tapered(V3(-1.9f, 0.5f, 1.2f), V3(1.8f, 1.4f, 2.1f), 0.7f, 0.6f, 0f, r3);
            near[s3 + 2] = b.Build("Monolith");
            b.Tapered(V3(0f, 2.4f, 0f), V3(3.6f, 6.0f, 3.2f), 0.5f, 0.55f, 0.2f, r2);
            far[s3 + 2] = b.Build("MonolithFar");
        }
    }
}
