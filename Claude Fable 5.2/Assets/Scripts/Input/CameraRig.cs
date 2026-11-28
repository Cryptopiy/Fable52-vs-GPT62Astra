using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WarStrategy
{
    /// <summary>
    /// RTS camera (W-09 .. W-12, V-18): pan with WASD / arrows / screen edges / middle-mouse drag, zoom with the
    /// wheel, rotate with Q / E around the view centre. The zoom is one continuous distance from 5 m above the
    /// ground to a view of the entire map; the pitch steepens while zooming out. Pan and zoom are damped, and the
    /// camera glides over trees, rocks and buildings instead of cutting into them. It runs on unscaled time, so it
    /// also works while the simulation is paused or sped up. The free camera of the test panel is a simple fly mode.
    /// </summary>
    public sealed class CameraRig
    {
        public readonly Camera cam;
        MapData map;
        public float2 focus;
        public float yaw;                 // degrees
        public float distance, targetDistance;
        float focusHeight;
        float minDistance, maxDistance;
        float2 panVelocity;               // metres per second, eased towards the wanted speed (V-18)
        float clearance;                  // extra height that keeps the camera out of trees, rocks and buildings
        float lastDt;
        public bool freeMode;
        Vector3 freePos;
        float freeYaw, freePitch;
        /// <summary>Set by the player controller: with units selected, tapping A / S is a command, only holding pans.</summary>
        public bool commandKeysShared;
        float holdA, holdS;
        public bool inputEnabled = true;
        public float shake;               // 0..1, set by the view: big explosions close by nudge the camera (V-13)
        int limitsWidth, limitsHeight;      // window size the zoom limits were computed for

        public CameraRig(Camera cam) { this.cam = cam; }

        public float HeightAboveGround { get { return cam.transform.position.y - math.max(map != null ? map.Height(new float2(cam.transform.position.x, cam.transform.position.z)) : 0f, 0f); } }
        public float ZoomFraction { get { return math.saturate(math.log(distance / minDistance) / math.log(maxDistance / minDistance)); } }

        public void Attach(MapData map, float2 lookAt)
        {
            this.map = map;
            ComputeLimits();
            focus = lookAt;
            focusHeight = math.max(map.Height(focus), 0f);
            distance = targetDistance = Config.CameraStartDistance;
            panVelocity = float2.zero;
            clearance = 0f;
            // Look from behind the player's start towards the middle of the map.
            float2 toCentre = map.Center - lookAt;
            yaw = math.degrees(math.atan2(toCentre.x, toCentre.y));
            freeMode = false;
            Apply();
        }

        /// <summary>
        /// Zoom range (W-10). Closest: CameraMinHeight above the ground. Farthest: the circle around the whole map
        /// fits into the window at any rotation, so all four corners are on screen whatever the yaw is.
        /// </summary>
        void ComputeLimits()
        {
            limitsWidth = Screen.width; limitsHeight = Screen.height;
            float pitchFar = math.radians(Config.CameraPitchFar);
            minDistance = Config.CameraMinHeight / math.sin(math.radians(Config.CameraPitchNear));
            float radius = map.size * 0.70711f * Config.CameraWholeMapMargin;
            float tanV = math.tan(math.radians(Config.CameraFov) * 0.5f);
            float aspect = math.max(0.3f, (float)limitsWidth / math.max(1, limitsHeight));
            // The near edge of the circle is the tight one vertically (the view is tilted), its side horizontally.
            float vertical = radius * math.sin(pitchFar) / tanV + radius * math.cos(pitchFar);
            float horizontal = radius / (tanV * aspect) + radius * math.cos(pitchFar);
            maxDistance = math.max(vertical, horizontal);
            if (targetDistance > 0f) targetDistance = math.clamp(targetDistance, minDistance, maxDistance);
        }

        public void FocusOn(float2 p)
        {
            focus = math.clamp(p, 0f, map.size);
            if (freeMode) freePos = new Vector3(p.x, freePos.y, p.y) - Quaternion.Euler(0f, freeYaw, 0f) * Vector3.forward * 60f;
        }

        /// <summary>Fixed viewpoint for the benchmark.</summary>
        public void SetView(float2 lookAt, float dist, float yawDegrees)
        {
            freeMode = false;
            focus = lookAt; distance = targetDistance = math.clamp(dist, minDistance, maxDistance); yaw = yawDegrees;
            focusHeight = math.max(map.Height(focus), 0f);
            panVelocity = float2.zero;
            lastDt = 0f;                  // a jump: the clearance is taken over at once, not eased
            Apply();
        }

        public void ZoomTo(float fraction)
        {
            targetDistance = minDistance * math.pow(maxDistance / minDistance, math.saturate(fraction));
        }

        public void SetFree(bool on)
        {
            if (on == freeMode) return;
            freeMode = on;
            Transform t = cam.transform;
            if (on)
            {
                freePos = t.position;
                freeYaw = t.eulerAngles.y;
                freePitch = t.eulerAngles.x > 180f ? t.eulerAngles.x - 360f : t.eulerAngles.x;
            }
            else
            {
                // Back to the RTS rig, looking at what is in the middle of the screen now.
                float3 hit;
                if (GameInput.GroundPoint(map, new Ray(t.position, t.forward), out hit)) focus = hit.xz;
                else focus = math.clamp(new float2(t.position.x, t.position.z), 0f, map.size);
                yaw = t.eulerAngles.y;
                distance = targetDistance = math.clamp(math.distance(t.position, new Vector3(focus.x, map.Height(focus), focus.y)), minDistance, maxDistance);
            }
        }

        float Pitch()
        {
            // Low and cinematic when close, almost top-down when the whole map is in view.
            float z = ZoomFraction;
            return math.lerp(Config.CameraPitchNear, Config.CameraPitchFar, math.smoothstep(0.05f, 0.85f, z));
        }

        /// <summary>A / S pan only when they are not being used as command hotkeys (tap = command, hold = pan).</summary>
        bool PanKey(Key k, ref float hold, float dt)
        {
            if (!GameInput.Held(k)) { hold = 0f; return false; }
            hold += dt;
            return !commandKeysShared || hold > Config.KeyTapSeconds;
        }

        public void Update(float dt, bool blockMouse)
        {
            if (map == null) return;
            lastDt = dt;
            if (Screen.width != limitsWidth || Screen.height != limitsHeight) ComputeLimits();   // the window was resized
            if (!inputEnabled || GameInput.Typing) { Apply(); return; }
            if (freeMode) { UpdateFree(dt, blockMouse); return; }

            // ---- zoom (multiplicative, smoothed)
            if (!blockMouse)
            {
                float notches = GameInput.Scroll;
                if (math.abs(notches) > 0.001f) targetDistance = math.clamp(targetDistance * math.pow(Config.CameraZoomStep, -notches), minDistance, maxDistance);
            }
            distance = math.lerp(distance, targetDistance, 1f - math.exp(-dt / Config.CameraZoomSmoothTime));

            // ---- rotate around the view centre
            if (GameInput.Held(Key.Q)) yaw -= Config.CameraRotateSpeed * dt;
            if (GameInput.Held(Key.E)) yaw += Config.CameraRotateSpeed * dt;

            // ---- pan (speed grows with the zoom distance)
            float2 move = float2.zero;
            if (GameInput.Held(Key.W) || GameInput.Held(Key.UpArrow)) move.y += 1f;
            if (PanKey(Key.S, ref holdS, dt) || GameInput.Held(Key.DownArrow)) move.y -= 1f;
            if (GameInput.Held(Key.D) || GameInput.Held(Key.RightArrow)) move.x += 1f;
            if (PanKey(Key.A, ref holdA, dt) || GameInput.Held(Key.LeftArrow)) move.x -= 1f;
            if (Application.isFocused && GameInput.MouseInWindow && !GameInput.MiddleHeld)
            {
                Vector2 m = GameInput.MousePos;
                float e = Config.CameraEdgeScrollPixels;
                if (m.x <= e) move.x -= 1f; else if (m.x >= Screen.width - e) move.x += 1f;
                if (m.y <= e) move.y -= 1f; else if (m.y >= Screen.height - e) move.y += 1f;
            }
            float rad = math.radians(yaw);
            float2 fwd = new float2(math.sin(rad), math.cos(rad)), right = new float2(fwd.y, -fwd.x);
            float2 wanted = float2.zero;
            if (math.lengthsq(move) > 0f)
            {
                float speed = math.max(Config.CameraPanMinSpeed, distance * Config.CameraPanSpeedPerHeight) * (GameInput.Shift ? 2f : 1f);
                move = math.normalize(move);
                wanted = (right * move.x + fwd * move.y) * speed;
            }
            // damped pan: the view accelerates and coasts to a stop instead of starting and stopping dead
            panVelocity = math.lerp(panVelocity, wanted, 1f - math.exp(-dt / Config.CameraPanSmoothTime));
            if (math.lengthsq(panVelocity) < 0.0004f * distance * distance && math.lengthsq(wanted) == 0f) panVelocity = float2.zero;
            focus += panVelocity * dt;
            if (GameInput.MiddleHeld && !blockMouse)
            {
                // Drag the ground: one pixel of mouse travel moves the view by one pixel worth of world.
                Vector2 d = GameInput.MouseDelta;
                float worldPerPixel = 2f * distance * math.tan(math.radians(Config.CameraFov) * 0.5f) / Screen.height;
                focus -= (right * d.x + fwd * d.y / math.max(0.35f, math.sin(math.radians(Pitch())))) * worldPerPixel;
            }

            // At the far end of the zoom the view glides to the map centre so the entire map is on screen.
            float far = math.smoothstep(0.9f, 1f, ZoomFraction);
            if (far > 0f) focus = math.lerp(focus, map.Center, 1f - math.exp(-dt * 6f * far));
            focus = math.clamp(focus, 0f, map.size);                         // W-08: the camera cannot leave the map
            focusHeight = math.lerp(focusHeight, math.max(map.Height(focus), 0f), 1f - math.exp(-dt * 8f));
            Apply();
        }

        void Apply()
        {
            if (freeMode) return;
            float pitch = Pitch();
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 target = new Vector3(focus.x, focusHeight, focus.y);
            Vector3 pos = target - rot * Vector3.forward * distance;
            // Never below (or inside) the terrain, and never inside what stands on it: the camera rises over
            // trees, rocks and buildings near its position and sinks back behind them (V-18).
            float2 xz = new float2(pos.x, pos.z);
            float need = ObstacleHeight(xz);
            clearance = lastDt > 0f ? math.lerp(clearance, need, 1f - math.exp(-lastDt * Config.CameraClearanceRate)) : need;
            float ground = math.max(map.Height(xz), 0f) + Config.CameraTerrainClearance + clearance;
            if (pos.y < ground) pos.y = ground;
            Quaternion look = Quaternion.LookRotation(target - pos, Vector3.up);
            if (shake > 0.001f)
            {
                float t = Time.unscaledTime * 41f, amp = shake * Config.ShakeAmplitude * math.min(distance * 0.02f, 1.5f);
                pos += look * new Vector3(math.sin(t * 1.3f) * amp, math.sin(t * 1.7f + 1.3f) * amp, 0f);
            }
            cam.transform.SetPositionAndRotation(pos, look);
            cam.nearClipPlane = math.clamp(distance * 0.03f, 0.3f, 80f);
            cam.farClipPlane = math.max(4000f, distance * 3f + map.size * 1.6f);
        }

        /// <summary>Height of the tallest thing standing within a few metres of a point (0 on open ground).</summary>
        float ObstacleHeight(float2 p)
        {
            if (!map.InMap(p)) return 0f;
            int cx = map.CellX(p.x), cz = map.CellZ(p.y);
            float h = 0f;
            for (int z = cz - 2; z <= cz + 2; z++)
                for (int x = cx - 2; x <= cx + 2; x++)
                {
                    if (x < 0 || z < 0 || x >= map.navRes || z >= map.navRes) continue;
                    byte f = map.navGround[z * map.navRes + x];
                    if ((f & NavFlag.Building) != 0) h = math.max(h, Config.CameraClearBuilding);
                    else if ((f & NavFlag.Tree) != 0) h = math.max(h, Config.CameraClearTree);
                    else if ((f & NavFlag.Rock) != 0) h = math.max(h, Config.CameraClearRock);
                }
            return h;
        }

        void UpdateFree(float dt, bool blockMouse)
        {
            if (GameInput.MiddleHeld && !blockMouse)
            {
                Vector2 d = GameInput.MouseDelta;
                freeYaw += d.x * 0.18f;
                freePitch = math.clamp(freePitch - d.y * 0.18f, -85f, 89f);
            }
            if (GameInput.Held(Key.Q)) freeYaw -= Config.CameraRotateSpeed * dt;
            if (GameInput.Held(Key.E)) freeYaw += Config.CameraRotateSpeed * dt;
            Quaternion rot = Quaternion.Euler(freePitch, freeYaw, 0f);
            float height = math.max(4f, freePos.y - math.max(map.Height(new float2(freePos.x, freePos.z)), 0f));
            float speed = math.max(20f, height * 1.2f) * (GameInput.Shift ? 2f : 1f);
            Vector3 move = Vector3.zero;
            if (GameInput.Held(Key.W) || GameInput.Held(Key.UpArrow)) move += rot * Vector3.forward;
            if (GameInput.Held(Key.S) || GameInput.Held(Key.DownArrow)) move -= rot * Vector3.forward;
            if (GameInput.Held(Key.D) || GameInput.Held(Key.RightArrow)) move += rot * Vector3.right;
            if (GameInput.Held(Key.A) || GameInput.Held(Key.LeftArrow)) move -= rot * Vector3.right;
            freePos += move * speed * dt;
            if (!blockMouse) freePos += rot * Vector3.forward * GameInput.Scroll * math.max(10f, height * 0.25f);
            // "Ignores map limits except the borders": free in height and angle, but still inside the map and above ground.
            freePos.x = math.clamp(freePos.x, 0f, map.size);
            freePos.z = math.clamp(freePos.z, 0f, map.size);
            float ground = math.max(map.Height(new float2(freePos.x, freePos.z)), 0f) + Config.CameraTerrainClearance;
            freePos.y = math.clamp(freePos.y, ground, 30000f);
            cam.transform.SetPositionAndRotation(freePos, rot);
            cam.nearClipPlane = math.clamp(height * 0.03f, 0.3f, 80f);
            cam.farClipPlane = math.max(4000f, height * 3f + map.size * 1.8f);
        }
    }
}
