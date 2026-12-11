using System.Globalization;

namespace Tuinet.Widgets;

/// <summary>The two parts of a <see cref="DateRangeInput"/>'s text.</summary>
public enum DateRangePart
{
    /// <summary>The first day, before the separator.</summary>
    Start,

    /// <summary>The last day, after the separator.</summary>
    End,
}

/// <summary>
/// A range of days typed into a <see cref="DateRangeInput"/> or picked from its calendar popup: two
/// <see cref="TextInputState"/> parts (selection, undo, paste) that take only what <see cref="Pattern"/> can contain,
/// with a separator drawn between them that is never typed. The caret moves across the separator with ← and →
/// (Backspace at the start of the end part deletes back into the start part); a space in the start part jumps to the
/// end part, and the start part moves on by itself once it holds a whole date of the pattern's longest length.
/// Both parts empty is a valid "no range" (<see cref="Value"/> null); one part empty is not (open-ended ranges aren't
/// supported). While the text isn't a valid range, <see cref="IsValid"/> is false and <see cref="Value"/> keeps the
/// last good one; <see cref="Commit"/> (e.g. when focus leaves) puts it back. Owned by the app; a class, like the text
/// it holds.
/// </summary>
public sealed class DateRangeInputState
{
    private const int MaxLength = 32;
    private const int MaxSteps = 256;

    // The parts each undo step of the field belongs to, oldest first.
    private const byte StartStep = 0;
    private const byte EndStep = 1;
    private const byte BothSteps = 2;

    private static readonly string[] Separators = ["–", "—", "-"];   // what a pasted range may have between its dates

    private readonly TextInputState _start = new();
    private readonly TextInputState _end = new();
    private readonly bool _names;
    private readonly byte[] _steps = new byte[MaxSteps];
    private int _stepCount;     // recorded steps; the ones past _stepsApplied were undone and can be redone
    private int _stepsApplied;
    private CalendarState _calendar;
    private DateRange? _value;
    private DateOnly _today;    // from the last render: where the calendar opens without a range
    private DateOnly _anchor;   // while picking: the start picked
    private DateOnly? _pressed; // the day a press in the popup started on, so a release on another day picks (a drag)
    private int _split;         // the column the end part starts at, for clicks on the separator
    private string _separator = " – ";

