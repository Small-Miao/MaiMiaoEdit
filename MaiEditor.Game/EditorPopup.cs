using osu.Framework.Graphics.Shapes;
using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    sealed record Option(string Title, Action? Run, string Hint = "", Action? Preview = null, bool Danger = false);

    // 菜单单独置于原生控件上方。点到菜单外只关闭本层，避免穿透到时间轴或工具按钮。
    sealed partial class PopupInput(Studio owner) : Container
    {
        public override bool ReceivePositionalInputAt(Vector2 screenSpacePos) =>
            owner.popup != null && !owner.modal && (!owner.chooser || owner.InPopup(owner.stage.ToLocalSpace(screenSpacePos)));
        protected override bool OnMouseDown(MouseDownEvent e)
        {
            owner.UpdateMouse(e);
            owner.Safe(() => owner.PopupDown(e.Button, e.ControlPressed));
            return true;
        }
        protected override void OnMouseUp(MouseUpEvent e)
        {
            if (owner.ObjectDrag)
                owner.OnMouseUp(e);
        }
        protected override bool OnScroll(ScrollEvent e)
        {
            owner.ScrollPopup(-Math.Sign(e.ScrollDelta.Y));
            return true;
        }
    }

    const float popupWidth = 270, menuRow = 32, menuTop = 38;
    PopupInput popupLayer = null!;
    Container? popup;
    readonly List<Box> rowBackgrounds = [];
    readonly List<Option> menuItems = [];
    int popupPage, menuOffset, menuIndex = -1;
    bool chooser;
    Vector2 popupAnchor, menuMouse;
    string menuTitle = "";
    int PageRows => Math.Min(19, (int)((H - 88) / menuRow));
    bool InPopup(Vector2 p) => popup != null && p.X >= popup.X && p.Y >= popup.Y && p.X < popup.X + popup.Width && p.Y < popup.Y + popup.Height;

    void ClosePopup()
    {
        if (popup == null)
            return;
        popup.FadeOut(80).Expire();
        popup = null;
        hoverStarted = Clock.CurrentTime;
        chooser = false;
        menuItems.Clear();
        menuIndex = -1;
        ClearPreview();
    }

    void ShowPopup(string titleText, IEnumerable<Option> items, Vector2 p, bool hover = false)
    {
        ClosePopup();
        if (Playing)
            Toggle();
        chooser = hover;
        menuExtend = false;
        popupPage = page;
        popupAnchor = p;
        menuMouse = mouse;
        menuTitle = titleText;
        menuOffset = 0;
        menuItems.AddRange(items);
        RenderPopup();
    }

    void RenderPopup()
    {
        int count = Math.Min(PageRows, menuItems.Count);
        float h = menuTop + menuRow * count + 7;
        float x = popupAnchor.X + (chooser ? 12 : 2);
        if (x + popupWidth + 6 > W)
            x = popupAnchor.X - popupWidth - (chooser ? 12 : 2);
        float y = Math.Clamp(popupAnchor.Y - (chooser ? 16 : 0), 6, H - h - 6);
        popup?.Expire();
        popup = new Container
        {
            Size = new(popupWidth, h), Position = new(Math.Max(6, x), y),
            Masking = true, CornerRadius = 10, BorderThickness = 1.5f, BorderColour = Col("507467")
        };
        popupLayer.Add(popup);
        popup.Add(new Box { RelativeSizeAxes = Axes.Both, Colour = Col("1B2522") });
        void Text(string text, float x, float cy, string color, float size, bool right = false, bool bold = false, float max = popupWidth - 28)
        {
            var label = new OsuSpriteText
            {
                Text = text, MaxWidth = max, Position = new(x, cy), Origin = right ? Anchor.CentreRight : Anchor.CentreLeft,
                Colour = Col(color), Font = OsuFont.GetFont(size: size, weight: bold ? FontWeight.Bold : FontWeight.Medium)
            };
            ((SpriteText)label).Truncate = true;
            popup.Add(label);
        }
        Text(menuTitle, 14, 19, cyan, 17, bold: true, max: menuItems.Count > count ? 158 : popupWidth - 28);
        if (menuItems.Count > count)
            Text($"{menuOffset + 1}–{menuOffset + count} / {menuItems.Count}", popupWidth - 14, 19, muted, 14, true);
        rowBackgrounds.Clear();
        for (int i = 0; i < count; i++)
        {
            var item = menuItems[menuOffset + i];
            float topY = menuTop + menuRow * i;
            var bg = new Box { Y = topY, Width = popupWidth, Height = menuRow, Colour = Col("466458"), Alpha = 0 };
            popup.Add(bg);
            rowBackgrounds.Add(bg);
            string tint = item.Run == null ? "72847E" : item.Danger ? "FF949E" : bright;
            float hintWidth = item.Hint.Length == 0 ? 0 : Math.Clamp(item.Hint.Sum(c => c > 127 ? 14 : 9), 26, 132);
            Text(item.Title, 15, topY + menuRow / 2, tint, 16, max: popupWidth - 38 - hintWidth);
            if (hintWidth > 0)
                Text(item.Hint, popupWidth - 14, topY + menuRow / 2, muted, 14, true, max: hintWidth);
        }
        popup.FadeInFromZero(95, Easing.OutQuint);
    }

    int PopupRow(Vector2 p)
    {
        if (popup == null || !InPopup(p))
            return -1;
        int i = (int)Math.Floor((p.Y - popup.Y - menuTop) / menuRow);
        return i < 0 || i >= rowBackgrounds.Count ? -1 : i + menuOffset;
    }
    void SetMenuRow(int i)
    {
        if (i == menuIndex)
            return;
        menuIndex = i;
        for (int j = 0; j < rowBackgrounds.Count; j++)
            rowBackgrounds[j].FadeTo(menuOffset + j == i ? .9f : 0, 70);
        ClearPreview();
        if (i >= 0 && menuItems[i].Preview is { } preview)
            Safe(preview);
    }
    void ScrollPopup(int delta)
    {
        int next = Math.Clamp(menuOffset + delta, 0, Math.Max(0, menuItems.Count - PageRows));
        if (next == menuOffset)
            return;
        SetMenuRow(-1);
        menuOffset = next;
        RenderPopup();
        SetMenuRow(PopupRow(mouse));
    }
    void RunMenuRow(int i)
    {
        if (i < 0 || i >= menuItems.Count || menuItems[i].Run is not { } action)
            return;
        ClosePopup();
        action();
    }
    bool menuExtend;
    void PopupDown(MouseButton button, bool extend)
    {
        menuExtend = extend;
        int i = PopupRow(mouse);
        if (button == MouseButton.Left && i >= 0)
            RunMenuRow(i);
        else
            ClosePopup();
    }
    bool PopupKey(Key key)
    {
        if (popup == null)
            return false;
        if (key is Key.ControlLeft or Key.ControlRight or Key.AltLeft or Key.AltRight or Key.ShiftLeft or Key.ShiftRight)
            return true;
        if (key == Key.Escape || key == Key.Left && !chooser)
        {
            ClosePopup();
            ResetPicks();
            return true;
        }
        if (key is Key.Enter or Key.KeypadEnter)
        {
            if (menuIndex >= 0)
            {
                RunMenuRow(menuIndex);
                if (ObjectDrag)
                    FinishObjectDrag();
            }
            else if (chooser)
                ClosePopup();
            else
                return true;
            return true;
        }
        if (key is Key.Down or Key.Up)
        {
            int i = menuIndex < 0 ? (key == Key.Down ? 0 : menuItems.Count - 1) :
                (menuIndex + (key == Key.Down ? 1 : -1) + menuItems.Count) % menuItems.Count;
            if (i < menuOffset || i >= menuOffset + PageRows)
                ScrollPopup(i - menuOffset);
            SetMenuRow(i);
            return true;
        }
        if (!chooser)
            return true;
        ClosePopup();
        return false;
    }
    void UpdatePopup()
    {
        if (modal || full || settings != null || popup != null && popupPage != page || (page is not (1 or 3)
#if !ANDROID
            && !Reviewing
#endif
            ))
        {
            ClosePopup();
            ResetPicks();
            return;
        }
        if (popup != null && mouse != menuMouse)
        {
            menuMouse = mouse;
            SetMenuRow(PopupRow(mouse));
        }
        if (ComposeSurface && (popup == null || chooser))
            UpdatePicks();
    }
}
