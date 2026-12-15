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
    private int _extraMonths;   // Months - 1, so the default state shows one

    // The last render, for keys and the mouse.
    private DateOnly _min;
    private DateOnly _max;
    private DayOfWeek _firstDay;
    private bool _narrow;       // drawn with one month for want of room

    public CalendarState(DateOnly selected) => Selected = selected;

    /// <summary>
    /// The selected day. Setting it shows its month: when that month isn't on screen, the months scroll so it's the
    /// last one shown (or the first, going back).
    /// </summary>
    public DateOnly Selected
    {
        readonly get => _selected;
        set
        {
            _selected = value;
            DateOnly month = FirstOfMonth(value);
            if (month < _month)
            {
                _month = month;
            }
            else if (month > LastShown)
            {
                _month = AddMonths(month, 1 - Shown);
            }
        }
    }

    /// <summary>The month on screen, the first of them with two (the day is ignored: it's kept as the 1st).</summary>
    public DateOnly Month
    {
        readonly get => _month;
        set => _month = FirstOfMonth(value);
    }

    /// <summary>
    /// How many months are drawn side by side: 1 (the default) or 2. Moving the selection past the last one shown
    /// scrolls by a month, and before the first scrolls back. The calendar draws one when its area is too narrow.
    /// </summary>
    public int Months
    {
        readonly get => _extraMonths + 1;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, 2);
            _extraMonths = value - 1;
        }
    }

    /// <summary>The months on screen: <see cref="Months"/>, or one when the last render had no room for two.</summary>
    internal readonly int Shown => _narrow ? 1 : _extraMonths + 1;

    private readonly DateOnly LastShown => AddMonths(_month, Shown - 1);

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
            else if (ev.X == Area.X + Calendar.SizeFor(Shown).Width - 1)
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

    /// <summary>
    /// The day drawn at a cell on the last render (the column after a day's digits counts too), or null: the
    /// header, the weekdays, the gap between two months, or a cell left blank.
    /// </summary>
    public readonly DateOnly? DayAt(int x, int y)
    {
        int row = y - Area.Y - 2;
        int column = x - Area.X;
        int width = Calendar.Size.Width;
        if (!Area.Contains(x, y) || row < 0 || row >= 6 || column < 0 || column >= Calendar.SizeFor(Shown).Width)
        {
            return null;
        }

        DateOnly month = _month;
        if (column >= width)
        {
            column -= width + Calendar.MonthGap;
            month = AddMonths(_month, 1);
            if (column < 0 || month == _month)
            {
                return null;   // the gap, or no month after December 9999
            }
        }

        int index = row * 7 + Math.Min(column / 3, 6);
        int number = GridStart(month, _firstDay).DayNumber + index;
        if (number > DateOnly.MaxValue.DayNumber)
        {
            return null;
        }

        var day = DateOnly.FromDayNumber(number);
        return IsHidden(day, month, _month, LastShown) ? null : day;
    }

    /// <summary>
    /// A day of the months around <paramref name="month"/> that another month on screen shows: with two months,
    /// the first one's last days and the second one's first days are drawn only once, in their own month.
    /// </summary>
    internal static bool IsHidden(DateOnly day, DateOnly month, DateOnly first, DateOnly last)
    {
        DateOnly own = FirstOfMonth(day);
        return own != month && own >= first && own <= last;
    }

    /// <summary>Moves the selection without scrolling the months (a drag over the days on screen).</summary>
    internal void Point(DateOnly day) => _selected = day;

    /// <summary>The limits keys keep to before the first render (a popup that has just opened).</summary>
    internal void Limit(DateOnly min, DateOnly max)
    {
        _min = min;
        _max = max;
    }

    internal void Rendered(Rect area, DateOnly min, DateOnly max, DayOfWeek firstDay, int months)
    {
        Area = area;
        _min = min;
        _max = max;
        _firstDay = firstDay;
        _narrow = months < Months;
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
/// the weekdays, then six weeks with the days of the months around it in <see cref="OutsideStyle"/>. With
/// <see cref="CalendarState.Months"/> = 2 and room for <see cref="SizeFor"/>(2), two months side by side, ‹ over the
/// first and › over the second. A <see cref="Range"/> is shaded with <see cref="RangeStyle"/>.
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
    /// <summary>Blank columns between two months.</summary>
    internal const int MonthGap = 2;

    public Calendar()
    {
    }

    /// <summary>The cells a calendar takes: 7 days of 2 columns with 1 between, and a header, the weekdays and 6 weeks.</summary>
    public static Size Size => new(20, 8);

    /// <summary>The cells <paramref name="months"/> (1 or 2) months take side by side: 20 × 8, or 42 × 8 with two blank columns between.</summary>
    public static Size SizeFor(int months)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(months, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(months, 2);
        return new Size(months * Size.Width + (months - 1) * MonthGap, Size.Height);
    }

    public DayOfWeek FirstDayOfWeek { get; init; } = DayOfWeek.Monday;

    /// <summary>Marked with <see cref="TodayStyle"/>; default marks no day.</summary>
    public DateOnly Today { get; init; }

    /// <summary>The first day that can be picked; days before it use <see cref="DisabledStyle"/>. Default: no limit.</summary>
    public DateOnly MinDate { get; init; }

    /// <summary>The last day that can be picked; days after it use <see cref="DisabledStyle"/>. Default: no limit.</summary>
    public DateOnly MaxDate { get; init; }

    /// <summary>
    /// Days shaded with <see cref="RangeStyle"/>, its first and last in <see cref="SelectedStyle"/>; null for none. The
    /// calendar keeps no range of its own: pass it each frame (e.g. a report's period in a sidebar).
    /// </summary>
    public DateRange? Range { get; init; }

    /// <summary>Month and day names (the shortest ones for the weekdays).</summary>
    public DateTimeFormatInfo Format { get; init; } = DateTimeFormatInfo.InvariantInfo;

    /// <summary>The days of the month.</summary>
    public Style Style { get; init; }

    /// <summary>The month and year, and the arrows.</summary>
    public Style HeaderStyle { get; init; }

    public Style WeekdayStyle { get; init; }

    /// <summary>Layered over the selected day, and over the ends of <see cref="Range"/>.</summary>
    public Style SelectedStyle { get; init; } = new(Color.Default, Color.Default, Attr.Reverse);

    /// <summary>Layered over the days of <see cref="Range"/> and the gaps between them; bold by default.</summary>
    public Style RangeStyle { get; init; } = new(Color.Default, Color.Default, Attr.Bold);

    /// <summary>Layered over today.</summary>
    public Style TodayStyle { get; init; } = new(Color.Default, Color.Default, Attr.Underline);

    /// <summary>Days of the months before and after.</summary>
    public Style OutsideStyle { get; init; } = new(Color.Default, Color.Default, Attr.Dim);

    /// <summary>Days outside <see cref="MinDate"/>..<see cref="MaxDate"/>, layered over their style.</summary>
    public Style DisabledStyle { get; init; } = new(Color.Default, Color.Default, Attr.Dim | Attr.Strike);

    public void Render(Rect area, CellBuffer buffer, ref CalendarState state)
    {
        Rect two = Clip(area, buffer, SizeFor(2));
        int months = state.Months == 2 && two.Width == SizeFor(2).Width ? 2 : 1;
        Rect box = months == 2 ? two : Clip(area, buffer, Size);
        DateOnly max = MaxDate == default ? DateOnly.MaxValue : MaxDate;
        state.Rendered(box, MinDate, max, FirstDayOfWeek, months);
        if (box.IsEmpty)
        {
            return;
        }

        buffer.Erase(box, Style);
        DateOnly first = state.Month;
        DateOnly last = months == 2 ? CalendarState.AddMonths(first, 1) : first;
        RenderMonth(buffer, box, first, state.Selected, first, last, max, back: true, forward: months == 1);
        if (last != first)   // no month after December 9999
        {
            var right = new Rect(box.X + Size.Width + MonthGap, box.Y, Size.Width, box.Height);
            RenderMonth(buffer, right, last, state.Selected, first, last, max, back: false, forward: true);
        }
    }

    private static Rect Clip(Rect area, CellBuffer buffer, Size size) =>
        new Rect(area.X, area.Y, size.Width, size.Height).Intersect(area).Intersect(buffer.Area);

    /// <summary>One month's header, weekdays and weeks in <paramref name="box"/>, with the months shown <paramref name="first"/>..<paramref name="last"/>.</summary>
    private void RenderMonth(CellBuffer buffer, Rect box, DateOnly month, DateOnly selected, DateOnly first, DateOnly last, DateOnly max, bool back, bool forward)
    {
        RenderHeader(buffer, box, month, back, forward);

        // Weekday names, starting on the first day of the week.
        for (int i = 0; i < 7 && box.Height > 1; i++)
        {
            var day = (DayOfWeek)(((int)FirstDayOfWeek + i) % 7);
            int x = box.X + i * 3;
            buffer.SetString(x, box.Y + 1, Format.GetShortestDayName(day), Style.Patch(WeekdayStyle), Math.Min(2, box.Right - x));
        }

        int start = CalendarState.GridStart(month, FirstDayOfWeek).DayNumber;
        DateRange range = Range.GetValueOrDefault();
        bool ranged = Range.HasValue;
        for (int i = 0; i < 42; i++)
        {
            int y = box.Y + 2 + i / 7;
            int x = box.X + i % 7 * 3;
            if (y >= box.Bottom || start + i > DateOnly.MaxValue.DayNumber)
            {
                break;
            }

            var day = DateOnly.FromDayNumber(start + i);
            if (CalendarState.IsHidden(day, month, first, last))
            {
                continue;   // drawn in its own month
            }

            Style style = day.Month == month.Month && day.Year == month.Year ? Style : Style.Patch(OutsideStyle);
            if (day < MinDate || day > max)
            {
                style = style.Patch(DisabledStyle);
            }

            if (ranged && range.Contains(day))
            {
                style = style.Patch(RangeStyle);
                if (day != range.End && i % 7 != 6 && x + 2 < box.Right
                    && !CalendarState.IsHidden(day.AddDays(1), month, first, last))
                {
                    buffer.SetString(x + 2, y, " ", Style.Patch(RangeStyle), 1);   // the band runs on to the next day
                }
            }

            if (day == Today && Today != default)
            {
                style = style.Patch(TodayStyle);
            }

            if (day == selected || (ranged && (day == range.Start || day == range.End)))
            {
                style = style.Patch(SelectedStyle);
            }

            buffer.SetString(x, y, Days[day.Day], style, box.Right - x);   // " 4": the selection covers both columns
        }
    }

    /// <summary>"‹   December 2026  ›": the month and year centered between the arrows (each one drawn if asked for).</summary>
    private void RenderHeader(CellBuffer buffer, Rect box, DateOnly month, bool back, bool forward)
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
        if (back)
        {
            buffer.SetString(box.X, box.Y, "‹", style, box.Width);
        }

        buffer.SetString(x, box.Y, title[..length], style, Math.Min(titleWidth, box.Right - x));
        if (forward && box.Width == width)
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
