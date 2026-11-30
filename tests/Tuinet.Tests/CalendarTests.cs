using System.Globalization;
using Tuinet.Widgets;
using Calendar = Tuinet.Widgets.Calendar;

namespace Tuinet.Tests;

public class CalendarTests
{
    private static readonly Style Selected = new(Color.Black, Color.Blue);
    private static readonly Style Today = new(Color.Yellow, Color.Default);
    private static readonly Style Outside = new(Color.BrightBlack, Color.Default);
    private static readonly Style Disabled = new(Color.Default, Color.Default, Attr.Strike);

    private static MouseEvent Click(int x, int y) => new(MouseKind.Down, MouseButton.Left, x, y, Modifiers.None);

    private static string[] Draw(Calendar calendar, ref CalendarState state)
    {
        var buffer = new CellBuffer(20, 8);
        buffer.Render(calendar, buffer.Area, ref state);
        return [.. Enumerable.Range(0, 8).Select(buffer.RowText)];
    }

    private static string[] Draw(DateOnly selected, DayOfWeek firstDay = DayOfWeek.Monday)
    {
        var state = new CalendarState(selected);
        return Draw(new Calendar { FirstDayOfWeek = firstDay }, ref state);
    }

    [Fact]
    public void A_month_is_a_header_the_weekdays_and_six_weeks()
    {
        Assert.Equal(
        [
            "‹  December 2026   ›",
            "Mo Tu We Th Fr Sa Su",
            "30  1  2  3  4  5  6",
            " 7  8  9 10 11 12 13",
            "14 15 16 17 18 19 20",
            "21 22 23 24 25 26 27",
            "28 29 30 31  1  2  3",
            " 4  5  6  7  8  9 10",
        ], Draw(new DateOnly(2026, 12, 4)));
        Assert.Equal(new Size(20, 8), Calendar.Size);
    }

    [Fact]
    public void Weeks_can_start_on_sunday()
    {
        Assert.Equal(
        [
            "‹  December 2026   ›",
            "Su Mo Tu We Th Fr Sa",
            "29 30  1  2  3  4  5",
            " 6  7  8  9 10 11 12",
            "13 14 15 16 17 18 19",
            "20 21 22 23 24 25 26",
            "27 28 29 30 31  1  2",
            " 3  4  5  6  7  8  9",
        ], Draw(new DateOnly(2026, 12, 4), DayOfWeek.Sunday));
    }

    [Fact]
    public void Leap_february_and_a_month_that_needs_six_weeks()
    {
        string[] february = Draw(new DateOnly(2028, 2, 10));
        Assert.Equal("‹  February 2028   ›", february[0]);
        Assert.Equal("28 29  1  2  3  4  5", february[6]);   // 2028 is a leap year
        string[] plain = Draw(new DateOnly(2027, 2, 10));   // starts on a Monday: four full weeks, then March
        Assert.Equal("22 23 24 25 26 27 28", plain[5]);
        Assert.Equal(" 1  2  3  4  5  6  7", plain[6]);

        string[] august = Draw(new DateOnly(2026, 8, 1));
        Assert.Equal("‹   August 2026    ›", august[0]);
        Assert.Equal("27 28 29 30 31  1  2", august[2]);
        Assert.Equal("31  1  2  3  4  5  6", august[7]);    // the 31st is on the sixth week
    }

    [Theory]
    [InlineData(DayOfWeek.Monday)]
    [InlineData(DayOfWeek.Sunday)]
    [InlineData(DayOfWeek.Saturday)]
    public void Every_month_starts_in_its_weekday_column(DayOfWeek firstDay)
    {
        // The months of 2026 and 2027 start on every day of the week.
        for (int i = 0; i < 24; i++)
        {
            var first = new DateOnly(2026 + i / 12, i % 12 + 1, 1);
            string row = Draw(first, firstDay)[2];
            int column = ((int)first.DayOfWeek - (int)firstDay + 7) % 7;
            Assert.Equal(" 1", row.Substring(column * 3, 2));
        }
    }

