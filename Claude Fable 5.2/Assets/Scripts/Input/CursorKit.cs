using UnityEngine;

namespace WarStrategy
{
    /// <summary>
    /// Mouse cursors generated in code (no image files): a crosshair while an order waits for its target and a
    /// "plus in a ring" while the spawn tool of the test panel is armed (W-59).
    /// </summary>
    public static class CursorKit
    {
        public const int Default = 0, Target = 1, Spawn = 2;
        static Texture2D target, spawn;
        static int current = -1;

        /// <summary>New play session: the operating system cursor is the default one again.</summary>
        public static void ResetState() { current = -1; }

        static Texture2D Make(bool spawnStyle)
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { name = spawnStyle ? "CursorSpawn" : "CursorTarget", hideFlags = HideFlags.HideAndDontSave };
            var px = new Color32[n * n];
            Color32 line = spawnStyle ? new Color32(255, 220, 70, 255) : new Color32(255, 255, 255, 255);
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = x - 15.5f, dy = y - 15.5f, r = Mathf.Sqrt(dx * dx + dy * dy);
                    bool ring = Mathf.Abs(r - (spawnStyle ? 12.5f : 10.5f)) < 1.3f;
                    bool cross = (Mathf.Abs(dx) < 1.3f || Mathf.Abs(dy) < 1.3f) && (spawnStyle ? r < 7.5f : (r > 4.5f && r < 15.5f));
                    bool edge = Mathf.Abs(r - (spawnStyle ? 12.5f : 10.5f)) < 2.4f || ((Mathf.Abs(dx) < 2.4f || Mathf.Abs(dy) < 2.4f) && (spawnStyle ? r < 8.6f : (r > 3.4f && r < 15.5f)));
                    // bright shape with a dark rim so the cursor is visible on any background
                    px[y * n + x] = (ring || cross) ? line : (edge ? new Color32(0, 0, 0, 200) : new Color32(0, 0, 0, 0));
                }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        public static void Set(int kind)
        {
            if (kind == current) return;
            current = kind;
            if (kind == Default) { Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto); return; }
            if (target == null) { target = Make(false); spawn = Make(true); }
            Cursor.SetCursor(kind == Spawn ? spawn : target, new Vector2(16f, 16f), CursorMode.Auto);
        }
    }
}
