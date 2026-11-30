using System.Text;

namespace Tuinet.Widgets;

/// <summary>
/// Where a <see cref="SplitPane"/>'s divider sits: the first pane's share of the space, in 1/1000. Owned by the app.
/// A share rather than a cell count, so a terminal resize keeps the proportions. A default state splits in half.
/// </summary>
public struct SplitState
{
    // Stored as Permille - 500, so a default (unconstructed) state splits in half.
    private int _share;
    private readonly int _initial;

    // The last layout, for the mouse and Nudge.
    private bool _horizontal;
    private int _start;        // the first pane's first column (or row)
    private int _available;    // cells for the two panes, without the divider
    private int _low;          // the first pane's smallest and largest size, from the minimums
    private int _high;
    private int _size;         // the first pane's size as last laid out
    private int _grab;         // pointer offset from the divider's start, while dragging

    /// <param name="permille">The first pane's share of the space, 0–1000 (500 is half).</param>
    public SplitState(int permille = 500)
    {
        Permille = permille;
        _initial = _share;
    }

    /// <summary>The first pane's share of the space (without the divider), 0–1000. Setting it clamps.</summary>
    public int Permille
    {
        readonly get => _share + 500;
        set => _share = Math.Clamp(value, 0, 1000) - 500;
    }

    /// <summary>A drag of the divider is under way (it started with a press on it).</summary>
    public bool IsDragging { get; private set; }

    /// <summary>The pointer is over the divider (needs <see cref="TerminalOptions.MouseMotion"/>).</summary>
    public bool IsHovered { get; private set; }

    /// <summary>
    /// Where the divider was last drawn, for hit-testing: its cells, or with <see cref="SplitPane.DividerWidth"/> 0 the
    /// first pane's last column (or row).
    /// </summary>
    public Rect Divider { get; private set; }

    /// <summary>
    /// Moves the divider by <paramref name="cells"/> from where it was last drawn (negative: toward the start), within
    /// the panes' minimums. Keyboard resizing: the app picks the keys.
    /// </summary>
    public void Nudge(int cells)
    {
        if (_available > 0)
        {
            Resize((int)Math.Clamp((long)_size + cells, int.MinValue, int.MaxValue));
        }
    }

    /// <summary>Back to the share the state was created with.</summary>
    public void Reset()
    {
        _share = _initial;
        IsDragging = false;
    }

    /// <summary>
    /// A press on the divider starts a drag, a drag moves it (within the panes' minimums, so past either end it stops
    /// there), and a release anywhere ends it. Pointer motion updates <see cref="IsHovered"/>. Returns whether the event
    /// was used: a move only while over the divider, so others still see the rest.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        int position = _horizontal ? ev.X : ev.Y;
        if (IsDragging)
        {
            if (ev.Kind == MouseKind.Drag)
            {
                Resize(position - _grab - _start);
                return true;
            }

            if (ev.Kind == MouseKind.Up)
            {
                IsDragging = false;
                IsHovered = ev.IsIn(Divider);
                return true;
            }
        }

        if (ev.Kind == MouseKind.Move)
        {
            IsHovered = ev.IsIn(Divider);
            return IsHovered;
        }

        if (!ev.IsClickIn(Divider))
        {
            return false;
        }

        IsDragging = true;
        _grab = position - (_start + _size);   // where on the divider it was grabbed, so it doesn't jump
        return true;
    }

    /// <summary>Stores the share that puts <paramref name="size"/> cells in the first pane (clamped to the minimums).</summary>
    private void Resize(int size)
    {
        if (_available <= 0 || _low > _high)
        {
            return;   // no room to move: the divider fills the space, or the minimums don't both fit
        }

        _size = Math.Clamp(size, _low, _high);
        Permille = (int)(((long)_size * 1000 + _available / 2) / _available);
    }

    internal void Rendered(bool horizontal, int start, int available, int low, int high, int size, Rect divider)
    {
        _horizontal = horizontal;
        _start = start;
        _available = available;
        _low = low;
        _high = high;
        _size = size;
        Divider = divider;
    }
}

