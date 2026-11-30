using System.Globalization;

namespace Tuinet.Widgets;

/// <summary>
/// The selected day of a <see cref="Calendar"/> and the month on screen. Owned by the app. The month follows the
/// selection when it changes, and can also be paged on its own (the header's arrows, the wheel).
/// </summary>
public struct CalendarState
{
    private DateOnly _selected;
    private DateOnly _month;

    // The last render, for keys and the mouse.
    private DateOnly _min;
    private DateOnly _max;
    private DayOfWeek _firstDay;

    public CalendarState(DateOnly selected) => Selected = selected;

    /// <summary>The selected day. Setting it shows its month.</summary>
    public DateOnly Selected
    {
        readonly get => _selected;
        set
        {
            _selected = value;
            _month = FirstOfMonth(value);
        }
    }

    /// <summary>The month on screen (the day is ignored: it's kept as the 1st).</summary>
    public DateOnly Month
    {
        readonly get => _month;
        set => _month = FirstOfMonth(value);
    }

    /// <summary>Where the calendar was last drawn (its header, weekdays and weeks), for mouse hit-testing.</summary>
    public Rect Area { get; private set; }

    /// <summary>
    /// ←/→ move a day, ↑/↓ a week, PageUp/PageDown a month, Shift+PageUp/PageDown a year, Home/End to the month's first and
    /// last day; a month or year away keeps the day where it can (Jan 31 + 1 month is Feb 28 or 29). The selection stays
    /// within the last render's <see cref="Calendar.MinDate"/> and <see cref="Calendar.MaxDate"/>. Returns whether the key
    /// was used.
    /// </summary>
    public bool Handle(KeyEvent key)
    {
        DateOnly target;
        if (key.Is(KeyCode.Left)) target = AddDays(_selected, -1);
        else if (key.Is(KeyCode.Right)) target = AddDays(_selected, 1);
        else if (key.Is(KeyCode.Up)) target = AddDays(_selected, -7);
        else if (key.Is(KeyCode.Down)) target = AddDays(_selected, 7);
        else if (key.Is(KeyCode.PageUp)) target = AddMonths(_selected, -1);
        else if (key.Is(KeyCode.PageDown)) target = AddMonths(_selected, 1);
        else if (key.Is(KeyCode.PageUp, Modifiers.Shift)) target = AddMonths(_selected, -12);
        else if (key.Is(KeyCode.PageDown, Modifiers.Shift)) target = AddMonths(_selected, 12);
        else if (key.Is(KeyCode.Home)) target = FirstOfMonth(_selected);
        else if (key.Is(KeyCode.End)) target = FirstOfMonth(_selected).AddDays(DaysIn(_selected) - 1);
        else return false;

        Selected = Clamp(target);
        return true;
    }

    /// <summary>
    /// A click on a day selects it (a day of the month before or after shows that month; a day outside
    /// <see cref="Calendar.MinDate"/>..<see cref="Calendar.MaxDate"/> is refused), a click on ‹ or › in the header shows
    /// the month before or after without changing the selection, and the wheel does the same. Returns whether the
    /// event was used: any press or wheel over the calendar is.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (!ev.IsIn(Area))
        {
            return false;
        }

        if (ev.Kind is MouseKind.ScrollUp or MouseKind.ScrollDown)
        {
            Month = AddMonths(_month, ev.WheelDelta);
            return true;
        }

        if (!ev.IsClick)
        {
            return ev.Kind == MouseKind.Down;
        }

        if (ev.Y == Area.Y)
        {
            if (ev.X == Area.X)
            {
                Month = AddMonths(_month, -1);
            }
            else if (ev.X == Area.X + Calendar.Size.Width - 1)
            {
                Month = AddMonths(_month, 1);
            }

            return true;
        }

        if (DayAt(ev.X, ev.Y) is DateOnly day && day >= _min && day <= _max)
        {
            Selected = day;
        }

