namespace Tuinet.Widgets;

/// <summary>
/// The chosen option of a <see cref="RadioGroup"/>. Owned by the app. Keys change the selection directly, as native
/// radio groups do: there's no separate highlight to confirm.
/// </summary>
public struct RadioState
{
    public RadioState(int selected = 0) => Selected = selected;

    /// <summary>Selected option, or -1 for none.</summary>
    public int Selected { get; set; }

    /// <summary>The area the group was last rendered into, for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    /// <summary>The direction the group was last rendered in: it picks the arrow keys <see cref="Handle"/> takes.</summary>
    internal Direction Direction { get; private set; }

    /// <summary>
    /// ↑/↓ (or k/j) for a vertical group, ←/→ (or h/l) for a horizontal one, Home/End for the ends, and a digit
    /// 1–9 for that option. Arrows don't wrap: past either end they return false, so the app's
    /// <see cref="FocusRing"/> can move on. Returns whether the key was used.
    /// </summary>
    public bool Handle(KeyEvent key, int count)
    {
        if (count <= 0)
        {
            Selected = -1;
            return false;
        }

        bool vertical = Direction == Direction.Vertical;
        int target;
        if (vertical ? key.Is(KeyCode.Up) || key.IsChar('k') : key.Is(KeyCode.Left) || key.IsChar('h'))
        {
            target = Selected - 1;
        }
        else if (vertical ? key.Is(KeyCode.Down) || key.IsChar('j') : key.Is(KeyCode.Right) || key.IsChar('l'))
        {
            target = Selected < 0 ? 0 : Selected + 1;
        }
        else if (key.Is(KeyCode.Home))
        {
            target = 0;
        }
        else if (key.Is(KeyCode.End))
        {
            target = count - 1;
        }
        else if (key.Rune.Value is >= '1' and <= '9' && key.IsChar((char)key.Rune.Value))
        {
            target = key.Rune.Value - '1';
            if (target >= count)
            {
                return false;
            }
        }
        else
        {
            return false;
        }

        if (target < 0 || target >= count)
        {
            return false;   // the end of the group: leave the key for the next control
        }

        Selected = target;
        return true;
    }

    internal void Rendered(Rect area, Direction direction)
    {
        Area = area;
        Direction = direction;
    }
}

