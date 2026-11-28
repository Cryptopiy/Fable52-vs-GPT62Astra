using UnityEngine;
using UnityEngine.UI;

namespace WarStrategy
{
    /// <summary>
    /// Bottom-right panel of the HUD: order buttons with hotkeys (W-47), the build menu of the Main Robot (W-36) and
    /// the production panel of a factory with unit buttons, the 20-slot queue and its progress bar (W-38).
    /// </summary>
    public sealed partial class Hud
    {
        RectTransform cmdPanel, orderRow, buildRow, prodRow, queueRow;
        Button[] orderButtons;
        readonly Button[] buildButtons = new Button[5];
        readonly Button[] prodButtons = new Button[6];
        readonly Button[] queueSlots = new Button[Config.ProductionQueueMax];
        RectTransform prodFill;
        Text prodStatus, panelTitle;
        Button cancelSite;
        UnitType shownFactory = UnitType.MainRobot;
        static readonly string[] hoverTips = new string[Types.Count * 2];

        static string Abbrev(UnitType t)
        {
            switch (t)
            {
                case UnitType.Tank: return "TK"; case UnitType.Artillery: return "AR"; case UnitType.Apc: return "AP"; case UnitType.Infantry: return "IN";
                case UnitType.MobileAA: return "AA"; case UnitType.Scout: return "SC"; case UnitType.Fighter: return "FI"; case UnitType.Bomber: return "BO";
                case UnitType.AirRecon: return "RE"; case UnitType.Cruiser: return "CR"; case UnitType.Destroyer: return "DE"; case UnitType.Battleship: return "BS";
                default: return "?";
            }
        }

        /// <summary>Cached hover tooltip of a unit type (no string building while the pointer rests on a unit).</summary>
        public static string HoverTip(int type, bool own)
        {
            int k = type * 2 + (own ? 0 : 1);
            if (hoverTips[k] == null)
                hoverTips[k] = "<b>" + Config.Units[type].name + "</b>" + (own ? "" : "  (enemy)") + "\n" + StatsText(Config.Units[type]);
            return hoverTips[k];
        }

