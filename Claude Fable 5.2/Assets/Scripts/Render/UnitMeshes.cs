using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Procedural models of the 13 unit types (W-32, V-09): a detailed mesh for close views (hull plates, hatches,
    /// antennas, lamps, running gear, animated turret / wheels / legs) and a few-box mesh with the same silhouette
    /// for the middle distance (V-11). Ground units and the Main Robot are here, aircraft and ships in
    /// UnitMeshes.AirSea.cs. All sizes in metres; the origin is on the ground (water line / flight level).
    /// </summary>
    public static partial class UnitMeshes
    {
        public static Mesh[] detail;     // indexed by UnitType (units only)
        public static Mesh[] simple;
        public static int[] detailTriangles, simpleTriangles;

        static Vector3 V3(float x, float y, float z) { return new Vector3(x, y, z); }
        static Vector2 V2(float z, float y) { return new Vector2(z, y); }

        public static void Build()
        {
            if (detail != null) return;
            detail = new Mesh[Types.UnitCount];
            simple = new Mesh[Types.UnitCount];
            detailTriangles = new int[Types.UnitCount];
            simpleTriangles = new int[Types.UnitCount];
            var b = new MeshBuilder();
            MainRobot(b); Tank(b); Artillery(b); Apc(b); Infantry(b); MobileAA(b); Scout(b);
            Fighter(b); Bomber(b); AirRecon(b); Cruiser(b); Destroyer(b); Battleship(b);
        }

        static void Set(MeshBuilder b, UnitType t, bool isDetail)
        {
            int tris = b.TriangleCount;
            Mesh m = b.Build(t + (isDetail ? "_detail" : "_simple"));
            if (isDetail) { detail[(int)t] = m; detailTriangles[(int)t] = tris; }
            else { simple[(int)t] = m; simpleTriangles[(int)t] = tris; }
        }

        static void MainRobot(MeshBuilder b)
        {
            // Walking commander, 11 m tall: two legs that stride, a torso that turns to the target, arm cannon,
            // construction arm, shoulder pods, reactor pack.
            for (int s = -1; s <= 1; s += 2)
            {
                var hip = V3(s * 1.65f, 5.0f, 0f);
                b.Part(AnimKind.Leg, hip, s > 0 ? 0f : Mathf.PI, MeshBuilder.LegParam(0.36f, 1.27f));
                b.Wheel(hip, 0.82f, 1.25f, 10, Mats.HullLight);
                b.Tapered(V3(s * 1.65f, 3.85f, 0.05f), V3(1.25f, 2.3f, 1.7f), 1.12f, 1.1f, 0f, Mats.Plate);
                b.Box(V3(s * 1.65f, 4.0f, 0.92f), V3(0.9f, 1.5f, 0.16f), Mats.TeamPlate);
                b.Wheel(V3(s * 1.65f, 2.75f, 0.1f), 0.62f, 1.35f, 10, Mats.HullDark);
                b.Tapered(V3(s * 1.65f, 1.55f, 0f), V3(1.1f, 2.3f, 1.35f), 1.15f, 1.15f, 0.1f, Mats.HullMid);
                b.Box(V3(s * 1.65f, 1.7f, 0.74f), V3(0.8f, 1.5f, 0.14f), Mats.TeamDark);
                b.Rod(V3(s * 1.65f, 0.6f, -0.75f), V3(s * 1.65f, 2.5f, -0.6f), 0.11f, 6, Mats.Steel);
                b.Extrude(new[] { V2(-1.25f, 0f), V2(-1.25f, 0.5f), V2(-0.3f, 0.82f), V2(1.0f, 0.82f), V2(2.05f, 0.34f), V2(2.05f, 0f) }, s * 1.65f - 0.92f, s * 1.65f + 0.92f, Mats.HullDark);
                b.Box(V3(s * 1.65f, 0.86f, 0.35f), V3(1.3f, 0.1f, 1.1f), Mats.Hazard);
                b.EndPart();
            }
            b.Box(V3(0f, 5.0f, 0f), V3(2.1f, 1.1f, 2.0f), Mats.Plate);
            b.Box(V3(0f, 4.55f, 1.02f), V3(1.5f, 0.5f, 0.2f), Mats.Grille);

            var waist = V3(0f, 5.6f, 0f);
            b.Part(AnimKind.Turret, waist);
            b.Lathe(waist, new[] { V2x(1.45f, 0f), V2x(1.45f, 0.18f), V2x(1.2f, 0.3f), V2x(1.2f, 0.55f) }, 12, Mats.Steel, false, false);
            b.Extrude(new[] { V2(-1.85f, 6.1f), V2(-2.05f, 8.5f), V2(-1.2f, 9.25f), V2(0.9f, 9.25f), V2(1.95f, 8.2f), V2(1.75f, 6.5f), V2(1.0f, 6.1f) }, -2.25f, 2.25f, Mats.Plate);
            b.SetTransform(V3(0f, 7.35f, 1.9f), V3(-8f, 0f, 0f));
            b.Box(Vector3.zero, V3(3.3f, 1.5f, 0.22f), Mats.TeamPlate);
            b.Box(V3(0f, 0.2f, 0.14f), V3(1.1f, 0.5f, 0.1f), Mats.Grille);
            b.ResetTransform();
            b.SetTransform(V3(0f, 8.65f, 1.52f), V3(-40f, 0f, 0f));
            b.Box(Vector3.zero, V3(1.7f, 0.95f, 0.18f), Mats.Glass.Glow(0.7f));
            b.ResetTransform();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 1.15f, 6.45f, 1.84f), V3(0.36f, 0.2f, 0.12f), Mats.HeadLamp);
                // shoulder pods with missile tubes
                b.Wheel(V3(s * 2.5f, 8.3f, 0f), 0.85f, 0.9f, 10, Mats.HullDark);
                b.Tapered(V3(s * 3.55f, 8.35f, 0f), V3(1.9f, 1.9f, 2.7f), 0.86f, 0.9f, 0f, Mats.TeamPlate);
                b.Box(V3(s * 3.55f, 8.45f, 1.36f), V3(1.5f, 1.3f, 0.1f), Mats.Grille);
                b.Box(V3(s * 3.55f, 9.36f, -0.2f), V3(1.2f, 0.14f, 1.6f), Mats.HullDark);
                b.Box(V3(s * 4.45f, 8.9f, 1.0f), V3(0.14f, 0.2f, 0.3f), Mats.TeamGlow);
            }
            // head with a glowing visor
            b.Tapered(V3(0f, 9.75f, 0.25f), V3(1.35f, 0.95f, 1.55f), 0.8f, 0.8f, -0.1f, Mats.HullMid);
            b.Box(V3(0f, 9.78f, 1.04f), V3(1.0f, 0.24f, 0.1f), Mats.TeamLamp(3.2f));
            ModelKit.Antenna(b, V3(-0.5f, 10.2f, -0.3f), 2.2f);
            ModelKit.Antenna(b, V3(0.45f, 10.2f, -0.4f), 1.4f, false);
            // reactor pack with exhaust stacks
            b.Box(V3(0f, 7.6f, -2.35f), V3(3.1f, 2.6f, 1.1f), Mats.HullDark.Panels(1.0f));
            b.Box(V3(0f, 7.6f, -2.93f), V3(2.3f, 1.6f, 0.08f), Mats.Grille);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Lathe(V3(s * 1.05f, 8.9f, -2.4f), new[] { V2x(0.3f, 0f), V2x(0.3f, 0.9f), V2x(0.38f, 0.95f), V2x(0.38f, 1.15f), V2x(0.26f, 1.15f) }, 8, Mats.Gun, true, false);
                b.Cylinder(V3(s * 1.05f, 9.95f, -2.4f), 0.26f, 0.26f, 0.02f, 8, Mats.EngineGlow, false, true);
            }
            // right arm: heavy cannon
            b.Box(V3(3.55f, 6.75f, 0.1f), V3(1.3f, 1.5f, 2.4f), Mats.Plate);
            b.Box(V3(3.55f, 7.56f, 0.1f), V3(0.9f, 0.14f, 1.8f), Mats.TeamDark);
            b.Box(V3(3.55f, 6.2f, 1.0f), V3(0.9f, 0.3f, 0.5f), Mats.Hazard);
            // left arm: construction manipulator with a welding head
            b.Tapered(V3(-3.55f, 6.5f, 0.2f), V3(1.1f, 2.2f, 1.3f), 1.1f, 1.1f, 0f, Mats.HullMid);
            b.Wheel(V3(-3.55f, 5.3f, 0.45f), 0.5f, 1.2f, 8, Mats.HullDark);
            b.SetTransform(V3(-3.55f, 5.25f, 0.5f), V3(-55f, 0f, 0f));
            b.Box(V3(0f, 0f, 1.1f), V3(0.8f, 0.8f, 2.0f), Mats.Plate);
            b.Tapered(V3(0.3f, 0f, 2.5f), V3(0.2f, 0.7f, 0.9f), 1f, 0.4f, 0.2f, Mats.Steel);
            b.Tapered(V3(-0.3f, 0f, 2.5f), V3(0.2f, 0.7f, 0.9f), 1f, 0.4f, 0.2f, Mats.Steel);
            b.Box(V3(0f, 0f, 2.2f), V3(0.3f, 0.3f, 0.3f), Mats.Lamp(120, 220, 255, 3.5f, 6f));
            b.ResetTransform();
            b.Part(AnimKind.Turret, waist, 0f, 0.55f);
            ModelKit.Cannon(b, V3(3.55f, 6.75f, 1.1f), 0.36f, 4.7f, true);
            b.EndPart();
            Set(b, UnitType.MainRobot, true);

            for (int s = -1; s <= 1; s += 2)
            {
                b.Part(AnimKind.Leg, V3(s * 1.65f, 5.0f, 0f), s > 0 ? 0f : Mathf.PI, MeshBuilder.LegParam(0.36f, 1.27f));
                b.Box(V3(s * 1.65f, 2.5f, 0f), V3(1.3f, 5.0f, 1.8f), Mats.HullDark);
                b.EndPart();
            }
            b.Part(AnimKind.Turret, waist);
            b.Box(V3(0f, 7.3f, 0f), V3(7.6f, 4.0f, 3.2f), Mats.TeamBright);
            b.Box(V3(0f, 9.8f, 0.2f), V3(1.5f, 1.2f, 1.6f), Mats.HullMid);
            b.Box(V3(3.55f, 6.8f, 2.6f), V3(0.9f, 0.9f, 5.0f), Mats.Gun);
            b.EndPart();
            Set(b, UnitType.MainRobot, false);
        }

        /// <summary>Lathe profile point: (radius, height).</summary>
        static Vector2 V2x(float radius, float height) { return new Vector2(radius, height); }

        static void Tank(MeshBuilder b)
        {
            ModelKit.TrackPair(b, 1.62f, 0.78f, 3.45f, 1.02f, 5, Mats.HullMid);
            b.Extrude(new[] { V2(-3.25f, 0.42f), V2(-3.35f, 1.18f), V2(-2.9f, 1.52f), V2(1.75f, 1.52f), V2(3.35f, 1.0f), V2(3.1f, 0.42f) }, -1.22f, 1.22f, Mats.Plate);
            b.Box(V3(0f, 1.34f, -0.6f), V3(4.0f, 0.34f, 4.4f), Mats.Plate);
            b.SetTransform(V3(0f, 1.3f, 2.55f), V3(18f, 0f, 0f));
            b.Box(Vector3.zero, V3(2.3f, 0.06f, 1.2f), Mats.TeamPlate);
            b.Box(V3(0f, 0.1f, 0.1f), V3(0.6f, 0.14f, 0.5f), Mats.HullDark);
            b.ResetTransform();
            b.Box(V3(0f, 1.54f, -2.3f), V3(2.2f, 0.07f, 1.3f), Mats.Grille);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 1.62f, 1.36f, -1.9f), V3(0.62f, 0.32f, 1.3f), Mats.HullDark.Panels(0.65f));
                b.Box(V3(s * 1.62f, 1.3f, 1.2f), V3(0.7f, 0.2f, 1.0f), Mats.TeamDark);
                b.Box(V3(s * 0.95f, 1.24f, 3.06f), V3(0.24f, 0.16f, 0.1f), Mats.HeadLamp);
                b.Rod(V3(s * 0.8f, 1.2f, -3.3f), V3(s * 0.8f, 1.2f, -3.65f), 0.12f, 6, Mats.Gun);
                b.Box(V3(s * 1.7f, 1.2f, -3.36f), V3(0.2f, 0.12f, 0.06f), Mats.Lamp(255, 50, 30, 2.2f));
            }
            b.Rod(V3(-1.3f, 1.6f, 0.6f), V3(-1.3f, 1.6f, 2.3f), 0.05f, 4, Mats.Gun);        // tow cable
            var ring = V3(0f, 1.52f, -0.25f);
            b.Lathe(ring, new[] { V2x(1.3f, 0f), V2x(1.3f, 0.12f), V2x(1.15f, 0.14f) }, 12, Mats.HullDark, false, false);
            b.Part(AnimKind.Turret, ring);
            b.Extrude(new[] { V2(-1.95f, 1.66f), V2(-1.85f, 2.34f), V2(0.45f, 2.46f), V2(1.3f, 2.18f), V2(1.45f, 1.66f) }, -1.2f, 1.2f, Mats.Plate);
            b.Box(V3(0f, 2.44f, -0.75f), V3(1.7f, 0.06f, 1.9f), Mats.TeamPlate);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 1.28f, 2.02f, -0.5f), V3(0.16f, 0.5f, 2.0f), Mats.TeamDark);
                for (int k = 0; k < 3; k++) b.Rod(V3(s * 1.1f, 2.0f + k * 0.01f, 1.0f - k * 0.2f), V3(s * 1.45f, 2.25f, 1.25f - k * 0.2f), 0.06f, 5, Mats.Gun);
            }
            b.Box(V3(0f, 2.0f, -2.2f), V3(2.0f, 0.5f, 0.55f), Mats.HullDark.Panels(0.5f));
            b.Box(V3(0f, 2.02f, 1.4f), V3(1.05f, 0.62f, 0.5f), Mats.HullDark);
            b.Lathe(V3(-0.55f, 2.44f, -0.7f), new[] { V2x(0.42f, 0f), V2x(0.42f, 0.2f), V2x(0.36f, 0.24f) }, 8, Mats.HullMid, false, false);
            ModelKit.Hatch(b, V3(-0.55f, 2.66f, -0.7f), 0.36f);
            ModelKit.Hatch(b, V3(0.55f, 2.46f, -0.5f), 0.3f);
            b.Box(V3(0.55f, 2.6f, 0.3f), V3(0.3f, 0.22f, 0.3f), Mats.Glass);
            ModelKit.Antenna(b, V3(-0.95f, 2.4f, -1.75f), 1.7f);
            b.Rod(V3(0.42f, 2.05f, 1.6f), V3(0.42f, 2.05f, 2.5f), 0.04f, 4, Mats.Gun);
            b.Part(AnimKind.Turret, ring, 0f, 0.45f);
            ModelKit.Cannon(b, V3(0f, 2.02f, 1.55f), 0.13f, 3.9f, true);
            b.EndPart();
            Set(b, UnitType.Tank, true);

            b.Box(V3(0f, 0.8f, 0f), V3(4.0f, 1.5f, 6.9f), Mats.HullMid);
            b.Part(AnimKind.Turret, ring);
            b.Tapered(V3(0f, 2.02f, -0.25f), V3(2.5f, 0.85f, 3.1f), 0.8f, 0.8f, -0.1f, Mats.TeamBright);
            b.Box(V3(0f, 2.02f, 3.3f), V3(0.3f, 0.3f, 3.9f), Mats.Gun);
            b.EndPart();
            Set(b, UnitType.Tank, false);
        }

        static void Artillery(MeshBuilder b)
        {
            // Tracked howitzer: open fighting compartment at the rear, long barrel raised for indirect fire.
            ModelKit.TrackPair(b, 1.5f, 0.7f, 3.2f, 0.95f, 5, Mats.HullMid);
            b.Extrude(new[] { V2(-3.1f, 0.4f), V2(-3.15f, 1.3f), V2(1.6f, 1.42f), V2(3.1f, 0.95f), V2(2.9f, 0.4f) }, -1.15f, 1.15f, Mats.Plate);
            b.Box(V3(0f, 1.3f, 1.3f), V3(3.6f, 0.26f, 2.2f), Mats.Plate);
            b.Box(V3(0f, 1.46f, 1.9f), V3(1.6f, 0.07f, 0.9f), Mats.Grille);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 0.9f, 1.15f, 2.86f), V3(0.24f, 0.16f, 0.1f), Mats.HeadLamp);
                b.Box(V3(s * 1.5f, 1.22f, 0.9f), V3(0.6f, 0.18f, 1.4f), Mats.TeamDark);
                // recoil spades
                b.Beam(V3(s * 1.1f, 1.0f, -3.0f), V3(s * 1.25f, 0.25f, -4.0f), 0.16f, Mats.HullDark);
                b.Box(V3(s * 1.25f, 0.22f, -4.05f), V3(0.9f, 0.5f, 0.12f), Mats.Steel);
                // ammunition racks
                b.Box(V3(s * 1.25f, 1.75f, -2.0f), V3(0.6f, 0.75f, 1.6f), Mats.HullDark.Panels(0.4f));
                for (int k = 0; k < 3; k++) b.Cylinder(V3(s * 1.25f, 2.12f, -2.5f + k * 0.5f), 0.14f, 0.1f, 0.36f, 6, Mats.Paint(196, 150, 60, 0.9f, 0.35f));
            }
            b.Box(V3(0f, 1.45f, -1.6f), V3(2.9f, 0.1f, 2.9f), Mats.HullDark.Panels(0.7f));
            b.Rod(V3(-1.4f, 1.5f, -3.0f), V3(-1.4f, 2.3f, -3.0f), 0.04f, 4, Mats.Steel);
            b.Rod(V3(1.4f, 1.5f, -3.0f), V3(1.4f, 2.3f, -3.0f), 0.04f, 4, Mats.Steel);
            b.Rod(V3(-1.4f, 2.3f, -3.0f), V3(1.4f, 2.3f, -3.0f), 0.04f, 4, Mats.Steel);
            var mount = V3(0f, 1.5f, -0.9f);
            b.Lathe(mount, new[] { V2x(1.0f, 0f), V2x(1.0f, 0.16f), V2x(0.85f, 0.2f) }, 10, Mats.HullDark, false, false);
            b.Part(AnimKind.Turret, mount);
            b.Tapered(V3(0f, 2.15f, -0.75f), V3(2.5f, 1.2f, 0.25f), 0.86f, 1f, -0.3f, Mats.TeamPlate);     // gun shield
            b.Box(V3(0f, 1.95f, -1.1f), V3(1.0f, 0.7f, 1.5f), Mats.HullMid);
            b.Wheel(V3(0f, 2.2f, -1.0f), 0.45f, 1.3f, 8, Mats.HullDark);
            b.Box(V3(-0.75f, 2.3f, -1.5f), V3(0.3f, 0.3f, 0.5f), Mats.Glass);
            ModelKit.Antenna(b, V3(0.9f, 2.7f, -0.8f), 1.5f);
            b.Part(AnimKind.Turret, mount, 0f, 0.6f);
            b.SetTransform(V3(0f, 2.2f, -1.0f), V3(-32f, 0f, 0f));
            ModelKit.Cannon(b, V3(0f, 0f, 0.2f), 0.17f, 6.2f, true);
            b.Box(V3(0f, -0.3f, 1.5f), V3(0.5f, 0.3f, 2.4f), Mats.HullDark);
            b.ResetTransform();
            b.EndPart();
            Set(b, UnitType.Artillery, true);

            b.Box(V3(0f, 0.75f, 0f), V3(3.7f, 1.4f, 6.5f), Mats.HullMid);
            b.Part(AnimKind.Turret, mount);
            b.Box(V3(0f, 2.1f, -1.2f), V3(2.5f, 1.2f, 1.6f), Mats.TeamBright);
            b.SetTransform(V3(0f, 2.2f, -1.0f), V3(-32f, 0f, 0f));
            b.Box(V3(0f, 0f, 3.2f), V3(0.42f, 0.42f, 6.2f), Mats.Gun);
            b.ResetTransform();
            b.EndPart();
            Set(b, UnitType.Artillery, false);
        }

        static void Apc(MeshBuilder b)
        {
            // Eight-wheeled carrier with a sloped nose and a machine-gun turret.
            ModelKit.Wheels(b, 1.42f, 0.6f, 0.5f, new[] { -2.25f, -0.8f, 0.75f, 2.2f });
            b.Box(V3(0f, 0.72f, 0f), V3(2.2f, 0.5f, 6.0f), Mats.HullDark);
            b.Extrude(new[] { V2(-3.1f, 0.9f), V2(-3.1f, 1.95f), V2(-2.7f, 2.35f), V2(1.5f, 2.35f), V2(2.55f, 1.8f), V2(3.1f, 1.3f), V2(2.9f, 0.9f) }, -1.25f, 1.25f, Mats.Plate);
            b.Box(V3(0f, 2.37f, -0.9f), V3(1.7f, 0.05f, 2.8f), Mats.TeamPlate);
            b.SetTransform(V3(0f, 2.1f, 2.05f), V3(27.6f, 0f, 0f));
            b.Box(V3(-0.55f, 0.04f, 0f), V3(0.8f, 0.05f, 0.7f), Mats.Glass);
            b.Box(V3(0.55f, 0.04f, 0f), V3(0.8f, 0.05f, 0.7f), Mats.Glass);
            b.ResetTransform();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 1.29f, 1.9f, -0.5f), V3(0.08f, 0.4f, 4.4f), Mats.TeamBright);
                b.Box(V3(s * 1.3f, 1.3f, -0.2f), V3(0.1f, 0.5f, 5.6f), Mats.HullMid.Panels(1.4f));
                for (int k = 0; k < 3; k++) b.Box(V3(s * 1.31f, 2.08f, -1.9f + k * 1.1f), V3(0.06f, 0.16f, 0.4f), Mats.Glass);
                b.Box(V3(s * 0.95f, 1.45f, 3.02f), V3(0.26f, 0.18f, 0.1f), Mats.HeadLamp);
                b.Box(V3(s * 1.0f, 1.5f, -3.12f), V3(0.2f, 0.14f, 0.06f), Mats.Lamp(255, 50, 30, 2.2f));
                ModelKit.Hatch(b, V3(s * 0.6f, 2.37f, 1.05f), 0.3f);
            }
            b.Box(V3(0f, 1.5f, -3.12f), V3(1.3f, 1.1f, 0.08f), Mats.HullDark.Panels(0.65f));       // rear door
            b.Rod(V3(1.3f, 1.2f, -2.9f), V3(1.3f, 2.5f, -2.9f), 0.07f, 5, Mats.Gun);             // exhaust
            ModelKit.Antenna(b, V3(-0.95f, 2.35f, -2.6f), 1.8f);
            var ring = V3(0f, 2.37f, 0.1f);
            b.Lathe(ring, new[] { V2x(0.75f, 0f), V2x(0.75f, 0.1f) }, 10, Mats.HullDark, false, true);
            b.Part(AnimKind.Turret, ring);
            b.Lathe(ring + Vector3.up * 0.1f, new[] { V2x(0.68f, 0f), V2x(0.6f, 0.42f), V2x(0.4f, 0.5f), V2x(0f, 0.5f) }, 8, Mats.TeamBright, false, false);
            b.Box(V3(0f, 2.7f, 0.65f), V3(0.6f, 0.34f, 0.3f), Mats.HullDark);
            b.Box(V3(-0.5f, 2.98f, 0.2f), V3(0.2f, 0.16f, 0.24f), Mats.HeadLamp);
            b.Part(AnimKind.Turret, ring, 0f, 0.12f);
            b.Rod(V3(0.14f, 2.72f, 0.7f), V3(0.14f, 2.72f, 2.3f), 0.05f, 5, Mats.Gun);
            b.Rod(V3(-0.14f, 2.72f, 0.7f), V3(-0.14f, 2.72f, 2.3f), 0.05f, 5, Mats.Gun);
            b.EndPart();
            Set(b, UnitType.Apc, true);

            b.Box(V3(0f, 1.45f, 0f), V3(2.7f, 1.9f, 6.2f), Mats.TeamBright);
            b.Box(V3(0f, 0.45f, 0f), V3(3.3f, 0.9f, 5.6f), Mats.Rubber);
            b.Part(AnimKind.Turret, ring);
            b.Box(V3(0f, 2.65f, 0.2f), V3(1.1f, 0.5f, 1.2f), Mats.HullMid);
            b.EndPart();
            Set(b, UnitType.Apc, false);
        }

        static void Infantry(MeshBuilder b)
        {
            // Humanoid robot: legs and arms swing while it walks, a launcher tube on the shoulder, a glowing visor.
            for (int s = -1; s <= 1; s += 2)
            {
                var hip = V3(s * 0.34f, 1.3f, 0f);
                b.Part(AnimKind.Leg, hip, s > 0 ? 0f : Mathf.PI, MeshBuilder.LegParam(0.55f, 0.5f));
                b.Tapered(V3(s * 0.34f, 0.98f, 0f), V3(0.36f, 0.66f, 0.42f), 1.15f, 1.15f, 0f, Mats.HullMid);
                b.Wheel(V3(s * 0.34f, 0.66f, 0.02f), 0.17f, 0.4f, 6, Mats.HullDark);
                b.Tapered(V3(s * 0.34f, 0.36f, 0f), V3(0.3f, 0.6f, 0.36f), 1.2f, 1.2f, 0f, Mats.HullDark);
                b.Box(V3(s * 0.34f, 0.08f, 0.1f), V3(0.36f, 0.16f, 0.62f), Mats.Gun);
                b.EndPart();
                var shoulder = V3(s * 0.74f, 2.3f, 0f);
                b.Part(AnimKind.Leg, shoulder, s > 0 ? Mathf.PI : 0f, MeshBuilder.LegParam(0.4f, 0.5f));
                b.Wheel(shoulder, 0.2f, 0.26f, 6, Mats.TeamDark);
                b.Box(V3(s * 0.78f, 1.95f, 0f), V3(0.24f, 0.56f, 0.28f), Mats.HullMid);
                b.Box(V3(s * 0.78f, 1.48f, 0.08f), V3(0.2f, 0.5f, 0.24f), Mats.HullDark);
                b.EndPart();
            }
            b.Box(V3(0f, 1.36f, 0f), V3(0.9f, 0.3f, 0.5f), Mats.HullDark);
            b.Tapered(V3(0f, 1.95f, 0f), V3(0.95f, 0.9f, 0.62f), 1.22f, 1.05f, 0f, Mats.HullMid);
            b.Box(V3(0f, 2.02f, 0.34f), V3(0.8f, 0.6f, 0.08f), Mats.TeamBright);
            b.Box(V3(0f, 2.45f, -0.02f), V3(1.2f, 0.12f, 0.6f), Mats.TeamDark);
            b.Tapered(V3(0f, 2.74f, 0.04f), V3(0.46f, 0.42f, 0.48f), 0.85f, 0.85f, 0f, Mats.HullLight);
            b.Box(V3(0f, 2.76f, 0.29f), V3(0.38f, 0.12f, 0.05f), Mats.TeamLamp(3.2f));
            b.Box(V3(0f, 1.95f, -0.48f), V3(0.66f, 0.8f, 0.34f), Mats.HullDark.Panels(0.3f));
            b.Rod(V3(-0.25f, 2.3f, -0.55f), V3(-0.25f, 3.4f, -0.6f), 0.018f, 4, Mats.Gun);
            b.LatheZ(V3(0.5f, 2.62f, -0.8f), new[] { V2x(0.15f, 0f), V2x(0.15f, 1.5f), V2x(0.19f, 1.52f), V2x(0.19f, 1.75f), V2x(0.12f, 1.75f) }, 6, Mats.Gun, true, false);
            b.Box(V3(0.5f, 2.62f, 0.2f), V3(0.36f, 0.06f, 0.3f), Mats.Hazard);
            Set(b, UnitType.Infantry, true);

            b.Box(V3(0f, 0.65f, 0f), V3(1.0f, 1.3f, 0.5f), Mats.HullDark);
            b.Box(V3(0f, 1.95f, 0f), V3(1.5f, 1.4f, 0.8f), Mats.TeamBright);
            b.Box(V3(0.5f, 2.6f, 0.2f), V3(0.3f, 0.3f, 1.6f), Mats.Gun);
            Set(b, UnitType.Infantry, false);
        }

        static void MobileAA(MeshBuilder b)
        {
            // Six-wheeled truck: cab in front, a spinning radar on the cab roof, a turning mount with four barrels.
            ModelKit.Wheels(b, 1.42f, 0.58f, 0.48f, new[] { -2.0f, 0f, 2.0f });
            b.Box(V3(0f, 0.72f, 0f), V3(2.2f, 0.44f, 5.8f), Mats.HullDark);
            b.Extrude(new[] { V2(-3.0f, 0.9f), V2(-3.0f, 1.55f), V2(1.15f, 1.55f), V2(1.4f, 2.3f), V2(2.5f, 2.3f), V2(3.0f, 1.6f), V2(3.0f, 0.9f) }, -1.25f, 1.25f, Mats.Plate);
            b.SetTransform(V3(0f, 1.97f, 2.77f), V3(54.5f, 0f, 0f));
            b.Box(V3(0f, 0.04f, 0f), V3(2.0f, 0.05f, 0.62f), Mats.Glass);
            b.ResetTransform();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(V3(s * 1.27f, 1.95f, 1.95f), V3(0.06f, 0.4f, 0.8f), Mats.Glass);
                b.Box(V3(s * 1.28f, 1.25f, -0.9f), V3(0.08f, 0.36f, 3.8f), Mats.TeamBright);
                b.Box(V3(s * 0.95f, 1.2f, 3.02f), V3(0.26f, 0.18f, 0.1f), Mats.HeadLamp);
                b.Box(V3(s * 1.0f, 1.2f, -3.02f), V3(0.2f, 0.14f, 0.06f), Mats.Lamp(255, 50, 30, 2.2f));
                b.Box(V3(s * 1.1f, 1.72f, -2.4f), V3(0.5f, 0.34f, 1.0f), Mats.HullDark.Panels(0.5f));
            }
            b.Box(V3(0f, 2.33f, 1.95f), V3(2.2f, 0.06f, 1.2f), Mats.TeamPlate);
            var dish = V3(0f, 2.36f, 1.95f);
            b.Cylinder(dish, 0.12f, 0.12f, 0.5f, 6, Mats.Gun);
            b.Part(AnimKind.SpinY, dish, 2.6f);
            b.SetTransform(dish + V3(0f, 0.75f, 0f), V3(-72f, 0f, 0f));
            b.Lathe(Vector3.zero, new[] { V2x(0f, 0f), V2x(0.5f, 0.1f), V2x(0.85f, 0.32f), V2x(0.8f, 0.34f), V2x(0.45f, 0.14f), V2x(0f, 0.06f) }, 10, Mats.HullLight, false, false);
            b.Rod(V3(0f, 0.1f, 0f), V3(0f, 0.55f, 0f), 0.03f, 4, Mats.Gun);
            b.ResetTransform();
            b.EndPart();
            var ring = V3(0f, 1.55f, -0.9f);
            b.Lathe(ring, new[] { V2x(1.15f, 0f), V2x(1.15f, 0.14f) }, 12, Mats.HullDark, false, true);
            b.Part(AnimKind.Turret, ring);
            b.Lathe(ring + Vector3.up * 0.14f, new[] { V2x(1.05f, 0f), V2x(1.05f, 0.25f), V2x(0.9f, 0.34f), V2x(0f, 0.34f) }, 10, Mats.TeamBright, false, false);
            b.Box(V3(0f, 2.45f, -1.0f), V3(0.7f, 0.9f, 1.1f), Mats.HullMid.Panels(0.45f));
            for (int s = -1; s <= 1; s += 2)
            {
                b.Wheel(V3(s * 0.72f, 2.5f, -1.0f), 0.42f, 0.5f, 8, Mats.TeamDark);          // ammunition drums
                b.Box(V3(s * 0.72f, 2.0f, -1.0f), V3(0.3f, 0.5f, 0.5f), Mats.HullDark);
            }
            b.Box(V3(0f, 2.95f, -1.25f), V3(0.4f, 0.26f, 0.4f), Mats.Glass);
            b.Part(AnimKind.Turret, ring, 0f, 0.16f);
            for (int s = -1; s <= 1; s += 2)
                for (int k = 0; k < 2; k++)
                {
                    b.SetTransform(V3(s * 0.74f, 2.38f + k * 0.26f, -0.75f), V3(-50f, 0f, 0f));
                    b.LatheZ(Vector3.zero, new[] { V2x(0.09f, 0f), V2x(0.09f, 0.4f), V2x(0.055f, 0.45f), V2x(0.055f, 2.7f), V2x(0.085f, 2.72f), V2x(0.085f, 3.0f), V2x(0.04f, 3.0f) }, 6, Mats.Gun, true, false);
                    b.ResetTransform();
                }
            b.EndPart();
            Set(b, UnitType.MobileAA, true);

            b.Box(V3(0f, 1.0f, 0f), V3(3.1f, 1.9f, 6.0f), Mats.HullMid);
            b.Part(AnimKind.Turret, ring);
            b.Box(V3(0f, 2.2f, -0.9f), V3(1.9f, 0.7f, 1.9f), Mats.TeamBright);
            b.SetTransform(V3(0f, 2.5f, -0.75f), V3(-50f, 0f, 0f));
            b.Box(V3(0f, 0f, 1.5f), V3(1.6f, 0.4f, 3.0f), Mats.Gun);
            b.ResetTransform();
            b.EndPart();
            Set(b, UnitType.MobileAA, false);
        }

        static void Scout(MeshBuilder b)
        {
            // Small, low buggy: roll cage, sensor mast with a spinning head, a light machine gun.
            ModelKit.Wheels(b, 0.95f, 0.5f, 0.38f, new[] { -1.2f, 1.2f }, 8);
            b.Extrude(new[] { V2(-1.75f, 0.42f), V2(-1.75f, 0.98f), V2(-0.5f, 1.06f), V2(0.25f, 0.98f), V2(1.75f, 0.7f), V2(1.8f, 0.42f) }, -0.72f, 0.72f, Mats.TeamPlate);
            b.Box(V3(0f, 0.5f, 0f), V3(1.3f, 0.2f, 3.3f), Mats.HullDark);
            b.SetTransform(V3(0f, 1.2f, 0.2f), V3(-55f, 0f, 0f));
            b.Box(Vector3.zero, V3(1.3f, 0.5f, 0.05f), Mats.Glass);
            b.ResetTransform();
            for (int s = -1; s <= 1; s += 2)
            {
                b.Rod(V3(s * 0.68f, 1.0f, 0.1f), V3(s * 0.62f, 1.75f, -0.35f), 0.04f, 4, Mats.Gun);
                b.Rod(V3(s * 0.62f, 1.75f, -0.35f), V3(s * 0.62f, 1.7f, -1.2f), 0.04f, 4, Mats.Gun);
                b.Rod(V3(s * 0.62f, 1.7f, -1.2f), V3(s * 0.68f, 1.0f, -1.6f), 0.04f, 4, Mats.Gun);
                b.Box(V3(s * 0.95f, 1.02f, 1.2f), V3(0.46f, 0.06f, 1.1f), Mats.HullDark);
                b.Box(V3(s * 0.95f, 1.02f, -1.2f), V3(0.46f, 0.06f, 1.1f), Mats.HullDark);
                b.Box(V3(s * 0.5f, 0.78f, 1.78f), V3(0.2f, 0.14f, 0.08f), Mats.HeadLamp);
            }
            b.Rod(V3(-0.62f, 1.75f, -0.35f), V3(0.62f, 1.75f, -0.35f), 0.04f, 4, Mats.Gun);
            b.Rod(V3(-0.62f, 1.7f, -1.2f), V3(0.62f, 1.7f, -1.2f), 0.04f, 4, Mats.Gun);
            b.Box(V3(0f, 1.0f, -0.75f), V3(1.0f, 0.5f, 0.3f), Mats.HullDark);                // seat
            b.Box(V3(0f, 1.2f, -1.55f), V3(0.9f, 0.3f, 0.34f), Mats.HullMid.Panels(0.3f));    // fuel can
            var mast = V3(-0.5f, 1.7f, -1.2f);
            b.Rod(mast, mast + Vector3.up * 1.3f, 0.035f, 4, Mats.Gun);
            b.Part(AnimKind.SpinY, mast + Vector3.up * 1.3f, 3.2f);
            b.Box(mast + V3(0f, 1.36f, 0f), V3(0.5f, 0.16f, 0.2f), Mats.HullLight);
            b.Box(mast + V3(0f, 1.36f, 0.11f), V3(0.34f, 0.1f, 0.04f), Mats.TeamLamp(3.0f));
            b.EndPart();
            var pintle = V3(0.2f, 1.75f, -0.35f);
            b.Part(AnimKind.Turret, pintle, 0f, 0.06f);
            b.Box(pintle + V3(0f, 0.12f, 0.1f), V3(0.16f, 0.2f, 0.5f), Mats.HullDark);
            b.Rod(pintle + V3(0f, 0.14f, 0.3f), pintle + V3(0f, 0.14f, 1.4f), 0.035f, 5, Mats.Gun);
            b.EndPart();
            Set(b, UnitType.Scout, true);

            b.Box(V3(0f, 0.7f, 0f), V3(1.9f, 1.0f, 3.5f), Mats.TeamBright);
            b.Box(V3(0f, 1.5f, -0.8f), V3(1.3f, 0.6f, 0.9f), Mats.HullDark);
            Set(b, UnitType.Scout, false);
        }
    }
}
