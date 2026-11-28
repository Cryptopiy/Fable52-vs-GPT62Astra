using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace WarStrategy
{
    public enum InputMode { Normal, Move, AttackMove, Patrol, Guard, Place, Spawn }

    /// <summary>
    /// Turns mouse and keyboard into selections and orders (W-44 .. W-48): click / box / double-click / Ctrl+A
    /// selection, control groups, context right-click, command hotkeys with a target cursor, Shift-queueing,
    /// building placement, factory hotkeys and rally points, and the spawn cursor of the test panel.
    /// Hotkeys and world clicks are ignored while the pointer is over UI or a text field has the focus.
    /// </summary>
    public sealed class PlayerController
    {
        readonly GameView view;
        readonly World world;
        readonly Selection sel;
        readonly CameraRig rig;
        public InputMode mode = InputMode.Normal;
        public UnitType placeType;
        // spawn tool parameters (set by the test panel)
        public UnitType spawnType;
        public int spawnFaction, spawnCount = 1;

        public bool dragging;
        public Vector2 dragStart;
        bool pressOnWorld;
        public int hoverUnit = -1;
        public bool hoverGroundValid;
        public float3 hoverGround;
        float hoverTimer, lastClickTime = -10f, lastGroupTime = -10f, tapA, tapS;
        int lastClickType = -1, lastGroupKey = -1;
        static readonly Key[] SlotKeys = { Key.Z, Key.X, Key.C, Key.V, Key.B, Key.N };

        public PlayerController(GameView view)
        {
            this.view = view;
            world = view.world;
            sel = view.selection;
            rig = view.rig;
        }

        void Say(string text) { view.hud.ShowMessage(text); }

        public void SetMode(InputMode m)
        {
            mode = m;
            if (m != InputMode.Place) view.units.previewActive = false;
            CursorKit.Set(m == InputMode.Normal || m == InputMode.Place ? CursorKit.Default : (m == InputMode.Spawn ? CursorKit.Spawn : CursorKit.Target));
        }

        // ------------------------------------------------------------------ commands (also called by the HUD buttons)

        public void CommandStop() { if (sel.Commandable) { world.orders.Stop(sel.units); Say("Stop"); } }
        public void CommandHold() { if (sel.Commandable) { world.orders.Hold(sel.units); Say("Hold position"); } }
        public void BeginTarget(InputMode m) { if (sel.Commandable) SetMode(m); }

        public void BeginPlace(UnitType type)
        {
            if (!sel.OnlyMainRobot) return;
            placeType = type;
            SetMode(InputMode.Place);
        }

        public void BeginSpawn(UnitType type, int faction, int count)
        {
            spawnType = type; spawnFaction = faction; spawnCount = count;
            SetMode(InputMode.Spawn);
        }

        public void Enqueue(UnitType type, int count)
        {
            Building b = sel.SingleBuilding;
            if (b == null || b.faction != Types.Player) return;
            if (!b.complete) { Say("The factory is not finished yet"); return; }
            int added = 0;
            for (int k = 0; k < count; k++) if (world.buildings.Enqueue(b, type)) added++;
            if (added == 0) Say("Production queue is full (" + Config.ProductionQueueMax + ")");
            else if (b.queue.Count == added && !world.economy.CanAfford(Types.Player, Config.Def(type).cost)) Say("Not enough resources");
        }

        public void CancelQueueItem(int index)
        {
            Building b = sel.SingleBuilding;
            if (b != null && b.faction == Types.Player) world.buildings.CancelItem(b, index);
        }

        public void CancelConstruction()
        {
            Building b = sel.SingleBuilding;
            if (b != null && b.faction == Types.Player && !b.complete && world.buildings.Cancel(b)) Say("Construction cancelled: full refund");
        }

        void SelectAllCombat()
        {
            sel.SelectInRect(rig.cam, Vector2.zero, Vector2.zero, false, -1, true, true);
            Say(sel.Count + " combat units selected");
        }

        // ------------------------------------------------------------------ per-frame update

        public void Update(float dt)
        {
            sel.Validate();
            bool overUi = GameInput.OverUi;
            bool typing = GameInput.Typing;
            Camera cam = rig.cam;
            Vector2 mouse = GameInput.MousePos;
            rig.commandKeysShared = sel.Commandable;

            // hover: unit under the cursor a few times per second, ground point every frame when a mode needs it
            hoverTimer -= dt;
            if (hoverTimer <= 0f)
            {
                hoverTimer = 0.08f;
                hoverUnit = overUi || !GameInput.MouseInWindow ? -1 : sel.Pick(cam, mouse);
            }
            hoverGroundValid = !overUi && GameInput.GroundPoint(world.map, GameInput.ScreenRay(cam, mouse), out hoverGround);

            if (!typing) Hotkeys();
            UpdatePlacementPreview();

            // ---- left mouse button
            if (GameInput.LeftDown)
            {
                pressOnWorld = !overUi;
                if (pressOnWorld)
                {
                    if (mode == InputMode.Normal) { dragging = true; dragStart = mouse; }
                    else LeftClickInMode();
                }
            }
            if (GameInput.LeftUp)
            {
                if (dragging)
                {
                    dragging = false;
                    if (Vector2.Distance(dragStart, mouse) > 6f) sel.SelectInRect(cam, dragStart, mouse, GameInput.Shift, -1, false, false);
                    else ClickSelect(mouse);
                }
                pressOnWorld = false;
            }
            // ---- right mouse button
            if (GameInput.RightDown && !overUi)
            {
                if (mode != InputMode.Normal) SetMode(InputMode.Normal);     // cancel targeting, placement or the spawn cursor
                else ContextOrder();
            }
        }

        void Hotkeys()
        {
            bool ctrl = GameInput.Ctrl;
            if (GameInput.Down(Key.Home) && world.mainRobot[Types.Player] >= 0) rig.FocusOn(world.units.pos[world.mainRobot[Types.Player]]);
            if (ctrl && GameInput.Down(Key.A)) { SelectAllCombat(); return; }

            for (int g = 1; g <= 9; g++)
            {
                if (!GameInput.Down(GameInput.DigitKey(g))) continue;
                if (ctrl) { sel.AssignGroup(g); Say("Group " + g + " assigned (" + sel.Count + " units)"); }
                else
                {
                    float2 centre;
                    bool any = sel.SelectGroup(g, out centre);
                    // double tap centres the camera on the group
                    if (any && lastGroupKey == g && Time.unscaledTime - lastGroupTime < 0.35f) rig.FocusOn(centre);
                    lastGroupKey = g; lastGroupTime = Time.unscaledTime;
                }
            }
            if (ctrl) return;

            if (sel.Commandable)
            {
                if (GameInput.Down(Key.M)) BeginTarget(InputMode.Move);
                if (GameInput.Down(Key.G)) BeginTarget(InputMode.Guard);
                if (GameInput.Down(Key.P)) BeginTarget(InputMode.Patrol);
                if (GameInput.Down(Key.H)) CommandHold();
                // A and S are also camera keys: a short tap is the command, holding the key pans the camera.
                if (GameInput.Down(Key.A)) tapA = Time.unscaledTime;
                if (GameInput.Up(Key.A) && Time.unscaledTime - tapA <= Config.KeyTapSeconds) BeginTarget(InputMode.AttackMove);
                if (GameInput.Down(Key.S)) tapS = Time.unscaledTime;
                if (GameInput.Up(Key.S) && Time.unscaledTime - tapS <= Config.KeyTapSeconds) CommandStop();
            }
            Key[] slots = SlotKeys;
            if (sel.OnlyMainRobot)
            {
                for (int k = 0; k < Config.Buildables.Length; k++)
                    if (GameInput.Down(slots[k])) BeginPlace(Config.Buildables[k]);
            }
            Building b = sel.SingleBuilding;
            if (b != null && b.faction == Types.Player && b.IsFactory)
            {
                UnitType[] products = Config.ProductsOf(b.type);
                for (int k = 0; k < products.Length; k++)
                    if (GameInput.Down(slots[k])) Enqueue(products[k], GameInput.Shift ? 5 : 1);
            }
        }

        void ClickSelect(Vector2 mouse)
        {
            UnitStore u = world.units;
            int hit = sel.Pick(rig.cam, mouse);
            float now = Time.unscaledTime;
            if (hit < 0)
            {
                if (!GameInput.Shift) sel.Clear();
                lastClickType = -1;
                return;
            }
            bool own = u.faction[hit] == Types.Player;
            int type = u.type[hit];
            if (own && !Types.IsBuilding(type) && lastClickType == type && now - lastClickTime < 0.35f)
            {
                // double click: every unit of this type on screen
                sel.SelectInRect(rig.cam, Vector2.zero, new Vector2(Screen.width, Screen.height), GameInput.Shift, type, false, false);
                lastClickType = -1;
                return;
            }
            lastClickTime = now; lastClickType = type;
            if (GameInput.Shift && own && !Types.IsBuilding(type) && sel.Commandable)
            {
                if (sel.Contains(hit)) sel.Remove(hit); else sel.Add(hit);      // Shift adds / removes
                return;
            }
            sel.Set(hit);
        }

        void LeftClickInMode()
        {
            if (!hoverGroundValid) return;
            hoverUnit = sel.Pick(rig.cam, GameInput.MousePos);        // fresh pick: the hover value is only refreshed a few times per second
            bool queue = GameInput.Shift;
            float2 p = hoverGround.xz;
            switch (mode)
            {
                case InputMode.Move:
                    world.orders.Move(sel.units, p, queue); Ping(p, new Color(0.4f, 1f, 0.5f)); SetMode(InputMode.Normal); break;
                case InputMode.AttackMove:
                    world.orders.Move(sel.units, p, queue, OrderType.AttackMove); Ping(p, new Color(1f, 0.45f, 0.3f)); SetMode(InputMode.Normal); break;
                case InputMode.Patrol:
                    world.orders.Patrol(sel.units, p, queue); Ping(p, new Color(0.4f, 0.8f, 1f));
                    if (!queue) SetMode(InputMode.Normal);            // with Shift further clicks add patrol points
                    break;
                case InputMode.Guard:
                    if (hoverUnit >= 0 && world.units.faction[hoverUnit] == Types.Player) world.orders.GuardUnit(sel.units, hoverUnit, queue);
                    else world.orders.GuardPosition(sel.units, p, queue);
                    Ping(p, new Color(1f, 0.9f, 0.3f)); SetMode(InputMode.Normal); break;
                case InputMode.Place:
                    TryPlace(); break;
                case InputMode.Spawn:
                {
                    string msg;
                    view.spawnTool.Request(spawnType, spawnFaction, spawnCount, p, out msg);
                    Say(msg);            // the spawn mode stays active for further clicks (W-59)
                    break;
                }
            }
        }

        /// <summary>Right click: attack a visible enemy, guard a friend, set a rally point, otherwise move (W-46).</summary>
        void ContextOrder()
        {
            UnitStore u = world.units;
            bool queue = GameInput.Shift;
            hoverUnit = sel.Pick(rig.cam, GameInput.MousePos);
            Building factory = sel.SingleBuilding;
            if (factory != null && factory.faction == Types.Player)
            {
                if (factory.IsFactory && hoverGroundValid)
                {
                    world.buildings.SetRally(factory, hoverGround.xz);
                    Ping(hoverGround.xz, new Color(1f, 1f, 0.4f));
                    Say("Rally point set");
                }
                return;
            }
            if (!sel.Commandable) return;
            if (hoverUnit >= 0 && u.IsAlive(hoverUnit))
            {
                if (u.faction[hoverUnit] != Types.Player)
                {
                    world.orders.Attack(sel.units, hoverUnit, queue);
                    Ping(u.pos[hoverUnit], new Color(1f, 0.25f, 0.2f));
                    return;
                }
                Building site = world.buildings.Get(hoverUnit);
                if (site != null && !site.complete && sel.OnlyMainRobot) { world.orders.Build(sel.units[0], site); Say("Resuming construction"); return; }
                if (!sel.Contains(hoverUnit) || sel.Count > 1)
                {
                    world.orders.GuardUnit(sel.units, hoverUnit, queue);
                    Ping(u.pos[hoverUnit], new Color(1f, 0.9f, 0.3f));
                    return;
                }
            }
            if (!hoverGroundValid) return;
            world.orders.notice = null;
            world.orders.Move(sel.units, hoverGround.xz, queue);
            if (world.orders.notice != null) Say(world.orders.notice);       // W-51 / W-52: "destination unreachable"
            Ping(hoverGround.xz, new Color(0.4f, 1f, 0.5f));
        }

        void Ping(float2 p, Color c) { view.markers.Ping(p, c); }

        void UpdatePlacementPreview()
        {
            UnitRenderer r = view.units;
            if (mode != InputMode.Place || !hoverGroundValid) { r.previewActive = false; return; }
            if (!sel.OnlyMainRobot) { SetMode(InputMode.Normal); return; }
            Footprint fp; string reason;
            bool ok = world.buildings.CanPlace(placeType, Types.Player, hoverGround.xz, true, out fp, out reason);
            r.previewActive = true;
            r.previewValid = ok && world.economy.CanAfford(Types.Player, Config.Def(placeType).cost);
            r.previewType = placeType;
            // An invalid site still shows the ghost under the cursor, snapped to the grid, in red.
            float2 c = ok ? fp.centre : world.map.CellCenter(world.map.CellAt(hoverGround.xz));
            r.previewPos = new float3(c.x, ok ? fp.height : math.max(world.map.Height(c), 0.4f), c.y);
        }

        void TryPlace()
        {
            Footprint fp; string reason;
            if (!world.buildings.CanPlace(placeType, Types.Player, hoverGround.xz, true, out fp, out reason)) { Say(reason ?? "Cannot build here"); return; }
            int cost = Config.Def(placeType).cost;
            if (!world.economy.TrySpend(Types.Player, cost)) { Say("Not enough resources"); return; }
            Building b = world.buildings.Create(placeType, Types.Player, fp, false);
            if (b == null) { world.economy.Refund(Types.Player, cost); Say("Cannot build here"); return; }
            world.orders.Build(world.mainRobot[Types.Player], b);
            Say(Config.Def(placeType).name + " placed: the Main Robot is on its way");
            SetMode(InputMode.Normal);
        }

        /// <summary>Esc: leave the current cursor mode. Returns false when there was nothing to cancel.</summary>
        public bool CancelMode()
        {
            if (mode == InputMode.Normal && !dragging) return false;
            dragging = false;
            SetMode(InputMode.Normal);
            return true;
        }
    }
}
