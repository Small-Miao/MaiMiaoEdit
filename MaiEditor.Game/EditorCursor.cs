// Copyright (c) ppy Pty Ltd <contact@ppy.sh>. Licensed under the MIT Licence.
// 适配 Osu_Miao 的 MenuCursorContainer 与 GlobalCursorDisplay。贴图直接取已引用的 osu.Game.Resources。
#if !ANDROID
using osu.Framework.Input.StateChanges;
using osu.Framework.Input.Handlers.Mouse;
using osu.Framework.Platform;
using osu.Game.Graphics;
using osu.Game.Resources;
using osu.Framework.Input;
using osuTK.Input;
namespace MaiEditor;

public partial class Studio
{
    MenuPointer? menuPointer;
    Texture? menuArrow;
    bool hidSystemCursor;

    void InitialisePointer()
    {
        // 隐藏系统光标时框架默认启用相对输入。编辑器始终沿用 Windows 的绝对位置和指针加速。
        foreach (var mouse in Host.AvailableInputHandlers.OfType<MouseHandler>())
            mouse.UseRelativeMode.Value = false;

        Texture? CursorTexture(string part)
        {
            using var stream = OsuResources.ResourceAssembly.GetManifestResourceStream($"osu.Game.Resources.Textures.Cursor.{part}.png");
            return stream == null ? null : Load(stream);
        }
        menuArrow = CursorTexture("menu-cursor");
        if (menuArrow != null && CursorTexture("menu-cursor-additive") is { } additive)
            stage.Add(menuPointer = new MenuPointer(menuArrow, additive) { Depth = -1000, Alpha = 0 });
    }

    void UpdatePointer()
    {
        if (menuPointer == null || Host.Window is not { } window || GetContainingInputManager() is not { } input) return;
        var pointer = input.CurrentState.Mouse;
        bool visible = cfg.OsuCursor && window.CursorInWindow.Value && pointer.LastSource is not (null or ISourcedFromTouch);
        // 仅恢复本程序改过的 Hidden 位，不改动框架的窗口约束和原有隐藏状态。
        bool hideSystem = visible || full && movieExport == null && PreviewOpacity == 0 && window.CursorInWindow.Value;
        if (hideSystem && !window.CursorState.HasFlag(CursorState.Hidden))
        {
            window.CursorState |= CursorState.Hidden;
            hidSystemCursor = true;
        }
        else if (!hideSystem && hidSystemCursor)
        {
            window.CursorState &= ~CursorState.Hidden;
            hidSystemCursor = false;
        }
        Vector2 pos = stage.ToLocalSpace(pointer.Position);
        bool pressed = pointer.Buttons.IsPressed(MouseButton.Left) || pointer.Buttons.IsPressed(MouseButton.Right);
        menuPointer.Alpha = visible ? full && movieExport == null ? PreviewOpacity : 1 : 0;
        menuPointer.Display(pos, visible && pressed, cfg.CursorSize);
    }

    // 无输入处理器，跟随框架鼠标状态。文本输入、滚动、菜单和拖动仍由原控件接收。
    sealed partial class MenuPointer : Container
    {
        readonly Container body = new();
        public readonly Sprite Highlight;
        public bool Pressing { get; private set; }
        public MenuPointer(Texture basis, Texture additive)
        {
            Add(body);
            body.Add(new Sprite { Texture = basis, Position = -tip });
            body.Add(Highlight = new Sprite
            {
                Texture = additive, Position = -tip, Colour = new OsuColour().Pink, Blending = BlendingParameters.Additive, Alpha = 0
            });
        }
        public static readonly Vector2 tip = new(23, 11);
        public void Display(Vector2 position, bool pressed, float scale)
        {
            Position = position;
            body.Scale = new Vector2(.15f * scale);
            if (pressed == Pressing) return;
            Pressing = pressed;
            if (pressed)
            {
                this.ScaleTo(1).ScaleTo(.90f, 800, Easing.OutQuint);
                Highlight.FadeInFromZero(800, Easing.OutQuint);
            }
            else
            {
                Highlight.FadeOutFromOne(500, Easing.OutQuint);
                this.ScaleTo(1, 500, Easing.OutElastic);
            }
        }
    }

    void DrawPeerCursor(Vector2 point, string tint)
    {
        if (menuArrow == null)
        {
            Dot(point.X, point.Y, 5, tint);
            return;
        }
        const float scale = .069f;
        var size = new Vector2(menuArrow.Width, menuArrow.Height) * scale;
        var middle = point + size / 2 - MenuPointer.tip * scale;
        Draw(menuArrow, middle.X, middle.Y, size.X, size.Y, tint, .98f);
    }
}
#endif