/// <summary>
/// One choice out of a few, all visible: a symbol and a label per option, one per row or, with
/// <see cref="Direction.Horizontal"/>, on one row with <see cref="Spacing"/> between them. A horizontal group too
/// narrow for every option drops the trailing ones rather than cutting a label (only the first is ever cut, with an
/// ellipsis). Styles match <see cref="Checkbox"/>, so the two sit side by side in a form.
/// <code>
/// if (focus.Is(2) &amp;&amp; priority.Handle(ev.Key, Priorities.Length)) return;
/// var group = new RadioGroup(Priorities) { Direction = Direction.Horizontal, Focused = focus.Is(2) };
/// if (ev.Kind == EventKind.Mouse &amp;&amp; group.HandleMouse(ev.Mouse, ref priority)) return;
/// frame.Render(group, area, ref priority);
/// </code>
/// </summary>
public readonly ref struct RadioGroup : IStatefulWidget<RadioState>
{
    private readonly ReadOnlySpan<string> _options;

    public RadioGroup(ReadOnlySpan<string> options) => _options = options;

    public Direction Direction { get; init; } = Direction.Vertical;

    /// <summary>Horizontal: blank cells between options.</summary>
    public int Spacing { get; init; } = 2;

    public bool Focused { get; init; }
    public Style Style { get; init; }

    /// <summary>Layered over <see cref="Style"/> for the selected option (symbol and label) when focused; over the first option when none is selected.</summary>
    public Style FocusedStyle { get; init; }

    /// <summary>Layered over the selected option's symbol.</summary>
    public Style SelectedStyle { get; init; }

    /// <summary>Layered over the other options' symbols (e.g. a dim empty circle).</summary>
    public Style UnselectedStyle { get; init; }

    public ReadOnlySpan<char> SelectedSymbol { get; init; } = "(•)";
    public ReadOnlySpan<char> UnselectedSymbol { get; init; } = "( )";

    /// <summary>Columns needed to show every option whole: their sum and spacing when horizontal, the widest when vertical.</summary>
    public int Width
    {
        get
        {
            int width = 0;
            for (int i = 0; i < _options.Length; i++)
            {
                width = Direction == Direction.Horizontal
                    ? width + OptionWidth(i, selected: false) + (i > 0 ? Gap : 0)
                    : Math.Max(width, OptionWidth(i, selected: false));
            }

            return width;
        }
    }

    private int Gap => Math.Max(0, Spacing);

    public void Render(Rect area, CellBuffer buffer, ref RadioState state)
    {
        area = area.Intersect(buffer.Area);
        int count = _options.Length;
        if (state.Selected >= count)
        {
            state.Selected = count - 1;
        }

        state.Rendered(area, Direction);
        if (area.IsEmpty)
        {
            return;
        }

        int focus = !Focused ? -1 : state.Selected >= 0 ? state.Selected : 0;
        for (int i = 0; i < count; i++)
        {
            Rect slot = Slot(i, area, state.Selected, Direction);
            if (slot.IsEmpty)
            {
                break;
            }

            bool selected = i == state.Selected;
            Style style = i == focus ? Style.Patch(FocusedStyle) : Style;
            int right = slot.Right;
            int x = buffer.SetString(slot.X, slot.Y, selected ? SelectedSymbol : UnselectedSymbol,
                style.Patch(selected ? SelectedStyle : UnselectedStyle), right - slot.X);
            x = buffer.SetString(x, slot.Y, " ", style, right - x);
            buffer.SetString(x, slot.Y, _options[i], style, right - x, Overflow.Ellipsis);
        }
    }

    /// <summary>The option drawn at cell (<paramref name="x"/>, <paramref name="y"/>) at the last render (symbol or label), or -1.</summary>
    public int OptionAt(int x, int y, in RadioState state)
    {
        Rect area = state.Area;
        if (!area.Contains(x, y))
        {
            return -1;
        }

        for (int i = 0; i < _options.Length; i++)
        {
            Rect slot = Slot(i, area, state.Selected, state.Direction);
            if (slot.IsEmpty)
            {
                break;
            }

            if (slot.Contains(x, y))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>A click on an option selects it. Returns whether the event was used (false for gaps and events elsewhere).</summary>
    public bool HandleMouse(MouseEvent ev, ref RadioState state)
    {
        if (!ev.IsClick)
        {
            return false;
        }

        int hit = OptionAt(ev.X, ev.Y, state);
        if (hit < 0)
        {
            return false;
        }

        state.Selected = hit;
        return true;
    }

    private int OptionWidth(int index, bool selected) =>
        TextWidth.Of(selected ? SelectedSymbol : UnselectedSymbol) + 1 + TextWidth.Of(_options[index]);

    /// <summary>
    /// Where option <paramref name="index"/> goes, or an empty rect when it (and so every later one) isn't drawn.
    /// Render and hit-testing share it, so a click lands on what was drawn.
    /// </summary>
    private Rect Slot(int index, Rect area, int selected, Direction direction)
    {
        if (direction == Direction.Vertical)
        {
            return index < area.Height
                ? new Rect(area.X, area.Y + index, Math.Min(OptionWidth(index, index == selected), area.Width), 1)
                : default;
        }

        int x = area.X;
        for (int i = 0; i < index; i++)
        {
            x += OptionWidth(i, i == selected) + Gap;
        }

        int width = OptionWidth(index, index == selected);
        if (index == 0)
        {
            return new Rect(x, area.Y, Math.Min(width, area.Width), 1);   // the first is cut rather than dropped
        }

        return x + width <= area.Right ? new Rect(x, area.Y, width, 1) : default;
    }
}