    [Fact]
    public void Selected_today_outside_and_disabled_days_have_their_styles()
    {
        var buffer = new CellBuffer(20, 8);
        var state = new CalendarState(new DateOnly(2026, 12, 4));
        buffer.Render(new Calendar
        {
            Today = new DateOnly(2026, 12, 1),
            MinDate = new DateOnly(2026, 12, 3),
            MaxDate = new DateOnly(2026, 12, 30),
            SelectedStyle = Selected,
            TodayStyle = Today,
            OutsideStyle = Outside,
            DisabledStyle = Disabled,
        }, buffer.Area, ref state);

        Assert.Equal(Selected, buffer[12, 2].Style);              // the 4th, both columns
        Assert.Equal(Selected, buffer[13, 2].Style);
        Assert.Equal(Today.Patch(Disabled), buffer[3, 2].Style);  // the 1st: today, but before MinDate
        Assert.Equal(default, buffer[15, 2].Style);               // the 5th
        Assert.Equal(Outside.Patch(Disabled), buffer[0, 2].Style); // Nov 30: another month, out of range
        Assert.Equal(Disabled, buffer[9, 6].Style);               // the 31st: after MaxDate
    }

    [Fact]
    public void Names_come_from_the_format()
    {
        var format = (DateTimeFormatInfo)DateTimeFormatInfo.InvariantInfo.Clone();
        format.MonthNames = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre", ""];
        format.ShortestDayNames = ["di", "lu", "ma", "me", "je", "ve", "sa"];
        var state = new CalendarState(new DateOnly(2026, 12, 4));
        string[] rows = Draw(new Calendar { Format = format }, ref state);
        Assert.Equal("‹  décembre 2026   ›", rows[0]);
        Assert.Equal("lu ma me je ve sa di", rows[1]);
    }

