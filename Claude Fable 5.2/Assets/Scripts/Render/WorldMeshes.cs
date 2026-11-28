using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Procedural architecture (W-36, V-10): the five buildings with chimneys, gates, lit windows, cranes, lamps and
    /// moving parts, a cheap far version of each (V-11), the scaffolding shown during construction, the crystal
    /// cluster of a resource field (V-08) and the shared quad / terrain grid meshes. Buildings sit on a slab that
    /// reaches below the ground, so uneven terrain never shows a gap.
    /// </summary>
    public static class WorldMeshes
    {
        public static Mesh[] buildings;        // indexed by UnitType - Types.FirstBuilding
        public static Mesh[] buildingsFar;
        public static Mesh[] scaffolds;
        public static float[] buildingHeight;  // height of the model above the ground (the construction line rises to it)
        public static Vector3[][] smokePoints; // chimney tops in model space (working smoke)
        public static Mesh fieldMarker, quad, groundQuad;

        static Vector3 V3(float x, float y, float z) { return new Vector3(x, y, z); }
        static Vector2 V2(float z, float y) { return new Vector2(z, y); }
        static Vector2 R(float radius, float height) { return new Vector2(radius, height); }

        public static void Build()
        {
            if (buildings != null) return;
            var b = new MeshBuilder();
            buildings = new Mesh[Types.BuildingCount];
            buildingsFar = new Mesh[Types.BuildingCount];
            scaffolds = new Mesh[Types.BuildingCount];
            buildingHeight = new float[Types.BuildingCount];
            smokePoints = new Vector3[Types.BuildingCount][];
            for (int far = 0; far < 2; far++)
            {
                Mesh[] set = far == 0 ? buildings : buildingsFar;
                GroundFactory(b, far == 1); set[0] = b.Build("GroundFactory" + far);
                AirFactory(b, far == 1); set[1] = b.Build("AirFactory" + far);
                Shipyard(b, far == 1); set[2] = b.Build("Shipyard" + far);
                Storage(b, far == 1); set[3] = b.Build("Storage" + far);
                Extractor(b, far == 1); set[4] = b.Build("Extractor" + far);
            }
            float[] footprint = { 37f, 37f, 37f, 18.5f, 14f };
            // height of the main mass of each building: the construction line rises to it (masts appear at the end)
            float[] mass = { 13.6f, 17f, 20.6f, 9.8f, 13.6f };
            for (int i = 0; i < Types.BuildingCount; i++)
            {
                buildingHeight[i] = mass[i];
                Scaffold(b, footprint[i] * 0.5f + 0.8f, Mathf.Min(buildingHeight[i], 16f));
                scaffolds[i] = b.Build("Scaffold" + i);
            }
            smokePoints[0] = new[] { V3(14f, 16.2f, -9f), V3(14f, 13.2f, -13.5f) };
            smokePoints[1] = new[] { V3(-15.5f, 5.4f, -15.5f) };
            smokePoints[2] = new[] { V3(-15.5f, 10.6f, -15.2f) };
            smokePoints[3] = new Vector3[0];
            smokePoints[4] = new[] { V3(-4.6f, 8.6f, -4.2f) };
            fieldMarker = FieldMarker(b);
            quad = Quad(1);
            groundQuad = Quad(6);
        }

        static void Slab(MeshBuilder b, float size)
        {
            b.Box(V3(0f, -1.6f, 0f), V3(size, 4.4f, size), Mats.Concrete);
            b.Box(V3(0f, 0.3f, 0f), V3(size + 0.5f, 0.5f, size + 0.5f), Mats.ConcreteDark);
        }

        static void Chimney(MeshBuilder b, Vector3 at, float radius, float height, int sides)
        {
            b.Lathe(at, new[] { R(radius * 1.25f, 0f), R(radius * 1.25f, 1.2f), R(radius, 1.5f), R(radius * 0.8f, height - 1.2f) }, sides, Mats.Rust, false, false);
            b.Lathe(at, new[] { R(radius * 0.8f, height - 1.2f), R(radius * 0.92f, height - 1.1f), R(radius * 0.92f, height - 0.5f), R(radius * 0.8f, height - 0.4f) }, sides, Mats.TeamBright, false, false);
            b.Lathe(at, new[] { R(radius * 0.8f, height - 0.4f), R(radius * 0.8f, height), R(radius * 0.6f, height), R(radius * 0.6f, height - 0.6f), R(0f, height - 0.6f) }, sides, Mats.Soot, false, false);
        }

        /// <summary>Roof fan that turns while the building works.</summary>
        static void Fan(MeshBuilder b, Vector3 at, float radius)
        {
            b.Lathe(at, new[] { R(radius, 0f), R(radius, 0.5f), R(radius * 0.85f, 0.5f), R(radius * 0.85f, 0.15f), R(0f, 0.15f) }, 10, Mats.HullMid, false, false);
            b.Part(AnimKind.SpinY, at, 7f, 1f);
            b.Box(at + V3(0f, 0.36f, 0f), V3(radius * 1.6f, 0.05f, radius * 0.3f), Mats.Gun);
            b.Box(at + V3(0f, 0.36f, 0f), V3(radius * 0.3f, 0.05f, radius * 1.6f), Mats.Gun);
            b.EndPart();
        }

        static void LampPost(MeshBuilder b, Vector3 at, float height, Mat lamp)
        {
            b.Rod(at, at + Vector3.up * height, 0.09f, 5, Mats.Gun);
            b.Box(at + V3(0f, height, 0.3f), V3(0.5f, 0.2f, 0.9f), Mats.HullDark);
            b.Box(at + V3(0f, height - 0.12f, 0.4f), V3(0.36f, 0.06f, 0.6f), lamp);
        }

        static void GroundFactory(MeshBuilder b, bool far)
        {
            // Production hall with a saw-tooth roof and skylights, a big gate with warm light behind it, an office
            // wing with lit windows, two chimneys, roof fans that turn while it works.
            Slab(b, 37f);
            b.Box(V3(-3f, 5.9f, -2f), V3(26f, 10.6f, 30f), far ? Mats.HullLight : Mats.Wall);
            for (int k = 0; k < 4; k++)
            {
                float z0 = -17f + k * 7.5f;
                b.Extrude(new[] { V2(z0, 11.2f), V2(z0, 13.4f), V2(z0 + 7.45f, 11.2f) }, -16f, 10f, far ? Mats.TeamBright : Mats.TeamSheet);
                if (!far) b.Box(V3(-3f, 12.35f, z0 - 0.04f), V3(24.6f, 1.5f, 0.08f), Mats.Glass.Glow(1.3f));
            }
            b.Box(V3(13.5f, 4.0f, 6f), V3(8f, 6.8f, 14f), far ? Mats.HullLight : Mats.WallLight);
            Chimney(b, V3(14f, 0.6f, -9f), 1.3f, 15.6f, far ? 6 : 10);
            Chimney(b, V3(14f, 0.6f, -13.5f), 1.1f, 12.6f, far ? 6 : 10);
            b.Box(V3(-3f, 3.9f, 13.03f), V3(11f, 6.6f, 0.1f), Mats.Soot);
            b.Box(V3(-3f, 9.6f, 13.05f), V3(26.1f, 1.4f, 0.14f), Mats.TeamBright);
            if (far) return;

            b.Box(V3(-3f, 0.63f, 15.7f), V3(13f, 0.06f, 5.2f), Mats.Asphalt);
            b.Box(V3(-3f, 1.3f, 13.1f), V3(10.2f, 1.4f, 0.06f), Mats.Lamp(255, 160, 70, 1.5f));
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(-3f + s * 4.2f, 3.9f, 13.16f), V3(2.6f, 6.6f, 0.16f), Mats.Sheet);
                b.Box(V3(-3f + s * 5.85f, 3.9f, 13.2f), V3(0.6f, 6.8f, 0.24f), Mats.Hazard);
                b.Box(V3(-3f + s * 6.6f, 0.66f, 15.7f), V3(0.5f, 0.06f, 5.2f), Mats.Hazard);
                b.Box(V3(-3f + s * 5.85f, 8.2f, 13.4f), V3(0.6f, 0.4f, 0.4f), Mats.WorkLamp);
                for (int k = 0; k < 5; k++) b.Box(V3(-3f + s * 13.06f, 5.9f, -14f + k * 6f), V3(0.3f, 10.6f, 0.7f), Mats.ConcreteDark);
            }
            b.Box(V3(-3f, 7.5f, 13.2f), V3(12.3f, 0.6f, 0.24f), Mats.Hazard);
            b.Box(V3(-3f, 1.1f, -2f), V3(26.3f, 1.0f, 30.3f), Mats.ConcreteDark);
            b.Box(V3(17.55f, 4.2f, 6f), V3(0.08f, 4.6f, 12.6f), Mats.Windows);
            b.Box(V3(13.5f, 4.2f, 13.05f), V3(6.8f, 4.6f, 0.08f), Mats.Windows);
            b.Box(V3(13.5f, 7.5f, 6f), V3(8.5f, 0.3f, 14.5f), Mats.ConcreteDark);
            b.Box(V3(11.6f, 8.1f, 9.5f), V3(2.4f, 1.0f, 3.0f), Mats.Grille);
            Fan(b, V3(15.2f, 7.65f, 3.2f), 1.1f);
            Fan(b, V3(12f, 7.65f, 3.2f), 1.1f);
            b.Box(V3(15.2f, 1.6f, 13.06f), V3(1.3f, 2.2f, 0.08f), Mats.HullDark.Panels(0.6f));          // door
            b.Lathe(V3(13.5f, 0.6f, -3.2f), new[] { R(1.7f, 0f), R(1.7f, 4.6f), R(1.3f, 5.3f), R(0f, 5.5f) }, 12, Mats.HullLight, false, false);
            b.Lathe(V3(13.5f, 0.6f, -3.2f), new[] { R(1.74f, 2.0f), R(1.74f, 3.0f) }, 12, Mats.TeamBright, false, false);
            b.Rod(V3(13.5f, 5.6f, -3.2f), V3(13.5f, 6.6f, -3.2f), 0.14f, 5, Mats.Steel);
            b.Rod(V3(13.5f, 6.6f, -3.2f), V3(13.5f, 6.6f, -8.2f), 0.14f, 5, Mats.Steel);
            b.Rod(V3(10.2f, 3.0f, -9f), V3(13f, 3.0f, -9f), 0.3f, 6, Mats.Steel);
            b.Rod(V3(10.2f, 3.0f, -13.5f), V3(13.2f, 3.0f, -13.5f), 0.3f, 6, Mats.Steel);
            b.Rod(V3(-14.5f, 11.2f, -15.5f), V3(-14.5f, 17.6f, -15.5f), 0.1f, 5, Mats.Gun);
            b.Box(V3(-14.5f, 17.7f, -15.5f), V3(0.3f, 0.3f, 0.3f), Mats.Beacon);
            LampPost(b, V3(-11.5f, 0.6f, 17.4f), 6f, Mats.HeadLamp);
            LampPost(b, V3(5.5f, 0.6f, 17.4f), 6f, Mats.HeadLamp);
            for (int k = 0; k < 3; k++) b.Box(V3(-15.8f + k * 0.1f, 1.5f, 15.5f - k * 2.4f), V3(2.2f, 1.8f, 2.2f), k == 1 ? Mats.TeamSheet : Mats.Sheet);
        }

        static void AirFactory(MeshBuilder b, bool far)
        {
            // Arched hangar of ribbed sheet metal, open towards the apron; control tower with a lit cabin and a
            // turning radar; fuel tanks; apron with markings and edge lamps.
            Slab(b, 37f);
            int seg = far ? 6 : 12;
            const float halfW = 12f, h = 9.6f, z0 = -15.5f, z1 = 8.5f, cx = -4f;
            for (int i = 0; i < seg; i++)
            {
                float a0 = Mathf.PI * i / seg, a1 = Mathf.PI * (i + 1) / seg;
                Vector3 p0 = V3(cx + Mathf.Cos(a0) * halfW, 0.6f + Mathf.Sin(a0) * h, 0f), p1 = V3(cx + Mathf.Cos(a1) * halfW, 0.6f + Mathf.Sin(a1) * h, 0f);
                b.Quad(p0 + Vector3.forward * z0, p1 + Vector3.forward * z0, p1 + Vector3.forward * z1, p0 + Vector3.forward * z1, far ? Mats.HullLight : Mats.Sheet, false, false);
                b.Tri(V3(cx, 0.6f, z0), p1 + Vector3.forward * z0, p0 + Vector3.forward * z0, Mats.Wall);
                b.Tri(V3(cx, 0.6f, z1 - 0.6f), p0 * 0.97f + V3(cx * 0.03f, 0f, z1 - 0.6f), p1 * 0.97f + V3(cx * 0.03f, 0f, z1 - 0.6f), Mats.Soot);
                // team-coloured ribs at both ends of the arch
                for (int e = 0; e < 2; e++)
                {
                    float z = e == 0 ? z1 - 0.4f : z0 + 0.4f;
                    Vector3 q0 = V3(cx + Mathf.Cos(a0) * (halfW + 0.25f), 0.6f + Mathf.Sin(a0) * (h + 0.25f), z), q1 = V3(cx + Mathf.Cos(a1) * (halfW + 0.25f), 0.6f + Mathf.Sin(a1) * (h + 0.25f), z);
                    b.Beam(q0, q1, far ? 1.0f : 0.8f, Mats.TeamBright);
                }
            }
            b.Box(V3(13.5f, 7.2f, -10f), V3(5f, 13.2f, 5f), far ? Mats.HullLight : Mats.WallLight);
            b.Box(V3(13.5f, 15.0f, -10f), V3(7.2f, 2.4f, 7.2f), Mats.Glass.Glow(far ? 0f : 1.1f));
            b.Box(V3(13.5f, 16.5f, -10f), V3(7.9f, 0.6f, 7.9f), Mats.TeamBright);
            if (far) return;

            b.Box(V3(cx, 1.0f, z1 - 0.55f), V3(21f, 0.8f, 0.06f), Mats.Lamp(255, 170, 80, 1.4f));
            b.Box(V3(13.5f, 13.6f, -10f), V3(7.5f, 0.4f, 7.5f), Mats.ConcreteDark);
            b.Rod(V3(13.5f, 16.8f, -10f), V3(13.5f, 18.2f, -10f), 0.12f, 5, Mats.Gun);
            b.Part(AnimKind.SpinY, V3(13.5f, 18.2f, -10f), 1.6f);
            b.Box(V3(13.5f, 18.6f, -10f), V3(3.6f, 0.9f, 0.14f), Mats.HullLight);
            b.Box(V3(13.5f, 18.6f, -9.9f), V3(3.3f, 0.7f, 0.05f), Mats.Grille);
            b.EndPart();
            b.Rod(V3(16.4f, 16.8f, -12.9f), V3(16.4f, 20.6f, -12.9f), 0.06f, 4, Mats.Gun);
            b.Box(V3(16.4f, 20.7f, -12.9f), V3(0.3f, 0.3f, 0.3f), Mats.Beacon);
            b.Box(V3(13.5f, 1.7f, -7.46f), V3(1.3f, 2.2f, 0.08f), Mats.HullDark.Panels(0.6f));
            // apron: asphalt, centre line, hazard edge, lamps that blink while aircraft are being built
            b.Box(V3(-2f, 0.63f, 13.6f), V3(30f, 0.06f, 9.2f), Mats.Asphalt);
            for (int k = -3; k <= 3; k++) b.Box(V3(-2f + k * 4f, 0.67f, 13.6f), V3(1.8f, 0.04f, 0.4f), Mats.Paint(225, 225, 215, 0f, 0.7f));
            b.Box(V3(-2f, 0.67f, 17.9f), V3(30f, 0.04f, 0.5f), Mats.Hazard);
            for (int k = 0; k < 6; k++)
            {
                b.Box(V3(-16.4f + k * 5.8f, 0.8f, 9.4f), V3(0.3f, 0.3f, 0.3f), Mats.WorkLamp);
                b.Box(V3(-16.4f + k * 5.8f, 0.8f, 17.4f), V3(0.3f, 0.3f, 0.3f), Mats.Lamp(110, 180, 255, 2.6f));
            }
            // fuel depot
            for (int s = -1; s <= 1; s += 2)
            {
                b.Part(AnimKind.None, Vector3.zero);
                b.Wheel(V3(13.6f, 2.3f, 2.6f + s * 2.1f), 1.5f, 6.4f, 12, Mats.HullLight);
                b.Wheel(V3(13.6f, 2.3f, 2.6f + s * 2.1f), 1.54f, 1.0f, 12, Mats.TeamBright);
                b.Box(V3(11.6f, 1.2f, 2.6f + s * 2.1f), V3(0.5f, 1.2f, 2.0f), Mats.ConcreteDark);
                b.Box(V3(15.6f, 1.2f, 2.6f + s * 2.1f), V3(0.5f, 1.2f, 2.0f), Mats.ConcreteDark);
            }
            b.Rod(V3(13.6f, 3.9f, 0.5f), V3(13.6f, 3.9f, 4.7f), 0.12f, 5, Mats.Steel);
            b.Box(V3(-15.5f, 2.6f, -15.5f), V3(3.2f, 4.0f, 3.2f), Mats.Wall);
            b.Box(V3(-15.5f, 4.9f, -15.5f), V3(2.2f, 0.8f, 2.2f), Mats.Grille);
            Fan(b, V3(-15.5f, 5.3f, -15.5f), 0.9f);
        }

        static void Shipyard(MeshBuilder b, bool far)
        {
            // Quay with a dry dock under a gantry crane whose trolley travels while a ship is built; workshop,
            // stacked containers, floodlights. Works for any direction the water lies in.
            Slab(b, 37f);
            b.Box(V3(0f, 0.9f, 0f), V3(30f, 0.6f, 12f), Mats.Asphalt);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(0f, 1.8f, s * 7f), V3(30f, 2.4f, 1.6f), far ? Mats.HullLight : Mats.Concrete);
                b.Box(V3(s * 11f, 9.9f, 9.5f), V3(1.5f, 18.2f, 1.5f), Mats.CraneYellow);
                b.Box(V3(s * 11f, 9.9f, -9.5f), V3(1.5f, 18.2f, 1.5f), Mats.CraneYellow);
                b.Box(V3(s * 11f, 18.4f, 0f), V3(1.9f, 1.6f, 21f), Mats.CraneYellow);
            }
            b.Box(V3(0f, 19.7f, -1.3f), V3(25f, 1.4f, 1.0f), Mats.CraneYellow);
            b.Box(V3(0f, 19.7f, 1.3f), V3(25f, 1.4f, 1.0f), Mats.CraneYellow);
            b.Box(V3(-12f, 4.2f, -14.5f), V3(11f, 7.2f, 6f), far ? Mats.HullLight : Mats.WallLight);
            b.Extrude(new[] { V2(-17.7f, 7.8f), V2(-14.5f, 9.6f), V2(-11.3f, 7.8f) }, -17.7f, -6.3f, far ? Mats.TeamBright : Mats.TeamSheet);
            b.Part(AnimKind.Slide, V3(0f, 19f, 0f), 7.5f);
            b.Box(V3(0f, 19.2f, 0f), V3(3.4f, 2.4f, 4.4f), Mats.TeamBright);
            b.EndPart();
            if (far) return;

            b.Part(AnimKind.Slide, V3(0f, 19f, 0f), 7.5f);
            b.Box(V3(0f, 17.6f, 1.2f), V3(2.0f, 1.2f, 1.6f), Mats.Glass.Glow(0.9f));
            b.Rod(V3(0f, 9.4f, 0f), V3(0f, 18f, 0f), 0.08f, 4, Mats.Gun);
            b.Box(V3(0f, 9.0f, 0f), V3(1.2f, 0.8f, 1.2f), Mats.Hazard);
            b.Box(V3(0f, 18.0f, -1.9f), V3(0.4f, 0.4f, 0.4f), Mats.WorkLamp);
            b.EndPart();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(0f, 3.03f, s * 7f), V3(30f, 0.06f, 1.7f), Mats.Hazard);
                b.Beam(V3(s * 11f, 1.4f, 9.5f), V3(s * 11f, 17.4f, -9.5f), 0.5f, Mats.CraneYellow);
                b.Beam(V3(s * 11f, 1.4f, -9.5f), V3(s * 11f, 17.4f, 9.5f), 0.5f, Mats.CraneYellow);
                for (int k = 0; k < 5; k++) b.Lathe(V3(-12f + k * 6f, 3.0f, s * 7f), new[] { R(0.3f, 0f), R(0.3f, 0.5f), R(0.45f, 0.6f), R(0.45f, 0.8f), R(0f, 0.8f) }, 6, Mats.Gun, false, false);
                b.Box(V3(s * 11f, 19.4f, 10.4f), V3(0.4f, 0.4f, 0.4f), Mats.Beacon);
                LampPost(b, V3(s * 16.5f, 0.6f, 16.5f), 9f, Mats.HeadLamp);
            }
            b.Box(V3(0f, 1.25f, 0f), V3(22f, 0.12f, 3.0f), Mats.HullDark.Panels(1.5f));                  // keel blocks
            b.Box(V3(-12f, 4.4f, -11.46f), V3(9.4f, 3.4f, 0.08f), Mats.Windows);
            b.Box(V3(-12f, 1.2f, -14.5f), V3(11.3f, 1.2f, 6.3f), Mats.ConcreteDark);
            Chimney(b, V3(-15.5f, 7.6f, -15.2f), 0.6f, 3.4f, 8);
            // containers
            Mat[] box = { Mats.TeamSheet, Mats.Sheet, Mats.Kind(SurfaceKind.Corrugated, 150, 96, 50, 0.5f, 0.6f, 0.5f, 0.6f), Mats.TeamSheet, Mats.Sheet };
            for (int k = 0; k < 5; k++)
                b.Box(V3(7.5f + (k % 2) * 6.4f, 1.9f + (k / 2 == 2 ? 2.6f : 0f), -15.4f + (k / 2 % 2) * 3.0f + (k / 2 == 2 ? 1.5f : 0f)), V3(6.0f, 2.6f, 2.6f), box[k]);
            b.Box(V3(10f, 2.6f, 14.5f), V3(9f, 4f, 5f), Mats.Wall);
            b.Box(V3(10f, 4.8f, 14.5f), V3(9.4f, 0.4f, 5.4f), Mats.TeamBright);
            b.Box(V3(10f, 2.6f, 17.04f), V3(7.4f, 2.4f, 0.08f), Mats.Windows);
        }

        static void Storage(MeshBuilder b, bool far)
        {
            // Two tanks with domed roofs and team bands, a pump house, pipes and a catwalk.
            Slab(b, 18.5f);
            int sides = far ? 8 : 14;
            for (int s = -1; s <= 1; s += 2)
            {
                var at = V3(s * 4.3f, 0.6f, -1.5f);
                b.Lathe(at, new[] { R(3.9f, 0f), R(3.9f, 2.7f) }, sides, far ? Mats.HullLight : Mats.WallLight, false, false);
                b.Lathe(at, new[] { R(3.98f, 2.7f), R(3.98f, 4.1f) }, sides, Mats.TeamBright, false, false);
                b.Lathe(at, new[] { R(3.9f, 4.1f), R(3.9f, 7.2f), R(4.05f, 7.25f), R(4.05f, 7.5f), R(3.2f, 8.3f), R(1.2f, 8.9f), R(0f, 9.0f) }, sides, far ? Mats.HullLight : Mats.WallLight, false, false);
                if (far) continue;
                b.Lathe(at + V3(0f, 8.9f, 0f), new[] { R(0.5f, 0f), R(0.5f, 0.5f), R(0f, 0.6f) }, 6, Mats.Gun, false, false);
                b.Box(at + V3(0f, 3.8f, 3.96f), V3(0.6f, 7.0f, 0.1f), Mats.Grille);              // ladder
                b.Rod(at + V3(0f, 1.0f, 3.9f), V3(0f, 1.6f, 4.4f), 0.22f, 6, Mats.Steel);
            }
            b.Box(V3(0f, 2.3f, 6f), V3(7f, 3.4f, 4f), far ? Mats.HullLight : Mats.Wall);
            b.Tapered(V3(0f, 4.5f, 6f), V3(7.4f, 1.0f, 4.4f), 1f, 0.1f, 0f, Mats.TeamBright);
            if (far) return;
            b.Box(V3(0f, 7.3f, -1.5f), V3(2.0f, 0.12f, 1.2f), Mats.Grille);                    // catwalk between the tanks
            b.Rod(V3(-1f, 7.4f, -0.9f), V3(1f, 7.4f, -0.9f), 0.04f, 4, Mats.Gun);
            b.Rod(V3(-1f, 7.4f, -2.1f), V3(1f, 7.4f, -2.1f), 0.04f, 4, Mats.Gun);
            b.Rod(V3(0f, 1.6f, 0.5f), V3(0f, 1.6f, 4.4f), 0.3f, 6, Mats.Steel);
            b.Wheel(V3(0f, 2.1f, 2.6f), 0.45f, 0.08f, 8, Mats.Paint(190, 40, 30, 0.2f, 0.5f));  // valve wheel
            b.Box(V3(1.6f, 1.9f, 8.03f), V3(1.2f, 2.2f, 0.08f), Mats.HullDark.Panels(0.6f));
            b.Box(V3(-1.6f, 2.6f, 8.03f), V3(1.8f, 1.2f, 0.08f), Mats.Windows);
            b.Box(V3(3.2f, 4.3f, 7.9f), V3(0.4f, 0.4f, 0.4f), Mats.Beacon);
            b.Box(V3(0f, 0.63f, 0f), V3(17f, 0.04f, 0.5f), Mats.Hazard);
        }

        static void Extractor(MeshBuilder b, bool far)
        {
            // Drilling derrick over the deposit with a turning drill string, pump, tank, flare stack.
            b.Lathe(V3(0f, -3.8f, 0f), new[] { R(7.0f, 0f), R(7.0f, 4.2f), R(6.6f, 4.4f), R(0f, 4.4f) }, far ? 8 : 12, Mats.Concrete, true, false);
            for (int k = 0; k < 4; k++)
            {
                float a = Mathf.PI * 0.25f + k * Mathf.PI * 0.5f, a2 = a + Mathf.PI * 0.5f;
                Vector3 foot = V3(Mathf.Cos(a) * 3.8f, 0.6f, Mathf.Sin(a) * 3.8f), top = V3(Mathf.Cos(a) * 0.6f, 12.6f, Mathf.Sin(a) * 0.6f);
                Vector3 foot2 = V3(Mathf.Cos(a2) * 3.8f, 0.6f, Mathf.Sin(a2) * 3.8f), top2 = V3(Mathf.Cos(a2) * 0.6f, 12.6f, Mathf.Sin(a2) * 0.6f);
                b.Beam(foot, top, far ? 0.6f : 0.4f, Mats.CraneYellow);
                if (far) continue;
                for (int r = 1; r <= 3; r++)
                {
                    float t0 = (r - 1) / 3.2f, t1 = r / 3.2f;
                    b.Beam(Vector3.Lerp(foot, top, t1), Vector3.Lerp(foot2, top2, t1), 0.2f, Mats.CraneYellow);
                    b.Beam(Vector3.Lerp(foot, top, t0), Vector3.Lerp(foot2, top2, t1), 0.14f, Mats.Steel);
                }
            }
            b.Box(V3(0f, 13.0f, 0f), V3(1.9f, 0.9f, 1.9f), Mats.TeamBright);
            b.Lathe(V3(4.2f, 0.6f, -3.6f), new[] { R(1.6f, 0f), R(1.6f, 3.2f), R(1.2f, 3.8f), R(0f, 3.9f) }, far ? 6 : 10, Mats.TeamBright, false, false);
            if (far) { b.Cylinder(V3(0f, 0.6f, 0f), 0.5f, 0.5f, 12f, 5, Mats.Gun); return; }
            b.Box(V3(0f, 13.6f, 0f), V3(0.3f, 0.3f, 0.3f), Mats.Beacon);
            b.Part(AnimKind.SpinY, V3(0f, 0.6f, 0f), 2.6f, 1f);
            b.Cylinder(V3(0f, 0.6f, 0f), 0.34f, 0.34f, 12f, 6, Mats.Gun);
            for (int k = 0; k < 4; k++) b.Box(V3(0f, 2.2f + k * 2.6f, 0f), V3(0.9f, 0.3f, 0.3f), Mats.Steel);
            b.Lathe(V3(0f, 0.6f, 0f), new[] { R(1.5f, 0f), R(1.2f, 1.2f), R(0.5f, 1.6f) }, 8, Mats.TeamDark, false, false);
            b.EndPart();
            b.Box(V3(-4.2f, 1.6f, 3.4f), V3(2.8f, 2.0f, 2.4f), Mats.Wall);
            b.Box(V3(-4.2f, 1.9f, 4.63f), V3(1.6f, 0.8f, 0.06f), Mats.Windows);
            b.Box(V3(-4.2f, 2.7f, 3.4f), V3(3.0f, 0.2f, 2.6f), Mats.TeamDark);
            b.Rod(V3(2.8f, 1.4f, -2.4f), V3(0.6f, 1.4f, -0.5f), 0.2f, 6, Mats.Steel);
            b.Rod(V3(-4.6f, 0.6f, -4.2f), V3(-4.6f, 8.2f, -4.2f), 0.16f, 6, Mats.Rust);        // flare stack
            b.Box(V3(-4.6f, 8.3f, -4.2f), V3(0.36f, 0.3f, 0.36f), Mats.EngineGlow);
            // ore crystals break through the pad
            Mat ore = Crystal();
            for (int k = 0; k < 5; k++)
            {
                float a = 0.6f + k * 1.31f;
                b.SetTransform(V3(Mathf.Cos(a) * 5.6f, 0.4f, Mathf.Sin(a) * 5.6f), V3(16f * Mathf.Sin(a * 3f), a * 57.3f, 14f * Mathf.Cos(a * 2f)));
                b.Cylinder(Vector3.zero, 0.42f, 0.3f, 0.9f + (k % 3) * 0.3f, 5, ore, false, false, false);
                b.Cylinder(V3(0f, 0.9f + (k % 3) * 0.3f, 0f), 0.3f, 0f, 0.5f, 5, ore, false, false, false);
                b.ResetTransform();
            }
        }

        static Mat Crystal()
        {
            return new Mat { color = new Color32(255, 186, 60, 0), roughness = 0.16f, emission = 2.6f, kind = SurfaceKind.Crystal };
        }

        static Mesh FieldMarker(MeshBuilder b)
        {
            // A cluster of glowing ore crystals in a ring of broken rock: a place worth fighting for, readable from
            // far away, low enough in the middle that the Extractor's pad covers it.
            Mat rock = Mats.Kind(SurfaceKind.Rock, 92, 84, 76), ore = Crystal(), oreDeep = Crystal().Shade(0.72f);
            b.Lathe(V3(0f, -0.5f, 0f), new[] { R(7.2f, 0f), R(6.4f, 0.55f), R(0f, 0.62f) }, 12, rock, false, false);
            var rnd = new System.Random(77);
            for (int k = 0; k < 9; k++)
            {
                float a = k * Mathf.PI * 2f / 9f + (float)rnd.NextDouble() * 0.3f, r = 5.4f + (float)rnd.NextDouble() * 1.2f;
                b.Blob(V3(Mathf.Cos(a) * r, 0.2f, Mathf.Sin(a) * r), V3(0.9f, 0.6f, 0.8f) * (0.7f + (float)rnd.NextDouble() * 0.8f), 3, 5, 0.5f, 30 + k, rock);
            }
            for (int k = 0; k < 13; k++)
            {
                float a = k * 2.4f, r = k < 5 ? 1.6f + k * 0.25f : 3.6f + (k % 4) * 0.55f;
                float height = (k < 5 ? 2.6f : 1.5f) + (float)rnd.NextDouble() * 1.6f, radius = 0.42f + (float)rnd.NextDouble() * 0.36f;
                b.SetTransform(V3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), V3(22f * Mathf.Sin(a * 3f), a * 57.3f, 20f * Mathf.Cos(a * 2f)));
                Mat m = k % 3 == 0 ? oreDeep : ore;
                b.Cylinder(Vector3.zero, radius, radius * 0.8f, height, 6, m, false, false, false);
                b.Cylinder(V3(0f, height, 0f), radius * 0.8f, 0f, radius * 1.5f, 6, m, false, false, false);
                b.ResetTransform();
            }
            return b.Build("FieldMarker");
        }

        /// <summary>Scaffolding around a building site: poles, rails and braces (drawn until the building is complete).</summary>
        static void Scaffold(MeshBuilder b, float half, float height)
        {
            Mat pole = Mats.Paint(150, 152, 150, 0.8f, 0.4f), plank = Mats.Paint(150, 120, 70, 0f, 0.8f);
            int bays = Mathf.Max(2, Mathf.RoundToInt(half * 2f / 6.5f));
            int levels = Mathf.Max(2, Mathf.RoundToInt(height / 3.2f));
            float step = half * 2f / bays, rise = height / levels;
            for (int side = 0; side < 4; side++)
            {
                Quaternion q = Quaternion.Euler(0f, side * 90f, 0f);
                for (int i = 0; i <= bays; i++)
                {
                    float x = -half + i * step;
                    b.Beam(q * V3(x, 0.4f, half), q * V3(x, height + 0.8f, half), 0.16f, pole);
                    if (i == bays) continue;
                    for (int l = 1; l <= levels; l++)
                    {
                        b.Beam(q * V3(x, l * rise, half), q * V3(x + step, l * rise, half), 0.12f, pole);
                        if ((i + l + side) % 2 == 0) b.Beam(q * V3(x, (l - 1) * rise + 0.4f, half), q * V3(x + step, l * rise, half), 0.08f, pole);
                        if ((i + l) % 3 != 0)
                        {
                            Vector3 c = q * V3(x + step * 0.5f, l * rise - 0.12f, half - 0.5f);
                            Vector3 size = side % 2 == 0 ? V3(step * 0.94f, 0.08f, 1.0f) : V3(1.0f, 0.08f, step * 0.94f);
                            b.Box(c, size, plank);
                        }
                    }
                }
            }
        }

        /// <summary>Quad in the xy plane (-0.5 .. 0.5), optionally tessellated: sprites that follow the terrain need inner vertices.</summary>
        static Mesh Quad(int cells)
        {
            int n = cells + 1;
            var verts = new Vector3[n * n];
            var tris = new int[cells * cells * 6];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                    verts[y * n + x] = new Vector3(x / (float)cells - 0.5f, y / (float)cells - 0.5f, 0f);
            int t = 0;
            for (int y = 0; y < cells; y++)
                for (int x = 0; x < cells; x++)
                {
                    int i = y * n + x;
                    tris[t++] = i; tris[t++] = i + n; tris[t++] = i + n + 1;
                    tris[t++] = i; tris[t++] = i + n + 1; tris[t++] = i + 1;
                }
            var m = new Mesh { name = "Quad" + cells };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            m.UploadMeshData(true);
            return m;
        }

        /// <summary>Flat grid in 0..1 for one terrain node, with a ring of skirt vertices (y = -1) around it.</summary>
        public static Mesh TerrainGrid(int quads)
        {
            int n = quads + 1, ring = n + 2;
            var verts = new Vector3[ring * ring];
            var tris = new int[(ring - 1) * (ring - 1) * 6];
            for (int z = 0; z < ring; z++)
                for (int x = 0; x < ring; x++)
                {
                    // The outermost ring repeats the border positions and is flagged as skirt.
                    bool skirt = x == 0 || z == 0 || x == ring - 1 || z == ring - 1;
                    float fx = Mathf.Clamp(x - 1, 0, quads) / (float)quads, fz = Mathf.Clamp(z - 1, 0, quads) / (float)quads;
                    verts[z * ring + x] = new Vector3(fx, skirt ? -1f : 0f, fz);
                }
            int t = 0;
            for (int z = 0; z < ring - 1; z++)
                for (int x = 0; x < ring - 1; x++)
                {
                    int i = z * ring + x;
                    tris[t++] = i; tris[t++] = i + ring; tris[t++] = i + ring + 1;
                    tris[t++] = i; tris[t++] = i + ring + 1; tris[t++] = i + 1;
                }
            var m = new Mesh { name = "TerrainGrid" };
            m.SetVertices(verts);
            m.SetTriangles(tris, 0);
            m.bounds = new Bounds(Vector3.zero, Vector3.one * 100000f);
            m.UploadMeshData(true);
            return m;
        }
    }
}
