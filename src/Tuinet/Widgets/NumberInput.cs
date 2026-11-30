using System.Globalization;

namespace Tuinet.Widgets;

/// <summary>
/// An int typed into a <see cref="NumberInput"/>: a <see cref="TextInputState"/> underneath (selection, undo, paste)
/// that takes only digits and a leading '-'. While the text doesn't parse or is out of range, <see cref="IsValid"/> is
/// false and <see cref="Value"/> keeps the last good number; <see cref="Commit"/> (e.g. when focus leaves) puts it back.
/// Owned by the app; a class, like the text it holds.
/// </summary>
public sealed class NumberInputState
{
    /// <summary>Longest text accepted: an int with its sign is 11 characters, plus a few leading zeros.</summary>
    private const int MaxLength = 16;

    private readonly TextInputState _input = new();
    private int _value;

    public NumberInputState(int value, int min = int.MinValue, int max = int.MaxValue, int step = 1)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        Min = min;
        Max = max;
        Step = step;
        Value = value;
    }

    public int Min { get; }
    public int Max { get; }

    /// <summary>What ↑/↓ and the wheel move by.</summary>
    public int Step { get; }

    /// <summary>
    /// The last valid value. Setting it clamps to <see cref="Min"/>..<see cref="Max"/> and replaces the text (and its
    /// undo history).
    /// </summary>
    public int Value
    {
        get => _value;
        set
        {
            _value = Math.Clamp(value, Min, Max);
            Span<char> text = stackalloc char[MaxLength];
            _input.Set(text[..Format(_value, text)]);
            IsValid = true;
        }
    }

    /// <summary>Whether the text is a number within range. False while it's empty, just "-", or out of range.</summary>
    public bool IsValid { get; private set; }

    /// <summary>The text as typed (allocates a string when it changed; render reads it without).</summary>
    public string Text => _input.Text;

    /// <summary>The area the input was last rendered into, for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    internal TextInputState Input => _input;

    /// <summary>
    /// ↑/↓ step by <see cref="Step"/> (clamped, from the last valid value), digits and '-' edit, and the editing keys of
    /// <see cref="TextInputState"/> (←/→, Backspace, Ctrl+U, undo, …) work as there. Other characters are refused: the
    /// text doesn't change, but the key counts as used, so it doesn't reach shortcuts while the field has focus.
    /// Returns whether the key was used.
    /// </summary>
    public bool Handle(KeyEvent key)
    {
        if (key.Kind == KeyKind.Release)
        {
            return false;
        }

        if (key.Is(KeyCode.Up) || key.Is(KeyCode.Down))
        {
            StepBy(key.Is(KeyCode.Up) ? Step : -(long)Step);
            return true;
        }

        if (key.Code == KeyCode.Char && key.Modifiers is Modifiers.None or Modifiers.Shift)
        {
            Span<char> typed = stackalloc char[2];
            if (Accepts(typed[..key.Rune.EncodeToUtf16(typed)]))
            {
                _input.Handle(key);   // typed, so runs of digits undo together
                Validate();
            }

            return true;
        }

        if (!_input.Handle(key))
        {
            return false;
        }

        Validate();
        return true;
    }

    /// <summary>
    /// Insert <paramref name="text"/> in place of the selection (a paste), as one undo step, if the result is still a
    /// number's text; otherwise nothing changes. Surrounding white space is ignored. Returns whether it was inserted.
    /// </summary>
    public bool Insert(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (!Accepts(text))
        {
            return false;
        }

        _input.Insert(text);
        Validate();
        return true;
    }

    /// <summary>
    /// A click places the caret (anywhere in the area: left of right-aligned text puts it at the start), a drag selects,
    /// and the wheel over it steps. Returns whether the event was used.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (ev.IsIn(Area))
        {
            switch (ev.Kind)
            {
                case MouseKind.ScrollUp:
                    StepBy(Step);
                    return true;
                case MouseKind.ScrollDown:
                    StepBy(-(long)Step);
                    return true;
            }
        }

        if (ev.IsClickIn(Area))
        {
            Rect text = _input.Area;
            int x = Math.Clamp(ev.X, text.X, Math.Max(text.X, text.Right - 1));
            return _input.HandleMouse(new MouseEvent(ev.Kind, ev.Button, x, text.Y, ev.Modifiers));
        }

        return _input.HandleMouse(ev);   // a drag or release after a click
    }

    /// <summary>
    /// Put the text back to <see cref="Value"/> written plainly, when it isn't valid or isn't written that way
    /// ("007"). Call it when focus leaves the field, or before reading the value to save.
    /// </summary>
    public void Commit()
    {
        Span<char> text = stackalloc char[MaxLength];
        int length = Format(_value, text);
        if (!IsValid || !_input.Slice(0, _input.Length).SequenceEqual(text[..length]))
        {
            Value = _value;
        }
    }

    internal void Rendered(Rect area) => Area = area;

    private void StepBy(long delta)
    {
        Span<char> text = stackalloc char[MaxLength];
        _value = (int)Math.Clamp(_value + delta, Min, Max);
        ReadOnlySpan<char> formatted = text[..Format(_value, text)];
        if (!IsValid || !_input.Slice(0, _input.Length).SequenceEqual(formatted))
        {
            _input.SelectAll();
            _input.Insert(formatted);   // one undo step, unlike Set
        }

        IsValid = true;
    }

    private void Validate()
    {
        IsValid = int.TryParse(_input.Slice(0, _input.Length), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value)
            && value >= Min && value <= Max;
        if (IsValid)
        {
            _value = value;
        }
    }

    /// <summary>Whether <paramref name="text"/> in place of the selection still leaves a number's text (or the start of one).</summary>
    private bool Accepts(ReadOnlySpan<char> text)
    {
        int start = _input.SelectionStart;
        int end = _input.SelectionEnd;
        int length = _input.Length - (end - start) + text.Length;
        if (text.IsEmpty || length > MaxLength)
        {
            return false;
        }

        Span<char> result = stackalloc char[MaxLength];
        int at = _input.CopyTo(0, result[..start]);
        text.CopyTo(result[at..]);
        _input.CopyTo(end, result[(at + text.Length)..length]);
        return IsNumberText(result[..length]);
    }

    /// <summary>Digits, after a '-' only when the range has negative numbers: text on its way to a number.</summary>
    private bool IsNumberText(ReadOnlySpan<char> text)
    {
        if (text.Length > 0 && text[0] == '-')
        {
            if (Min >= 0)
            {
                return false;
            }

            text = text[1..];
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    private static int Format(int value, Span<char> destination)
    {
        value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
        return written;
    }
}

/// <summary>
/// Draws a <see cref="NumberInputState"/> on the first row of its area, right-aligned by default (with a column kept
/// for the caret), in <see cref="InvalidStyle"/> while the text isn't a valid number.
/// <code>
/// var estimate = new NumberInputState(8, min: 0, max: 999);   // state, kept across frames
/// frame.Render(new NumberInput { Focused = focus.Is(2), InvalidStyle = new Style(Color.Red, default) }, area, ref estimate);
/// if (focus.Is(2) &amp;&amp; estimate.Handle(ev.Key)) return;          // digits, ↑/↓ steps, editing keys
/// if (ev.Kind == EventKind.Paste) estimate.Insert(ev.Paste);
/// estimate.Commit();                                           // when focus leaves: back to the last valid value
/// </code>
/// </summary>
public readonly ref struct NumberInput : IStatefulWidget<NumberInputState>
{
    public NumberInput()
    {
    }

    /// <summary>Text style; the row is erased with it.</summary>
    public Style Style { get; init; }

    /// <summary>Layered over <see cref="Style"/> when focused.</summary>
    public Style FocusedStyle { get; init; }

    /// <summary>Layered over the text while it isn't a valid number.</summary>
    public Style InvalidStyle { get; init; }

    /// <summary>Layered over selected text; reverse video by default.</summary>
    public Style SelectionStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Shows the terminal cursor at the caret, and the selection.</summary>
    public bool Focused { get; init; }

    public Alignment Alignment { get; init; } = Alignment.Right;

    public void Render(Rect area, CellBuffer buffer, ref NumberInputState state)
    {
        area = area.Intersect(buffer.Area);
        var row = new Rect(area.X, area.Y, area.Width, Math.Min(area.Height, 1));
        state.Rendered(row);
        if (row.IsEmpty)
        {
            return;
        }

        Style style = Focused ? Style.Patch(FocusedStyle) : Style;
        if (!state.IsValid)
        {
            style = style.Patch(InvalidStyle);
        }

        buffer.Erase(row, style);
        TextInputState input = state.Input;
        int width = Math.Min(row.Width, input.Length + 1);   // digits are one column each, plus the caret's
        int x = Alignment switch
        {
            Alignment.Right => row.Right - width,
            Alignment.Center => row.X + (row.Width - width) / 2,
            _ => row.X,
        };
        var text = Alignment == Alignment.Left ? row : new Rect(x, row.Y, width, 1);
        buffer.Render(new TextInput { Focused = Focused, Style = style, SelectionStyle = SelectionStyle }, text, ref input);
    }
}