    [Fact]
    public void Keys_move_by_days_weeks_months_and_years()
    {
        var state = new CalendarState(new DateOnly(2027, 1, 31));
        Assert.True(state.Handle(new KeyEvent(KeyCode.PageDown)));
        Assert.Equal(new DateOnly(2027, 2, 28), state.Selected);   // Jan 31 + 1 month: the last day of February
        Assert.Equal(new DateOnly(2027, 2, 1), state.Month);
        state.Handle(new KeyEvent(KeyCode.PageDown, modifiers: Modifiers.Shift));
        Assert.Equal(new DateOnly(2028, 2, 28), state.Selected);
        state.Handle(new KeyEvent(KeyCode.Right));
        Assert.Equal(new DateOnly(2028, 2, 29), state.Selected);
        state.Handle(new KeyEvent(KeyCode.PageUp, modifiers: Modifiers.Shift));
        Assert.Equal(new DateOnly(2027, 2, 28), state.Selected);   // no Feb 29 in 2027

        state.Selected = new DateOnly(2026, 12, 31);
        state.Handle(new KeyEvent(KeyCode.Right));
        Assert.Equal(new DateOnly(2027, 1, 1), state.Selected);
        state.Handle(new KeyEvent(KeyCode.Up));
        Assert.Equal(new DateOnly(2026, 12, 25), state.Selected);
        state.Handle(new KeyEvent(KeyCode.Down));
        state.Handle(new KeyEvent(KeyCode.Left));
        Assert.Equal(new DateOnly(2026, 12, 31), state.Selected);
        state.Handle(new KeyEvent(KeyCode.Home));
        Assert.Equal(new DateOnly(2026, 12, 1), state.Selected);
        state.Handle(new KeyEvent(KeyCode.End));
        Assert.Equal(new DateOnly(2026, 12, 31), state.Selected);
        state.Handle(new KeyEvent(KeyCode.PageUp));
        Assert.Equal(new DateOnly(2026, 11, 30), state.Selected);

        Assert.False(state.Handle(KeyEvent.Char('x')));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Enter)));
    }

    [Fact]
    public void Keys_stay_within_the_rendered_limits_and_the_calendar()
    {
        var state = new CalendarState(new DateOnly(2026, 12, 4));
        Draw(new Calendar { MinDate = new DateOnly(2026, 12, 2), MaxDate = new DateOnly(2026, 12, 20) }, ref state);
        state.Handle(new KeyEvent(KeyCode.PageUp));
        Assert.Equal(new DateOnly(2026, 12, 2), state.Selected);
        state.Handle(new KeyEvent(KeyCode.End));
        Assert.Equal(new DateOnly(2026, 12, 20), state.Selected);
        state.Handle(new KeyEvent(KeyCode.PageDown, modifiers: Modifiers.Shift));
        Assert.Equal(new DateOnly(2026, 12, 20), state.Selected);

        var last = new CalendarState(DateOnly.MaxValue);
        last.Handle(new KeyEvent(KeyCode.Right));
        last.Handle(new KeyEvent(KeyCode.PageDown, modifiers: Modifiers.Shift));
        Assert.Equal(DateOnly.MaxValue, last.Selected);
        Assert.Equal("‹  December 9999   ›", Draw(DateOnly.MaxValue)[0]);
        Assert.Equal("27 28 29 30 31      ", Draw(DateOnly.MaxValue)[6]);   // nothing after the last day there is

        var first = new CalendarState(DateOnly.MinValue);
        first.Handle(new KeyEvent(KeyCode.PageUp, modifiers: Modifiers.Shift));
        first.Handle(new KeyEvent(KeyCode.Left));
        Assert.Equal(DateOnly.MinValue, first.Selected);
        Draw(DateOnly.MinValue);   // the grid would start before day one: drawn without throwing
    }

    [Fact]
    public void Clicks_pick_days_and_the_arrows_page_the_months()
    {
        var state = new CalendarState(new DateOnly(2026, 12, 4));
        var calendar = new Calendar { MaxDate = new DateOnly(2027, 1, 5) };
        var buffer = new CellBuffer(30, 12);
        var area = new Rect(5, 2, 20, 8);
        buffer.Render(calendar, area, ref state);
        Assert.Equal(area, state.Area);

        Assert.True(state.HandleMouse(Click(5 + 3 * 3 + 1, 2 + 3)));   // Thursday of the second week: the 10th
        Assert.Equal(new DateOnly(2026, 12, 10), state.Selected);
        Assert.True(state.HandleMouse(Click(5 + 3 * 3 + 2, 2 + 3)));   // the gap after it counts too
        Assert.Equal(new DateOnly(2026, 12, 10), state.Selected);
        Assert.Equal(new DateOnly(2026, 12, 3), state.DayAt(5 + 3 * 3, 2 + 2));

        Assert.True(state.HandleMouse(Click(5 + 4 * 3, 2 + 6)));       // Jan 1, shown after the 31st
        Assert.Equal(new DateOnly(2027, 1, 1), state.Selected);
        Assert.Equal(new DateOnly(2027, 1, 1), state.Month);

        buffer.Render(calendar, area, ref state);
        Assert.True(state.HandleMouse(Click(5 + 6 * 3, 2 + 3)));       // Jan 10: after MaxDate, refused
        Assert.Equal(new DateOnly(2027, 1, 1), state.Selected);

        Assert.True(state.HandleMouse(Click(5, 2)));                    // ‹: the month before, the selection stays
        Assert.Equal(new DateOnly(2026, 12, 1), state.Month);
        Assert.True(state.HandleMouse(Click(5 + 19, 2)));               // ›
        Assert.True(state.HandleMouse(Click(5 + 19, 2)));
        Assert.Equal(new DateOnly(2027, 2, 1), state.Month);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollUp, MouseButton.None, 10, 5, Modifiers.None)));
        Assert.Equal(new DateOnly(2027, 1, 1), state.Month);
        Assert.True(state.HandleMouse(Click(12, 2)));                   // the title: used, nothing changes
        Assert.Equal(new DateOnly(2027, 1, 1), state.Selected);
        Assert.True(state.HandleMouse(Click(10, 3)));                   // the weekday names
        Assert.Equal(new DateOnly(2027, 1, 1), state.Selected);

        Assert.False(state.HandleMouse(Click(4, 5)));                   // outside
        Assert.False(state.HandleMouse(new MouseEvent(MouseKind.Move, MouseButton.None, 10, 5, Modifiers.None)));
        Assert.Null(state.DayAt(4, 5));
    }

    [Fact]
    public void A_small_area_clips_the_calendar()
    {
        var buffer = new CellBuffer(12, 4);
        var state = new CalendarState(new DateOnly(2026, 12, 4));
        buffer.Render(new Calendar(), buffer.Area, ref state);
        Assert.Equal(new Rect(0, 0, 12, 4), state.Area);
        Assert.Equal("‹  December", buffer.RowText(0).TrimEnd());
        Assert.Equal("30  1  2  3 ", buffer.RowText(2));   // the 12th column: the 4th's padding
        Assert.Null(state.DayAt(5, 5));
    }
}
