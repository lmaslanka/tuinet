namespace Tuinet.Widgets;

/// <summary>
/// A time of day typed into a <see cref="TimeInput"/>: a <see cref="TextInputState"/> underneath (selection, undo, paste)
/// that takes only digits and ':'. The text is read as people type times: "19:00" and "7:5" (hours and minutes around
/// a ':'), "7" and "19" (hours), "930" (H + mm), "1900" (HH + mm), and longer runs of digits by their last four. Empty
/// text is a valid "no time" (<see cref="Value"/> null). While the text isn't a time or is out of range,
/// <see cref="IsValid"/> is false and <see cref="Value"/> keeps the last good time. Enter and <see cref="Commit"/> write
/// the text as HH:mm (Commit puts invalid text back to <see cref="Value"/>); typing never rewrites it. A time the field
/// wrote itself (set, stepped or committed) is replaced by the next digit typed, as if it were selected, so typing
/// "0700" over "19:00" gives 07:00; moving the caret with the keys first edits it in place instead.
/// Owned by the app; a class, like the text it holds.
/// </summary>
public sealed class TimeInputState
{
    /// <summary>Longest text accepted: room for a few leading zeros, which only the last four digits survive.</summary>
    private const int MaxLength = 16;

    private const int MinutesPerHour = 60;

    private readonly TextInputState _input = new();
    private TimeOnly? _value;
    private bool _replace;   // the text was written by the field, not typed: the next character typed replaces it

    /// <param name="value">The time, or null for none.</param>
    /// <param name="min">The earliest time accepted; default: 00:00.</param>
    /// <param name="max">The latest time accepted; default: 23:59. A range that crosses midnight isn't allowed.</param>
    /// <param name="step">Minutes that ↑/↓ and the wheel move by.</param>
    public TimeInputState(TimeOnly? value, TimeOnly min = default, TimeOnly max = default, int step = 15)
    {
        min = Truncate(min);
        max = max == default ? new TimeOnly(23, 59) : Truncate(max);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(min, max);
        ArgumentOutOfRangeException.ThrowIfLessThan(step, 1);
        Min = min;
        Max = max;
        Step = step;
        Value = value;
    }

    /// <summary>The earliest time accepted (whole minutes).</summary>
    public TimeOnly Min { get; }

    /// <summary>The latest time accepted (whole minutes).</summary>
    public TimeOnly Max { get; }

    /// <summary>Minutes that ↑/↓ and the wheel move by; PgUp/PgDn move by an hour.</summary>
    public int Step { get; }

    /// <summary>
    /// The last valid time, or null for none. Setting it drops seconds, clamps to <see cref="Min"/>..<see cref="Max"/>,
    /// and replaces the text with HH:mm (and its undo history).
    /// </summary>
    public TimeOnly? Value
    {
        get => _value;
        set
        {
            _value = value is TimeOnly time ? Clamp(Truncate(time)) : null;
            Span<char> text = stackalloc char[MaxLength];
            _input.Set(text[..Format(_value, text)]);
            IsValid = true;
            _replace = true;
        }
    }

    /// <summary>Whether the text is empty or a time within <see cref="Min"/>..<see cref="Max"/>.</summary>
    public bool IsValid { get; private set; }

    /// <summary>The text as typed (allocates a string when it changed; render reads it without).</summary>
    public string Text => _input.Text;

    /// <summary>The area the input was last rendered into, for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    internal TextInputState Input => _input;

