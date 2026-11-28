using System.Text;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>
    /// In-match HUD (W-53): resource bank with capacity, income and FULL warning, match clock, enemy-AI status, the
    /// message line, the selection info panel, the command / build / production panel (Hud.Commands.cs), the stats
    /// tooltip and the selection box. Texts are refreshed five times per second, never every frame.
    /// </summary>
    public sealed partial class Hud
    {
        readonly GameView view;
        public readonly Canvas canvas;
        readonly RectTransform root;
        Text bankText, incomeText, clockText, aiText;
        Text messageText;
        float messageUntil;
        RectTransform infoPanel, infoHp, infoHpBack;
        Text infoTitle, infoBody;
        RawImage infoPortrait;
        Image infoPortraitFrame;
        int shownPortrait = -2;
        RectTransform tipPanel, boxRect;
        Text tipText;
        float refresh;
        int shownSelection = -1;
        readonly StringBuilder sb = new StringBuilder(512);
        World world { get { return view.world; } }

        public Hud(GameView view)
        {
            this.view = view;
            canvas = UiKit.CreateCanvas("HUD", 10);
            root = (RectTransform)canvas.transform;

            // ---- top bar
            RectTransform bar = UiKit.Panel(root, "TopBar", UiKit.PanelColor);
            bar.anchorMin = new Vector2(0f, 1f); bar.anchorMax = new Vector2(1f, 1f); bar.pivot = new Vector2(0.5f, 1f);
            bar.anchoredPosition = new Vector2(0f, 6f); bar.sizeDelta = new Vector2(12f, 52f);
            UiKit.Icon(bar, UiTheme.IconResource, 22f, 15f, 24f, UiTheme.Gold);
            bankText = UiKit.LabelAt(bar, "", 19, 54f, 12f, 400f, 30f);
            incomeText = UiKit.LabelAt(bar, "", 19, 470f, 12f, 360f, 30f);
            incomeText.color = UiKit.DimText;
            UiKit.SetTooltip(UiKit.Panel(bar, "BankTip", new Color(0f, 0f, 0f, 0.001f)), "Resource bank: current / capacity. Storages raise the capacity; income above it is lost (FULL).");
            UiKit.At((RectTransform)bar.Find("BankTip"), 0f, 6f, 820f, 44f);
            clockText = UiKit.Label(bar, "", 19, TextAnchor.MiddleLeft, UiKit.TextColor);
            UiKit.Place(clockText.rectTransform, new Vector2(0.5f, 0.5f), 90f, -3f, 420f, 30f);
            Image clock = UiKit.Icon(bar, UiTheme.IconClock, 0f, 0f, 22f, UiKit.DimText);
            UiKit.Place(clock.rectTransform, new Vector2(0.5f, 0.5f), -150f, -3f, 22f, 22f);
            clock.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            aiText = UiKit.Label(bar, "", 19, TextAnchor.MiddleRight, UiKit.TextColor);
            UiKit.Place(aiText.rectTransform, new Vector2(1f, 0.5f), -24f, -3f, 420f, 30f);
            Image chip = UiKit.Icon(bar, UiTheme.IconAi, 0f, 0f, 22f, UiKit.DimText);
            UiKit.Place(chip.rectTransform, new Vector2(1f, 0.5f), -196f, -3f, 22f, 22f);

            // ---- message line (errors and notices)
            messageText = UiKit.Label(root, "", 24, TextAnchor.MiddleCenter, new Color(1f, 0.92f, 0.5f));
            UiKit.Place(messageText.rectTransform, new Vector2(0.5f, 1f), 0f, -62f, 1200f, 40f);
            var outline = messageText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.9f); outline.effectDistance = new Vector2(1.5f, -1.5f);

            // ---- selection info (bottom left)
            infoPanel = UiKit.Panel(root, "Info", UiKit.PanelColor);
            UiKit.Place(infoPanel, new Vector2(0f, 0f), 12f, 12f, 440f, 244f);
            // portrait of the selected unit in an inset frame, title and health bar beside it
            RectTransform pf = UiKit.Panel(infoPanel, "PortraitFrame", new Color(0.55f, 0.68f, 0.85f, 1f), false);
            UiKit.At(pf, 14f, 14f, 96f, 72f);
            infoPortraitFrame = pf.GetComponent<Image>();
            infoPortraitFrame.sprite = UiTheme.slot; infoPortraitFrame.type = Image.Type.Sliced;
            infoPortrait = UiKit.Portrait(pf, UnitType.MainRobot, 3f, 3f, 90f, 66f);
            infoTitle = UiKit.LabelAt(infoPanel, "", 21, 122f, 14f, 304f, 28f);
            infoTitle.fontStyle = FontStyle.Bold;
            infoHp = UiKit.Bar(infoPanel, 122f, 50f, 304f, 12f, new Color(0.3f, 0.9f, 0.35f));
            infoHpBack = (RectTransform)infoHp.parent;
            infoBody = UiKit.LabelAt(infoPanel, "", 15, 16f, 96f, 410f, 142f, TextAnchor.UpperLeft);
            infoBody.lineSpacing = 1.1f;

            BuildCommandPanel();

            // ---- selection box and tooltip (on top)
            boxRect = UiKit.Panel(root, "SelectionBox", new Color(0.4f, 1f, 0.5f, 0.12f), false);
            boxRect.gameObject.AddComponent<Outline>().effectColor = new Color(0.4f, 1f, 0.5f, 0.9f);
            boxRect.gameObject.SetActive(false);
            tipPanel = UiKit.Panel(root, "Tooltip", UiKit.PanelColor, false);
            tipPanel.GetComponent<Image>().color = new Color(0.22f, 0.29f, 0.38f, 0.99f);
            tipText = UiKit.Label(tipPanel, "", 15, TextAnchor.UpperLeft, UiKit.TextColor);
            UiKit.Stretch(tipText.rectTransform, 14f, 11f, 14f, 11f);
            tipPanel.gameObject.SetActive(false);
        }

        public void ShowMessage(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            messageText.text = text;
            messageUntil = Time.unscaledTime + 3.5f;
        }

        public void SetVisible(bool on) { canvas.enabled = on; }

        /// <summary>Stats block used by tooltips and the info panel (W-53).</summary>
        public static string StatsText(UnitDef d)
        {
            var s = new StringBuilder(256);
            s.Append("HP ").Append((int)d.hp).Append("   armor ").Append(d.armor);
            if (d.move != MoveClass.Static) s.Append("   speed ").Append((int)d.speed).Append(" m/s");
            s.Append("\nvision ").Append((int)d.vision).Append(" m");
            if (d.cost > 0) s.Append("   cost ").Append(d.cost).Append("   build ").Append((int)d.buildTime).Append(" s");
            AppendWeapon(s, d.weaponA);
            AppendWeapon(s, d.weaponB);
            if (!d.weaponA.Enabled && d.move != MoveClass.Static) s.Append("\nunarmed");
            s.Append('\n').Append(d.role);
            return s.ToString();
        }

        static void AppendWeapon(StringBuilder s, WeaponDef w)
        {
            if (!w.Enabled) return;
            s.Append("\n").Append(w.damageType).Append(": ").Append((int)w.damage).Append(" dmg / ").Append(w.reload.ToString("0.##")).Append(" s, range ").Append((int)w.range).Append(" m");
            if (w.minRange > 0f) s.Append(" (min ").Append((int)w.minRange).Append(')');
            if (w.splash > 0f) s.Append(", splash ").Append(w.splash.ToString("0.#")).Append(" m");
            s.Append(", hits ");
            bool first = true;
            if ((w.targets & TargetMask.Ground) != 0) { s.Append("ground"); first = false; }
            if ((w.targets & TargetMask.Naval) != 0) { s.Append(first ? "" : "+").Append("naval"); first = false; }
            if ((w.targets & TargetMask.Air) != 0) s.Append(first ? "" : "+").Append("air");
        }

        static string OrderName(byte order)
        {
            switch ((OrderType)order)
            {
                case OrderType.Move: return "moving";
                case OrderType.AttackMove: return "attack-move";
                case OrderType.Attack: return "attacking";
                case OrderType.Guard: return "guarding";
                case OrderType.Patrol: return "patrolling";
                case OrderType.Hold: return "holding position";
                case OrderType.Build: return "building";
                default: return "idle";
            }
        }

        public void Update(float dt)
        {
            if (world == null) return;
            UpdateSelectionBox();
            UpdateTooltip();
            if (messageUntil > 0f && Time.unscaledTime > messageUntil) { messageText.text = ""; messageUntil = 0f; }
            if (world.capReached) { world.capReached = false; ShowMessage("Unit cap reached (" + Config.MaxUnitsPerFaction + " per faction)"); }

            refresh -= dt;
            bool selectionChanged = shownSelection != view.selection.version;
            if (refresh > 0f && !selectionChanged) return;
            refresh = 0.2f;
            shownSelection = view.selection.version;

            Economy e = world.economy;
            int p = Types.Player;
            bankText.text = "Resources  " + ((int)e.bank[p]).ToString("N0") + " / " + e.capacity[p].ToString("N0") + (e.full[p] ? "   <color=#ff5040><b>FULL</b></color>" : "");
            incomeText.text = "Income  +" + e.incomePerSecond[p].ToString("F1") + " /s     total " + ((int)e.totalIncome[p]).ToString("N0");
            clockText.text = UiKit.Time(world.Time) + (world.paused ? "   PAUSED" : (math.abs(world.gameSpeed - 1f) > 0.01f ? "   x" + world.gameSpeed.ToString("0.##") : "")) +
                             "     units " + world.unitCount[p];
            aiText.text = world.aiEnabled ? "ENEMY AI: <color=#70e070>ON</color>" : "ENEMY AI: <color=#ff6050>OFF</color>";
            RefreshInfo();
            RefreshCommands();
        }

        /// <summary>Portrait beside the title: the type of a single selection, or of the most common type of a group (-1 = none).</summary>
        void ShowPortrait(int type)
        {
            if (type == shownPortrait && infoPortrait.texture == UiKit.portraits) return;
            shownPortrait = type;
            bool on = type >= 0 && UiKit.portraits != null;
            infoPortrait.texture = UiKit.portraits;
            infoPortrait.enabled = on;
            infoPortraitFrame.enabled = type >= 0;
            if (type >= 0) infoPortrait.uvRect = IconStudio.Uv((UnitType)type);
            float left = type >= 0 ? 122f : 16f;
            UiKit.At(infoTitle.rectTransform, left, 14f, 426f - left, 28f);
            UiKit.At(infoHpBack, left, 50f, 426f - left, 12f);
            UiKit.At(infoBody.rectTransform, 16f, type >= 0 ? 96f : 74f, 410f, 142f);
        }

        void RefreshInfo()
        {
            Selection sel = view.selection;
            UnitStore u = world.units;
            sb.Length = 0;
            if (sel.Count == 0)
            {
                infoTitle.text = "Nothing selected";
                ShowPortrait(-1);
                UiKit.SetBar(infoHp, 0f);
                infoBody.text = "Left click selects, drag a box for a group.\nRight click: move / attack / guard.\nCtrl+A all combat units, Ctrl+1..9 assign groups.\nHome: jump to the Main Robot.";
                return;
            }
            if (sel.Count == 1)
            {
                int i = sel.units[0];
                UnitDef d = Config.Units[u.type[i]];
                bool own = u.faction[i] == Types.Player;
                infoTitle.text = d.name + (own ? "" : "  <color=#ff6050>(enemy)</color>");
                ShowPortrait(u.type[i]);
                float hp = math.max(0f, u.hp[i]);
                UiKit.SetBar(infoHp, hp / d.hp);
                sb.Append("HP ").Append((int)hp).Append(" / ").Append((int)d.hp);
                Building b = world.buildings.Get(i);
                if (b != null)
                {
                    if (!b.complete) sb.Append("\nUnder construction: ").Append((int)(b.progress * 100f)).Append(" %  (the Main Robot must stay next to it)");
                    else if (b.IsFactory && own) sb.Append("\nQueue ").Append(b.queue.Count).Append(" / ").Append(Config.ProductionQueueMax).Append(b.hasRally ? "   rally point set" : "   right click sets the rally point");
                    else if (b.type == UnitType.Extractor) sb.Append("\nIncome +").Append(Config.ExtractorIncome).Append(" /s while its field is ours");
                    else if (b.type == UnitType.Storage) sb.Append("\nBank capacity +").Append(Config.StorageCapacity);
                }
                else if (own) sb.Append("     ").Append(OrderName(u.order[i])).Append(u.queueCount[i] > 0 ? " (+" + u.queueCount[i] + " queued)" : "");
                sb.Append('\n').Append(StatsText(d));
                infoBody.text = sb.ToString();
                return;
            }
            // group: counts by type
            infoTitle.text = sel.Count + " units selected";
            float total = 0f, max = 0f;
            int shownUnits = math.min(sel.Count, 2000);
            for (int k = 0; k < shownUnits; k++) { int i = sel.units[k]; total += math.max(0f, u.hp[i]); max += Config.Units[u.type[i]].hp; }
            UiKit.SetBar(infoHp, max > 0f ? total / max : 0f);
            int col = 0, most = -1;
            for (int t = 0; t < Types.Count; t++)
                if (sel.countByType[t] > 0 && (most < 0 || sel.countByType[t] > sel.countByType[most])) most = t;
            ShowPortrait(most);
            for (int t = 0; t < Types.Count; t++)
            {
                if (sel.countByType[t] == 0) continue;
                sb.Append(Config.Units[t].name).Append("  x").Append(sel.countByType[t]);
                sb.Append(++col % 2 == 0 ? "\n" : "      ");
            }
            infoBody.text = sb.ToString();
        }

        void UpdateSelectionBox()
        {
            PlayerController pc = view.controller;
            bool show = pc != null && pc.dragging && Vector2.Distance(pc.dragStart, GameInput.MousePos) > 6f;
            if (boxRect.gameObject.activeSelf != show) boxRect.gameObject.SetActive(show);
            if (!show) return;
            // screen pixels -> canvas units
            float k = 1f / canvas.scaleFactor;
            Vector2 a = pc.dragStart * k, b = GameInput.MousePos * k;
            Vector2 min = Vector2.Min(a, b), size = Vector2.Max(a, b) - min;
            boxRect.anchorMin = boxRect.anchorMax = Vector2.zero; boxRect.pivot = Vector2.zero;
            boxRect.anchoredPosition = min; boxRect.sizeDelta = size;
        }

        void UpdateTooltip()
        {
            string text = null;
            if (TooltipSource.current != null) text = TooltipSource.current.text;
            else
            {
                // hovering a unit in the world shows its stats (W-53)
                PlayerController pc = view.controller;
                int h = pc != null ? pc.hoverUnit : -1;
                if (h >= 0 && world.units.IsAlive(h) && pc.mode == InputMode.Normal && !pc.dragging)
                {
                    text = HoverTip(world.units.type[h], world.units.faction[h] == Types.Player);
                }
            }
            bool show = !string.IsNullOrEmpty(text);
            if (tipPanel.gameObject.activeSelf != show)
            {
                tipPanel.gameObject.SetActive(show);
                if (show) tipPanel.SetAsLastSibling();      // above the test panel and the overlays that were added later
            }
            if (!show) return;
            if (tipText.text != text) tipText.text = text;
            float k = 1f / canvas.scaleFactor;
            float w = 440f, hgt = tipText.preferredHeight + 24f;
            Vector2 m = GameInput.MousePos * k;
            float x = m.x + 22f, y = m.y - 22f;
            float screenW = Screen.width * k, screenH = Screen.height * k;
            if (x + w > screenW - 8f) x = m.x - w - 16f;
            if (y - hgt < 8f) y = hgt + 8f;
            if (y > screenH - 8f) y = screenH - 8f;
            tipPanel.anchorMin = tipPanel.anchorMax = Vector2.zero; tipPanel.pivot = new Vector2(0f, 1f);
            tipPanel.anchoredPosition = new Vector2(x, y); tipPanel.sizeDelta = new Vector2(w, hgt);
        }
    }
}