/// <summary>
/// Two panes side by side (or stacked) with a divider the user can drag. A layout helper rather than a container: it
/// hands back the panes' rects for the app to render into and draws only the divider, so nesting is a second call in
/// one of the panes. The share lives in <see cref="SplitState"/>; <see cref="MinFirst"/> and <see cref="MinSecond"/>
/// apply when laying out, without changing it.
/// <code>
/// var split = new SplitState(700);                                   // state, kept across frames: 70 % to the list
/// new SplitPane { MinSecond = 30, DividerWidth = 3 }.Render(area, buffer, ref split, out Rect list, out Rect details);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; split.HandleMouse(ev.Mouse)) return;   // drag the divider
/// if (ev.Key.IsChar('&gt;')) split.Nudge(2);                                  // the app picks the keys
/// </code>
/// </summary>
public readonly ref struct SplitPane
{
    public SplitPane()
    {
    }

    /// <summary><see cref="Direction.Horizontal"/>: side by side, with a vertical divider. Vertical: stacked.</summary>
    public Direction Direction { get; init; } = Direction.Horizontal;

    /// <summary>The first pane's smallest size; when the space is too small for both minimums, this one wins.</summary>
    public int MinFirst { get; init; } = 1;

    public int MinSecond { get; init; } = 1;

    /// <summary>
    /// Cells between the panes, with the line in the middle one (the others are padding, left as they are). 0 draws
    /// no line; the first pane's last column (or row) is still the handle to drag.
    /// </summary>
    public int DividerWidth { get; init; } = 1;

    /// <summary>The line; default colors keep the ones under it.</summary>
    public Style DividerStyle { get; init; }

    /// <summary>Layered over <see cref="DividerStyle"/> while the divider is dragged or hovered.</summary>
    public Style ActiveStyle { get; init; }

    /// <summary>
    /// Drawn around both panes when it has borders. The divider joins them with tees (┬/┴, or ├/┤ when stacked) that
    /// match its <see cref="BorderType"/>, and a dashed block gets a dashed line.
    /// </summary>
    public Block Block { get; init; }

    /// <summary>Lays out the two panes and draws the divider (and <see cref="Block"/>); the app renders into the panes.</summary>
    public void Render(Rect area, CellBuffer buffer, ref SplitState state, out Rect first, out Rect second)
    {
        area = area.Intersect(buffer.Area);
        bool horizontal = Direction == Direction.Horizontal;
        if (Block.Borders != Borders.None && !area.IsEmpty)
        {
            buffer.Render(Block, area);
        }

        Rect inner = Block.Borders != Borders.None ? Block.Inner(area) : area;
        if (inner.Width <= 0 || inner.Height <= 0)
        {
            inner = new Rect(inner.X, inner.Y, Math.Max(0, inner.Width), Math.Max(0, inner.Height));
        }

        int start = horizontal ? inner.X : inner.Y;
        int total = horizontal ? inner.Width : inner.Height;
        int divider = Math.Clamp(DividerWidth, 0, total);
        int available = total - divider;

        // The share as cells, then the minimums; when both minimums don't fit, the first pane gets its own.
        int low = Math.Clamp(MinFirst, 0, available);
        int high = available - Math.Clamp(MinSecond, 0, available);
        int size = (int)(((long)available * state.Permille + 500) / 1000);
        size = low <= high ? Math.Clamp(size, low, high) : low;

        Rect line;
        Rect handle;
        if (horizontal)
        {
            first = new Rect(inner.X, inner.Y, size, inner.Height);
            line = new Rect(inner.X + size, inner.Y, divider, inner.Height);
            second = new Rect(line.Right, inner.Y, inner.Right - line.Right, inner.Height);
            handle = divider > 0 || total == 0 ? line : new Rect(Math.Max(inner.X, first.Right - 1), inner.Y, 1, inner.Height);
        }
        else
        {
            first = new Rect(inner.X, inner.Y, inner.Width, size);
            line = new Rect(inner.X, inner.Y + size, inner.Width, divider);
            second = new Rect(inner.X, line.Bottom, inner.Width, inner.Bottom - line.Bottom);
            handle = divider > 0 || total == 0 ? line : new Rect(inner.X, Math.Max(inner.Y, first.Bottom - 1), inner.Width, 1);
        }

        state.Rendered(horizontal, start, available, low, high, size, handle);
        if (divider == 0 || line.IsEmpty)
        {
            return;
        }

        (char glyph, char startTee, char endTee) = BorderLines.Across(Block.BorderType, vertical: horizontal);
        Style style = state.IsDragging || state.IsHovered ? DividerStyle.Patch(ActiveStyle) : DividerStyle;
        Style border = Block.Style.Patch(Block.BorderStyle);
        if (horizontal)
        {
            int x = line.X + divider / 2;
            buffer.SetRune(new Rect(x, line.Y, 1, line.Height), new Rune(glyph), style);
            if ((Block.Borders & Borders.Top) != 0 && inner.Y > area.Y)
            {
                buffer.SetRune(x, area.Y, new Rune(startTee), border);
            }

            if ((Block.Borders & Borders.Bottom) != 0 && inner.Bottom < area.Bottom)
            {
                buffer.SetRune(x, area.Bottom - 1, new Rune(endTee), border);
            }
        }
        else
        {
            int y = line.Y + divider / 2;
            buffer.SetRune(new Rect(line.X, y, line.Width, 1), new Rune(glyph), style);
            if ((Block.Borders & Borders.Left) != 0 && inner.X > area.X)
            {
                buffer.SetRune(area.X, y, new Rune(startTee), border);
            }

            if ((Block.Borders & Borders.Right) != 0 && inner.Right < area.Right)
            {
                buffer.SetRune(area.Right - 1, y, new Rune(endTee), border);
            }
        }
    }
}