    /// <summary>
    /// ↑/↓ step by <see cref="Step"/> minutes and PgUp/PgDn by an hour (from <see cref="Value"/>, or from
    /// <see cref="Min"/> without one; clamped, never past midnight). Enter on a valid time writes it as HH:mm, as one
    /// undo step. Digits and ':' edit, and the editing keys of <see cref="TextInputState"/> (←/→, Backspace, Ctrl+U,
    /// undo, …) work as there. Other characters are refused: the text doesn't change, but the key counts as used, so it
    /// doesn't reach shortcuts while the field has focus. Enter on invalid or empty text is left for the app.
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
            StepBy(key.Is(KeyCode.Up) ? Step : -Step);
            return true;
        }

        if (key.Is(KeyCode.PageUp) || key.Is(KeyCode.PageDown))
        {
            StepBy(key.Is(KeyCode.PageUp) ? MinutesPerHour : -MinutesPerHour);
            return true;
        }

        if (key.Is(KeyCode.Enter))
        {
            if (!IsValid || _value is null)
            {
                return false;
            }

            Write(_value);
            return true;
        }

        if (key.Code == KeyCode.Char && key.Modifiers is Modifiers.None or Modifiers.Shift)
        {
            Span<char> typed = stackalloc char[2];
            if (Accepts(typed[..key.Rune.EncodeToUtf16(typed)]))
            {
                ReplaceWritten();
                _input.Handle(key);   // typed, so runs of digits undo together
                Validate();
            }

            return true;
        }

        if (!_input.Handle(key))
        {
            return false;
        }

        _replace = false;   // the caret moved or the text was edited by hand: typing goes where the caret is
        Validate();
        return true;
    }

    /// <summary>
    /// Insert <paramref name="text"/> in place of the selection (a paste), as one undo step, if every character is a digit
    /// or ':' and it fits; otherwise nothing changes. Surrounding white space is ignored. Returns whether it was inserted.
    /// </summary>
    public bool Insert(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (!Accepts(text))
        {
            return false;
        }

        ReplaceWritten();
        _input.Insert(text);
        Validate();
        return true;
    }

    /// <summary>
    /// A click places the caret (anywhere in the area), a drag selects, and the wheel over it steps by
    /// <see cref="Step"/>. Returns whether the event was used.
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
                    StepBy(-Step);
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
    /// Write a valid time as HH:mm, or put invalid text back to <see cref="Value"/>, as one undo step. Call it when
    /// focus leaves the field, or before reading the value to save.
    /// </summary>
    public void Commit()
    {
        Write(_value);
        IsValid = true;
    }

    internal void Rendered(Rect area) => Area = area;

    /// <summary>Read a time of day from typed text: null when it isn't one (or is empty; check that first).</summary>
    private static TimeOnly? Parse(ReadOnlySpan<char> text)
    {
        int colon = text.IndexOf(':');
        int hours;
        int minutes;
        if (colon >= 0)
        {
            ReadOnlySpan<char> h = text[..colon];
            ReadOnlySpan<char> m = text[(colon + 1)..];
            if (h.Length is < 1 or > 2 || m.Length is < 1 or > 2 || !Digits(h, out hours) || !Digits(m, out minutes))
            {
                return null;   // a second ':' fails Digits
            }
        }
        else
        {
            if (text.IsEmpty || !AllDigits(text))
            {
                return null;
            }

            if (text.Length > 4)
            {
                text = text[^4..];
            }

            int split = text.Length <= 2 ? text.Length : text.Length - 2;
            Digits(text[..split], out hours);
            Digits(text[split..], out minutes);
        }

        return hours < 24 && minutes < MinutesPerHour ? new TimeOnly(hours, minutes) : null;
    }

    /// <summary>Put <paramref name="value"/> as HH:mm in place of the text, as one undo step, unless it's already that.</summary>
    private void Write(TimeOnly? value)
    {
        Span<char> text = stackalloc char[MaxLength];
        ReadOnlySpan<char> formatted = text[..Format(value, text)];
        if (!_input.Slice(0, _input.Length).SequenceEqual(formatted))
        {
            _input.SelectAll();
            _input.Insert(formatted);   // one undo step, unlike Set
        }

        _replace = true;
    }

    /// <summary>Select the whole text before typing into it, if the field wrote it and nothing is selected.</summary>
    private void ReplaceWritten()
    {
        if (_replace && _input.SelectionStart == _input.SelectionEnd)
        {
            _input.SelectAll();
        }

        _replace = false;
    }

    private void StepBy(int minutes)
    {
        TimeOnly from = _value ?? Min;
        int total = Math.Clamp(Minutes(from) + minutes, Minutes(Min), Minutes(Max));
        _value = new TimeOnly(total / MinutesPerHour, total % MinutesPerHour);
        Write(_value);
        IsValid = true;
    }

    private void Validate()
    {
        ReadOnlySpan<char> text = _input.Slice(0, _input.Length);
        if (text.IsEmpty)
        {
            IsValid = true;
            _value = null;
            return;
        }

        TimeOnly? time = Parse(text);
        IsValid = time is TimeOnly t && t >= Min && t <= Max;
        if (IsValid)
        {
            _value = time;
        }
    }

    /// <summary>Whether <paramref name="text"/> fits in place of the selection and is all digits and ':'.</summary>
    private bool Accepts(ReadOnlySpan<char> text)
    {
        int length = _input.Length - (_input.SelectionEnd - _input.SelectionStart) + text.Length;
        if (text.IsEmpty || length > MaxLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c) && c != ':')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether <paramref name="text"/> is all ASCII digits (a loop: ContainsAnyExceptInRange allocates).</summary>
    private static bool AllDigits(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The number in <paramref name="text"/>, if it's all ASCII digits (at most 4 are ever read).</summary>
    private static bool Digits(ReadOnlySpan<char> text, out int value)
    {
        value = 0;
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }

            value = value * 10 + (c - '0');
        }

        return true;
    }

    private TimeOnly Clamp(TimeOnly time) => time < Min ? Min : time > Max ? Max : time;

    private static TimeOnly Truncate(TimeOnly time) => new(time.Hour, time.Minute);

    private static int Minutes(TimeOnly time) => time.Hour * MinutesPerHour + time.Minute;

    private static int Format(TimeOnly? value, Span<char> destination)
    {
        if (value is not TimeOnly time)
        {
            return 0;
        }

        destination[0] = (char)('0' + time.Hour / 10);
        destination[1] = (char)('0' + time.Hour % 10);
        destination[2] = ':';
        destination[3] = (char)('0' + time.Minute / 10);
        destination[4] = (char)('0' + time.Minute % 10);
        return 5;
    }
}