    /// <param name="value">The range, or null for none.</param>
    /// <param name="pattern">How each date is typed and shown, e.g. "yyyy-MM-dd" or "dd.MM.yyyy" (invariant culture).</param>
    /// <param name="minDate">The first date accepted; default: no limit.</param>
    /// <param name="maxDate">The last date accepted; default: no limit.</param>
    /// <param name="maxDays">The most days a range may hold, its ends included; 0: no limit.</param>
    public DateRangeInputState(DateRange? value, string pattern = "yyyy-MM-dd", DateOnly minDate = default, DateOnly maxDate = default, int maxDays = 0)
    {
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDays);
        Pattern = pattern;
        MinDate = minDate;
        MaxDate = maxDate == default ? DateOnly.MaxValue : maxDate;
        MaxDays = maxDays;
        _names = pattern.Contains("MMM", StringComparison.Ordinal) || pattern.Contains("ddd", StringComparison.Ordinal);
        FullLength = LongestLength(pattern);
        _calendar.Months = 2;
        Value = value;
    }

    public string Pattern { get; }
    public DateOnly MinDate { get; }
    public DateOnly MaxDate { get; }

    /// <summary>The most days a range may hold, its ends included; 0: no limit.</summary>
    public int MaxDays { get; }

    /// <summary>The last valid range, or null for none. Setting it replaces the text of both parts (and their undo history).</summary>
    public DateRange? Value
    {
        get => _value;
        set
        {
            _value = value;
            Span<char> text = stackalloc char[MaxLength];
            _start.Set(text[..Format(value?.Start, text)]);
            _end.Set(text[..Format(value?.End, text)]);
            IsValid = StartValid = EndValid = true;
            _stepCount = _stepsApplied = 0;
        }
    }

    /// <summary>
    /// Whether both parts are empty, or both are dates in <see cref="Pattern"/>, the start not after the end, within
    /// <see cref="MinDate"/>..<see cref="MaxDate"/> and at most <see cref="MaxDays"/> days.
    /// </summary>
    public bool IsValid { get; private set; }

    /// <summary>The part the caret is in.</summary>
    public DateRangePart Part { get; private set; }

    /// <summary>The calendar popup is open.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>The popup is open and its start is picked: the next pick is the end.</summary>
    public bool IsPicking { get; private set; }

    /// <summary>The start part as typed (allocates a string when it changed; render reads it without).</summary>
    public string StartText => _start.Text;

    /// <summary>The end part as typed (allocates a string when it changed; render reads it without).</summary>
    public string EndText => _end.Text;

    /// <summary>The field as last rendered (both parts, the separator and ▾), for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    /// <summary>The ▾ that opens the calendar.</summary>
    public Rect Button { get; private set; }

    /// <summary>The open calendar's box as last rendered (border included), or empty while closed.</summary>
    public Rect Popup { get; private set; }

    /// <summary>The popup's calendar: its selection is the day Enter would pick.</summary>
    public CalendarState Calendar => _calendar;

    internal TextInputState StartInput => _start;

    internal TextInputState EndInput => _end;

    internal ref CalendarState CalendarRef => ref _calendar;

    /// <summary>The start part is empty with the end part, or a date in range (and not after a valid end).</summary>
    internal bool StartValid { get; private set; }

    /// <summary>The end part is empty with the start part, or a date in range (and not before a valid start).</summary>
    internal bool EndValid { get; private set; }

    /// <summary>The pattern's longest formatted date: the start part's width, and the length it moves on at.</summary>
    internal int FullLength { get; }

    /// <summary>The range the popup shades: from the start picked to the cursor while picking, otherwise <see cref="Value"/>.</summary>
    internal DateRange? ShownRange
    {
        get
        {
            if (!IsPicking)
            {
                return _value;
            }

            DateOnly cursor = _calendar.Selected;
            return cursor < _anchor ? new DateRange(cursor, _anchor) : new DateRange(_anchor, cursor);
        }
    }

    private TextInputState Active => Part == DateRangePart.Start ? _start : _end;

    /// <summary>
    /// Opens the calendar on the start of <see cref="Value"/>, or on <see cref="Calendar.Today"/> without one. Nothing
    /// happens while the text isn't valid: there's no range to show.
    /// </summary>
    public void Open()
    {
        if (!IsValid)
        {
            return;
        }

        DateOnly day = _value?.Start ?? (_today != default ? _today : DateOnly.FromDateTime(DateTime.Today));
        day = day < MinDate ? MinDate : day > MaxDate ? MaxDate : day;
        _calendar.Limit(MinDate, MaxDate);
        _calendar.Selected = day;
        _calendar.Month = day;   // the first month shown
        IsOpen = true;
        IsPicking = false;
        _pressed = null;
    }

    public void Close()
    {
        IsOpen = false;
        IsPicking = false;
        _pressed = null;
    }

    /// <summary>
    /// Closed: Alt+↓, or Enter on a valid range, opens the calendar; digits and the pattern's separators edit the part
    /// with the caret, and the editing keys of <see cref="TextInputState"/> work as there. ← at the start of the end
    /// part and → at the end of the start part cross the separator, Backspace at the start of the end part deletes the
    /// start part's last character, a space in the start part jumps to the end part, and Home/End go to the start and
    /// end of the whole field. Undo and redo take back the field's last edit, whichever part it was in. Other characters
    /// are refused (the key still counts as used). ↑/↓, Tab and Enter on an invalid range are left for the app.
    /// Open: the calendar takes the keys (see <see cref="CalendarState.Handle"/>); the first Enter picks the start
    /// (<see cref="IsPicking"/>) and the second the end (an end before the start swaps them; a range longer than
    /// <see cref="MaxDays"/> is refused). Esc while picking drops the start, otherwise closes; Tab closes and is left for
    /// the app. Returns whether the key was used.
    /// </summary>
    public bool Handle(KeyEvent key)
    {
        if (key.Kind == KeyKind.Release)
        {
            return false;
        }

        if (IsOpen)
        {
            return HandleOpen(key);
        }

        if (key.Is(KeyCode.Down, Modifiers.Alt) || (key.Is(KeyCode.Enter) && IsValid))
        {
            Open();
            return true;
        }

        Modifiers mods = key.Modifiers;
        if (key.Code == KeyCode.Char && mods is Modifiers.None or Modifiers.Shift)
        {
            Span<char> typed = stackalloc char[2];
            ReadOnlySpan<char> text = typed[..key.Rune.EncodeToUtf16(typed)];
            if (Part == DateRangePart.Start && text is " " && (!Pattern.Contains(' ') || Parses(Slice(_start))))
            {
                ToEnd(selectAll: true);
            }
            else if (Accepts(Active, text))
            {
                Edit(key);   // typed, so runs of digits undo together
                MoveOnWhenFull();
            }

            return true;
        }

        if (key.Code == KeyCode.Char && IsUndo(key, out bool redo))
        {
            if (redo)
            {
                Redo();
            }
            else
            {
                Undo();
            }

            return true;
        }

        if (mods == Modifiers.None)
        {
            bool atEndStart = Part == DateRangePart.End && !_end.HasSelection && _end.Caret == 0;
            if (atEndStart && key.Code == KeyCode.Left)
            {
                ToStart();
                return true;
            }

            if (atEndStart && key.Code == KeyCode.Backspace)
            {
                ToStart();
                Edit(key);
                return true;
            }

            if (Part == DateRangePart.Start && key.Code == KeyCode.Right && !_start.HasSelection && _start.Caret == _start.Length)
            {
                ToEnd(selectAll: false);
                return true;
            }
        }

        if (key.Is(KeyCode.Home) || key.IsCtrl('a'))
        {
            Part = DateRangePart.Start;
            _start.MoveCaret(0);
            return true;
        }

        if (key.Is(KeyCode.End) || key.IsCtrl('e'))
        {
            Part = DateRangePart.End;
            _end.MoveCaret(_end.Length);
            return true;
        }

        return Edit(key);
    }

    /// <summary>
    /// Insert <paramref name="text"/> (a paste), as one undo step. A whole range, two dates in <see cref="Pattern"/>
    /// with the separator, "–", "—" or "-" between them, fills both parts; otherwise the text goes into the part with the
    /// caret in place of its selection, if every character could be part of the pattern. Anything else changes nothing.
    /// Surrounding white space is ignored. Returns whether it was inserted.
    /// </summary>
    public bool Insert(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        if (SplitRange(text, out ReadOnlySpan<char> start, out ReadOnlySpan<char> end))
        {
            Write(start, end);
            Part = DateRangePart.End;
            Validate();
            return true;
        }

        TextInputState input = Active;
        if (!Accepts(input, text))
        {
            return false;
        }

        int startDepth = _start.UndoDepth;
        int endDepth = _end.UndoDepth;
        input.Insert(text);
        Recorded(startDepth, endDepth);
        Validate();
        MoveOnWhenFull();
        return true;
    }

    /// <summary>
    /// Closed: a click on ▾ opens the calendar, a click on a part places the caret there and a drag selects, and the
    /// wheel over a part moves that end of a valid range by a day. Open: a click on a day picks the start, and a second
    /// click the end; a drag from one day to another picks both. The header's arrows and the wheel page the months, and
    /// a click anywhere else closes the calendar (returning false, so the caller can act on it, unless it was on ▾).
    /// Returns whether the event was used.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (IsOpen)
        {
            return HandleOpenMouse(ev);
        }

        if (ev.IsClickIn(Button))
        {
            Open();
            return true;
        }

        if (ev.IsIn(Area) && ev.IsWheel)
        {
            if (IsValid && _value is DateRange current)
            {
                int days = ev.WheelDelta < 0 ? 1 : -1;
                DateOnly start = current.Start;
                DateOnly end = current.End;
                if (ev.X < _split)
                {
                    start = CalendarState.AddDays(start, days);
                }
                else
                {
                    end = CalendarState.AddDays(end, days);
                }

                if (Fits(start, end))
                {
                    Value = new DateRange(start, end);
                }
            }

            return true;
        }

        if (ev.IsClickIn(Area))
        {
            Part = ev.X < _split ? DateRangePart.Start : DateRangePart.End;
            TextInputState input = Active;
            Rect text = input.Area;
            int x = Math.Clamp(ev.X, text.X, Math.Max(text.X, text.Right - 1));
            return input.HandleMouse(new MouseEvent(ev.Kind, ev.Button, x, text.Y, ev.Modifiers));
        }

        return Active.HandleMouse(ev);   // a drag or release after a click
    }

    /// <summary>
    /// Put the text back to <see cref="Value"/> in <see cref="Pattern"/> when it isn't valid or isn't written that way.
    /// Call it when focus leaves the field, or before reading the value to save.
    /// </summary>
    public void Commit()
    {
        Span<char> text = stackalloc char[MaxLength];
        bool written = Slice(_start).SequenceEqual(text[..Format(_value?.Start, text)])
            && Slice(_end).SequenceEqual(text[..Format(_value?.End, text)]);
        if (!IsValid || !written)
        {
            Value = _value;
        }
    }

    internal void Rendered(Rect area, Rect button, int split, DateOnly today, ReadOnlySpan<char> separator)
    {
        Area = area;
        Button = button;
        _split = split;
        _today = today;
        Popup = default;
        if (!separator.SequenceEqual(_separator))
        {
            _separator = separator.ToString();   // only when the app changes it: for pasted ranges
        }
    }

    internal void RenderedPopup(Rect popup) => Popup = popup;

    private bool HandleOpen(KeyEvent key)
    {
        if (key.Is(KeyCode.Enter))
        {
            if (IsPicking)
            {
                Pick(_anchor, _calendar.Selected);
            }
            else
            {
                _anchor = _calendar.Selected;
                IsPicking = true;
            }
        }
        else if (key.Is(KeyCode.Escape))
        {
            if (IsPicking)
            {
                IsPicking = false;
            }
            else
            {
                Close();
            }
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

    private bool HandleOpenMouse(MouseEvent ev)
    {
        if (_pressed is DateOnly from && ev.Kind is MouseKind.Drag or MouseKind.Up)
        {
            DateOnly? over = _calendar.DayAt(ev.X, ev.Y);
            if (ev.Kind == MouseKind.Drag)
            {
                if (over is DateOnly day && InLimits(day))
                {
                    _calendar.Point(day);   // the preview follows, the months stay
                }

                return true;
            }

            _pressed = null;
            if (IsPicking && over is DateOnly to && to != from && InLimits(to))
            {
                Pick(_anchor, to);
            }

            return true;
        }

        if (ev.IsIn(Popup))
        {
            if (ev.IsClick && _calendar.DayAt(ev.X, ev.Y) is DateOnly day)
            {
                if (InLimits(day))
                {
                    _calendar.Point(day);
                    if (IsPicking)
                    {
                        Pick(_anchor, day);
                    }
                    else
                    {
                        _anchor = day;
                        IsPicking = true;
                        _pressed = day;
                    }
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

    /// <summary>Writes the range from <paramref name="a"/> to <paramref name="b"/> (either way round) into both parts, as one undo step, and closes; refused past <see cref="MaxDays"/>.</summary>
    private void Pick(DateOnly a, DateOnly b)
    {
        DateOnly start = a <= b ? a : b;
        DateOnly end = a <= b ? b : a;
        if (MaxDays > 0 && end.DayNumber - start.DayNumber + 1 > MaxDays)
        {
            return;   // refused: still picking from the same start
        }

        Span<char> first = stackalloc char[MaxLength];
        Span<char> last = stackalloc char[MaxLength];
        Write(first[..Format(start, first)], last[..Format(end, last)]);
        _value = new DateRange(start, end);
        IsValid = StartValid = EndValid = true;
        Part = DateRangePart.End;
        Close();
    }

    /// <summary>Replace both parts' text, as one undo step (unlike <see cref="Value"/>, which clears the history).</summary>
    private void Write(ReadOnlySpan<char> start, ReadOnlySpan<char> end)
    {
        int startDepth = _start.UndoDepth;
        int endDepth = _end.UndoDepth;
        _start.SelectAll();
        _start.Insert(start);
        _end.SelectAll();
        _end.Insert(end);
        Recorded(startDepth, endDepth);
    }

    /// <summary>An editing key for the part with the caret. Returns whether it was one.</summary>
    private bool Edit(KeyEvent key)
    {
        int startDepth = _start.UndoDepth;
        int endDepth = _end.UndoDepth;
        if (!Active.Handle(key))
        {
            return false;
        }

        Recorded(startDepth, endDepth);
        Validate();
        return true;
    }

    /// <summary>Note the parts that started an undo step since their depths were <paramref name="startDepth"/> and <paramref name="endDepth"/>.</summary>
    private void Recorded(int startDepth, int endDepth)
    {
        bool start = _start.UndoDepth > startDepth;
        bool end = _end.UndoDepth > endDepth;
        if (!start && !end)
        {
            return;   // nothing, or more typing in the same step
        }

        _stepCount = _stepsApplied;   // a new edit drops what could be redone
        if (_stepCount == MaxSteps)
        {
            int drop = MaxSteps / 4;   // the oldest quarter: the parts can still undo them, one part at a time
            _steps.AsSpan(drop).CopyTo(_steps);
            _stepCount -= drop;
        }

        _steps[_stepCount++] = start && end ? BothSteps : start ? StartStep : EndStep;
        _stepsApplied = _stepCount;
    }

    private void Undo()
    {
        if (_stepsApplied == 0)
        {
            Active.Undo();
        }
        else
        {
            byte step = _steps[--_stepsApplied];
            if (step != EndStep)
            {
                _start.Undo();
            }

            if (step != StartStep)
            {
                _end.Undo();
            }

            Part = step == StartStep ? DateRangePart.Start : DateRangePart.End;
        }

        Validate();
    }

    private void Redo()
    {
        // Only the field's own steps: a new edit dropped them, and a part's own redo history may be older than that edit.
        if (_stepsApplied == _stepCount)
        {
            return;
        }

        byte step = _steps[_stepsApplied++];
        if (step != EndStep)
        {
            _start.Redo();
        }

        if (step != StartStep)
        {
            _end.Redo();
        }

        Part = step == StartStep ? DateRangePart.Start : DateRangePart.End;
        Validate();
    }

    /// <summary>Ctrl+Z, Ctrl+/ or Ctrl+_ (undo), Ctrl+Y or Ctrl+Shift+Z (redo), as in <see cref="TextInputState"/>.</summary>
    private static bool IsUndo(KeyEvent key, out bool redo)
    {
        Modifiers mods = key.Modifiers;
        int c = key.Rune.Value;
        redo = (mods == Modifiers.Ctrl && c == 'y') || (mods == (Modifiers.Ctrl | Modifiers.Shift) && c is 'z' or 'Z');
        return redo || (mods == Modifiers.Ctrl && c is 'z' or '/' or '_');
    }

    private void ToStart()
    {
        Part = DateRangePart.Start;
        _start.MoveCaret(_start.Length);
    }

    /// <summary>Into the end part: at its start, or with its text selected so typing replaces it.</summary>
    private void ToEnd(bool selectAll)
    {
        Part = DateRangePart.End;
        if (selectAll)
        {
            _end.SelectAll();
        }
        else
        {
            _end.MoveCaret(0);
        }
    }

    /// <summary>The start part moves on once the caret ends a whole date as long as the pattern's longest.</summary>
    private void MoveOnWhenFull()
    {
        if (Part == DateRangePart.Start && _start.Caret == _start.Length && _start.Length >= FullLength && Parses(Slice(_start)))
        {
            ToEnd(selectAll: true);
        }
    }

    private void Validate()
    {
        ReadOnlySpan<char> startText = Slice(_start);
        ReadOnlySpan<char> endText = Slice(_end);
        if (startText.IsEmpty && endText.IsEmpty)
        {
            IsValid = StartValid = EndValid = true;
            _value = null;
            return;
        }

        bool startParses = TryParse(startText, out DateOnly start);
        bool endParses = TryParse(endText, out DateOnly end);
        if (startParses && endParses)
        {
            IsValid = StartValid = EndValid = start <= end && Fits(start, end);
            if (IsValid)
            {
                _value = new DateRange(start, end);
            }

            return;
        }

        // A part on its own: the other one is missing or isn't a date.
        StartValid = startParses && InLimits(start);
        EndValid = endParses && InLimits(end);
        IsValid = false;
    }

    /// <summary>Within the limits, and no more than <see cref="MaxDays"/> days (<paramref name="start"/> not after <paramref name="end"/>).</summary>
    private bool Fits(DateOnly start, DateOnly end) =>
        start <= end && start >= MinDate && end <= MaxDate && (MaxDays == 0 || end.DayNumber - start.DayNumber + 1 <= MaxDays);

    private bool InLimits(DateOnly day) => day >= MinDate && day <= MaxDate;

    private bool TryParse(ReadOnlySpan<char> text, out DateOnly day)
    {
        day = default;
        return !text.IsEmpty && DateOnly.TryParseExact(text, Pattern, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    private bool Parses(ReadOnlySpan<char> text) => TryParse(text, out _);

    private static ReadOnlySpan<char> Slice(TextInputState input) => input.Slice(0, input.Length);

    /// <summary>
    /// A pasted range: two dates in the pattern with a separator between them (the one drawn, without its spaces, or a
    /// dash). Only a split that leaves a whole date on both sides counts, so a dash that is in the pattern can't be
    /// taken for the separator.
    /// </summary>
    private bool SplitRange(ReadOnlySpan<char> text, out ReadOnlySpan<char> start, out ReadOnlySpan<char> end)
    {
        ReadOnlySpan<char> drawn = _separator.AsSpan().Trim();
        if (!drawn.IsEmpty && SplitAt(text, drawn, out start, out end))
        {
            return true;
        }

        foreach (string separator in Separators)
        {
            if (SplitAt(text, separator, out start, out end))
            {
                return true;
            }
        }

        start = end = default;
        return false;
    }

    private bool SplitAt(ReadOnlySpan<char> text, ReadOnlySpan<char> separator, out ReadOnlySpan<char> start, out ReadOnlySpan<char> end)
    {
        for (int from = 0; from < text.Length;)
        {
            int at = text[from..].IndexOf(separator);
            if (at < 0)
            {
                break;
            }

            at += from;
            start = text[..at].Trim();
            end = text[(at + separator.Length)..].Trim();
            if (start.Length <= MaxLength && end.Length <= MaxLength && Parses(start) && Parses(end))
            {
                return true;
            }

            from = at + 1;
        }

        start = end = default;
        return false;
    }

    /// <summary>Whether <paramref name="text"/> fits in place of the part's selection and every character could be in a date.</summary>
    private bool Accepts(TextInputState input, ReadOnlySpan<char> text)
    {
        int length = input.Length - (input.SelectionEnd - input.SelectionStart) + text.Length;
        if (text.IsEmpty || length > MaxLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            bool ok = char.IsAsciiDigit(c) || (_names && char.IsLetter(c)) || (!char.IsAsciiLetter(c) && Pattern.Contains(c));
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

    /// <summary>The longest date <paramref name="pattern"/> writes: every day of a year covers each month, weekday and two-digit day.</summary>
    private static int LongestLength(string pattern)
    {
        Span<char> text = stackalloc char[MaxLength];
        int longest = 0;
        for (var day = new DateOnly(2026, 1, 1); day.Year == 2026; day = day.AddDays(1))
        {
            longest = Math.Max(longest, day.TryFormat(text, out int written, pattern, CultureInfo.InvariantCulture) ? written : MaxLength);
        }

        return longest;
    }
}

/// <summary>
/// A date range field: the start, a separator, the end, and a ▾ at the end that opens a <see cref="Widgets.Calendar"/>
/// popup of two months side by side (one when the screen is narrow) to pick the range in. <see cref="Render"/> draws
/// the field; after drawing everything else, call <see cref="RenderPopup"/> so the open calendar sits on top (below
/// the field, or above it when there's no room).
/// <code>
/// var period = new DateRangeInputState(null, maxDays: 366);            // state, kept across frames
/// var input = new DateRangeInput { Focused = focus.Is(3), Calendar = new Calendar { Today = today } };
/// input.Render(area, frame, ref period);   // … the rest of the form …   input.RenderPopup(area, frame, ref period);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; period.HandleMouse(ev.Mouse)) return;   // ▾, days, ‹ ›, outside closes
/// if (focus.Is(3) &amp;&amp; period.Handle(ev.Key)) return;                         // typing, Alt+↓ or Enter opens
/// period.Commit();                                                          // when focus leaves
/// </code>
/// </summary>
public readonly ref struct DateRangeInput : IStatefulWidget<DateRangeInputState>
{
    public DateRangeInput()
    {
    }

    /// <summary>Text style; the row is erased with it.</summary>
    public Style Style { get; init; }

    /// <summary>Layered over <see cref="Style"/> when focused.</summary>
    public Style FocusedStyle { get; init; }

    /// <summary>Layered over a part while it isn't valid: on its own, or both parts when the range as a whole isn't.</summary>
    public Style InvalidStyle { get; init; }

    /// <summary>Layered over selected text; reverse video by default.</summary>
    public Style SelectionStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Shown in each part while it is empty, e.g. the pattern: "yyyy-mm-dd".</summary>
    public ReadOnlySpan<char> Placeholder { get; init; }

    public Style PlaceholderStyle { get; init; }

    /// <summary>The ▾ (▴ while open), layered over the field's style.</summary>
    public Style ButtonStyle { get; init; }

    /// <summary>Drawn between the parts, in the field's style; it is never typed. A pasted range may use it too.</summary>
    public ReadOnlySpan<char> Separator { get; init; } = " – ";

    /// <summary>Shows the terminal cursor at the caret, and the selection.</summary>
    public bool Focused { get; init; }

    /// <summary>
    /// The popup's calendar: <see cref="Widgets.Calendar.Today"/>, the first day of the week, names and styles,
    /// <see cref="Widgets.Calendar.RangeStyle"/> included. Its <see cref="Widgets.Calendar.MinDate"/>,
    /// <see cref="Widgets.Calendar.MaxDate"/> and <see cref="Widgets.Calendar.Range"/> come from the state.
    /// </summary>
    public Calendar Calendar { get; init; } = new();

    /// <summary>The box around the open calendar: border, fill and shadow.</summary>
    public Popup Popup { get; init; } = new();

    public void Render(Rect area, CellBuffer buffer, ref DateRangeInputState state)
    {
        area = area.Intersect(buffer.Area);
        var row = new Rect(area.X, area.Y, area.Width, Math.Min(area.Height, 1));
        var button = row.Width >= 2 ? new Rect(row.Right - 1, row.Y, 1, row.Height) : default;
        int textRight = row.X + Math.Max(0, row.Width - 1);   // the gap before ▾ is the end part's
        int separatorX = Math.Min(row.X + state.FullLength, textRight);
        int separatorWidth = TextWidth.Of(Separator);
        int endX = Math.Min(separatorX + separatorWidth, textRight);
        state.Rendered(row, button, separatorX + (separatorWidth + 1) / 2, Calendar.Today, Separator);
        if (row.IsEmpty)
        {
            return;
        }

        Style style = Focused ? Style.Patch(FocusedStyle) : Style;
        buffer.Erase(row, style);
        bool editing = Focused && !state.IsOpen;

        // The start part's caret after a whole date sits on the separator's first column.
        TextInputState start = state.StartInput;
        RenderPart(buffer, new Rect(row.X, row.Y, Math.Min(separatorX + 1, textRight) - row.X, 1), ref start, style, state.StartValid,
            editing && state.Part == DateRangePart.Start);
        buffer.SetString(separatorX, row.Y, Separator, style, textRight - separatorX);
        TextInputState end = state.EndInput;
        RenderPart(buffer, new Rect(endX, row.Y, textRight - endX, 1), ref end, style, state.EndValid,
            editing && state.Part == DateRangePart.End);

        if (!button.IsEmpty)
        {
            buffer.SetString(button.X, button.Y, state.IsOpen ? "▴" : "▾", style.Patch(ButtonStyle), 1);
        }
    }

    private void RenderPart(CellBuffer buffer, Rect area, ref TextInputState input, Style style, bool valid, bool focused)
    {
        if (!valid)
        {
            style = style.Patch(InvalidStyle);
        }

        buffer.Render(new TextInput
        {
            Focused = focused,
            Style = style,
            SelectionStyle = SelectionStyle,
            Placeholder = Placeholder,
            PlaceholderStyle = style.Patch(PlaceholderStyle),
        }, area, ref input);
    }

    /// <summary>
    /// Draw the open calendar under <paramref name="anchor"/> (above it if there is no room): two months side by side,
    /// or one when the screen is too narrow for two. The range shown is the one being picked, or the current one.
    /// </summary>
    public void RenderPopup(Rect anchor, CellBuffer buffer, ref DateRangeInputState state)
    {
        if (!state.IsOpen)
        {
            return;
        }

        // Placed by the box alone, so it lines up with the anchor; the shadow hangs off it (clipped).
        int shadowWidth = Popup.Shadow ? 2 : 0;
        int shadowHeight = Popup.Shadow ? 1 : 0;
        Size outer = Popup.Outer(Calendar.SizeFor(2).Width, Calendar.Size.Height);
        if (outer.Width - shadowWidth > buffer.Area.Width)
        {
            outer = Popup.Outer(Calendar.Size.Width, Calendar.Size.Height);
        }

        Rect box = buffer.Area.PlaceNear(anchor, new Size(outer.Width - shadowWidth, outer.Height - shadowHeight));
        var area = new Rect(box.X, box.Y, box.Width + shadowWidth, box.Height + shadowHeight);
        state.RenderedPopup(box);
        buffer.Render(Popup, area);
        buffer.Render(Calendar with { MinDate = state.MinDate, MaxDate = state.MaxDate, Range = state.ShownRange },
            Popup.Inner(area), ref state.CalendarRef);
    }
}
