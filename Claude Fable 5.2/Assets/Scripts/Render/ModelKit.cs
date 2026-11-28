using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// The material language of all models (V-01, V-09): gunmetal and grey armour with worn edges, dark tracks and
    /// rubber, blue-black glass, warm lamps and the team colour as an accent. One place, so every unit and building
    /// is made of the same stuff.
    /// </summary>
    public static class Mats
    {
        public static Mat Paint(int r, int g, int b, float metallic = 0.35f, float roughness = 0.52f, float panel = 0f, float wear = 0.6f)
        {
            return new Mat { color = new Color32((byte)r, (byte)g, (byte)b, 0), metallic = metallic, roughness = roughness, panel = panel, wear = wear, kind = SurfaceKind.Paint };
        }

        /// <summary>Team-coloured paint; `shade` (0..255) sets how bright it is.</summary>
        public static Mat Team(int shade, float panel = 0f, float roughness = 0.42f, float wear = 0.5f)
        {
            return new Mat { color = new Color32((byte)shade, (byte)shade, (byte)shade, 255), metallic = 0.25f, roughness = roughness, panel = panel, wear = wear, kind = SurfaceKind.Paint };
        }

        public static Mat Kind(float kind, int r, int g, int b, float panel = 0f, float wear = 0.5f, float roughness = 0.7f, float metallic = 0f)
        {
            return new Mat { color = new Color32((byte)r, (byte)g, (byte)b, 0), metallic = metallic, roughness = roughness, panel = panel, wear = wear, kind = kind };
        }

        /// <summary>Lamp; `blink` &gt; 0 blinks always (Hz), &lt; 0 only while a building works.</summary>
        public static Mat Lamp(int r, int g, int b, float strength, float blink = 0f)
        {
            return new Mat { color = new Color32((byte)r, (byte)g, (byte)b, 0), emission = strength, panel = blink, kind = SurfaceKind.Light, roughness = 0.3f };
        }

        public static Mat TeamLamp(float strength, float blink = 0f)
        {
            return new Mat { color = new Color32(255, 255, 255, 255), emission = strength, panel = blink, kind = SurfaceKind.Light, roughness = 0.3f };
        }

        // armour and structure
        public static readonly Mat HullDark = Paint(48, 52, 57, 0.55f, 0.50f, 0f, 0.75f);
        public static readonly Mat HullMid = Paint(88, 95, 102, 0.45f, 0.50f, 0f, 0.7f);
        public static readonly Mat HullLight = Paint(140, 146, 150, 0.40f, 0.48f, 0f, 0.6f);
        public static readonly Mat Plate = Paint(88, 95, 102, 0.45f, 0.50f, 1.15f, 0.7f);          // armour with panel lines
        public static readonly Mat PlateLight = Paint(140, 146, 150, 0.40f, 0.48f, 1.3f, 0.6f);
        public static readonly Mat Gun = Paint(34, 36, 40, 0.85f, 0.36f, 0f, 0.9f);
        public static readonly Mat Steel = Paint(120, 124, 128, 0.9f, 0.34f, 0f, 0.5f);
        public static readonly Mat Rubber = Paint(22, 22, 24, 0f, 0.92f, 0f, 0.1f);
        public static readonly Mat Track = Kind(SurfaceKind.Track, 44, 44, 46);
        public static readonly Mat Grille = Kind(SurfaceKind.Grille, 60, 62, 66, 0f, 0.4f, 0.6f, 0.5f);
        public static readonly Mat Glass = Kind(SurfaceKind.Glass, 40, 96, 128);
        public static readonly Mat Hazard = Kind(SurfaceKind.Hazard, 200, 150, 20, 0f, 0.6f, 0.6f, 0.2f);
        public static readonly Mat Rust = Paint(112, 66, 44, 0.3f, 0.8f, 0f, 0.3f);
        public static readonly Mat Soot = Paint(18, 17, 16, 0f, 0.95f, 0f, 0f);
        // team colour
        public static readonly Mat TeamBright = Team(225);
        public static readonly Mat TeamPlate = Team(225, 1.15f);
        public static readonly Mat TeamDark = Team(140);
        public static readonly Mat TeamGlow = TeamLamp(2.6f);
        // lamps
        public static readonly Mat HeadLamp = Lamp(255, 236, 190, 3.2f);
        public static readonly Mat RedLamp = Lamp(255, 60, 40, 3.0f, 1.1f);
        public static readonly Mat EngineGlow = Lamp(255, 150, 60, 4.5f);
        // buildings
        public static readonly Mat Concrete = Kind(SurfaceKind.Concrete, 122, 120, 112, 4.2f);
        public static readonly Mat ConcreteDark = Kind(SurfaceKind.Concrete, 84, 84, 80, 4.2f);
        public static readonly Mat Wall = Paint(132, 136, 138, 0.2f, 0.62f, 2.6f, 0.45f);
        public static readonly Mat WallLight = Paint(164, 164, 156, 0.15f, 0.64f, 2.6f, 0.45f);
        public static readonly Mat Sheet = Kind(SurfaceKind.Corrugated, 138, 142, 146, 0.55f, 0.5f, 0.45f, 0.7f);
        public static readonly Mat TeamSheet = new Mat { color = new Color32(215, 215, 215, 255), metallic = 0.6f, roughness = 0.45f, panel = 0.55f, wear = 0.5f, kind = SurfaceKind.Corrugated };
        public static readonly Mat Windows = new Mat { color = new Color32(150, 152, 148, 0), roughness = 0.6f, panel = 1.7f, emission = 2.2f, kind = SurfaceKind.Windows };
        public static readonly Mat CraneYellow = Paint(206, 156, 34, 0.3f, 0.5f, 0f, 0.8f);
        public static readonly Mat Asphalt = Kind(SurfaceKind.Concrete, 44, 45, 48, 0f);
        public static readonly Mat WorkLamp = Lamp(255, 190, 70, 3.4f, -1.6f);
        public static readonly Mat Beacon = Lamp(255, 70, 50, 3.4f, 0.8f);
    }

    /// <summary>Building blocks shared by several models: running gear, lamps, antennas, hatches.</summary>
    public static class ModelKit
    {
        /// <summary>Wheel that rolls with the distance travelled: tyre, hub and a bolt stripe that makes the rotation visible.</summary>
        public static void RollingWheel(MeshBuilder b, Vector3 centre, float radius, float width, int sides, Mat tyre, Mat hub)
        {
            b.Part(AnimKind.Wheel, centre, radius);
            b.Wheel(centre, radius, width, sides, tyre);
            float side = centre.x >= 0f ? 1f : -1f;
            b.Wheel(centre + new Vector3(side * width * 0.5f, 0f, 0f), radius * 0.58f, 0.06f, sides, hub);
            b.Box(centre + new Vector3(side * (width * 0.5f + 0.04f), 0f, 0f), new Vector3(0.05f, radius * 0.22f, radius * 1.0f), Mats.HullDark);
            b.EndPart();
        }

        public static void Wheels(MeshBuilder b, float halfWidth, float radius, float width, float[] zs, int sides = 10)
        {
            for (int i = 0; i < zs.Length; i++)
            {
                RollingWheel(b, new Vector3(-halfWidth, radius, zs[i]), radius, width, sides, Mats.Rubber, Mats.HullLight);
                RollingWheel(b, new Vector3(halfWidth, radius, zs[i]), radius, width, sides, Mats.Rubber, Mats.HullLight);
            }
        }

        /// <summary>
        /// One track unit per side: the belt (scrolling links), road wheels that roll, a raised sprocket and idler,
        /// and a fender above. `x` is the centre of the belt, the track reaches from -halfLength to +halfLength.
        /// </summary>
        public static void TrackPair(MeshBuilder b, float x, float width, float halfLength, float height, int roadWheels, Mat fender)
        {
            for (int s = -1; s <= 1; s += 2)
            {
                float cx = s * x, x0 = cx - width * 0.5f, x1 = cx + width * 0.5f;
                float r = height * 0.36f;
                // belt: a flat loop with a raised front and rear
                var loop = new[]
                {
                    new Vector2(-halfLength + r * 0.9f, 0f), new Vector2(-halfLength, height * 0.55f), new Vector2(-halfLength + r * 0.5f, height),
                    new Vector2(halfLength - r * 0.5f, height), new Vector2(halfLength, height * 0.55f), new Vector2(halfLength - r * 0.9f, 0f)
                };
                b.Extrude(loop, x0, x1, Mats.Track);
                float span = (halfLength - r * 1.5f) * 2f;
                for (int k = 0; k < roadWheels; k++)
                {
                    float z = -span * 0.5f + span * k / Mathf.Max(1, roadWheels - 1);
                    var c = new Vector3(cx + s * (width * 0.5f + 0.02f), r * 1.02f, z);
                    b.Part(AnimKind.Wheel, c, r);
                    b.Wheel(c, r, 0.10f, 8, Mats.HullDark);
                    b.Wheel(c + new Vector3(s * 0.06f, 0f, 0f), r * 0.5f, 0.05f, 6, Mats.Steel);
                    b.Box(c + new Vector3(s * 0.09f, 0f, 0f), new Vector3(0.04f, r * 0.2f, r * 1.3f), Mats.Gun);
                    b.EndPart();
                }
                for (int e = -1; e <= 1; e += 2)
                {
                    var c = new Vector3(cx + s * (width * 0.5f + 0.02f), height * 0.62f, e * (halfLength - r * 0.75f));
                    b.Part(AnimKind.Wheel, c, r * 0.8f);
                    b.Wheel(c, r * 0.8f, 0.10f, 8, Mats.Gun);
                    b.Box(c + new Vector3(s * 0.06f, 0f, 0f), new Vector3(0.04f, r * 0.2f, r * 1.2f), Mats.Steel);
                    b.EndPart();
                }
                b.Box(new Vector3(cx, height + 0.06f, 0f), new Vector3(width + 0.16f, 0.1f, halfLength * 2f - r * 0.6f), fender);
            }
        }

        public static void Antenna(MeshBuilder b, Vector3 basePoint, float height, bool light = true)
        {
            b.Cylinder(basePoint, 0.06f, 0.05f, 0.18f, 5, Mats.Gun);
            b.Rod(basePoint + Vector3.up * 0.16f, basePoint + new Vector3(0f, height, -height * 0.08f), 0.022f, 4, Mats.Gun);
            if (light) b.Box(basePoint + new Vector3(0f, height, -height * 0.08f), Vector3.one * 0.09f, Mats.TeamGlow);
        }

        public static void Hatch(MeshBuilder b, Vector3 centre, float radius)
        {
            b.Lathe(centre, new[] { new Vector2(radius, 0f), new Vector2(radius, 0.07f), new Vector2(radius * 0.8f, 0.12f), new Vector2(0f, 0.13f) }, 8, Mats.HullDark, false, false);
            b.Box(centre + new Vector3(0f, 0.15f, radius * 0.55f), new Vector3(radius * 0.5f, 0.06f, 0.08f), Mats.Gun);
        }

        /// <summary>Gun barrel along +z with a thicker base, an evacuator and a muzzle brake.</summary>
        public static void Cannon(MeshBuilder b, Vector3 start, float radius, float length, bool brake)
        {
            var profile = new System.Collections.Generic.List<Vector2>
            {
                new Vector2(radius * 1.6f, 0f), new Vector2(radius * 1.6f, length * 0.10f), new Vector2(radius, length * 0.13f),
                new Vector2(radius, length * 0.42f), new Vector2(radius * 1.45f, length * 0.44f), new Vector2(radius * 1.45f, length * 0.56f), new Vector2(radius, length * 0.58f)
            };
            if (brake)
            {
                profile.Add(new Vector2(radius, length * 0.90f));
                profile.Add(new Vector2(radius * 1.55f, length * 0.91f));
                profile.Add(new Vector2(radius * 1.55f, length));
                profile.Add(new Vector2(radius * 0.7f, length));
            }
            else
            {
                profile.Add(new Vector2(radius, length));
                profile.Add(new Vector2(radius * 0.7f, length));
            }
            b.LatheZ(start, profile.ToArray(), 8, Mats.Gun, true, false);
            // the dark bore
            b.LatheZ(start + new Vector3(0f, 0f, length - 0.02f), new[] { new Vector2(radius * 0.7f, 0f), new Vector2(0f, 0.001f) }, 8, Mats.Soot, false, false);
        }

        public static void Lamp(MeshBuilder b, Vector3 centre, Vector3 size, Mat lamp)
        {
            b.Box(centre, size, lamp);
        }
    }
}