        void BuildCommandPanel()
        {
            cmdPanel = UiKit.Panel(root, "Commands", UiKit.PanelColor);
            UiKit.Place(cmdPanel, new Vector2(1f, 0f), -12f, 12f, 572f, 244f);
            panelTitle = UiKit.LabelAt(cmdPanel, "", 15, 18f, 10f, 536f, 22f);
            panelTitle.color = UiKit.DimText;

            // ---- orders (W-47)
            orderRow = (RectTransform)new GameObject("Orders", typeof(RectTransform)).transform;
            orderRow.SetParent(cmdPanel, false);
            UiKit.At(orderRow, 6f, 36f, 560f, 62f);
            PlayerController pc() { return view.controller; }
            orderButtons = new[]
            {
                UiKit.Button(orderRow, "Move", 10f, 0f, 86f, 58f, () => pc().BeginTarget(InputMode.Move), "Move  [M]\nGo to a point without stopping to fight. Right click does the same.", 13),
                UiKit.Button(orderRow, "Attack-move", 100f, 0f, 96f, 58f, () => pc().BeginTarget(InputMode.AttackMove), "Attack-move  [A, then click]\nMove and fight everything on the way. (Tap A; holding A pans the camera.)", 13),
                UiKit.Button(orderRow, "Stop", 200f, 0f, 76f, 58f, () => pc().CommandStop(), "Stop  [S]\nCancel all orders. (Tap S; holding S pans the camera.)", 13),
                UiKit.Button(orderRow, "Guard", 280f, 0f, 82f, 58f, () => pc().BeginTarget(InputMode.Guard), "Guard  [G, then click]\nClick a friendly unit to escort it, or the ground to guard that position.", 13),
                UiKit.Button(orderRow, "Patrol", 366f, 0f, 86f, 58f, () => pc().BeginTarget(InputMode.Patrol), "Patrol  [P, then click]\nGo back and forth between here and the point, attacking on the way. Shift adds points.", 13),
                UiKit.Button(orderRow, "Hold", 456f, 0f, 94f, 58f, () => pc().CommandHold(), "Hold position  [H]\nNever move; fire only at what comes into range.", 13),
            };
            int[] orderIcons = { UiTheme.IconMove, UiTheme.IconAttack, UiTheme.IconStop, UiTheme.IconGuard, UiTheme.IconPatrol, UiTheme.IconHold };
            for (int k = 0; k < orderButtons.Length; k++) UiKit.SetButtonIcon(orderButtons[k], orderIcons[k], 30f);

            // ---- build menu of the Main Robot
            buildRow = (RectTransform)new GameObject("Build", typeof(RectTransform)).transform;
            buildRow.SetParent(cmdPanel, false);
            UiKit.At(buildRow, 6f, 102f, 560f, 136f);
            for (int k = 0; k < Config.Buildables.Length; k++)
            {
                UnitType t = Config.Buildables[k];
                UnitDef d = Config.Def(t);
                buildButtons[k] = UiKit.Button(buildRow, d.name + "\n" + d.cost, 10f + k * 108f, 0f, 104f, 106f, () => pc().BeginPlace(t),
                    "<b>" + d.name + "</b>  [" + Config.SlotHotkeys[k] + "]\n" + StatsText(d) + "\nLeft click places it (green = valid), right click or Esc cancels.", 13);
                UiKit.SetButtonPortrait(buildButtons[k], t).rectTransform.offsetMin = new Vector2(4f, 36f);
            }
            UiKit.LabelAt(buildRow, "Only the Main Robot builds, one building at a time. It must stay next to the site.", 13, 12f, 110f, 540f, 20f).color = UiKit.DimText;

            // ---- production panel of a factory
            prodRow = (RectTransform)new GameObject("Production", typeof(RectTransform)).transform;
            prodRow.SetParent(cmdPanel, false);
            UiKit.At(prodRow, 6f, 36f, 560f, 204f);
            for (int k = 0; k < prodButtons.Length; k++)
            {
                int slot = k;
                prodButtons[k] = UiKit.Button(prodRow, "", 10f + k * 91f, 0f, 87f, 88f, () => OnProductButton(slot), null, 12);
                UiKit.SetButtonPortrait(prodButtons[k], UnitType.Tank).rectTransform.offsetMin = new Vector2(4f, 32f);
            }
            prodFill = UiKit.Bar(prodRow, 10f, 94f, 540f, 12f, UiKit.AccentColor);
            prodStatus = UiKit.LabelAt(prodRow, "", 14, 12f, 108f, 536f, 20f);
            queueRow = (RectTransform)new GameObject("Queue", typeof(RectTransform)).transform;
            queueRow.SetParent(prodRow, false);
            UiKit.At(queueRow, 0f, 132f, 560f, 60f);
            for (int k = 0; k < queueSlots.Length; k++)
            {
                int index = k;
                queueSlots[k] = UiKit.Button(queueRow, "", 10f + (k % 10) * 54.4f, (k / 10) * 30f, 51f, 27f, () => view.controller.CancelQueueItem(index),
                    "Queued unit. Click to cancel it; a unit already in production is refunded in full.", 11);
                UiKit.SetButtonPortrait(queueSlots[k], UnitType.Tank, true);
            }

            cancelSite = UiKit.Button(cmdPanel, "Cancel construction (full refund)", 16f, 180f, 320f, 46f, () => view.controller.CancelConstruction(),
                "Cancel this construction site and get the full price back.");
            UiKit.SetButtonIcon(cancelSite, UiTheme.IconCancel, 18f);
        }

        void OnProductButton(int slot)
        {
            Building b = view.selection.SingleBuilding;
            if (b == null) return;
            UnitType[] products = Config.ProductsOf(b.type);
            if (slot < products.Length) view.controller.Enqueue(products[slot], GameInput.Shift ? 5 : 1);
        }

