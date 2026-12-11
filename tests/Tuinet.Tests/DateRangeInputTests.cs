using Tuinet.Widgets;
using Calendar = Tuinet.Widgets.Calendar;

namespace Tuinet.Tests;

public class DateRangeInputTests
{
    private static readonly Style Body = new(Color.White, Color.Default);
    private static readonly Style Invalid = new(Color.Red, Color.Default);
    private static readonly Style Selected = new(Color.Black, Color.Blue);
    private static readonly Style InRange = new(Color.Default, Color.Green);
    private static readonly DateOnly Today = new(2026, 11, 30);

    private static readonly KeyEvent Enter = new(KeyCode.Enter);
    private static readonly KeyEvent Escape = new(KeyCode.Escape);
    private static readonly KeyEvent Left = new(KeyCode.Left);
    private static readonly KeyEvent Right = new(KeyCode.Right);
    private static readonly KeyEvent Backspace = new(KeyCode.Backspace);
    private static readonly KeyEvent Undo = KeyEvent.Char('z', Modifiers.Ctrl);
    private static readonly KeyEvent Redo = KeyEvent.Char('y', Modifiers.Ctrl);
    private static readonly KeyEvent ClearLine = KeyEvent.Char('u', Modifiers.Ctrl);

    private static readonly DateRange December = new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    private static DateOnly D(int month, int day, int year = 2026) => new(year, month, day);

    private static void Type(DateRangeInputState state, string text)
    {
        foreach (char c in text)
        {
            state.Handle(KeyEvent.Char(c));
        }
    }

    private static MouseEvent Mouse(MouseKind kind, int x, int y) =>
        new(kind, kind is MouseKind.Down or MouseKind.Up or MouseKind.Drag ? MouseButton.Left : MouseButton.None, x, y, Modifiers.None);

    private static MouseEvent Click(int x, int y) => Mouse(MouseKind.Down, x, y);

    private static MouseEvent Click((int X, int Y) cell) => Click(cell.X, cell.Y);

    /// <summary>The field (26 columns at x 2, row <paramref name="y"/>) and the popup when open, on a <paramref name="width"/> × 14 screen.</summary>
    private static CellBuffer Draw(DateRangeInputState state, int y = 0, bool focused = false, int width = 50, string separator = " – ")
    {
        var buffer = new CellBuffer(width, 14);
        var input = new DateRangeInput
        {
            Style = Body,
            InvalidStyle = Invalid,
            Focused = focused,
            Separator = separator,
            Calendar = new Calendar { Today = Today, SelectedStyle = Selected, RangeStyle = InRange },
        };
        var field = new Rect(2, y, 26, 1);
        input.Render(field, buffer, ref state);
        input.RenderPopup(field, buffer, ref state);
        return buffer;
    }

    /// <summary>Where the popup's last render drew <paramref name="day"/>.</summary>
    private static (int X, int Y) Cell(DateRangeInputState state, DateOnly day)
    {
        Rect area = state.Calendar.Area;
        for (int y = area.Y; y < area.Bottom; y++)
        {
            for (int x = area.X; x < area.Right; x++)
            {
                if (state.Calendar.DayAt(x, y) == day)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException($"{day} isn't on screen");
    }

    [Fact]
    public void Draws_both_parts_the_separator_and_a_button()
    {
        var state = new DateRangeInputState(December);
        CellBuffer buffer = Draw(state);
        Assert.Equal("  2026-12-01 – 2026-12-31  ▾", buffer.RowText(0).TrimEnd());
        Assert.Equal(Body, buffer[2, 0].Style);
        Assert.Equal(Body, buffer[13, 0].Style);
        Assert.Equal(new Rect(2, 0, 26, 1), state.Area);
        Assert.Equal(new Rect(27, 0, 1, 1), state.Button);
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);

        state = new DateRangeInputState(null);
        buffer = new CellBuffer(26, 1);
        buffer.Render(new DateRangeInput { Placeholder = "yyyy-mm-dd" }, buffer.Area, ref state);
        Assert.Equal("yyyy-mm-dd – yyyy-mm-dd  ▾", buffer.RowText(0));

        // The separator is the app's to choose, and the parts are as wide as the pattern's longest date.
        state = new DateRangeInputState(December, "d MMMM yyyy");   // "28 September 2026" is the longest
        Assert.Equal("  1 December 2026   to 31 D▾", Draw(state, separator: " to ").RowText(0)[..28]);
    }

    [Fact]
    public void Typing_moves_on_to_the_end_part()
    {
        var state = new DateRangeInputState(null);
        Assert.Equal(DateRangePart.Start, state.Part);
        Type(state, "2026-12-0");
        Assert.Equal(DateRangePart.Start, state.Part);
        Type(state, "1");                                  // a whole date: on to the end
        Assert.Equal(DateRangePart.End, state.Part);
        Type(state, "2026-12-31");
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);
        Assert.True(state.IsValid);
        Assert.Equal(December, state.Value);

        // A pattern whose dates vary in length moves on only at its longest; a space moves on before.
        var short_ = new DateRangeInputState(null, "d.M.yyyy");
        Type(short_, "1.12.2026");
        Assert.Equal(DateRangePart.Start, short_.Part);
        Type(short_, " 31.12.2026");
        Assert.Equal(DateRangePart.End, short_.Part);
        Assert.Equal(December, short_.Value);
    }

