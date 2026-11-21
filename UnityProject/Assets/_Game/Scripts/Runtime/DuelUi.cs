using System;
using System.Collections.Generic;
using FixedDuel.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace FixedDuel.Runtime
{
    public sealed class DuelUi : IDisposable
    {
        private static readonly Color Ink = new Color(.045f, .062f, .085f, .94f);
        private static readonly Color Muted = new Color(.61f, .68f, .75f);
        private readonly DuelController owner;
        private readonly GameObject root;
        private readonly Font font;
        private readonly InputActionAsset pointerActions;
        private readonly InputSystemUIInputModule pointerModule;
        private readonly InputActionReference[] pointerReferences;
        private GameObject content;
        private Text status, score, timer, countdown, debug, modeChoice;
        private readonly Text[] readyLabels = new Text[2];
        private readonly List<Hud> huds = new List<Hud>();
        private readonly Image[] modeButtons = new Image[2];

        private sealed class Hud
        {
            internal int Slot;
            internal Text Life, Stamina, State, Threat, Counter;
            internal RectTransform LifeFill, StaminaFill;
            internal Image[] Directions;
            internal RectTransform EnemyLifeFill;
            internal Text EnemyLife;
        }

        public DuelUi(DuelController controller)
        {
            owner = controller;
            font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei", "SimHei", "Noto Sans CJK SC", "Arial" }, 32);
            if (font == null) font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            root = new GameObject("Duel UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(controller.transform, false);
            Canvas canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = .5f;
            // Own this asset rather than sharing InputSystemUIInputModule's static default actions
            // across scene unload/reload. Configure while inactive so OnEnable never assigns defaults.
            var events = new GameObject("Pointer UI"); events.SetActive(false); events.transform.SetParent(root.transform);
            events.AddComponent<EventSystem>(); pointerModule = events.AddComponent<InputSystemUIInputModule>();
            pointerActions = ScriptableObject.CreateInstance<InputActionAsset>();
            InputActionMap ui = pointerActions.AddActionMap("PointerUI");
            InputAction point = ui.AddAction("Point", InputActionType.PassThrough, "<Mouse>/position"); point.expectedControlType = "Vector2";
            InputAction click = ui.AddAction("Click", InputActionType.PassThrough, "<Mouse>/leftButton"); click.expectedControlType = "Button";
            InputAction scroll = ui.AddAction("Scroll", InputActionType.PassThrough, "<Mouse>/scroll"); scroll.expectedControlType = "Vector2";
            pointerReferences = new[] { InputActionReference.Create(point), InputActionReference.Create(click), InputActionReference.Create(scroll) };
            pointerModule.actionsAsset = pointerActions; pointerModule.point = pointerReferences[0];
            pointerModule.leftClick = pointerReferences[1]; pointerModule.scrollWheel = pointerReferences[2];
            // Pads/keyboard confirmations route through each paired player, never another player's pointer button.
            pointerModule.move = null; pointerModule.submit = null; pointerModule.cancel = null;
            events.SetActive(true);
            Rebuild();
        }

        public void Rebuild()
        {
            if (content != null) { content.SetActive(false); Object.Destroy(content); }
            content = Rect("Current screen", root.transform); Stretch(content.GetComponent<RectTransform>(), Vector2.zero, Vector2.one);
            status = score = timer = countdown = debug = modeChoice = null;
            modeButtons[0] = modeButtons[1] = null; readyLabels[0] = readyLabels[1] = null; huds.Clear();
            Header();
            MatchPhase phase = owner.Phase;
            if (phase == MatchPhase.ModeSelect) Modes();
            else if (phase == MatchPhase.Lobby) Lobby();
            else
            {
                int count = owner.Mode == DemoMode.PvE ? 1 : 2;
                for (int i = 0; i < count; i++) if (owner.Humans[i] != null) MakeHud(i);
                if (owner.Mode == DemoMode.PvP)
                {
                    var divider = Panel("Divider", content.transform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(2, 900), new Color(.8f, .87f, .91f, .12f));
                    divider.raycastTarget = false;
                }
                if (phase == MatchPhase.Countdown)
                    countdown = Label(content.transform, "3", new Vector2(.5f, .5f), Vector2.zero, new Vector2(600, 160), 90, TextAnchor.MiddleCenter, Color.white);
                if (phase == MatchPhase.Paused) Pause();
                if (phase == MatchPhase.RoundOver || phase == MatchPhase.MatchOver) Results();
            }
            if (owner.Settings.showDebug)
                debug = Label(content.transform, "", new Vector2(.5f, 1), new Vector2(0, -117), new Vector2(1400, 72), 15, TextAnchor.MiddleCenter, Muted);
            Refresh();
        }

        private void Header()
        {
            var bar = Panel("Top rail", content.transform, new Vector2(.5f, 1), new Vector2(0, -46), new Vector2(3000, 92), Ink);
            bar.raycastTarget = false;
            Label(content.transform, "FIXED DUEL", new Vector2(0, 1), new Vector2(40, -30), new Vector2(330, 40), 28, TextAnchor.MiddleLeft, Color.white);
            Label(content.transform, "固定站位剑斗 / 训练场", new Vector2(0, 1), new Vector2(40, -67), new Vector2(420, 25), 16, TextAnchor.MiddleLeft, Muted);
            score = Label(content.transform, "", new Vector2(.5f, 1), new Vector2(0, -27), new Vector2(680, 36), 22, TextAnchor.MiddleCenter, Color.white);
            timer = Label(content.transform, "", new Vector2(.5f, 1), new Vector2(0, -65), new Vector2(300, 32), 22, TextAnchor.MiddleCenter, Muted);
        }

        private void Modes()
        {
            Dim();
            Label(content.transform, "剑斗训练", new Vector2(.5f, .5f), new Vector2(0, 210), new Vector2(900, 80), 52, TextAnchor.MiddleCenter, Color.white);
            Label(content.transform, "观察方向 · 判断时机 · 争夺主动权", new Vector2(.5f, .5f), new Vector2(0, 140), new Vector2(900, 40), 22, TextAnchor.MiddleCenter, Muted);
            Button first = Button(content.transform, "单人练剑  /  PvE\n与基础电脑对手对练", new Vector2(-245, 15), new Vector2(450, 150), () => owner.SelectMode(DemoMode.PvE), DuelWorld.FirstColor);
            Button second = Button(content.transform, "本地对战  /  PvP\n双手柄，或手柄搭配键鼠 / 鼠标", new Vector2(245, 15), new Vector2(450, 150), () => owner.SelectMode(DemoMode.PvP), DuelWorld.SecondColor);
            modeButtons[0] = first.GetComponent<Image>(); modeButtons[1] = second.GetComponent<Image>();
            modeChoice = Label(content.transform, "", new Vector2(.5f, .5f), new Vector2(0, -130), new Vector2(1100, 40), 19, TextAnchor.MiddleCenter, Color.white);
            Label(content.transform, "鼠标点击选择，或 Tab / 手柄方向键切换，Enter / A 确认", new Vector2(.5f, .5f), new Vector2(0, -185), new Vector2(1200, 40), 18, TextAnchor.MiddleCenter, Muted);
            Label(content.transform, "手柄、键鼠和纯鼠标均可操作。双方位置始终固定。", new Vector2(.5f, .5f), new Vector2(0, -255), new Vector2(1100, 36), 18, TextAnchor.MiddleCenter, Muted);
        }

        private void Lobby()
        {
            Dim();
            Label(content.transform, owner.Mode == DemoMode.PvE ? "单人练剑" : "本地双人对战", new Vector2(.5f, .5f), new Vector2(0, 280), new Vector2(1100, 65), 40, TextAnchor.MiddleCenter, Color.white);
            for (int i = 0; i < 2; i++) Card(i, new Vector2(i == 0 ? -230 : 230, 0));
            status = Label(content.transform, owner.Status, new Vector2(.5f, .5f), new Vector2(0, -285), new Vector2(1200, 40), 20, TextAnchor.MiddleCenter, Muted);
            Button(content.transform, "返回模式选择", new Vector2(0, -355), new Vector2(330, 52), owner.ReturnToModes, Muted);
        }

        private void Card(int slot, Vector2 pos)
        {
            Image card = Panel("Player card " + slot, content.transform, new Vector2(.5f, .5f), pos, new Vector2(420, 420), Ink);
            Color color = slot == 0 ? DuelWorld.FirstColor : DuelWorld.SecondColor;
            Label(card.transform, slot == 1 && owner.Mode == DemoMode.PvE ? "电脑剑士" : "P" + (slot + 1), new Vector2(.5f, .5f), new Vector2(0, 165), new Vector2(380, 50), 32, TextAnchor.MiddleCenter, color);
            if (slot == 1 && owner.Mode == DemoMode.PvE)
            {
                Label(card.transform, "基础对手\n\n会进攻、格挡、误判与等待恢复\n遵循相同的动作与体力规则", new Vector2(.5f, .5f), new Vector2(0, 12), new Vector2(370, 170), 20, TextAnchor.MiddleCenter, Muted);
                Label(card.transform, "已准备", new Vector2(.5f, .5f), new Vector2(0, -140), new Vector2(320, 45), 23, TextAnchor.MiddleCenter, color); return;
            }
            if (owner.Humans[slot] == null)
            {
                Label(card.transform, "手柄按 Start / A 加入\n或选择下方输入方式", new Vector2(.5f, .5f), new Vector2(0, 65), new Vector2(350, 70), 20, TextAnchor.MiddleCenter, Muted);
                int target = slot;
                Button(card.transform, "使用键鼠", new Vector2(0, -20), new Vector2(340, 58), () => { owner.JoinMouse(InputScheme.KeyboardMouse, target); Refresh(); }, color);
                Button(card.transform, "只用鼠标", new Vector2(0, -100), new Vector2(340, 58), () => { owner.JoinMouse(InputScheme.MouseOnly, target); Refresh(); }, color);
            }
            else
            {
                HumanInputSource human = owner.Humans[slot];
                Label(card.transform, human.DisplayName + " 已绑定\n\n" + Controls(human.Scheme, false), new Vector2(.5f, .5f), new Vector2(0, 35), new Vector2(360, 160), 18, TextAnchor.MiddleCenter, Muted);
                int target = slot;
                Button ready = Button(card.transform, human.Scheme == InputScheme.Gamepad ? "手柄 A 准备" : "点击准备 / Enter", new Vector2(0, -125), new Vector2(340, 58), () => owner.ConfirmFromPointer(target), color);
                if (human.Scheme == InputScheme.MouseOnly) ready.GetComponentInChildren<Text>().text = "点击准备";
                readyLabels[slot] = ready.GetComponentInChildren<Text>();
            }
        }

        private void Pause()
        {
            Dim();
            Label(content.transform, "暂停", new Vector2(.5f, .5f), new Vector2(0, 160), new Vector2(900, 70), 46, TextAnchor.MiddleCenter, Color.white);
            status = Label(content.transform, owner.Status, new Vector2(.5f, .5f), new Vector2(0, 90), new Vector2(1100, 50), 22, TextAnchor.MiddleCenter, Muted);
            Button(content.transform, "继续对战", new Vector2(0, 0), new Vector2(450, 70), owner.ResumeGame, DuelWorld.FirstColor);
            Button(content.transform, "返回模式选择", new Vector2(0, -100), new Vector2(450, 70), owner.ReturnToModes, Muted);
            Label(content.transform, "手柄 A 继续 / B 返回模式选择", new Vector2(.5f, .5f), new Vector2(0, -155), new Vector2(900, 30), 17, TextAnchor.MiddleCenter, Muted);
            Button(content.transform, owner.Settings.showDebug ? "关闭调试信息" : "显示调试信息", new Vector2(0, -210), new Vector2(340, 48), () => { owner.Settings.showDebug = !owner.Settings.showDebug; Rebuild(); }, Muted);
        }

        private void Results()
        {
            Dim();
            bool match = owner.Phase == MatchPhase.MatchOver;
            Label(content.transform, match ? "整场结束" : "回合结束", new Vector2(.5f, .5f), new Vector2(0, 210), new Vector2(900, 70), 46, TextAnchor.MiddleCenter, Color.white);
            status = Label(content.transform, owner.Status, new Vector2(.5f, .5f), new Vector2(0, 135), new Vector2(1000, 50), 25, TextAnchor.MiddleCenter, Color.white);
            Label(content.transform, owner.Score.First + "  :  " + owner.Score.Second, new Vector2(.5f, .5f), new Vector2(0, 55), new Vector2(900, 75), 48, TextAnchor.MiddleCenter, Muted);
            for (int slot = 0; slot < (owner.Mode == DemoMode.PvE ? 1 : 2); slot++)
            {
                HumanInputSource human = owner.Humans[slot]; int target = slot;
                Vector2 pos = new Vector2(owner.Mode == DemoMode.PvE ? 0 : slot == 0 ? -245 : 245, -55);
                Button ready = Button(content.transform, "P" + (slot + 1) + " " + (match ? "再来一场" : "继续") +
                    (human.Scheme == InputScheme.Gamepad ? "  /  A" : ""), pos, new Vector2(450, 68), () => owner.ConfirmFromPointer(target), slot == 0 ? DuelWorld.FirstColor : DuelWorld.SecondColor);
                readyLabels[slot] = ready.GetComponentInChildren<Text>();
            }
            Label(content.transform, owner.Mode == DemoMode.PvP ? "双方确认后继续" : "确认后开始下一次对战", new Vector2(.5f, .5f), new Vector2(0, -130), new Vector2(1000, 40), 18, TextAnchor.MiddleCenter, Muted);
            Button(content.transform, "返回模式选择", new Vector2(0, -225), new Vector2(360, 52), owner.ReturnToModes, Muted);
        }

        private void MakeHud(int slot)
        {
            GameObject pane = Rect("HUD P" + (slot + 1), content.transform);
            Stretch(pane.GetComponent<RectTransform>(), new Vector2(owner.Mode == DemoMode.PvP ? slot * .5f : 0, 0), new Vector2(owner.Mode == DemoMode.PvP ? (slot + 1) * .5f : 1, 1));
            Color color = slot == 0 ? DuelWorld.FirstColor : DuelWorld.SecondColor;
            var hud = new Hud { Slot = slot, Directions = new Image[4] }; huds.Add(hud);
            Image panel = Panel("Vitals", pane.transform, new Vector2(.5f, 0), Vector2.zero, Vector2.zero, Ink);
            RectTransform panelRect = panel.rectTransform; panelRect.anchorMin = new Vector2(0, 0); panelRect.anchorMax = new Vector2(1, 0);
            panelRect.offsetMin = new Vector2(24, 26); panelRect.offsetMax = new Vector2(-24, 189); panel.raycastTarget = false;
            Label(panel.transform, "P" + (slot + 1) + "  /  " + owner.Humans[slot].DisplayName, new Vector2(0, 1), new Vector2(22, -14), new Vector2(700, 26), 19, TextAnchor.MiddleLeft, color);
            hud.LifeFill = Bar(panel.transform, 60, new Color(.78f, .27f, .26f), out hud.Life);
            hud.StaminaFill = Bar(panel.transform, 97, color, out hud.Stamina);
            hud.State = Label(panel.transform, "", new Vector2(0, 0), new Vector2(22, 22), new Vector2(820, 30), 17, TextAnchor.MiddleLeft, Muted);
            Label(pane.transform, Controls(owner.Humans[slot].Scheme, true), new Vector2(.5f, 0), new Vector2(0, 220), new Vector2(owner.Mode == DemoMode.PvP ? 900 : 1500, 35), 16, TextAnchor.MiddleCenter, Muted);
            Vector2[] offsets = { new Vector2(0, 48), new Vector2(-52, 0), new Vector2(52, 0), new Vector2(0, -48) };
            for (int d = 0; d < 4; d++)
            {
                Image cell = Panel("Direction " + d, pane.transform, new Vector2(.5f, .38f), offsets[d], new Vector2(40, 32), Ink); cell.raycastTarget = false;
                Label(cell.transform, DirectionName((Direction)d), new Vector2(.5f, .5f), Vector2.zero, new Vector2(40, 32), 16, TextAnchor.MiddleCenter, Color.white);
                hud.Directions[d] = cell;
            }
            hud.Threat = Label(pane.transform, "", new Vector2(.5f, .38f), new Vector2(0, 109), new Vector2(650, 38), 22, TextAnchor.MiddleCenter, DuelWorld.SecondColor);
            hud.Counter = Label(pane.transform, "", new Vector2(.5f, .38f), new Vector2(0, -105), new Vector2(650, 32), 20, TextAnchor.MiddleCenter, DuelWorld.FirstColor);
            if (owner.Mode == DemoMode.PvE)
            {
                Image enemyPanel = Panel("Opponent vitals", pane.transform, new Vector2(1, 1), new Vector2(-215, -148), new Vector2(350, 78), Ink); enemyPanel.raycastTarget = false;
                hud.EnemyLifeFill = Bar(enemyPanel.transform, 46, DuelWorld.SecondColor, out hud.EnemyLife);
                Label(enemyPanel.transform, "电脑剑士", new Vector2(.5f, 1), new Vector2(0, -6), new Vector2(320, 22), 17, TextAnchor.MiddleCenter, DuelWorld.SecondColor);
            }
        }

        public void Refresh()
        {
            if (status != null) status.text = owner.Status;
            if (score != null) score.text = (owner.Mode == DemoMode.PvE ? "PvE" : "PvP") + "  ·  第 " + Mathf.Min(3, owner.Score.RoundNumber) + " 回合     " + owner.Score.First + " : " + owner.Score.Second;
            if (timer != null)
            {
                int seconds = Mathf.CeilToInt(owner.RoundRemaining);
                timer.text = owner.Phase == MatchPhase.ModeSelect || owner.Phase == MatchPhase.Lobby ? "三局两胜" : $"{seconds / 60:00}:{seconds % 60:00}";
            }
            if (countdown != null) countdown.text = Mathf.CeilToInt(owner.CountdownRemaining).ToString();
            if (modeChoice != null) modeChoice.text = "当前选择：" + (owner.Mode == DemoMode.PvE ? "单人练剑" : "本地对战");
            for (int i = 0; i < 2; i++)
            {
                if (modeButtons[i] != null) modeButtons[i].color = owner.Mode == (DemoMode)i ? new Color(.16f, .26f, .3f, 1) : Ink;
                if (readyLabels[i] != null && owner.Ready[i]) readyLabels[i].text = "已准备，等待对手";
            }
            CombatConfig config = owner.Simulation.Settings;
            foreach (Hud hud in huds)
            {
                FighterSnapshot self = owner.Simulation.GetFighter(hud.Slot), enemy = owner.Simulation.GetFighter(1 - hud.Slot);
                Fill(hud.LifeFill, self.Health / (float)config.MaxHealth); Fill(hud.StaminaFill, self.Stamina / config.MaxStamina);
                hud.Life.text = "生命  " + self.Health + " / " + config.MaxHealth;
                hud.Stamina.text = "体力  " + Mathf.CeilToInt(self.Stamina) + " / " + config.MaxStamina;
                hud.State.text = (self.GuardSwitching ? "换防中" : PhaseName(self.Phase)) + "  ·  " + owner.LastEvent;
                for (int d = 0; d < 4; d++) hud.Directions[d].color = d == (int)self.Direction
                    ? (hud.Slot == 0 ? DuelWorld.FirstColor : DuelWorld.SecondColor) : Ink;
                bool threat = enemy.Phase == FighterPhase.Preparing || enemy.Phase == FighterPhase.Windup;
                Direction incoming = DirectionMapper.ForDefender(enemy.Phase == FighterPhase.Preparing ? enemy.Direction : enemy.AttackDirection);
                bool parryCue = enemy.Phase == FighterPhase.Windup && enemy.PhaseDuration - (enemy.Tick - enemy.PhaseStartedTick) < config.PerfectWindowTicks;
                hud.Threat.text = threat ? (parryCue ? "格挡时机  /  " : "来袭  /  ") + DirectionName(incoming) : "";
                hud.Threat.color = parryCue ? new Color(.45f, .94f, .6f) : DuelWorld.SecondColor;
                hud.Counter.text = self.CounterAvailable ? "反击机会 · 松开格挡后出招" : "";
                if (hud.EnemyLife != null)
                { Fill(hud.EnemyLifeFill, enemy.Health / (float)config.MaxHealth); hud.EnemyLife.text = "生命  " + enemy.Health + " / " + config.MaxHealth; }
            }
            if (debug != null)
                debug.text = $"Tick {owner.Simulation.Tick} | P1 {owner.Simulation.GetFighter(0).Phase} | P2 {owner.Simulation.GetFighter(1).Phase}\n" + owner.AiTrace;
        }

        private void Dim()
        {
            Image shade = Panel("Menu backdrop", content.transform, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, new Color(.025f, .035f, .05f, .79f));
            Stretch(shade.rectTransform, Vector2.zero, Vector2.one); shade.transform.SetAsFirstSibling();
        }
        private RectTransform Bar(Transform parent, float y, Color color, out Text label)
        {
            Image back = Panel("Bar", parent, new Vector2(.5f, 1), Vector2.zero, Vector2.zero, new Color(.15f, .18f, .22f));
            back.raycastTarget = false; back.rectTransform.anchorMin = new Vector2(0, 1); back.rectTransform.anchorMax = new Vector2(1, 1);
            back.rectTransform.offsetMin = new Vector2(22, -y - 12); back.rectTransform.offsetMax = new Vector2(-22, -y + 12);
            Image fill = Panel("Fill", back.transform, new Vector2(.5f, .5f), Vector2.zero, Vector2.zero, color); fill.raycastTarget = false;
            Stretch(fill.rectTransform, Vector2.zero, Vector2.one);
            label = Label(back.transform, "", new Vector2(.5f, .5f), Vector2.zero, new Vector2(800, 24), 15, TextAnchor.MiddleCenter, Color.white);
            return fill.rectTransform;
        }
        private Button Button(Transform parent, string text, Vector2 pos, Vector2 size, Action onClick, Color accent)
        {
            Image background = Panel(text, parent, new Vector2(.5f, .5f), pos, size, Ink);
            Button button = background.gameObject.AddComponent<Button>(); button.targetGraphic = background;
            ColorBlock colors = button.colors; colors.normalColor = Color.white; colors.highlightedColor = new Color(.68f, .8f, .9f);
            colors.pressedColor = new Color(.55f, .7f, .83f); button.colors = colors;
            Label(background.transform, text, new Vector2(.5f, .5f), Vector2.zero, size - new Vector2(30, 6), 22, TextAnchor.MiddleCenter, accent);
            Image line = Panel("Accent", background.transform, new Vector2(0, .5f), new Vector2(2, 0), new Vector2(4, size.y), accent); line.raycastTarget = false;
            button.onClick.AddListener(() => onClick()); return button;
        }
        private Image Panel(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
        {
            GameObject go = Rect(name, parent); RectTransform rect = go.GetComponent<RectTransform>(); At(rect, anchor, pos, size);
            Image image = go.AddComponent<Image>(); image.color = color; return image;
        }
        private Text Label(Transform parent, string text, Vector2 anchor, Vector2 pos, Vector2 size, int fontSize, TextAnchor alignment, Color color)
        {
            GameObject go = Rect("Text", parent); At(go.GetComponent<RectTransform>(), anchor, pos, size);
            Text label = go.AddComponent<Text>(); label.font = font; label.fontSize = fontSize; label.color = color;
            label.text = text; label.alignment = alignment; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Overflow; return label;
        }
        private static GameObject Rect(string name, Transform parent)
        { var go = new GameObject(name, typeof(RectTransform)); go.transform.SetParent(parent, false); return go; }
        private static void At(RectTransform rect, Vector2 anchor, Vector2 pos, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = new Vector2(anchor.x == 0 ? 0 : anchor.x == 1 ? 1 : .5f, anchor.y == 0 ? 0 : anchor.y == 1 ? 1 : .5f);
            rect.anchoredPosition = pos; rect.sizeDelta = size;
        }
        private static void Stretch(RectTransform rect, Vector2 min, Vector2 max)
        { rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero; }
        private static void Fill(RectTransform rect, float ratio)
        { rect.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1); }
        public static string DirectionName(Direction direction)
        { return direction == Direction.High ? "上" : direction == Direction.Left ? "左" : direction == Direction.Right ? "右" : "刺"; }
        private static string PhaseName(FighterPhase phase)
        {
            switch (phase)
            {
                case FighterPhase.Ready: return "就绪";
                case FighterPhase.Preparing: return "准备进攻";
                case FighterPhase.Windup: return "挥剑";
                case FighterPhase.Active: return "出招";
                case FighterPhase.Recovery: return "动作恢复";
                case FighterPhase.Guarding: return "格挡";
                case FighterPhase.Parried: return "被拨开";
                case FighterPhase.HitStun: return "受击";
                case FighterPhase.GuardBroken: return "破防";
                default: return "倒下";
            }
        }
        private static string Controls(InputScheme scheme, bool compact)
        {
            if (scheme == InputScheme.Gamepad) return compact ? "右摇杆方向 · RT 攻 · LT 防 · LB 假动作 · Start 暂停" : "右摇杆选方向\nRT 攻击 / LT 格挡 / LB 假动作";
            if (scheme == InputScheme.KeyboardMouse) return compact ? "移动鼠标 / WASD 选方向 · 左键攻 · 右键防 · Q / 中键假动作 · Esc 暂停" : "鼠标移动 / WASD 选方向\n左键攻击 / 右键格挡 / Q 或中键假动作";
            return compact ? "移动鼠标选方向 · 左键攻 · 右键防 · 中键假动作 · 滚轮向上暂停" : "鼠标移动选方向\n左键攻击 / 右键格挡 / 中键假动作\n滚轮向上暂停";
        }
        public void Dispose()
        {
            if (pointerModule != null) pointerModule.enabled = false;
            pointerActions.Disable();
            foreach (InputActionReference reference in pointerReferences) Object.Destroy(reference);
            Object.Destroy(pointerActions);
            if (root != null) Object.Destroy(root);
            if (font != null && font.name != "LegacyRuntime") Object.Destroy(font);
        }
    }
}