        return true;
    }

    /// <summary>The day drawn at a cell on the last render (the column after a day's digits counts too), or null.</summary>
    public readonly DateOnly? DayAt(int x, int y)
    {
        int row = y - Area.Y - 2;
        int column = x - Area.X;
        if (!Area.Contains(x, y) || row < 0 || row >= 6 || column < 0 || column >= Calendar.Size.Width)
        {
            return null;
        }

        int index = row * 7 + Math.Min(column / 3, 6);
        int day = GridStart(_month, _firstDay).DayNumber + index;
        return day <= DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber(day) : null;
    }

    /// <summary>The limits keys keep to before the first render (a popup that has just opened).</summary>
    internal void Limit(DateOnly min, DateOnly max)
    {
        _min = min;
        _max = max;
    }

    internal void Rendered(Rect area, DateOnly min, DateOnly max, DayOfWeek firstDay)
    {
        Area = area;
        _min = min;
        _max = max;
        _firstDay = firstDay;
    }

    private readonly DateOnly Clamp(DateOnly day)
    {
        DateOnly max = _max == default ? DateOnly.MaxValue : _max;
        return day < _min ? _min : day > max ? max : day;
    }

    internal static DateOnly FirstOfMonth(DateOnly day) => new(day.Year, day.Month, 1);

    internal static int DaysIn(DateOnly day) => DateTime.DaysInMonth(day.Year, day.Month);

    /// <summary>The first day drawn: the week of the month's 1st, starting on <paramref name="firstDay"/>.</summary>
    internal static DateOnly GridStart(DateOnly month, DayOfWeek firstDay)
    {
        int offset = ((int)month.DayOfWeek - (int)firstDay + 7) % 7;
        return DateOnly.FromDayNumber(Math.Max(0, month.DayNumber - offset));
    }

    internal static DateOnly AddDays(DateOnly day, int days) =>
        DateOnly.FromDayNumber(Math.Clamp(day.DayNumber + days, DateOnly.MinValue.DayNumber, DateOnly.MaxValue.DayNumber));

    /// <summary>Months away, keeping the day where the month has it (the last day otherwise), within years 1–9999.</summary>
    internal static DateOnly AddMonths(DateOnly day, int months)
    {
        int index = Math.Clamp(day.Year * 12 + day.Month - 1 + months, 12, 9999 * 12 + 11);
        int year = index / 12;
        int month = index % 12 + 1;
        return new DateOnly(year, month, Math.Min(day.Day, DateTime.DaysInMonth(year, month)));
    }
}

