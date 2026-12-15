using System.Globalization;

namespace Tuinet.Widgets;

/// <summary>
/// A date typed into a <see cref="DateInput"/> or picked from its calendar popup: a <see cref="TextInputState"/>
/// underneath (selection, undo, paste) that takes only what <see cref="Pattern"/> can contain. Empty text is a valid
/// "no date" (<see cref="Value"/> null). While the text doesn't parse or is out of range, <see cref="IsValid"/> is false
/// and <see cref="Value"/> keeps the last good date; <see cref="Commit"/> (e.g. when focus leaves) puts it back.
/// Owned by the app; a class, like the text it holds.
/// </summary>
public sealed class DateInputState
{
    private const int MaxLength = 32;

    private readonly TextInputState _input = new();
    private CalendarState _calendar;
    private DateOnly? _value;
    private DateOnly _today;   // from the last render: where the calendar opens without a date

    /// <param name="value">The date, or null for none.</param>
    /// <param name="pattern">How the date is typed and shown, e.g. "yyyy-MM-dd" or "dd.MM.yyyy" (invariant culture).</param>
    /// <param name="minDate">The first date accepted; default: no limit.</param>
    /// <param name="maxDate">The last date accepted; default: no limit.</param>
    public DateInputState(DateOnly? value, string pattern = "yyyy-MM-dd", DateOnly minDate = default, DateOnly maxDate = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        Pattern = pattern;
        MinDate = minDate;
        MaxDate = maxDate == default ? DateOnly.MaxValue : maxDate;
        Value = value;
    }

    public string Pattern { get; }
    public DateOnly MinDate { get; }
    public DateOnly MaxDate { get; }

    /// <summary>The last valid date, or null for none. Setting it replaces the text (and its undo history).</summary>
    public DateOnly? Value
    {
        get => _value;
        set
        {
            _value = value;
            Span<char> text = stackalloc char[MaxLength];
            _input.Set(text[..Format(value, text)]);
            IsValid = true;
        }
    }

    /// <summary>Whether the text is empty or a date in <see cref="Pattern"/> within <see cref="MinDate"/>..<see cref="MaxDate"/>.</summary>
    public bool IsValid { get; private set; }

    /// <summary>The calendar popup is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The text as typed (allocates a string when it changed; render reads it without).</summary>
    public string Text => _input.Text;

    /// <summary>The field as last rendered (text and ▾), for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    /// <summary>The ▾ that opens the calendar.</summary>
    public Rect Button { get; private set; }

    /// <summary>The open calendar's box as last rendered (border included), or empty while closed.</summary>
    public Rect Popup { get; private set; }

    /// <summary>The popup's calendar: its selection is the day Enter would pick.</summary>
    public CalendarState Calendar => _calendar;

    internal TextInputState Input => _input;

    internal ref CalendarState CalendarRef => ref _calendar;

