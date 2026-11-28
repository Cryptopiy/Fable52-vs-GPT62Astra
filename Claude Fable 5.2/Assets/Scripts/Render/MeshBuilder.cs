using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarStrategy
{
    /// <summary>How the instanced shader shades a face (V-09): every kind is a small procedural material.</summary>
    public static class SurfaceKind
    {
        public const float Paint = 0;        // painted metal: worn bright edges, optional panel lines, dust near the ground
        public const float Glass = 1;        // dark, glossy, mirrors the sky; `emission` lights it from inside
        public const float Track = 2;        // rubber / track links that scroll with the distance travelled
        public const float Concrete = 3;     // stained, with casting joints
        public const float Corrugated = 4;   // ribbed sheet metal
        public const float Foliage = 5;      // leaves: mottled, light shines through
        public const float Rock = 6;         // layered stone
        public const float Light = 7;        // lamp: glows (and blinks when `panel` > 0)
        public const float Hazard = 8;       // yellow / black warning stripes
        public const float Windows = 9;      // rows of windows, some of them lit
        public const float Grille = 10;      // dark slats
        public const float Crystal = 11;     // glowing ore
        public const float Bark = 12;        // trunks
    }

    /// <summary>How the vertex shader moves a part of a model (V-09, V-10).</summary>
    public static class AnimKind
    {
        public const float None = 0;
        public const float Turret = 1;       // turns around the vertical axis through the pivot; param = rest yaw, param2 = recoil length
        public const float Wheel = 2;        // rolls around the x axis through the pivot; param = radius
        public const float SpinZ = 3;        // propeller: spins around the z axis through the pivot; param = radians per second
        public const float SpinY = 4;        // radar, fan: spins around the vertical axis; param = speed, param2 = 1: only while the building works
        public const float Sway = 5;         // trees in the wind; param = how much this vertex moves (0 at the root)
        public const float Leg = 6;          // swings around the x axis through the pivot while walking; param = phase, param2 = MeshBuilder.LegParam
        public const float Slide = 7;        // crane trolley: slides along x while the building works; param = distance
    }

    /// <summary>Surface of a model part: colour (alpha = share of the team colour), PBR values and the procedural kind.</summary>
    public struct Mat
    {
        public Color32 color;
        public float metallic, roughness, emission, kind, panel, wear;

        public static implicit operator Mat(Color32 c) { return new Mat { color = c, roughness = 0.6f, wear = 0.4f }; }

        public Mat Shade(float k)
        {
            Mat m = this;
            m.color = new Color32((byte)Mathf.Clamp(color.r * k, 0f, 255f), (byte)Mathf.Clamp(color.g * k, 0f, 255f), (byte)Mathf.Clamp(color.b * k, 0f, 255f), color.a);
            return m;
        }

        public Mat Panels(float metres) { Mat m = this; m.panel = metres; return m; }
        public Mat Glow(float strength) { Mat m = this; m.emission = strength; return m; }
    }

    /// <summary>
    /// Assembles the procedural models (W-32, V-09): boxes, extrusions, lathed and lofted shapes with per-face
    /// coordinates in metres. The shader uses those coordinates for bevelled, worn edges and panel lines, so even a
    /// plain box reads as a manufactured part. Every vertex also carries its material and the part animation
    /// (turret, wheel, propeller, leg, tree sway). Mesh space: x = right, y = up, z = forward.
    /// </summary>
    public sealed class MeshBuilder
    {
        const float NoEdge = 500f;          // face coordinate offset that keeps a border away from the edge effects
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Vector3> normals = new List<Vector3>();
        readonly List<Color32> colors = new List<Color32>();
        readonly List<Vector4> uv0 = new List<Vector4>(), uv1 = new List<Vector4>(), uv2 = new List<Vector4>(), uv3 = new List<Vector4>();
        readonly List<int> tris = new List<int>();
        public Matrix4x4 matrix = Matrix4x4.identity;
        Mat mat;
        float animKind, animParam, animParam2;
        Vector3 pivot;

        public static Color32 Paint(int r, int g, int b) { return new Color32((byte)r, (byte)g, (byte)b, 0); }
        /// <summary>A part in the team colour; `shade` (0..255) only sets how bright it is.</summary>
        public static Color32 Team(int shade) { return new Color32((byte)shade, (byte)shade, (byte)shade, 255); }

        public void SetTransform(Vector3 position, Vector3 eulerDegrees) { matrix = Matrix4x4.TRS(position, Quaternion.Euler(eulerDegrees), Vector3.one); }
        public void ResetTransform() { matrix = Matrix4x4.identity; }

        /// <summary>Everything emitted from now on belongs to an animated part; the pivot is given in mesh space.</summary>
        public void Part(float kind, Vector3 pivotPoint, float param = 0f, float param2 = 0f)
        {
            animKind = kind; pivot = pivotPoint; animParam = param; animParam2 = param2;
        }

        public void EndPart() { animKind = 0f; animParam = 0f; animParam2 = 0f; pivot = Vector3.zero; }

        /// <summary>Second parameter of a leg part: swing amplitude (radians, below 1) and stride (metres walked per radian of the cycle).</summary>
        public static float LegParam(float amplitude, float stride) { return Mathf.Floor(stride * 100f) + Mathf.Clamp(amplitude, 0f, 0.99f); }

        int Vert(Vector3 p, Vector3 n, float u, float v, float su, float sv)
        {
            verts.Add(matrix.MultiplyPoint3x4(p));
            normals.Add(matrix.MultiplyVector(n).normalized);
            colors.Add(mat.color);
            uv0.Add(new Vector4(u, v, su, sv));
            uv1.Add(new Vector4(mat.metallic, mat.roughness, mat.emission, animKind));
            uv2.Add(new Vector4(pivot.x, pivot.y, pivot.z, animParam));
            uv3.Add(new Vector4(mat.kind, mat.panel, mat.wear, animParam2));
            return verts.Count - 1;
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Mat m)
        {
            mat = m;
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            int i = Vert(a, n, NoEdge, NoEdge, NoEdge * 2f, NoEdge * 2f);
            Vert(b, n, NoEdge, NoEdge, NoEdge * 2f, NoEdge * 2f);
            Vert(c, n, NoEdge, NoEdge, NoEdge * 2f, NoEdge * 2f);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
        }

        /// <summary>Quad with corners in clockwise order when seen from outside; a-d is the u direction, a-b the v direction.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Mat m, bool edgeU = true, bool edgeV = true, float u0 = 0f)
        {
            mat = m;
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - a, d - a);
            n.Normalize();
            float w = ((d - a).magnitude + (c - b).magnitude) * 0.5f, h = ((b - a).magnitude + (c - d).magnitude) * 0.5f;
            float su = edgeU ? w : NoEdge * 2f, sv = edgeV ? h : NoEdge * 2f;
            float ou = edgeU ? 0f : NoEdge + u0, ov = edgeV ? 0f : NoEdge;
            int i = Vert(a, n, ou, ov, su, sv);
            Vert(b, n, ou, ov + h, su, sv);
            Vert(c, n, ou + w, ov + h, su, sv);
            Vert(d, n, ou + w, ov, su, sv);
            tris.Add(i); tris.Add(i + 1); tris.Add(i + 2);
            tris.Add(i); tris.Add(i + 2); tris.Add(i + 3);
        }

        /// <summary>Quad whose winding is chosen so that it faces away from `inside`.</summary>
        void QuadOut(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Mat m, bool edgeU = true, bool edgeV = true, float u0 = 0f)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c + d) * 0.25f - inside) >= 0f) Quad(a, b, c, d, m, edgeU, edgeV, u0);
            else Quad(d, c, b, a, m, edgeU, edgeV, u0);
        }

        void TriOut(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Mat m)
        {
            Vector3 n = Vector3.Cross(b - a, c - a);
            if (Vector3.Dot(n, (a + b + c) / 3f - inside) >= 0f) Tri(a, b, c, m); else Tri(c, b, a, m);
        }

        public void Box(Vector3 centre, Vector3 size, Mat m) { Tapered(centre, size, 1f, 1f, 0f, m); }

        /// <summary>Box whose top face is scaled (taper) and shifted along z: hulls, wedges, bows.</summary>
        public void Tapered(Vector3 centre, Vector3 size, float topScaleX, float topScaleZ, float topShiftZ, Mat m)
        {
            Vector3 h = size * 0.5f;
            float tx = h.x * topScaleX, tz = h.z * topScaleZ;
            Vector3 b00 = centre + new Vector3(-h.x, -h.y, -h.z), b10 = centre + new Vector3(h.x, -h.y, -h.z);
            Vector3 b01 = centre + new Vector3(-h.x, -h.y, h.z), b11 = centre + new Vector3(h.x, -h.y, h.z);
            Vector3 t00 = centre + new Vector3(-tx, h.y, -tz + topShiftZ), t10 = centre + new Vector3(tx, h.y, -tz + topShiftZ);
            Vector3 t01 = centre + new Vector3(-tx, h.y, tz + topShiftZ), t11 = centre + new Vector3(tx, h.y, tz + topShiftZ);
            if (tx > 0.0005f && tz > 0.0005f) Quad(t00, t01, t11, t10, m);
            Quad(b00, b10, b11, b01, m);
            Quad(b00, t00, t10, b10, m);
            Quad(b11, t11, t01, b01, m);
            Quad(b01, t01, t00, b00, m);
            Quad(b10, t10, t11, b11, m);
        }

        /// <summary>
        /// A side profile pushed through from x0 to x1: `profile` holds (z, y) points of a convex outline, clockwise
        /// when z points right and y up. Hulls with a sloped glacis, roofs, wedges.
        /// </summary>
        public void Extrude(Vector2[] profile, float x0, float x1, Mat m, bool caps = true)
        {
            int n = profile.Length;
            Vector3 inside = Vector3.zero;
            for (int i = 0; i < n; i++) inside += new Vector3((x0 + x1) * 0.5f, profile[i].y, profile[i].x);
            inside /= n;
            for (int i = 0; i < n; i++)
            {
                Vector2 p = profile[i], q = profile[(i + 1) % n];
                QuadOut(new Vector3(x0, p.y, p.x), new Vector3(x0, q.y, q.x), new Vector3(x1, q.y, q.x), new Vector3(x1, p.y, p.x), inside, m);
            }
            if (!caps) return;
            for (int i = 1; i < n - 1; i++)
            {
                TriOut(new Vector3(x1, profile[0].y, profile[0].x), new Vector3(x1, profile[i].y, profile[i].x), new Vector3(x1, profile[i + 1].y, profile[i + 1].x), inside, m);
                TriOut(new Vector3(x0, profile[0].y, profile[0].x), new Vector3(x0, profile[i].y, profile[i].x), new Vector3(x0, profile[i + 1].y, profile[i + 1].x), inside, m);
            }
        }

        /// <summary>Round prism / cylinder / cone along +y from `baseCentre` with smooth sides (top radius 0 gives a cone).</summary>
        public void Cylinder(Vector3 baseCentre, float radius, float topRadius, float height, int sides, Mat m, bool capBottom = true, bool capTop = true, bool smooth = true)
        {
            mat = m;
            Vector3 top = baseCentre + Vector3.up * height;
            if (!smooth)
            {
                // faceted (crystals, bolts): flat faces with their own bevelled edges
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    Vector3 b0 = baseCentre + d0 * radius, b1 = baseCentre + d1 * radius, t0 = top + d0 * topRadius, t1 = top + d1 * topRadius;
                    if (topRadius > 0.0001f) Quad(b0, t0, t1, b1, m); else Tri(b0, top, b1, m);
                    if (capBottom && radius > 0.0001f) Tri(baseCentre, b0, b1, m);
                    if (capTop && topRadius > 0.0001f) Tri(top, t1, t0, m);
                }
                return;
            }
            float slope = (radius - topRadius) / Mathf.Max(height, 0.0001f);
            float seg = Mathf.PI * 2f * Mathf.Max(radius, topRadius) / sides;
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                Vector3 n0 = new Vector3(d0.x, slope, d0.z).normalized, n1 = new Vector3(d1.x, slope, d1.z).normalized;
                float u0 = NoEdge + i * seg, u1 = u0 + seg;
                int k = Vert(baseCentre + d0 * radius, n0, u0, 0f, NoEdge * 2f, height);
                Vert(top + d0 * topRadius, n0, u0, height, NoEdge * 2f, height);
                Vert(top + d1 * topRadius, n1, u1, height, NoEdge * 2f, height);
                Vert(baseCentre + d1 * radius, n1, u1, 0f, NoEdge * 2f, height);
                if (topRadius > 0.0001f) { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); }
                tris.Add(k); tris.Add(k + 2); tris.Add(k + 3);
                if (capBottom && radius > 0.0001f) Tri(baseCentre, baseCentre + d0 * radius, baseCentre + d1 * radius, m);
                if (capTop && topRadius > 0.0001f) Tri(top, top + d1 * topRadius, top + d0 * topRadius, m);
            }
        }

        /// <summary>
        /// Surface of revolution around the y axis through `centre`: `profile` holds (radius, height) from bottom to
        /// top. Round around the axis, crisp along the profile, so rims and steps catch the light.
        /// </summary>
        public void Lathe(Vector3 centre, Vector2[] profile, int sides, Mat m, bool capBottom = true, bool capTop = true)
        {
            for (int s = 0; s < profile.Length - 1; s++)
            {
                Vector2 p = profile[s], q = profile[s + 1];
                float len = Vector2.Distance(p, q);
                if (len < 0.0001f) continue;
                mat = m;
                float ny = (p.x - q.x) / len, nr = (q.y - p.y) / len;       // normal of the profile segment (radial, y)
                float seg = Mathf.PI * 2f * Mathf.Max(p.x, q.x) / sides;
                for (int i = 0; i < sides; i++)
                {
                    float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                    Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                    Vector3 n0 = new Vector3(d0.x * nr, ny, d0.z * nr), n1 = new Vector3(d1.x * nr, ny, d1.z * nr);
                    float u0 = NoEdge + i * seg, u1 = u0 + seg;
                    Vector3 A = centre + d0 * p.x + Vector3.up * p.y, B = centre + d0 * q.x + Vector3.up * q.y;
                    Vector3 C = centre + d1 * q.x + Vector3.up * q.y, D = centre + d1 * p.x + Vector3.up * p.y;
                    Vector3 g = Vector3.Cross(B - A, C - A);
                    if (g.sqrMagnitude < 1e-12f) g = Vector3.Cross(C - A, D - A);
                    bool flip = Vector3.Dot(g, n0 + n1) < 0f;       // segments that run downwards or inwards face the other way
                    int k = Vert(A, n0, u0, 0f, NoEdge * 2f, len);
                    Vert(B, n0, u0, len, NoEdge * 2f, len);
                    Vert(C, n1, u1, len, NoEdge * 2f, len);
                    Vert(D, n1, u1, 0f, NoEdge * 2f, len);
                    if (flip) { tris.Add(k); tris.Add(k + 2); tris.Add(k + 1); tris.Add(k); tris.Add(k + 3); tris.Add(k + 2); }
                    else { tris.Add(k); tris.Add(k + 1); tris.Add(k + 2); tris.Add(k); tris.Add(k + 2); tris.Add(k + 3); }
                }
            }
            Vector2 first = profile[0], last = profile[profile.Length - 1];
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 d0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)), d1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                if (capBottom && first.x > 0.0001f) Tri(centre + Vector3.up * first.y, centre + d0 * first.x + Vector3.up * first.y, centre + d1 * first.x + Vector3.up * first.y, m);
                if (capTop && last.x > 0.0001f) Tri(centre + Vector3.up * last.y, centre + d1 * last.x + Vector3.up * last.y, centre + d0 * last.x + Vector3.up * last.y, m);
            }
        }

        /// <summary>Cylinder along +z (gun barrels).</summary>
        public void Barrel(Vector3 start, float radius, float length, int sides, Mat m)
        {
            Matrix4x4 keep = matrix;
            matrix = keep * Matrix4x4.TRS(start, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            Cylinder(Vector3.zero, radius, radius, length, sides, m);
            matrix = keep;
        }

        /// <summary>Lathed shape along +z from `start` (muzzle brakes, engine nacelles, nose cones).</summary>
        public void LatheZ(Vector3 start, Vector2[] profile, int sides, Mat m, bool capBack = true, bool capFront = true)
        {
            Matrix4x4 keep = matrix;
            matrix = keep * Matrix4x4.TRS(start, Quaternion.Euler(90f, 0f, 0f), Vector3.one);
            Lathe(Vector3.zero, profile, sides, m, capBack, capFront);
            matrix = keep;
        }

        /// <summary>Wheel / drum with its axle along x.</summary>
        public void Wheel(Vector3 centre, float radius, float width, int sides, Mat m)
        {
            Matrix4x4 keep = matrix;
            matrix = keep * Matrix4x4.TRS(centre - new Vector3(width * 0.5f, 0f, 0f), Quaternion.Euler(0f, 0f, -90f), Vector3.one);
            Cylinder(Vector3.zero, radius, radius, width, sides, m);
            matrix = keep;
        }

        /// <summary>Round bar between two points (antennas, struts, railings, pipes).</summary>
        public void Rod(Vector3 a, Vector3 b, float radius, int sides, Mat m)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.0001f) return;
            Matrix4x4 keep = matrix;
            matrix = keep * Matrix4x4.TRS(a, Quaternion.FromToRotation(Vector3.up, d / len), Vector3.one);
            Cylinder(Vector3.zero, radius, radius, len, sides, m);
            matrix = keep;
        }

        /// <summary>Square beam between two points (crane girders, scaffolding).</summary>
        public void Beam(Vector3 a, Vector3 b, float width, Mat m)
        {
            Vector3 d = b - a;
            float len = d.magnitude;
            if (len < 0.0001f) return;
            Matrix4x4 keep = matrix;
            matrix = keep * Matrix4x4.TRS((a + b) * 0.5f, Quaternion.FromToRotation(Vector3.up, d / len), Vector3.one);
            Box(Vector3.zero, new Vector3(width, len, width), m);
            matrix = keep;
        }

        /// <summary>
        /// Skin over a row of cross-sections (ship hulls, fuselages): every ring has the same number of points, going
        /// around in the same direction. Smooth around the ring, the ends can be closed.
        /// </summary>
        public void Loft(Vector3[][] rings, Mat m, bool capStart = true, bool capEnd = true, bool smooth = true)
        {
            int n = rings[0].Length, first = verts.Count;
            for (int r = 0; r < rings.Length - 1; r++)
            {
                Vector3 inside = Vector3.zero;
                for (int i = 0; i < n; i++) inside += rings[r][i] + rings[r + 1][i];
                inside /= n * 2;
                for (int i = 0; i < n; i++)
                {
                    int j = (i + 1) % n;
                    Vector3 a = rings[r][i], b = rings[r + 1][i], c = rings[r + 1][j], d = rings[r][j];
                    if ((a - d).sqrMagnitude < 1e-10f && (b - c).sqrMagnitude < 1e-10f) continue;
                    QuadOut(a, b, c, d, inside, m, false, false);
                }
            }
            if (smooth) SmoothNormals(first);
            if (capStart) Cap(rings[0], rings[1], m);
            if (capEnd) Cap(rings[rings.Length - 1], rings[rings.Length - 2], m);
        }

        void Cap(Vector3[] ring, Vector3[] neighbour, Mat m)
        {
            Vector3 c = Vector3.zero, inside = Vector3.zero;
            for (int i = 0; i < ring.Length; i++) { c += ring[i]; inside += neighbour[i]; }
            c /= ring.Length; inside /= ring.Length;
            for (int i = 0; i < ring.Length; i++)
            {
                Vector3 a = ring[i], b = ring[(i + 1) % ring.Length];
                if ((a - b).sqrMagnitude < 1e-10f) continue;
                TriOut(c, a, b, inside, m);
            }
        }

        /// <summary>Low-poly ball with per-vertex radius noise (rocks, tree crowns, domes); `smooth` rounds the shading.</summary>
        public void Blob(Vector3 centre, Vector3 radii, int rings, int segments, float roughness, int seed, Mat m, bool smooth = false)
        {
            var rnd = new System.Random(seed);
            var pts = new Vector3[(rings + 1) * segments];
            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings * Mathf.PI;
                for (int s = 0; s < segments; s++)
                {
                    float u = s / (float)segments * Mathf.PI * 2f;
                    float k = 1f + ((float)rnd.NextDouble() - 0.5f) * roughness;
                    if (r == 0 || r == rings) k = 1f;
                    Vector3 d = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                    pts[r * segments + s] = centre + Vector3.Scale(d, radii) * k;
                }
            }
            int first = verts.Count;
            for (int r = 0; r < rings; r++)
                for (int s = 0; s < segments; s++)
                {
                    int s1 = (s + 1) % segments;
                    Vector3 a = pts[r * segments + s], b = pts[r * segments + s1];
                    Vector3 c = pts[(r + 1) * segments + s1], d = pts[(r + 1) * segments + s];
                    if (r == 0) Tri(a, c, d, m);
                    else if (r == rings - 1) Tri(a, b, d, m);
                    else Quad(a, b, c, d, m, false, false);
                }
            if (smooth) SmoothNormals(first);
        }

        /// <summary>Averages the normals of all vertices added since `first` that share a position.</summary>
        void SmoothNormals(int first)
        {
            var sums = new Dictionary<Vector3Int, Vector3>();
            for (int i = first; i < verts.Count; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(verts[i] * 2000f);
                Vector3 s;
                sums.TryGetValue(key, out s);
                sums[key] = s + normals[i];
            }
            for (int i = first; i < verts.Count; i++)
            {
                Vector3 s = sums[Vector3Int.RoundToInt(verts[i] * 2000f)];
                if (s.sqrMagnitude > 1e-8f) normals[i] = s.normalized;
            }
        }

        /// <summary>Thin plate given by its outline (wings, fins, flags): visible from both sides.</summary>
        public void Plate(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, Vector3 thickness, Mat m)
        {
            Vector3 inside = (p0 + p1 + p2 + p3) * 0.25f - thickness * 0.5f;
            QuadOut(p0, p1, p2, p3, inside, m);
            QuadOut(p0 - thickness, p1 - thickness, p2 - thickness, p3 - thickness, inside, m);
            QuadOut(p0, p1, p1 - thickness, p0 - thickness, inside, m);
            QuadOut(p1, p2, p2 - thickness, p1 - thickness, inside, m);
            QuadOut(p2, p3, p3 - thickness, p2 - thickness, inside, m);
            QuadOut(p3, p0, p0 - thickness, p3 - thickness, inside, m);
        }

        public int VertexCount { get { return verts.Count; } }
        public int TriangleCount { get { return tris.Count / 3; } }

        public Mesh Build(string name)
        {
            var m = new Mesh { name = name };
            if (verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
            m.SetVertices(verts);
            m.SetNormals(normals);
            m.SetColors(colors);
            m.SetUVs(0, uv0);
            m.SetUVs(1, uv1);
            m.SetUVs(2, uv2);
            m.SetUVs(3, uv3);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);
            verts.Clear(); normals.Clear(); colors.Clear(); uv0.Clear(); uv1.Clear(); uv2.Clear(); uv3.Clear(); tris.Clear();
            matrix = Matrix4x4.identity;
            EndPart();
            return m;
        }
    }
}