    [Fact]
    public void Arrows_and_backspace_cross_the_separator()
    {
        var state = new DateRangeInputState(December);
        Assert.Equal(DateRangePart.Start, state.Part);
        Assert.True(state.Handle(Right));                  // the caret ends the start part: across
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.Equal(0, state.EndInput.Caret);
        state.Handle(Right);
        Assert.Equal(1, state.EndInput.Caret);
        state.Handle(Left);
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.True(state.Handle(Left));                   // at the end part's start: back
        Assert.Equal(DateRangePart.Start, state.Part);
        Assert.Equal(10, state.StartInput.Caret);

        state.Handle(Right);
        Assert.True(state.Handle(Backspace));              // deletes the start part's last character
        Assert.Equal(DateRangePart.Start, state.Part);
        Assert.Equal("2026-12-0", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);
        Assert.False(state.IsValid);

        Assert.True(state.Handle(new KeyEvent(KeyCode.End)));    // the whole field's end
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.Equal(10, state.EndInput.Caret);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Home)));
        Assert.Equal(DateRangePart.Start, state.Part);
        Assert.Equal(0, state.StartInput.Caret);

        // Shift+→ selects within the part, and ↑/↓ and Tab are the app's.
        state.Handle(new KeyEvent(KeyCode.End));
        state.Handle(new KeyEvent(KeyCode.Right, modifiers: Modifiers.Shift));
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.False(state.Handle(new KeyEvent(KeyCode.Up)));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Down)));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Tab)));
    }

    [Fact]
    public void A_space_jumps_to_the_end_part()
    {
        var state = new DateRangeInputState(December);
        state.Handle(new KeyEvent(KeyCode.Home));
        state.Handle(KeyEvent.Char('k', Modifiers.Ctrl));
        Type(state, "2026-11-1");
        Assert.True(state.Handle(KeyEvent.Char(' ')));
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.Equal("2026-12-31", state.EndInput.Selection.ToString());   // selected: typing replaces it
        Type(state, "2026-12-05");
        Assert.Equal("2026-11-1", state.StartText);
        Assert.Equal("2026-12-05", state.EndText);
        Assert.False(state.IsValid);

        Type(state, " ");                                   // not in the pattern: refused in the end part
        Assert.Equal("2026-12-05", state.EndText);

        // A pattern with spaces takes them in the start part until it holds a date.
        var named = new DateRangeInputState(null, "d MMM yyyy");
        Type(named, "1 Dec 2026");
        Assert.Equal(DateRangePart.Start, named.Part);
        Type(named, " 31 Dec 2026");
        Assert.Equal(DateRangePart.End, named.Part);
        Assert.Equal(December, named.Value);
    }

    [Fact]
    public void Each_part_is_checked_on_its_own()
    {
        var state = new DateRangeInputState(null);
        Type(state, "2026-13-01 2026-12-31");             // no 13th month: the start part stays bad
        Assert.Equal("2026-13-01", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);
        Assert.False(state.IsValid);
        Assert.Null(state.Value);
        CellBuffer buffer = Draw(state);
        Assert.Equal(Invalid, buffer[2, 0].Style);
        Assert.Equal(Body, buffer[13, 0].Style);           // the separator
        Assert.Equal(Body, buffer[15, 0].Style);           // the end part is fine

        state.Handle(new KeyEvent(KeyCode.Home));
        state.Handle(KeyEvent.Char('k', Modifiers.Ctrl));
        Type(state, "2026-12-01");
        Assert.True(state.IsValid);
        Assert.Equal(December, state.Value);
        buffer = Draw(state);
        Assert.Equal(Body, buffer[2, 0].Style);
    }

    [Fact]
    public void A_start_after_the_end_the_limits_and_max_days_mark_both_parts()
    {
        var state = new DateRangeInputState(null, minDate: D(11, 1), maxDate: D(12, 31), maxDays: 31);
        void Retype(string text)
        {
            state.Value = null;
            state.Handle(new KeyEvent(KeyCode.Home));
            Type(state, text);
        }

        Retype("2026-12-102026-12-09");                   // the end before the start
        Assert.False(state.IsValid);
        CellBuffer buffer = Draw(state);
        Assert.Equal(Invalid, buffer[2, 0].Style);
        Assert.Equal(Invalid, buffer[15, 0].Style);
        Assert.Equal(Body, buffer[13, 0].Style);

        Retype("2026-10-312026-11-05");                   // the start before MinDate
        Assert.False(state.IsValid);
        Assert.False(state.StartValid);
        Assert.False(state.EndValid);

        Retype("2026-12-012027-01-01");                   // the end after MaxDate
        Assert.False(state.IsValid);
        Assert.False(state.StartValid);

        Retype("2026-11-012026-12-02");                   // 31 days is the most: this is 32
        Assert.False(state.IsValid);
        Assert.False(state.StartValid);
        Assert.False(state.EndValid);
        Assert.Null(state.Value);
        state.Handle(ClearLine);
        Type(state, "2026-12-01");                         // 31
        Assert.True(state.IsValid);
        Assert.Equal(new DateRange(D(11, 1), D(12, 1)), state.Value);

        // A part out of range with the other one missing is bad on its own.
        Retype("2026-10-31");
        Assert.False(state.StartValid);
        Assert.False(state.EndValid);
        Retype("2026-11-05");
        Assert.True(state.StartValid);
        Assert.False(state.EndValid);
        Assert.Throws<ArgumentOutOfRangeException>(() => new DateRangeInputState(null, maxDays: -1));
        Assert.Throws<ArgumentException>(() => new DateRangeInputState(null, ""));
    }

    [Fact]
    public void Both_parts_empty_is_no_range_and_one_empty_is_invalid()
    {
        var state = new DateRangeInputState(December);
        state.Handle(new KeyEvent(KeyCode.Home));
        state.Handle(KeyEvent.Char('k', Modifiers.Ctrl));  // the start part emptied
        Assert.False(state.IsValid);
        Assert.False(state.StartValid);
        Assert.True(state.EndValid);
        Assert.Equal(December, state.Value);               // the last valid range

        state.Handle(new KeyEvent(KeyCode.End));
        state.Handle(ClearLine);
        Assert.True(state.IsValid);
        Assert.Null(state.Value);

        Assert.True(new DateRangeInputState(null).IsValid);
    }

    [Fact]
    public void Commit_puts_back_the_last_valid_range()
    {
        var state = new DateRangeInputState(December);
        state.Handle(new KeyEvent(KeyCode.End));
        state.Handle(Backspace);
        Assert.False(state.IsValid);
        state.Commit();
        Assert.True(state.IsValid);
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);

        // Valid, but not written the way the pattern writes it.
        var loose = new DateRangeInputState(null, "d.M.yyyy");
        Type(loose, "01.12.2026 31.12.2026");
        Assert.Equal(December, loose.Value);
        loose.Commit();
        Assert.Equal("1.12.2026", loose.StartText);

        var empty = new DateRangeInputState(null);
        Type(empty, "2026-12-01");
        empty.Commit();
        Assert.Equal("", empty.StartText);
        Assert.True(empty.IsValid);
    }

    [Fact]
    public void Undo_takes_back_the_last_edit_in_either_part()
    {
        var state = new DateRangeInputState(null);
        Type(state, "2026-12-01");
        Type(state, "2026-12-31");
        state.Handle(Undo);                                // the end part's typing
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("", state.EndText);
        state.Handle(Undo);                                // then the start part's
        Assert.Equal("", state.StartText);
        Assert.Equal(DateRangePart.Start, state.Part);
        state.Handle(Redo);
        state.Handle(Redo);
        Assert.Equal(December, state.Value);
        Assert.Equal(DateRangePart.End, state.Part);
    }

    [Fact]
    public void A_new_edit_leaves_nothing_to_redo_in_the_other_part()
    {
        var state = new DateRangeInputState(null);
        Type(state, "2026-12-01");
        Type(state, "2026-12-31");
        state.Handle(Undo);
        state.Handle(Undo);                                // both parts empty, the end part's typing undone
        Type(state, "2026-11-01");                         // a new edit: the old end can't come back
        Assert.Equal(DateRangePart.End, state.Part);
        state.Handle(Redo);
        Assert.Equal("", state.EndText);
        Assert.False(state.IsValid);
        state.Handle(Undo);
        Assert.Equal("", state.StartText);
        Assert.Equal("", state.EndText);
    }

    [Fact]
    public void A_pick_is_one_undo_step()
    {
        var state = new DateRangeInputState(December);
        Draw(state);
        state.Handle(Enter);                               // open on Dec 1
        state.Handle(Right);
        state.Handle(Enter);                               // from Dec 2
        state.Handle(new KeyEvent(KeyCode.Down));
        state.Handle(Enter);                               // to Dec 9
        Assert.False(state.IsOpen);
        Assert.Equal(new DateRange(D(12, 2), D(12, 9)), state.Value);
        Assert.Equal("2026-12-02", state.StartText);
        Assert.Equal("2026-12-09", state.EndText);

        Assert.True(state.Handle(Undo));
        Assert.Equal("2026-12-01", state.StartText);       // both parts at once
        Assert.Equal("2026-12-31", state.EndText);
        Assert.Equal(December, state.Value);
        Assert.True(state.Handle(Redo));
        Assert.Equal(new DateRange(D(12, 2), D(12, 9)), state.Value);
        Assert.Equal("2026-12-09", state.EndText);
    }

    [Fact]
    public void A_pasted_range_fills_both_parts()
    {
        var state = new DateRangeInputState(null);
        Assert.True(state.Insert("  2026-12-01 – 2026-12-31\n"));
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("2026-12-31", state.EndText);
        Assert.Equal(December, state.Value);
        Assert.Equal(DateRangePart.End, state.Part);
        state.Handle(Undo);                                // one step
        Assert.Equal("", state.StartText);
        Assert.Equal("", state.EndText);

        state.Handle(new KeyEvent(KeyCode.Home));
        Assert.True(state.Insert("2026-12-01 - 2026-12-31"));   // a dash that is also in the pattern
        Assert.Equal(December, state.Value);
        state.Value = null;
        Assert.True(state.Insert("2026-12-01-2026-12-31"));
        Assert.Equal(December, state.Value);
        state.Value = null;
        Assert.True(state.Insert("2026-12-01—2026-12-31"));
        Assert.Equal(December, state.Value);

        var dots = new DateRangeInputState(null, "dd.MM.yyyy");
        Assert.True(dots.Insert("01.12.2026-31.12.2026"));
        Assert.Equal(December, dots.Value);

        // The separator drawn counts too, once rendered.
        var words = new DateRangeInputState(null);
        Assert.False(words.Insert("2026-12-01 to 2026-12-31"));
        Draw(words, separator: " to ");
        Assert.True(words.Insert("2026-12-01 to 2026-12-31"));
        Assert.Equal(December, words.Value);
    }

    [Fact]
    public void A_pasted_date_fills_the_part_with_the_caret()
    {
        var state = new DateRangeInputState(December);
        state.Handle(new KeyEvent(KeyCode.End));
        state.EndInput.SelectAll();
        Assert.True(state.Insert("2026-12-24"));
        Assert.Equal("2026-12-01", state.StartText);
        Assert.Equal("2026-12-24", state.EndText);
        Assert.Equal(new DateRange(D(12, 1), D(12, 24)), state.Value);

        Assert.False(state.Insert("next tuesday"));
        Assert.False(state.Insert("2026-12-01 – 2026-13-31"));   // not two dates, and '–' isn't in the pattern
        Assert.Equal("2026-12-24", state.EndText);

        var empty = new DateRangeInputState(null);
        Assert.True(empty.Insert("2026-12-01"));          // a whole date in the start part moves on
        Assert.Equal(DateRangePart.End, empty.Part);
        Assert.True(empty.Insert("2026-12-31"));
        Assert.Equal(December, empty.Value);
    }

    [Fact]
    public void Enter_picks_the_start_then_the_end()
    {
        var state = new DateRangeInputState(December);
        Assert.True(state.Handle(Enter));
        Assert.True(state.IsOpen);
        Assert.False(state.IsPicking);
        Assert.Equal(D(12, 1), state.Calendar.Selected);
        Assert.Equal(2, state.Calendar.Months);
        CellBuffer buffer = Draw(state);
        Assert.Equal(new Rect(2, 1, 44, 10), state.Popup);   // two months and the border, under the field
        Assert.Equal(new Rect(3, 2, 42, 8), state.Calendar.Area);
        Assert.Equal("‹  December 2026          January 2027   ›", buffer.RowText(2)[3..45]);
        Assert.Equal('▴', buffer.RowText(0)[27]);
        (int x, int y) = Cell(state, D(12, 15));
        Assert.Equal(InRange, buffer[x, y].Style);          // the current range, until a start is picked

        Assert.True(state.Handle(Right));
        Assert.True(state.Handle(Enter));                  // the start: Dec 2
        Assert.True(state.IsPicking);
        Assert.True(state.Handle(Right));
        Assert.True(state.Handle(Right));
        buffer = Draw(state);
        Assert.Equal(Selected, Style(buffer, state, D(12, 2)));
        Assert.Equal(InRange, Style(buffer, state, D(12, 3)));   // the preview, start to cursor
        Assert.Equal(Selected, Style(buffer, state, D(12, 4)));
        Assert.Equal(default, Style(buffer, state, D(12, 15)));
        Assert.True(state.Handle(KeyEvent.Char('7')));     // the calendar takes every key while open
        Assert.Equal("2026-12-01", state.StartText);

        Assert.True(state.Handle(Enter));                  // the end: Dec 4
        Assert.False(state.IsOpen);
        Assert.False(state.IsPicking);
        Assert.Equal(new DateRange(D(12, 2), D(12, 4)), state.Value);
        Assert.Equal("2026-12-02", state.StartText);
        Assert.Equal("2026-12-04", state.EndText);
    }

    private static Style Style(CellBuffer buffer, DateRangeInputState state, DateOnly day)
    {
        (int x, int y) = Cell(state, day);
        return buffer[x, y].Style;
    }

    [Fact]
    public void An_end_before_the_start_swaps_and_a_range_too_long_is_refused()
    {
        var state = new DateRangeInputState(December, maxDays: 10);
        state.Open();
        state.Handle(new KeyEvent(KeyCode.End));           // Dec 31
        state.Handle(Enter);
        state.Handle(new KeyEvent(KeyCode.Up));            // Dec 24
        state.Handle(Enter);
        Assert.False(state.IsOpen);
        Assert.Equal(new DateRange(D(12, 24), D(12, 31)), state.Value);

        state.Open();                                      // on Dec 24
        state.Handle(Enter);
        state.Handle(new KeyEvent(KeyCode.Up));
        state.Handle(new KeyEvent(KeyCode.Up));            // Dec 10: 15 days
        Assert.True(state.Handle(Enter));
        Assert.True(state.IsOpen);                         // refused: still picking from the 24th
        Assert.True(state.IsPicking);
        state.Handle(new KeyEvent(KeyCode.Down));          // Dec 17: 8 days
        state.Handle(Enter);
        Assert.Equal(new DateRange(D(12, 17), D(12, 24)), state.Value);
    }

    [Fact]
    public void Escape_drops_the_start_then_closes_and_tab_closes()
    {
        var state = new DateRangeInputState(December);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Down, modifiers: Modifiers.Alt)));
        state.Handle(Enter);
        Assert.True(state.IsPicking);
        Assert.True(state.Handle(Escape));
        Assert.True(state.IsOpen);                         // the start is dropped
        Assert.False(state.IsPicking);
        Assert.True(state.Handle(Escape));
        Assert.False(state.IsOpen);
        Assert.Equal(December, state.Value);

        state.Open();
        state.Handle(Enter);
        Assert.False(state.Handle(new KeyEvent(KeyCode.Tab)));   // closes, and the app moves focus
        Assert.False(state.IsOpen);
        Assert.False(state.IsPicking);
        Assert.Equal(December, state.Value);

        // Closed, Enter on an invalid range is the app's: there's nothing to show.
        state.Handle(Backspace);
        Assert.False(state.Handle(Enter));
        state.Open();
        Assert.False(state.IsOpen);
    }

    [Fact]
    public void Without_a_range_the_calendar_opens_on_today_within_the_limits()
    {
        var state = new DateRangeInputState(null);
        Draw(state);                                       // the render passes Today
        state.Handle(Enter);
        Assert.Equal(Today, state.Calendar.Selected);
        Assert.Equal(D(11, 1), state.Calendar.Month);      // on the left
        state.Handle(Enter);
        state.Handle(Enter);
        Assert.Equal(new DateRange(Today, Today), state.Value);   // a single day is a range

        var later = new DateRangeInputState(null, minDate: D(3, 1, 2027));
        Draw(later);
        later.Open();
        Assert.Equal(D(3, 1, 2027), later.Calendar.Selected);
        later.Handle(new KeyEvent(KeyCode.PageUp));        // the limits hold in the popup
        Assert.Equal(D(3, 1, 2027), later.Calendar.Selected);
    }

    [Fact]
    public void Click_click_picks_and_the_popup_closes_on_a_click_outside()
    {
        var state = new DateRangeInputState(December, maxDate: D(1, 20, 2027));
        Draw(state);
        Assert.True(state.HandleMouse(Click(27, 0)));     // ▾
        Assert.True(state.IsOpen);
        Draw(state);

        Assert.True(state.HandleMouse(Click(Cell(state, D(1, 25, 2027)))));   // after MaxDate: refused
        Assert.False(state.IsPicking);
        Assert.True(state.HandleMouse(Click(Cell(state, D(1, 5, 2027)))));    // the right month: the start
        Assert.True(state.HandleMouse(Mouse(MouseKind.Up, Cell(state, D(1, 5, 2027)).X, Cell(state, D(1, 5, 2027)).Y)));
        Assert.True(state.IsPicking);
        Assert.True(state.IsOpen);
        Draw(state);
        Assert.True(state.HandleMouse(Click(Cell(state, D(12, 20)))));        // before it: swapped
        Assert.False(state.IsOpen);
        Assert.Equal(new DateRange(D(12, 20), D(1, 5, 2027)), state.Value);

        Draw(state);
        state.Open();
        Draw(state);
        Assert.True(state.HandleMouse(Click(state.Calendar.Area.X + 41, state.Calendar.Area.Y)));   // ›: pages, stays open
        Assert.Equal(D(1, 1, 2027), state.Calendar.Month);
        Assert.False(state.HandleMouse(Click(48, 12)));   // outside: closes, and the app can act on it
        Assert.False(state.IsOpen);
        state.Open();
        Draw(state);
        Assert.True(state.HandleMouse(Click(27, 0)));     // ▾ again: closes
        Assert.False(state.IsOpen);
        Assert.Equal(new DateRange(D(12, 20), D(1, 5, 2027)), state.Value);
    }

    [Fact]
    public void A_drag_picks_in_one_go()
    {
        var state = new DateRangeInputState(December);
        state.Open();
        Draw(state);
        (int x8, int y8) = Cell(state, D(12, 8));
        (int x10, int y10) = Cell(state, D(12, 10));
        (int x12, int y12) = Cell(state, D(12, 12));
        Assert.True(state.HandleMouse(Click(x8, y8)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, x10, y10)));
        Assert.Equal(D(12, 10), state.Calendar.Selected);  // the preview follows
        CellBuffer buffer = Draw(state);
        Assert.Equal(InRange, Style(buffer, state, D(12, 9)));
        Assert.Equal(default, Style(buffer, state, D(12, 11)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 49, 13)));   // off the days: nothing moves
        Assert.True(state.HandleMouse(Mouse(MouseKind.Up, x12, y12)));
        Assert.False(state.IsOpen);
        Assert.Equal(new DateRange(D(12, 8), D(12, 12)), state.Value);
    }

    [Fact]
    public void One_month_when_narrow()
    {
        var state = new DateRangeInputState(December);
        state.Open();
        CellBuffer buffer = Draw(state, width: 30);
        Assert.Equal(new Rect(2, 1, 22, 10), state.Popup);
        Assert.Equal(new Rect(3, 2, 20, 8), state.Calendar.Area);
        Assert.Equal("‹  December 2026   ›", buffer.RowText(2)[3..23]);
        state.Handle(new KeyEvent(KeyCode.PageDown));     // January: one month, so it scrolls
        Assert.Equal(D(1, 1, 2027), state.Calendar.Month);
        state.Handle(Enter);
        state.Handle(new KeyEvent(KeyCode.Down));
        state.Handle(Enter);
        Assert.Equal(new DateRange(D(1, 1, 2027), D(1, 8, 2027)), state.Value);
    }

    [Fact]
    public void The_calendar_opens_above_when_there_is_no_room_below()
    {
        var state = new DateRangeInputState(December);
        state.Open();
        CellBuffer buffer = Draw(state, y: 12);
        Assert.Equal(new Rect(2, 2, 44, 10), state.Popup);
        Assert.Contains("December 2026", buffer.RowText(3));
        Assert.Contains("2026-12-01 – 2026-12-31", buffer.RowText(12));
    }

    [Fact]
    public void The_wheel_moves_an_end_and_a_click_places_the_caret_in_its_part()
    {
        var state = new DateRangeInputState(December, maxDays: 31);
        Draw(state);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollDown, MouseButton.None, 5, 0, Modifiers.None)));
        Assert.Equal(December, state.Value);              // the start a day earlier: 32 days, too long
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollDown, MouseButton.None, 20, 0, Modifiers.None)));
        Assert.Equal(new DateRange(D(12, 1), D(12, 30)), state.Value);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollDown, MouseButton.None, 5, 0, Modifiers.None)));
        Assert.Equal(new DateRange(D(11, 30), D(12, 30)), state.Value);

        Draw(state, focused: true);
        Assert.True(state.HandleMouse(Click(18, 0)));     // the end part's fourth column
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.Equal(3, state.EndInput.Caret);
        Assert.True(state.HandleMouse(Click(13, 0)));     // the separator's left half: the start part's end
        Assert.Equal(DateRangePart.Start, state.Part);
        Assert.Equal(10, state.StartInput.Caret);
        Assert.True(state.HandleMouse(Click(14, 0)));     // its right half: the end part's start
        Assert.Equal(DateRangePart.End, state.Part);
        Assert.Equal(0, state.EndInput.Caret);
        Assert.False(state.HandleMouse(Click(40, 0)));
    }

    [Fact]
    public void The_terminal_cursor_is_in_the_part_with_the_caret_only_while_closed()
    {
        var state = new DateRangeInputState(December);
        CellBuffer buffer = Draw(state, focused: true);
        Assert.True(buffer.CursorVisible);
        Assert.Equal(12, buffer.CursorX);                 // after the start part, on the separator's space
        state.Handle(Right);
        Assert.Equal(15, Draw(state, focused: true).CursorX);
        state.Open();
        Assert.False(Draw(state, focused: true).CursorVisible);
    }
}