        void RefreshCommands()
        {
            Selection sel = view.selection;
            Building b = sel.SingleBuilding;
            bool ownBuilding = b != null && b.faction == Types.Player;
            bool factory = ownBuilding && b.IsFactory && b.complete;
            bool robot = sel.OnlyMainRobot;
            bool units = sel.Commandable;

            orderRow.gameObject.SetActive(units);
            buildRow.gameObject.SetActive(robot);
            prodRow.gameObject.SetActive(factory);
            cancelSite.gameObject.SetActive(ownBuilding && !b.complete);
            // nothing to command: the panel makes room for the battlefield
            bool anything = units || robot || ownBuilding;
            if (cmdPanel.gameObject.activeSelf != anything) cmdPanel.gameObject.SetActive(anything);
            panelTitle.text = factory ? Config.Def(b.type).name + " production (Shift+click queues 5)" : (robot ? "Orders and build menu" : (units ? "Orders" : (ownBuilding ? Config.Def(b.type).name : "")));

            if (robot)
            {
                for (int k = 0; k < buildButtons.Length; k++)
                    UiKit.Caption(buildButtons[k]).color = world.economy.CanAfford(Types.Player, Config.Def(Config.Buildables[k]).cost) ? UiKit.TextColor : new Color(1f, 0.45f, 0.4f);
            }
            if (!factory) { shownFactory = UnitType.MainRobot; return; }

            UnitType[] products = Config.ProductsOf(b.type);
            if (shownFactory != b.type)
            {
                shownFactory = b.type;
                for (int k = 0; k < prodButtons.Length; k++)
                {
                    bool used = k < products.Length;
                    prodButtons[k].gameObject.SetActive(used);
                    if (!used) continue;
                    UnitDef d = Config.Def(products[k]);
                    UiKit.Caption(prodButtons[k]).text = d.name + "\n" + d.cost;
                    UiKit.SetButtonPortrait(prodButtons[k], products[k]).rectTransform.offsetMin = new Vector2(4f, 32f);
                    UiKit.SetTooltip(prodButtons[k], "<b>" + d.name + "</b>  [" + Config.SlotHotkeys[k] + "]\n" + StatsText(d));
                }
            }
            for (int k = 0; k < products.Length; k++)
                UiKit.Caption(prodButtons[k]).color = world.economy.CanAfford(Types.Player, Config.Def(products[k]).cost) ? UiKit.TextColor : new Color(1f, 0.45f, 0.4f);
            for (int k = 0; k < queueSlots.Length; k++)
            {
                bool used = k < b.queue.Count;
                if (queueSlots[k].gameObject.activeSelf != used) queueSlots[k].gameObject.SetActive(used);
                if (!used) continue;
                Text cap = UiKit.Caption(queueSlots[k]);
                string code = Abbrev(b.queue[k]);
                if (cap.text != code || !queueSlots[k].transform.GetChild(0).GetComponent<RawImage>().enabled)
                {
                    cap.text = code;
                    UiKit.SetButtonPortrait(queueSlots[k], b.queue[k], true);
                }
            }
            UiKit.SetBar(prodFill, b.queue.Count > 0 && b.prodPaid ? b.prodProgress : 0f);
            if (b.queue.Count == 0) prodStatus.text = "Queue empty. Right click on the map sets the rally point.";
            else if (b.waitingCap && !b.prodPaid) prodStatus.text = "<color=#ff6050>Unit cap reached</color>";
            else if (b.waitingResources && !b.prodPaid) prodStatus.text = "<color=#ff6050>Not enough resources</color> for " + Config.Def(b.queue[0]).name + " (" + Config.Def(b.queue[0]).cost + ")";
            else prodStatus.text = "Building " + Config.Def(b.queue[0]).name + "  " + (int)(b.prodProgress * 100f) + " %     queue " + b.queue.Count + " / " + Config.ProductionQueueMax;
        }
    }
}