    /// <summary>
    /// Opens the calendar on <see cref="Value"/>, or on <see cref="Calendar.Today"/> without one. Nothing happens while the
    /// text isn't valid: there's no date to show.
    /// </summary>
    public void Open()
    {
        if (!IsValid)
        {
            return;
        }

        DateOnly day = _value ?? (_today != default ? _today : DateOnly.FromDateTime(DateTime.Today));
        _calendar.Limit(MinDate, MaxDate);
        _calendar.Selected = day < MinDate ? MinDate : day > MaxDate ? MaxDate : day;
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>
    /// Closed: Alt+↓, or Enter on a valid date, opens the calendar; digits and the pattern's separators edit, and the
    /// editing keys of <see cref="TextInputState"/> work as there. Other characters are refused (the key still counts as
    /// used). ↑/↓ and Enter on invalid text are left for the app, e.g. to move focus.
    /// Open: the calendar takes the keys (see <see cref="CalendarState.Handle"/>), Enter picks its day, Esc closes, and
    /// Tab closes and is left for the app. Returns whether the key was used.
    /// </summary>
    public bool Handle(KeyEvent key)
    {
        if (key.Kind == KeyKind.Release)
        {
            return false;
        }

        if (IsOpen)
        {
            if (key.Is(KeyCode.Enter))
            {
                Pick(_calendar.Selected);
            }
            else if (key.Is(KeyCode.Escape))
            {
                Close();
            }
            else if (key.Code == KeyCode.Tab)
            {
                Close();
                return false;
            }
            else
            {
                _calendar.Handle(key);
            }

            return true;
        }

        if (key.Is(KeyCode.Down, Modifiers.Alt) || (key.Is(KeyCode.Enter) && IsValid))
        {
            Open();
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
    /// Insert <paramref name="text"/> in place of the selection (a paste), as one undo step, if every character could be
    /// part of the pattern; otherwise nothing changes. Surrounding white space is ignored. Returns whether it was inserted.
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
    /// Closed: a click on ▾ opens the calendar, a click on the text places the caret and a drag selects, and the wheel
    /// over the field moves a valid date by a day. Open: a click on a day picks it, the header's arrows and the wheel page
    /// the months, and a click anywhere else closes the calendar (returning false, so the caller can act on it, unless it
    /// was on ▾). Returns whether the event was used.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (IsOpen)
        {
            if (ev.IsIn(Popup))
            {
                if (ev.IsClick && _calendar.DayAt(ev.X, ev.Y) is DateOnly day)
                {
                    if (day >= MinDate && day <= MaxDate)
                    {
                        Pick(day);
                    }

                    return true;
                }

                _calendar.HandleMouse(ev);
                return true;
            }

            if (!ev.IsClick)
            {
                return false;
            }

            Close();
            return ev.IsIn(Button);
        }

        if (ev.IsClickIn(Button))
        {
            Open();
            return true;
        }

        if (ev.IsIn(Area) && ev.IsWheel)
        {
            if (IsValid && _value is DateOnly current)
            {
                DateOnly next = CalendarState.AddDays(current, ev.WheelDelta < 0 ? 1 : -1);
                if (next >= MinDate && next <= MaxDate)
                {
                    Value = next;
                }
            }

            return true;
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
    /// Put the text back to <see cref="Value"/> in <see cref="Pattern"/> when it isn't valid or isn't written that way.
    /// Call it when focus leaves the field, or before reading the value to save.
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

    internal void Rendered(Rect area, Rect button, DateOnly today)
    {
        Area = area;
        Button = button;
        _today = today;
        Popup = default;
    }

    internal void RenderedPopup(Rect popup) => Popup = popup;

    private void Pick(DateOnly day)
    {
        Span<char> text = stackalloc char[MaxLength];
        _input.SelectAll();
        _input.Insert(text[..Format(day, text)]);   // one undo step, unlike Set
        _value = day;
        IsValid = true;
        Close();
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

        IsValid = DateOnly.TryParseExact(text, Pattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly day)
            && day >= MinDate && day <= MaxDate;
        if (IsValid)
        {
            _value = day;
        }
    }

    /// <summary>Whether <paramref name="text"/> fits in place of the selection and every character could be in a date.</summary>
    private bool Accepts(ReadOnlySpan<char> text)
    {
        int length = _input.Length - (_input.SelectionEnd - _input.SelectionStart) + text.Length;
        if (text.IsEmpty || length > MaxLength)
        {
            return false;
        }

        bool names = Pattern.Contains("MMM", StringComparison.Ordinal) || Pattern.Contains("ddd", StringComparison.Ordinal);
        foreach (char c in text)
        {
            bool ok = char.IsAsciiDigit(c) || (names && char.IsLetter(c)) || (!char.IsAsciiLetter(c) && Pattern.Contains(c));
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    private int Format(DateOnly? value, Span<char> destination)
    {
        if (value is not DateOnly day)
        {
            return 0;
        }

        day.TryFormat(destination, out int written, Pattern, CultureInfo.InvariantCulture);
        return written;
    }
}

/// <summary>
/// A date field: the text, and a ▾ at the end that opens a <see cref="Widgets.Calendar"/> popup. <see cref="Render"/>
/// draws the field; after drawing everything else, call <see cref="RenderPopup"/> so the open calendar sits on top
/// (below the field, or above it when there's no room).
/// <code>
/// var due = new DateInputState(null, minDate: today);                 // state, kept across frames
/// var input = new DateInput { Focused = focus.Is(3), Calendar = new Calendar { Today = today } };
/// input.Render(area, frame, ref due);   // … the rest of the form …   input.RenderPopup(area, frame, ref due);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; due.HandleMouse(ev.Mouse)) return;   // ▾, a day, ‹ ›, outside closes
/// if (focus.Is(3) &amp;&amp; due.Handle(ev.Key)) return;                         // typing, Alt+↓ or Enter opens
/// due.Commit();                                                          // when focus leaves
/// </code>
/// </summary>
public readonly ref struct DateInput : IStatefulWidget<DateInputState>
{
    public DateInput()
    {
    }

    /// <summary>Text style; the row is erased with it.</summary>
    public Style Style { get; init; }

    /// <summary>Layered over <see cref="Style"/> when focused.</summary>
    public Style FocusedStyle { get; init; }

    /// <summary>Layered over the text while it isn't a valid date.</summary>
    public Style InvalidStyle { get; init; }

    /// <summary>Layered over selected text; reverse video by default.</summary>
    public Style SelectionStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Shown while the text is empty, e.g. the pattern: "yyyy-mm-dd".</summary>
    public ReadOnlySpan<char> Placeholder { get; init; }

    public Style PlaceholderStyle { get; init; }

    /// <summary>The ▾ (▴ while open), layered over the field's style.</summary>
    public Style ButtonStyle { get; init; }

    /// <summary>Shows the terminal cursor at the caret, and the selection.</summary>
    public bool Focused { get; init; }

    /// <summary>
    /// The popup's calendar: <see cref="Widgets.Calendar.Today"/>, the first day of the week, names and styles. Its
    /// <see cref="Widgets.Calendar.MinDate"/> and <see cref="Widgets.Calendar.MaxDate"/> come from the state.
    /// </summary>
    public Calendar Calendar { get; init; } = new();

    /// <summary>The box around the open calendar: border, fill and shadow.</summary>
    public Popup Popup { get; init; } = new();

    public void Render(Rect area, CellBuffer buffer, ref DateInputState state)
    {
        area = area.Intersect(buffer.Area);
        var row = new Rect(area.X, area.Y, area.Width, Math.Min(area.Height, 1));
        var button = row.Width >= 2 ? new Rect(row.Right - 1, row.Y, 1, row.Height) : default;
        state.Rendered(row, button, Calendar.Today);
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
        var text = new Rect(row.X, row.Y, Math.Max(0, row.Width - 1), 1);   // the caret after a full date takes the gap before ▾
        buffer.Render(new TextInput
        {
            Focused = Focused && !state.IsOpen,
            Style = style,
            SelectionStyle = SelectionStyle,
            Placeholder = Placeholder,
            PlaceholderStyle = style.Patch(PlaceholderStyle),
        }, text, ref input);

        if (!button.IsEmpty)
        {
            buffer.SetString(button.X, button.Y, state.IsOpen ? "▴" : "▾", style.Patch(ButtonStyle), 1);
        }
    }

    /// <summary>Draw the open calendar under <paramref name="anchor"/> (above it if there is no room).</summary>
    public void RenderPopup(Rect anchor, CellBuffer buffer, ref DateInputState state)
    {
        if (!state.IsOpen)
        {
            return;
        }

        // Placed by the box alone, so it lines up with the anchor; the shadow hangs off it (clipped).
        int shadowWidth = Popup.Shadow ? 2 : 0;
        int shadowHeight = Popup.Shadow ? 1 : 0;
        Size outer = Popup.Outer(Calendar.Size.Width, Calendar.Size.Height);
        Rect box = buffer.Area.PlaceNear(anchor, new Size(outer.Width - shadowWidth, outer.Height - shadowHeight));
        var area = new Rect(box.X, box.Y, box.Width + shadowWidth, box.Height + shadowHeight);
        state.RenderedPopup(box);
        buffer.Render(Popup, area);
        buffer.Render(Calendar with { MinDate = state.MinDate, MaxDate = state.MaxDate }, Popup.Inner(area), ref state.CalendarRef);
    }
}
