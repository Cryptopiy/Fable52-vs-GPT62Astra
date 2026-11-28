using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Aircraft and ships (W-32, V-09). Aircraft are modelled around their flight level with lofted fuselages,
    /// spinning propellers and glowing engines; ships around the water line with a lofted hull, superstructure,
    /// funnels, radar and turrets that turn towards the target.
    /// </summary>
    public static partial class UnitMeshes
    {
        /// <summary>Round body along z through elliptical cross-sections (z, half width, half height, centre height).</summary>
        static void Fuselage(MeshBuilder b, float[] z, float[] halfW, float[] halfH, float[] y, int sides, Mat m)
        {
            var rings = new Vector3[z.Length][];
            for (int k = 0; k < z.Length; k++)
            {
                rings[k] = new Vector3[sides];
                for (int i = 0; i < sides; i++)
                {
                    float a = i * Mathf.PI * 2f / sides;
                    rings[k][i] = new Vector3(Mathf.Cos(a) * halfW[k], y[k] + Mathf.Sin(a) * halfH[k], z[k]);
                }
            }
            b.Loft(rings, m);
        }

        /// <summary>A wing on both sides: inner part in the hull colour, the outer third in the team colour.</summary>
        static void Wings(MeshBuilder b, float rootX, float rootFrontZ, float rootRearZ, float tipX, float tipFrontZ, float tipRearZ, float y, float thickness, Mat inner, Mat outer, float split = 0.64f)
        {
            float midX = Mathf.Lerp(rootX, tipX, split), midFront = Mathf.Lerp(rootFrontZ, tipFrontZ, split), midRear = Mathf.Lerp(rootRearZ, tipRearZ, split);
            Vector3 t = new Vector3(0f, thickness, 0f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Plate(V3(s * rootX, y, rootRearZ), V3(s * rootX, y, rootFrontZ), V3(s * midX, y, midFront), V3(s * midX, y, midRear), t, inner);
                b.Plate(V3(s * midX, y, midRear), V3(s * midX, y, midFront), V3(s * tipX, y, tipFrontZ), V3(s * tipX, y, tipRearZ), t * 0.8f, outer);
            }
        }

        /// <summary>Jet nozzle at `at`, pointing backwards, with a glowing core.</summary>
        static void Nozzle(MeshBuilder b, Vector3 at, float radius)
        {
            b.LatheZ(at + V3(0f, 0f, -0.7f), new[] { V2x(radius * 0.82f, 0f), V2x(radius, 0.5f), V2x(radius, 0.72f) }, 8, Mats.Gun, false, false);
            b.LatheZ(at + V3(0f, 0f, -0.45f), new[] { V2x(0f, 0f), V2x(radius * 0.86f, 0.001f) }, 8, Mats.EngineGlow, false, false);
        }

        /// <summary>Propeller with three blades spinning around the z axis through `hub`.</summary>
        static void Propeller(MeshBuilder b, Vector3 hub, float radius, float speed)
        {
            b.Part(AnimKind.SpinZ, hub, speed);
            b.LatheZ(hub + V3(0f, 0f, -0.1f), new[] { V2x(radius * 0.16f, 0f), V2x(radius * 0.13f, 0.2f), V2x(0f, 0.42f) }, 6, Mats.Steel, true, false);
            for (int k = 0; k < 3; k++)
            {
                float a = k * Mathf.PI * 2f / 3f;
                Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f), side = new Vector3(-Mathf.Sin(a), Mathf.Cos(a), 0f);
                b.Plate(hub + dir * radius * 0.1f - side * 0.09f, hub + dir * radius - side * 0.05f, hub + dir * radius + side * 0.05f, hub + dir * radius * 0.1f + side * 0.09f,
                        V3(0f, 0f, 0.05f), Mats.HullDark);
            }
            b.EndPart();
        }

        static void Fighter(MeshBuilder b)
        {
            // Dart shape: slim fuselage, swept wings, twin canted fins, two engines.
            Fuselage(b, new[] { -4.0f, -3.2f, -1.0f, 1.2f, 2.6f, 3.7f, 4.5f }, new[] { 0.5f, 0.66f, 0.74f, 0.62f, 0.46f, 0.25f, 0.03f },
                     new[] { 0.34f, 0.44f, 0.5f, 0.48f, 0.38f, 0.2f, 0.03f }, new[] { 0.05f, 0f, 0f, 0.02f, 0f, -0.05f, -0.08f }, 10, Mats.HullLight);
            b.Blob(V3(0f, 0.42f, 1.55f), V3(0.4f, 0.4f, 1.15f), 4, 8, 0f, 1, Mats.Glass, true);
            b.Rod(V3(0f, -0.08f, 4.45f), V3(0f, -0.08f, 5.3f), 0.025f, 4, Mats.Gun);
            Wings(b, 0.55f, 1.1f, -2.4f, 4.0f, -1.5f, -2.65f, -0.02f, 0.13f, Mats.PlateLight, Mats.TeamBright);
            Wings(b, 0.45f, -2.5f, -3.75f, 1.95f, -3.3f, -3.95f, 0.05f, 0.1f, Mats.HullMid, Mats.TeamDark, 0.5f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Plate(V3(s * 0.5f, 0.35f, -3.6f), V3(s * 0.5f, 0.35f, -2.1f), V3(s * 0.85f, 1.8f, -3.05f), V3(s * 0.85f, 1.8f, -3.7f), V3(s * 0.1f, 0f, 0f), Mats.TeamBright);
                b.Box(V3(s * 0.86f, -0.12f, 0.5f), V3(0.5f, 0.52f, 1.9f), Mats.HullMid);
                b.Box(V3(s * 0.86f, -0.12f, 1.46f), V3(0.4f, 0.42f, 0.04f), Mats.Soot);
                Nozzle(b, V3(s * 0.36f, 0f, -3.9f), 0.34f);
                b.Rod(V3(s * 2.3f, -0.2f, -1.6f), V3(s * 2.3f, -0.2f, 0.3f), 0.07f, 5, Mats.HullLight);        // missile
                b.Rod(V3(s * 2.3f, -0.2f, 0.3f), V3(s * 2.3f, -0.2f, 0.55f), 0.05f, 5, Mats.TeamBright);
                b.Box(V3(s * 2.3f, -0.1f, -1.0f), V3(0.08f, 0.14f, 0.9f), Mats.HullDark);
                b.Box(V3(s * 4.0f, 0f, -2.1f), V3(0.1f, 0.1f, 0.5f), Mats.TeamGlow);
            }
            Set(b, UnitType.Fighter, true);

            b.Box(V3(0f, 0f, 0.2f), V3(1.1f, 0.9f, 8.2f), Mats.HullLight);
            Wings(b, 0.5f, 1.2f, -2.2f, 4.0f, -1.6f, -2.7f, 0f, 0.14f, Mats.TeamBright, Mats.TeamBright);
            Set(b, UnitType.Fighter, false);
        }

        static void Bomber(MeshBuilder b)
        {
            // Heavy aircraft: fat fuselage with a glazed nose, long straight wings with four propeller engines, tall fin.
            Fuselage(b, new[] { -5.3f, -4.2f, -2.0f, 1.5f, 3.6f, 4.7f }, new[] { 0.25f, 0.6f, 0.95f, 1.0f, 0.9f, 0.62f },
                     new[] { 0.3f, 0.6f, 0.9f, 0.95f, 0.85f, 0.62f }, new[] { 0.5f, 0.3f, 0f, 0f, 0f, -0.08f }, 10, Mats.PlateLight);
            b.Blob(V3(0f, -0.08f, 4.75f), V3(0.6f, 0.6f, 0.85f), 4, 8, 0f, 2, Mats.Glass, true);
            b.Tapered(V3(0f, 0.92f, 3.1f), V3(1.1f, 0.4f, 1.5f), 0.7f, 0.7f, -0.1f, Mats.Glass);
            b.Blob(V3(0f, 0.95f, -0.6f), V3(0.42f, 0.36f, 0.42f), 3, 8, 0f, 3, Mats.Glass, true);          // dorsal turret
            b.Box(V3(0f, -0.9f, 0.2f), V3(1.3f, 0.12f, 3.8f), Mats.HullDark.Panels(0.95f));                  // bomb bay doors
            b.LatheZ(V3(0f, 0f, -2.6f), new[] { V2x(0.99f, 0f), V2x(0.99f, 0.6f) }, 10, Mats.TeamBright, false, false);
            Wings(b, 0.9f, 1.9f, -1.3f, 6.5f, 0.95f, -0.8f, 0.22f, 0.2f, Mats.PlateLight, Mats.TeamBright, 0.72f);
            Wings(b, 0.5f, -3.5f, -4.7f, 2.7f, -3.9f, -4.8f, 0.5f, 0.12f, Mats.HullMid, Mats.TeamDark, 0.6f);
            b.Plate(V3(0.08f, 0.8f, -4.9f), V3(0.08f, 0.8f, -2.8f), V3(0.08f, 3.1f, -4.1f), V3(0.08f, 3.1f, -5.0f), V3(0.16f, 0f, 0f), Mats.TeamBright);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Plate(V3(s * 2.7f, 0.1f, -4.8f), V3(s * 2.7f, 0.1f, -3.95f), V3(s * 2.7f, 1.2f, -4.3f), V3(s * 2.7f, 1.2f, -4.85f), V3(s * 0.1f, 0f, 0f), Mats.TeamDark);
                for (int k = 0; k < 2; k++)
                {
                    float x = s * (k == 0 ? 2.3f : 4.3f), y = 0.05f + k * 0.04f, len = k == 0 ? 2.7f : 2.3f;
                    b.LatheZ(V3(x, y, -0.9f), new[] { V2x(0.12f, 0f), V2x(0.36f, 0.5f), V2x(0.4f, len - 0.5f), V2x(0.3f, len) }, 8, Mats.HullMid, true, true);
                    b.LatheZ(V3(x, y, len - 1.3f), new[] { V2x(0.41f, 0f), V2x(0.41f, 0.2f) }, 8, Mats.TeamDark, false, false);
                    Propeller(b, V3(x, y, len - 0.86f), 1.05f, 42f);
                }
                b.Box(V3(s * 6.5f, 0.2f, 0.1f), V3(0.1f, 0.1f, 0.6f), Mats.TeamGlow);
            }
            b.Box(V3(0f, 0.3f, -5.25f), V3(0.3f, 0.3f, 0.2f), Mats.Glass);
            Set(b, UnitType.Bomber, true);

            b.Box(V3(0f, 0f, -0.2f), V3(1.9f, 1.7f, 10.4f), Mats.HullLight);
            Wings(b, 0.9f, 1.9f, -1.3f, 6.5f, 0.95f, -0.8f, 0.22f, 0.2f, Mats.TeamBright, Mats.TeamBright);
            Set(b, UnitType.Bomber, false);
        }

        static void AirRecon(MeshBuilder b)
        {
            // Glider-like drone: thin body, very long narrow wings with winglets, V-tail, pusher propeller, sensor ball.
            Fuselage(b, new[] { -2.9f, -2.0f, 0f, 1.6f, 2.6f, 3.15f }, new[] { 0.12f, 0.26f, 0.32f, 0.3f, 0.22f, 0.04f },
                     new[] { 0.14f, 0.28f, 0.34f, 0.34f, 0.24f, 0.04f }, new[] { 0.1f, 0.02f, 0f, 0f, -0.04f, -0.08f }, 8, Mats.HullLight);
            b.Blob(V3(0f, -0.42f, 1.9f), V3(0.3f, 0.3f, 0.3f), 4, 8, 0f, 4, Mats.Glass.Glow(0.8f), true);
            b.Box(V3(0f, 0.36f, 1.2f), V3(0.36f, 0.1f, 1.3f), Mats.Glass);
            Wings(b, 0.28f, 0.65f, -0.35f, 5.3f, 0.2f, -0.2f, 0.3f, 0.09f, Mats.PlateLight, Mats.TeamBright, 0.6f);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Plate(V3(s * 5.3f, 0.3f, -0.2f), V3(s * 5.3f, 0.3f, 0.2f), V3(s * 5.5f, 0.95f, 0f), V3(s * 5.5f, 0.95f, -0.25f), V3(s * 0.07f, 0f, 0f), Mats.TeamBright);
                b.Plate(V3(s * 0.1f, 0.2f, -2.85f), V3(s * 0.1f, 0.2f, -2.0f), V3(s * 1.35f, 1.25f, -2.5f), V3(s * 1.35f, 1.25f, -2.95f), V3(0f, 0.08f, 0f), Mats.TeamDark);
                b.Box(V3(s * 5.45f, 0.95f, -0.1f), V3(0.08f, 0.08f, 0.3f), Mats.TeamGlow);
            }
            b.Rod(V3(0f, -0.3f, -0.6f), V3(0f, -0.75f, -0.8f), 0.02f, 4, Mats.Gun);
            Propeller(b, V3(0f, 0.1f, -3.0f), 0.62f, -46f);
            Set(b, UnitType.AirRecon, true);

            b.Box(V3(0f, 0f, 0f), V3(0.6f, 0.6f, 6.2f), Mats.HullLight);
            Wings(b, 0.25f, 0.7f, -0.3f, 5.2f, 0.25f, -0.25f, 0.25f, 0.1f, Mats.TeamBright, Mats.TeamBright);
            Set(b, UnitType.AirRecon, false);
        }

        static readonly float[] HullT = { 0f, 0.05f, 0.18f, 0.45f, 0.68f, 0.84f, 0.94f, 1f };
        static readonly float[] HullW = { 0.60f, 0.84f, 1f, 1f, 0.86f, 0.56f, 0.27f, 0.02f };

        static float Sheer(float t, float deckY, float bowRise) { return deckY + bowRise * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 1f, t)); }

        /// <summary>Ship hull through eight cross-sections with a rising bow, a wooden deck and a team stripe at the bow.</summary>
        static void Hull(MeshBuilder b, float length, float beam, float deckY, float bowRise, Mat deck)
        {
            int n = HullT.Length;
            var rings = new Vector3[n][];
            float h = length * 0.5f, w = beam * 0.5f;
            for (int k = 0; k < n; k++)
            {
                float z = Mathf.Lerp(-h, h, HullT[k]), x = w * HullW[k], dy = Sheer(HullT[k], deckY, bowRise);
                rings[k] = new[]
                {
                    V3(-x, dy, z), V3(-x * 0.97f, 0.25f, z), V3(-x * 0.68f, -1.25f, z * 0.985f), V3(0f, -1.75f, z * 0.97f),
                    V3(x * 0.68f, -1.25f, z * 0.985f), V3(x * 0.97f, 0.25f, z), V3(x, dy, z)
                };
            }
            b.Loft(rings, Mats.Plate.Panels(2.4f), true, false, false);
            for (int k = 0; k < n - 1; k++)
            {
                float z0 = Mathf.Lerp(-h, h, HullT[k]) + (k == 0 ? 0.15f : 0f), z1 = Mathf.Lerp(-h, h, HullT[k + 1]);
                float x0 = w * HullW[k] * 0.93f, x1 = w * HullW[k + 1] * 0.93f;
                float y0 = Sheer(HullT[k], deckY, bowRise) + 0.04f, y1 = Sheer(HullT[k + 1], deckY, bowRise) + 0.04f;
                b.Quad(V3(-x0, y0, z0), V3(-x1, y1, z1), V3(x1, y1, z1), V3(x0, y0, z0), deck, false, false);
                if (k >= 5)
                {
                    // team stripe on both sides of the bow
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 a = V3(s * w * HullW[k] * 1.01f, y0 - 0.25f, z0), c = V3(s * w * HullW[k + 1] * 1.01f, y1 - 0.25f, z1);
                        b.Plate(a, a - V3(0f, 0.6f, 0f), c - V3(0f, 0.6f, 0f), c, V3(s * -0.05f, 0f, 0f), Mats.TeamBright);
                    }
                }
            }
        }

        /// <summary>Gun turret that turns towards the target (rear turrets are built facing aft and have a limited arc).</summary>
        static void NavalTurret(MeshBuilder b, Vector3 pivot, float size, int barrels, float barrelLength, bool aft, Mat house)
        {
            float rest = aft ? Mathf.PI : 0f;
            b.Lathe(pivot, new[] { V2x(size * 0.5f, 0f), V2x(size * 0.5f, size * 0.12f) }, 10, Mats.HullDark, false, true);
            Matrix4x4 place = Matrix4x4.TRS(pivot, Quaternion.Euler(0f, aft ? 180f : 0f, 0f), Vector3.one);
            b.Part(AnimKind.Turret, pivot, rest);
            b.matrix = place;
            b.Extrude(new[] { V2(-size * 0.62f, size * 0.12f), V2(-size * 0.56f, size * 0.5f), V2(size * 0.22f, size * 0.52f), V2(size * 0.62f, size * 0.3f), V2(size * 0.62f, size * 0.12f) },
                      -size * 0.5f, size * 0.5f, house);
            b.Box(V3(0f, size * 0.53f, -size * 0.18f), V3(size * 0.62f, 0.05f, size * 0.5f), Mats.TeamDark);
            b.Box(V3(0f, size * 0.44f, -size * 0.34f), V3(size * 1.24f, size * 0.12f, size * 0.14f), Mats.HullDark);
            b.Part(AnimKind.Turret, pivot, rest, size * 0.14f);
            for (int k = 0; k < barrels; k++)
            {
                float x = (k - (barrels - 1) * 0.5f) * size * 0.3f;
                ModelKit.Cannon(b, V3(x, size * 0.3f, size * 0.55f), size * 0.045f, barrelLength, false);
            }
            b.ResetTransform();
            b.EndPart();
        }

        static void Funnel(MeshBuilder b, Vector3 at, float radius, float height)
        {
            b.Lathe(at, new[] { V2x(radius * 1.1f, 0f), V2x(radius, height * 0.2f), V2x(radius * 0.9f, height * 0.7f) }, 10, Mats.HullMid, false, false);
            b.Lathe(at, new[] { V2x(radius * 0.9f, height * 0.7f), V2x(radius * 0.88f, height * 0.86f) }, 10, Mats.TeamBright, false, false);
            b.Lathe(at, new[] { V2x(radius * 0.88f, height * 0.86f), V2x(radius * 0.86f, height), V2x(radius * 0.7f, height), V2x(radius * 0.7f, height * 0.9f), V2x(0f, height * 0.9f) }, 10, Mats.Soot, false, false);
        }

        /// <summary>Mast with a slowly turning radar and a beacon.</summary>
        static void RadarMast(MeshBuilder b, Vector3 at, float height, float span)
        {
            b.Rod(at, at + Vector3.up * height, 0.14f, 6, Mats.Gun);
            b.Box(at + V3(0f, height * 0.6f, 0f), V3(span * 0.8f, 0.1f, 0.1f), Mats.Gun);
            b.Part(AnimKind.SpinY, at + Vector3.up * height, 1.7f);
            b.Box(at + V3(0f, height + 0.3f, 0f), V3(span, 0.5f, 0.12f), Mats.HullLight);
            b.Box(at + V3(0f, height + 0.3f, 0.08f), V3(span * 0.9f, 0.36f, 0.04f), Mats.Grille);
            b.EndPart();
            b.Box(at + V3(0f, height * 0.6f + 0.15f, 0f), V3(0.16f, 0.16f, 0.16f), Mats.TeamGlow);
        }

        static readonly Mat DeckWood = Mats.Kind(SurfaceKind.Concrete, 112, 96, 74, 1.4f);
        static readonly Mat DeckSteel = Mats.Paint(70, 76, 82, 0.5f, 0.6f, 2.2f, 0.5f);

        static void Destroyer(MeshBuilder b)
        {
            // Slim hull, one gun fore and one aft, bridge, a single funnel, torpedo tubes.
            Hull(b, 34f, 5.2f, 2.0f, 1.1f, DeckSteel);
            b.Extrude(new[] { V2(-1.2f, 2.0f), V2(-1.2f, 4.9f), V2(4.6f, 4.9f), V2(5.4f, 3.6f), V2(5.4f, 2.0f) }, -1.7f, 1.7f, Mats.PlateLight);
            b.Box(V3(0f, 5.5f, 3.2f), V3(3.7f, 1.2f, 2.9f), Mats.HullLight);
            b.Box(V3(0f, 5.55f, 4.67f), V3(3.3f, 0.6f, 0.06f), Mats.Glass.Glow(0.6f));
            b.Box(V3(1.87f, 5.55f, 3.4f), V3(0.06f, 0.6f, 2.2f), Mats.Glass);
            b.Box(V3(-1.87f, 5.55f, 3.4f), V3(0.06f, 0.6f, 2.2f), Mats.Glass);
            b.Box(V3(0f, 6.16f, 3.2f), V3(4.0f, 0.12f, 3.2f), Mats.TeamDark);
            RadarMast(b, V3(0f, 6.2f, 2.4f), 4.2f, 2.2f);
            Funnel(b, V3(0f, 2.0f, -3.4f), 1.05f, 4.4f);
            b.Box(V3(0f, 2.8f, -7.2f), V3(3.0f, 1.6f, 4.4f), Mats.HullLight.Panels(1.5f));
            for (int s = -1; s <= 1; s += 2)
            {
                b.Blob(V3(s * 1.9f, 3.0f, -0.5f), V3(0.5f, 0.45f, 1.5f), 3, 6, 0f, 7, Mats.TeamBright, true);           // boats
                b.Rod(V3(s * 1.6f, 2.3f, -11.5f), V3(s * 1.6f, 2.3f, -8.8f), 0.24f, 6, Mats.HullDark);              // torpedo tubes
                b.Box(V3(s * 2.3f, 2.15f, 9.5f), V3(0.2f, 0.3f, 0.2f), Mats.Lamp(s > 0 ? 60 : 255, s > 0 ? 255 : 60, 60, 2.4f));
            }
            NavalTurret(b, V3(0f, 2.05f, 9.2f), 2.5f, 1, 4.3f, false, Mats.TeamPlate);
            NavalTurret(b, V3(0f, 2.05f, -12.4f), 2.5f, 1, 4.3f, true, Mats.TeamPlate);
            b.Rod(V3(0f, 3.1f, 15.6f), V3(0f, 4.6f, 15.3f), 0.05f, 4, Mats.Gun);
            Set(b, UnitType.Destroyer, true);

            Hull(b, 34f, 5.2f, 2.0f, 1.1f, Mats.TeamDark);
            b.Box(V3(0f, 3.8f, 2f), V3(3.3f, 3.4f, 6.4f), Mats.HullLight);
            b.Box(V3(0f, 2.8f, 9.4f), V3(2.2f, 1.4f, 2.8f), Mats.TeamBright);
            b.Box(V3(0f, 2.8f, -12.4f), V3(2.2f, 1.4f, 2.8f), Mats.TeamBright);
            Set(b, UnitType.Destroyer, false);
        }

        static void Cruiser(MeshBuilder b)
        {
            // Missile cruiser: launcher blocks fore and aft, a tall bridge with a big radar, anti-aircraft mounts.
            Hull(b, 42f, 6.8f, 2.3f, 1.3f, DeckSteel);
            b.Extrude(new[] { V2(-4.0f, 2.3f), V2(-4.0f, 6.4f), V2(4.2f, 6.4f), V2(5.6f, 4.2f), V2(5.6f, 2.3f) }, -2.3f, 2.3f, Mats.PlateLight);
            b.Box(V3(0f, 7.4f, 2.2f), V3(4.9f, 2.0f, 3.8f), Mats.HullLight);
            b.Box(V3(0f, 7.7f, 4.12f), V3(4.4f, 0.8f, 0.06f), Mats.Glass.Glow(0.6f));
            b.Box(V3(2.47f, 7.7f, 2.4f), V3(0.06f, 0.8f, 3.0f), Mats.Glass);
            b.Box(V3(-2.47f, 7.7f, 2.4f), V3(0.06f, 0.8f, 3.0f), Mats.Glass);
            b.Box(V3(0f, 8.46f, 2.2f), V3(5.2f, 0.12f, 4.1f), Mats.TeamDark);
            RadarMast(b, V3(0f, 8.5f, 1.2f), 4.6f, 3.6f);
            b.Lathe(V3(0f, 8.5f, 3.0f), new[] { V2x(0.7f, 0f), V2x(0.9f, 0.9f), V2x(0.6f, 1.5f), V2x(0f, 1.6f) }, 8, Mats.HullLight, false, false);
            Funnel(b, V3(0f, 6.4f, -2.2f), 1.25f, 3.4f);
            b.Box(V3(0f, 3.3f, -8.5f), V3(4.2f, 2.0f, 5.0f), Mats.HullLight.Panels(1.6f));
            for (int s = -1; s <= 1; s += 2)
            {
                // box launchers with rows of missile hatches
                float z = s > 0 ? 12.8f : -15.2f;
                b.Box(V3(0f, 3.1f, z), V3(4.4f, 1.6f, 5.0f), Mats.TeamPlate);
                for (int i = 0; i < 4; i++)
                    for (int j = 0; j < 3; j++)
                        b.Box(V3(-1.5f + i * 1.0f, 3.93f, z - 1.6f + j * 1.6f), V3(0.72f, 0.06f, 1.2f), (i + j) % 2 == 0 ? Mats.HullDark : Mats.Hazard);
                b.Blob(V3(s * 2.6f, 3.6f, -3.5f), V3(0.55f, 0.5f, 1.7f), 3, 6, 0f, 8, Mats.TeamBright, true);
                NavalTurret(b, V3(s * 2.2f, 4.35f, -8.5f), 1.2f, 2, 1.7f, false, Mats.HullMid);
                NavalTurret(b, V3(s * 2.2f, 2.35f, 7.6f), 1.2f, 2, 1.7f, false, Mats.HullMid);
                b.Box(V3(s * 2.9f, 2.45f, 12f), V3(0.2f, 0.3f, 0.2f), Mats.Lamp(s > 0 ? 60 : 255, s > 0 ? 255 : 60, 60, 2.4f));
            }
            // helicopter deck marking at the stern
            b.Lathe(V3(0f, 2.36f, -18.6f), new[] { V2x(1.5f, 0f), V2x(1.9f, 0.001f) }, 14, Mats.TeamBright, false, false);
            b.Rod(V3(0f, 3.5f, 19.4f), V3(0f, 5.2f, 19.0f), 0.05f, 4, Mats.Gun);
            Set(b, UnitType.Cruiser, true);

            Hull(b, 42f, 6.8f, 2.3f, 1.3f, Mats.TeamDark);
            b.Box(V3(0f, 5.0f, 1f), V3(4.4f, 5.2f, 8.4f), Mats.HullLight);
            b.Box(V3(0f, 3.2f, 12.8f), V3(4.0f, 1.8f, 4.8f), Mats.TeamBright);
            b.Box(V3(0f, 3.2f, -14.5f), V3(4.0f, 1.8f, 5.6f), Mats.TeamBright);
            Set(b, UnitType.Cruiser, false);
        }

        static void Battleship(MeshBuilder b)
        {
            // The biggest ship: wide hull, three heavy twin turrets, tower bridge, two funnels, secondary guns.
            Hull(b, 58f, 9.4f, 2.8f, 1.6f, DeckWood);
            b.Extrude(new[] { V2(-9.5f, 2.8f), V2(-9.5f, 5.6f), V2(6.6f, 5.6f), V2(7.6f, 4.2f), V2(7.6f, 2.8f) }, -3.2f, 3.2f, Mats.PlateLight);
            b.Extrude(new[] { V2(-1.0f, 5.6f), V2(-1.0f, 9.4f), V2(3.8f, 9.4f), V2(4.8f, 7.6f), V2(4.8f, 5.6f) }, -2.3f, 2.3f, Mats.PlateLight);
            b.Box(V3(0f, 10.4f, 2.0f), V3(5.0f, 2.0f, 4.0f), Mats.HullLight);
            b.Box(V3(0f, 10.7f, 4.02f), V3(4.5f, 0.8f, 0.06f), Mats.Glass.Glow(0.6f));
            b.Box(V3(2.52f, 10.7f, 2.2f), V3(0.06f, 0.8f, 3.2f), Mats.Glass);
            b.Box(V3(-2.52f, 10.7f, 2.2f), V3(0.06f, 0.8f, 3.2f), Mats.Glass);
            b.Box(V3(0f, 11.46f, 2.0f), V3(5.4f, 0.12f, 4.4f), Mats.TeamDark);
            b.Tapered(V3(0f, 12.8f, 1.6f), V3(2.4f, 2.6f, 2.4f), 0.8f, 0.8f, 0f, Mats.HullMid.Panels(0.9f));
            b.Box(V3(0f, 13.4f, 1.6f), V3(6.2f, 0.5f, 0.6f), Mats.HullDark);             // rangefinder arms
            RadarMast(b, V3(0f, 14.1f, 1.2f), 4.4f, 4.2f);
            Funnel(b, V3(0f, 5.6f, -3.6f), 1.55f, 5.6f);
            Funnel(b, V3(0f, 5.6f, -7.6f), 1.35f, 4.8f);
            RadarMast(b, V3(0f, 5.6f, -10.8f), 6.0f, 2.4f);
            NavalTurret(b, V3(0f, 2.85f, 18.6f), 4.7f, 2, 8.6f, false, Mats.TeamPlate);
            NavalTurret(b, V3(0f, 4.6f, 12.2f), 4.7f, 2, 8.6f, false, Mats.TeamPlate);
            b.Lathe(V3(0f, 2.8f, 12.2f), new[] { V2x(2.6f, 0f), V2x(2.6f, 1.8f) }, 12, Mats.HullMid, false, true);
            NavalTurret(b, V3(0f, 2.85f, -19.4f), 4.7f, 2, 8.6f, true, Mats.TeamPlate);
            for (int s = -1; s <= 1; s += 2)
            {
                NavalTurret(b, V3(s * 3.7f, 2.85f, 4.6f), 1.5f, 2, 2.1f, false, Mats.HullMid);
                NavalTurret(b, V3(s * 3.7f, 2.85f, -12.6f), 1.5f, 2, 2.1f, true, Mats.HullMid);
                NavalTurret(b, V3(s * 2.6f, 5.65f, -1.0f), 1.1f, 2, 1.5f, false, Mats.HullMid);
                b.Blob(V3(s * 3.9f, 3.6f, -6.2f), V3(0.6f, 0.55f, 2.0f), 3, 6, 0f, 9, Mats.TeamBright, true);
                b.Box(V3(s * 4.1f, 2.95f, 16f), V3(0.2f, 0.3f, 0.2f), Mats.Lamp(s > 0 ? 60 : 255, s > 0 ? 255 : 60, 60, 2.4f));
                for (int k = 0; k < 5; k++) b.Rod(V3(s * 4.3f, 2.85f, -22f + k * 9.5f), V3(s * 4.3f, 3.75f, -22f + k * 9.5f), 0.04f, 4, Mats.Gun);
            }
            b.Rod(V3(0f, 4.4f, 27.6f), V3(0f, 6.6f, 27.0f), 0.06f, 4, Mats.Gun);
            b.Plate(V3(0f, 6.6f, 27.0f), V3(0f, 6.0f, 27.1f), V3(0f, 6.0f, 25.9f), V3(0f, 6.6f, 25.8f), V3(0.05f, 0f, 0f), Mats.TeamBright);     // jack
            Set(b, UnitType.Battleship, true);

            Hull(b, 58f, 9.4f, 2.8f, 1.6f, Mats.TeamDark);
            b.Box(V3(0f, 6.6f, -1f), V3(5.8f, 7.4f, 13f), Mats.HullLight);
            b.Box(V3(0f, 4.1f, 16f), V3(4.6f, 2.4f, 9f), Mats.TeamBright);
            b.Box(V3(0f, 4.1f, -19.4f), V3(4.6f, 2.4f, 6f), Mats.TeamBright);
            Set(b, UnitType.Battleship, false);
        }
    }
}
