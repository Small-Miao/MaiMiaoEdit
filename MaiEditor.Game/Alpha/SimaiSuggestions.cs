using osu.Framework.Input.Events;
using osu.Game.Graphics;
using osu.Game.Graphics.Sprites;
using osuTK.Input;
using Fill = osu.Framework.Graphics.Shapes.Box;

namespace MaiEditor;

public partial class Studio
{
    sealed partial class CodeView
    {
        const int visibleItems = 6, itemHeight = 34;
        readonly Container suggestions = new()
        {
            Width = 506, Masking = true, CornerRadius = 8, Alpha = 0,
            BorderThickness = 1, BorderColour = Col(EditorTheme.Border)
        };
        SimaiCompletion? options;
        int choice, firstChoice;
        public bool Suggesting => options != null;

        static string Ink(SimaiKind kind) => kind switch
        {
            SimaiKind.Comment => "94B5A9",
            SimaiKind.Beat or SimaiKind.DKey => "83D7FF",
            SimaiKind.Duration or SimaiKind.Command => cyan,
            SimaiKind.Modifier or SimaiKind.Directive or SimaiKind.Media => gold,
            SimaiKind.Touch => "8CE8D6",
            SimaiKind.Route or SimaiKind.Filter => "FF9AC8",
            SimaiKind.Noise => "FF847B",
            SimaiKind.Attachment or SimaiKind.Stream or SimaiKind.Display => "C4A1FF",
            SimaiKind.Argument => "83CEFF",
            SimaiKind.Value => "CAEEDC",
            SimaiKind.String => "FFCE96",
            SimaiKind.Unknown => "FF6888",
            _ => bright
        };

        void HideOptions()
        {
            if (options == null) return;
            options = null;
            suggestions.Alpha = 0;
            Status();
        }

        void Suggest(bool manual)
        {
            if (ReadOnly) return;
            options = SimaiCompletion.At(buffer, manual, Plus);
            if (options == null) { suggestions.Alpha = 0; return; }
            choice = firstChoice = 0;
            if (manual)
            {
                Status();
                Render();
            }
        }

        void DrawOptions()
        {
            if (options == null) return;
            var items = options.Choices;
            int count = Math.Min(visibleItems, items.Length);
            firstChoice = Math.Clamp(firstChoice, Math.Max(0, choice - count + 1), Math.Min(choice, items.Length - count));
            suggestions.Clear();
            suggestions.Height = count * itemHeight + 10;
            float y = 6 + (buffer.Row - top + 1) * height;
            if (y + suggestions.Height > Height - 4) y -= suggestions.Height + height;
            suggestions.Position = new(Math.Clamp(caret.X - 8, margin - 6, Width - suggestions.Width - 12), y);
            suggestions.Alpha = 1;
            suggestions.Add(new Fill { RelativeSizeAxes = Axes.Both, Colour = Col(EditorTheme.Elevated) });
            void Label(string value, int x, int row, float max, string color, bool strong = false)
            {
                var text = new OsuSpriteText
                {
                    Position = new(x, row), Origin = Anchor.CentreLeft, MaxWidth = max,
                    Font = OsuFont.GetFont(size: 17, weight: strong ? FontWeight.Bold : FontWeight.Medium),
                    Text = value, Colour = Col(color)
                };
                ((SpriteText)text).Truncate = true;
                suggestions.Add(text);
            }
            bool variants = items.Length > 1 && items.All(c => c.Label == items[0].Label && c.Example.StartsWith('<'));
            for (int row = 0; row < count; row++)
            {
                int i = firstChoice + row;
                var item = items[i];
                int topY = row * itemHeight + 5;
                if (i == choice)
                    suggestions.Add(new Fill { Position = new(5, topY), Size = new(suggestions.Width - 10, itemHeight), Colour = Col(EditorTheme.Selected) });
                suggestions.Add(new Fill { Position = new(9, topY + 6), Size = new(3, itemHeight - 12), Colour = Col(Ink(item.Kind)) });
                if (variants)
                {
                    Label(item.Example, 22, topY + itemHeight / 2, 463, i == choice ? bright : EditorTheme.Code);
                    continue;
                }
                Label(item.Label, 22, topY + itemHeight / 2, 171, Ink(item.Kind), true);
                Label(item.Example.TrimEnd(), 198, topY + itemHeight / 2, 289, i == choice ? bright : EditorTheme.Code);
            }
            if (items.Length > count)
            {
                float h = suggestions.Height - 10, thumb = Math.Max(14, h * count / items.Length);
                suggestions.Add(new Fill
                {
                    Position = new(suggestions.Width - 6, 5 + (h - thumb) * firstChoice / (items.Length - count)),
                    Size = new(3, thumb), Colour = Col(muted)
                });
            }
        }

        int ChoiceAt(Vector2 screen)
        {
            if (options == null) return -1;
            var p = suggestions.ToLocalSpace(screen);
            return p.X >= 0 && p.X < suggestions.Width && p.Y >= 5 && p.Y < suggestions.Height - 5
                ? firstChoice + (int)((p.Y - 5) / itemHeight) : -1;
        }

        void Accept(int index)
        {
            if (options is not { } list) return;
            Edit(() => list.Apply(buffer, index));
        }

        bool SuggestionKey(KeyDownEvent e)
        {
            if (e.ControlPressed && e.Key == Key.Space)
            {
                Suggest(true);
                return true;
            }
            if (options == null) return false;
            switch (e.Key)
            {
                case Key.Escape:
                    HideOptions();
                    Render();
                    return true;
                case Key.Tab:
                case Key.Enter:
                case Key.KeypadEnter:
                    if (!e.Repeat) Accept(choice);
                    return true;
                case Key.Up:
                case Key.Down:
                case Key.PageUp:
                case Key.PageDown:
                    int delta = e.Key is Key.Up or Key.PageUp ? -1 : 1;
                    if (e.Key is Key.PageUp or Key.PageDown) delta *= visibleItems;
                    choice = Math.Clamp(choice + delta, 0, options.Choices.Length - 1);
                    DrawOptions();
                    return true;
                default:
                    return false;
            }
        }

        protected override bool OnMouseMove(MouseMoveEvent e)
        {
            int hovered = ChoiceAt(e.ScreenSpaceMousePosition);
            if (hovered < 0) return false;
            if (choice != hovered)
            {
                choice = hovered;
                DrawOptions();
            }
            return true;
        }
    }
}
