namespace Tuinet.Widgets;

/// <summary>
/// The value of a <see cref="Slider"/>: an int between <see cref="Min"/> and <see cref="Max"/>, moved by
/// <see cref="Step"/>. Owned by the app.
/// </summary>
public struct SliderState
{
    private int _value;
    private Rect _track;
    private bool _dragging;

    public SliderState(int value, int min, int max, int step = 1)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        Min = min;
        Max = max;
        Step = step;
        LargeStep = Math.Max(step, (int)(((long)max - min) / 10));
        Value = value;
    }

    /// <summary>The value, always within <see cref="Min"/>..<see cref="Max"/> (setting it clamps).</summary>
    public int Value
    {
        readonly get => _value;
        set => _value = Math.Clamp(value, Min, Max);
    }

    public int Min { get; }
    public int Max { get; }

    /// <summary>What ←/→ and the wheel move by; clicks and drags round to it, counting from <see cref="Min"/>.</summary>
    public int Step { get; }

    /// <summary>What PageUp/PageDown move by: a tenth of the range by default, at least <see cref="Step"/>.</summary>
    public int LargeStep { get; init; }

    /// <summary>The area the slider was last rendered into (track and value), for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    /// <summary>
    /// ←/→ (or h/l) move by <see cref="Step"/>, PageDown/PageUp by <see cref="LargeStep"/>, Home/End go to
    /// <see cref="Min"/>/<see cref="Max"/>. ↑/↓ are left for the app (e.g. to move focus). Returns whether the key was used,
    /// at the ends too.
    /// </summary>
    public bool Handle(KeyEvent key)
    {
        long delta;
        if (key.Is(KeyCode.Left) || key.IsChar('h'))
        {
            delta = -Step;
        }
        else if (key.Is(KeyCode.Right) || key.IsChar('l'))
        {
            delta = Step;
        }
        else if (key.Is(KeyCode.PageDown))
        {
            delta = -Math.Max(1, LargeStep);
        }
        else if (key.Is(KeyCode.PageUp))
        {
            delta = Math.Max(1, LargeStep);
        }
        else if (key.Is(KeyCode.Home))
        {
            Value = Min;
            return true;
        }
        else if (key.Is(KeyCode.End))
        {
            Value = Max;
            return true;
        }
        else
        {
            return false;
        }

        Value = (int)Math.Clamp(_value + delta, Min, Max);
        return true;
    }

    /// <summary>
    /// A click on the slider sets the value by position (the first track cell is <see cref="Min"/>, the last
    /// <see cref="Max"/>), and a drag follows the pointer until release, past the ends too. The wheel over it steps.
    /// Returns whether the event was used.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (_dragging)
        {
            if (ev.Kind == MouseKind.Drag)
            {
                Value = ValueAt(ev.X);
                return true;
            }

            if (ev.Kind == MouseKind.Up)
            {
                _dragging = false;
                return true;
            }
        }

        if (!ev.IsIn(Area))
        {
            return false;
        }

        switch (ev.Kind)
        {
            case MouseKind.ScrollUp or MouseKind.ScrollRight:
                Value = (int)Math.Min((long)_value + Step, Max);
                return true;
            case MouseKind.ScrollDown or MouseKind.ScrollLeft:
                Value = (int)Math.Max((long)_value - Step, Min);
                return true;
        }

        if (!ev.IsClick)
        {
            return false;
        }

        Value = ValueAt(ev.X);
        _dragging = true;
        return true;
    }

    /// <summary>The track cell the thumb is drawn in, for a track <paramref name="width"/> cells wide.</summary>
    internal readonly int ThumbAt(int width)
    {
        long range = (long)Max - Min;
        return range == 0 || width <= 1 ? 0 : (int)Math.Round((double)(_value - (long)Min) * (width - 1) / range);
    }

    internal void Rendered(Rect area, Rect track)
    {
        Area = area;
        _track = track;
    }

    /// <summary>The value at screen column <paramref name="x"/> on the last drawn track, rounded to a step.</summary>
    private readonly int ValueAt(int x)
    {
        if (_track.Width <= 1)
        {
            return _value;
        }

        long range = (long)Max - Min;
        double at = Math.Clamp(x - _track.X, 0, _track.Width - 1) * (double)range / (_track.Width - 1);
        long steps = (long)Math.Round(at / Math.Max(1, Step));
        return (int)Math.Min(Min + steps * Math.Max(1, Step), Max);
    }
}