/// <summary>
/// Draws a <see cref="TimeInputState"/> on the first row of its area, in <see cref="InvalidStyle"/> while the text
/// isn't a valid time. Pairs with <see cref="DateInput"/>: join them with <c>date.ToDateTime(time)</c>.
/// <code>
/// var due = new TimeInputState(null, step: 30);                       // state, kept across frames
/// frame.Render(new TimeInput { Focused = focus.Is(4), Placeholder = "hh:mm" }, area, ref due);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; due.HandleMouse(ev.Mouse)) return;   // caret, drag, wheel steps
/// if (focus.Is(4) &amp;&amp; due.Handle(ev.Key)) return;                         // digits, ':', ↑/↓, Enter writes HH:mm
/// if (ev.Kind == EventKind.Paste) due.Insert(ev.Paste);
/// due.Commit();                                                          // when focus leaves
/// </code>
/// </summary>
public readonly ref struct TimeInput : IStatefulWidget<TimeInputState>
{
    public TimeInput()
    {
    }

    /// <summary>Text style; the row is erased with it.</summary>
    public Style Style { get; init; }

    /// <summary>Layered over <see cref="Style"/> when focused.</summary>
    public Style FocusedStyle { get; init; }

    /// <summary>Layered over the text while it isn't a valid time.</summary>
    public Style InvalidStyle { get; init; }

    /// <summary>Layered over selected text; reverse video by default.</summary>
    public Style SelectionStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Shown while the text is empty, e.g. "hh:mm".</summary>
    public ReadOnlySpan<char> Placeholder { get; init; }

    public Style PlaceholderStyle { get; init; }

    /// <summary>Shows the terminal cursor at the caret, and the selection.</summary>
    public bool Focused { get; init; }

    public void Render(Rect area, CellBuffer buffer, ref TimeInputState state)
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
        buffer.Render(new TextInput
        {
            Focused = Focused,
            Style = style,
            SelectionStyle = SelectionStyle,
            Placeholder = Placeholder,
            PlaceholderStyle = style.Patch(PlaceholderStyle),
        }, row, ref input);
    }
}