/// <summary>
/// A month as a grid, <see cref="Size"/> (20 × 8) at the top left of its area: the month and year between ‹ and ›,
/// the weekdays, then six weeks with the days of the months around it in <see cref="OutsideStyle"/>.
/// <code>
/// var due = new CalendarState(new DateOnly(2026, 12, 4));            // state, kept across frames
/// frame.Render(new Calendar { Today = today, SelectedStyle = accent }, area, ref due);
/// if (ev.Kind == EventKind.Mouse &amp;&amp; due.HandleMouse(ev.Mouse)) return;   // click a day, ‹ ›, wheel
/// if (focused &amp;&amp; due.Handle(ev.Key)) return;                               // arrows, PageUp/PageDown, Home/End
/// </code>
/// The library never reads the clock: pass <see cref="Today"/> to mark it. Names come from <see cref="Format"/>
/// without allocating, so a frame costs nothing on the heap.
/// </summary>
public readonly ref struct Calendar : IStatefulWidget<CalendarState>
{
    public Calendar()
    {
    }

    /// <summary>The cells a calendar takes: 7 days of 2 columns with 1 between, and a header, the weekdays and 6 weeks.</summary>
    public static Size Size => new(20, 8);

    public DayOfWeek FirstDayOfWeek { get; init; } = DayOfWeek.Monday;

    /// <summary>Marked with <see cref="TodayStyle"/>; default marks no day.</summary>
    public DateOnly Today { get; init; }

    /// <summary>The first day that can be picked; days before it use <see cref="DisabledStyle"/>. Default: no limit.</summary>
    public DateOnly MinDate { get; init; }

    /// <summary>The last day that can be picked; days after it use <see cref="DisabledStyle"/>. Default: no limit.</summary>
    public DateOnly MaxDate { get; init; }

    /// <summary>Month and day names (the shortest ones for the weekdays).</summary>
    public DateTimeFormatInfo Format { get; init; } = DateTimeFormatInfo.InvariantInfo;

    /// <summary>The days of the month.</summary>
    public Style Style { get; init; }

    /// <summary>The month and year, and the arrows.</summary>
    public Style HeaderStyle { get; init; }

    public Style WeekdayStyle { get; init; }

    /// <summary>Layered over the selected day.</summary>
    public Style SelectedStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Layered over today.</summary>
    public Style TodayStyle { get; init; } = new(Color.Default, Color.Default, Attr.Underline);

    /// <summary>Days of the months before and after.</summary>
    public Style OutsideStyle { get; init; } = new(Color.Default, Color.Default, Attr.Dim);

    /// <summary>Days outside <see cref="MinDate"/>..<see cref="MaxDate"/>, layered over their style.</summary>
    public Style DisabledStyle { get; init; } = new(Color.Default, Color.Default, Attr.Dim | Attr.Strike);

    public void Render(Rect area, CellBuffer buffer, ref CalendarState state)
    {
        Size size = Size;
        Rect box = new Rect(area.X, area.Y, size.Width, size.Height).Intersect(area).Intersect(buffer.Area);
        DateOnly max = MaxDate == default ? DateOnly.MaxValue : MaxDate;
        state.Rendered(box, MinDate, max, FirstDayOfWeek);
        if (box.IsEmpty)
        {
            return;
        }

        buffer.Erase(box, Style);
        RenderHeader(buffer, box, state.Month);

        // Weekday names, starting on the first day of the week.
        for (int i = 0; i < 7 && box.Height > 1; i++)
        {
            var day = (DayOfWeek)(((int)FirstDayOfWeek + i) % 7);
            int x = box.X + i * 3;
            buffer.SetString(x, box.Y + 1, Format.GetShortestDayName(day), Style.Patch(WeekdayStyle), Math.Min(2, box.Right - x));
        }

        DateOnly month = state.Month;
        int first = CalendarState.GridStart(month, FirstDayOfWeek).DayNumber;
        for (int i = 0; i < 42; i++)
        {
            int y = box.Y + 2 + i / 7;
            int x = box.X + i % 7 * 3;
            if (y >= box.Bottom || first + i > DateOnly.MaxValue.DayNumber)
            {
                break;
            }

            var day = DateOnly.FromDayNumber(first + i);
            Style style = day.Month == month.Month && day.Year == month.Year ? Style : Style.Patch(OutsideStyle);
            if (day < MinDate || day > max)
            {
                style = style.Patch(DisabledStyle);
            }

            if (day == Today && Today != default)
            {
                style = style.Patch(TodayStyle);
            }

            if (day == state.Selected)
            {
                style = style.Patch(SelectedStyle);
            }

            buffer.SetString(x, y, Days[day.Day], style, box.Right - x);   // " 4": the selection covers both columns
        }
    }

    /// <summary>"‹   December 2026  ›": the month and year centered between the arrows.</summary>
    private void RenderHeader(CellBuffer buffer, Rect box, DateOnly month)
    {
        Style style = Style.Patch(HeaderStyle);
        Span<char> title = stackalloc char[48];
        string name = Format.GetMonthName(month.Month);
        int length = Math.Min(name.Length, title.Length - 5);
        name.AsSpan(0, length).CopyTo(title);
        title[length++] = ' ';
        month.Year.TryFormat(title[length..], out int written, default, CultureInfo.InvariantCulture);
        length += written;

        int width = Size.Width;
        int titleWidth = Math.Min(TextWidth.Of(title[..length]), width - 4);
        int x = box.X + (width - titleWidth) / 2;
        buffer.SetString(box.X, box.Y, "‹", style, box.Width);
        buffer.SetString(x, box.Y, title[..length], style, Math.Min(titleWidth, box.Right - x));
        if (box.Width == width)
        {
            buffer.SetString(box.Right - 1, box.Y, "›", style, 1);
        }
    }

    private static readonly string[] Days =
    [
        "", " 1", " 2", " 3", " 4", " 5", " 6", " 7", " 8", " 9", "10", "11", "12", "13", "14", "15", "16",
        "17", "18", "19", "20", "21", "22", "23", "24", "25", "26", "27", "28", "29", "30", "31",
    ];
}