/// <summary>
/// A horizontal slider on the first row of its area: the fill up to the thumb, then the track, and with
/// <see cref="ShowValue"/> the value to the right (in a column wide enough for <see cref="SliderState.Min"/> and
/// <see cref="SliderState.Max"/>, so the track doesn't jump as the value changes).
/// <code>
/// var volume = new SliderState(40, 0, 100, step: 5);           // state, kept across frames
/// frame.Render(new Slider { Focused = focus.Is(1), ShowValue = true, Suffix = "%" }, area, ref volume);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; volume.HandleMouse(ev.Mouse)) return;   // click, drag, wheel
/// if (focus.Is(1) &amp;&amp; volume.Handle(ev.Key)) return;                         // ←/→, PageUp/PageDown, Home/End
/// </code>
/// </summary>
public readonly ref struct Slider : IStatefulWidget<SliderState>
{
    public Slider()
    {
    }

    public bool Focused { get; init; }

    /// <summary>The part of the track right of the thumb.</summary>
    public Style TrackStyle { get; init; }

    /// <summary>The part of the track left of the thumb.</summary>
    public Style FillStyle { get; init; }

    public Style ThumbStyle { get; init; }

    /// <summary>Layered over <see cref="ThumbStyle"/> when focused.</summary>
    public Style FocusedStyle { get; init; }

    public ReadOnlySpan<char> TrackSymbol { get; init; } = "─";
    public ReadOnlySpan<char> FillSymbol { get; init; } = "━";
    public ReadOnlySpan<char> ThumbSymbol { get; init; } = "●";

    /// <summary>Draw the value right of the track, formatted on the stack.</summary>
    public bool ShowValue { get; init; }

    /// <summary>After the value, e.g. "%" or " ms".</summary>
    public ReadOnlySpan<char> Suffix { get; init; }

    public Style ValueStyle { get; init; }

    public void Render(Rect area, CellBuffer buffer, ref SliderState state)
    {
        area = area.Intersect(buffer.Area);
        var row = new Rect(area.X, area.Y, area.Width, Math.Min(area.Height, 1));
        if (row.IsEmpty)
        {
            state.Rendered(row, row);
            return;
        }

        Rect track = row;
        if (ShowValue)
        {
            Span<char> text = stackalloc char[11];
            int width = Math.Max(Digits(state.Min, text), Digits(state.Max, text)) + TextWidth.Of(Suffix);
            int label = Math.Min(width + 1, row.Width - 1);   // the value, and a gap before it; at least one track cell
            track = new Rect(row.X, row.Y, row.Width - label, 1);
            int length = Digits(state.Value, text);
            int x = row.Right - length - TextWidth.Of(Suffix);
            buffer.Erase(new Rect(track.Right, row.Y, label, 1), ValueStyle);
            x = buffer.SetString(Math.Max(x, track.Right + 1), row.Y, text[..length], ValueStyle, row.Right - Math.Max(x, track.Right + 1));
            buffer.SetString(x, row.Y, Suffix, ValueStyle, row.Right - x);
        }

        state.Rendered(row, track);
        int thumb = state.ThumbAt(track.Width);
        for (int i = 0; i < track.Width; i++)
        {
            int x = track.X + i;
            if (i < thumb)
            {
                buffer.SetString(x, row.Y, FillSymbol, FillStyle, 1);
            }
            else if (i > thumb)
            {
                buffer.SetString(x, row.Y, TrackSymbol, TrackStyle, 1);
            }
        }

        buffer.SetString(track.X + thumb, row.Y, ThumbSymbol, Focused ? ThumbStyle.Patch(FocusedStyle) : ThumbStyle, 1);
    }

    private static int Digits(int value, Span<char> destination)
    {
        value.TryFormat(destination, out int written, default, System.Globalization.CultureInfo.InvariantCulture);
        return written;
    }
}
