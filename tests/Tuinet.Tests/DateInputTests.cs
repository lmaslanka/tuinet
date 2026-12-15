using Tuinet.Widgets;
using Calendar = Tuinet.Widgets.Calendar;

namespace Tuinet.Tests;

public class DateInputTests
{
    private static readonly Style Body = new(Color.White, Color.Default);
    private static readonly Style Invalid = new(Color.Red, Color.Default);
    private static readonly DateOnly Today = new(2026, 11, 30);

    private static void Type(DateInputState state, string text)
    {
        foreach (char c in text)
        {
            state.Handle(KeyEvent.Char(c));
        }
    }

    private static MouseEvent Click(int x, int y) => new(MouseKind.Down, MouseButton.Left, x, y, Modifiers.None);

    private static readonly KeyEvent ClearLine = KeyEvent.Char('u', Modifiers.Ctrl);

    /// <summary>The field on row <paramref name="y"/> of a 30 × 14 screen, and the popup under it when open.</summary>
    private static CellBuffer Draw(DateInputState state, int y = 0, bool focused = false)
    {
        var buffer = new CellBuffer(30, 14);
        var input = new DateInput { Style = Body, InvalidStyle = Invalid, Focused = focused, Calendar = new Calendar { Today = Today } };
        var field = new Rect(2, y, 14, 1);
        input.Render(field, buffer, ref state);
        input.RenderPopup(field, buffer, ref state);
        return buffer;
    }

    [Fact]
    public void Draws_the_date_and_a_button()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4));
        CellBuffer buffer = Draw(state);
        Assert.Equal("  2026-12-04   ▾", buffer.RowText(0).TrimEnd());   // 12 columns of text, a gap, ▾
        Assert.Equal(Body, buffer[2, 0].Style);
        Assert.Equal(new Rect(2, 0, 14, 1), state.Area);
        Assert.Equal(new Rect(15, 0, 1, 1), state.Button);

        state = new DateInputState(null);
        buffer = new CellBuffer(14, 1);
        buffer.Render(new DateInput { Placeholder = "yyyy-mm-dd" }, buffer.Area, ref state);
        Assert.Equal("yyyy-mm-dd   ▾", buffer.RowText(0));
    }

    [Fact]
    public void Typed_text_is_valid_once_it_is_a_date_in_range()
    {
        var state = new DateInputState(null, minDate: new DateOnly(2026, 1, 1));
        Assert.True(state.IsValid);   // empty: no date
        Assert.Null(state.Value);

        Type(state, "2026-12-0");
        Assert.False(state.IsValid);
        Assert.Null(state.Value);
        Assert.Equal(Invalid, Draw(state)[2, 0].Style);
        Type(state, "4");
        Assert.True(state.IsValid);
        Assert.Equal(new DateOnly(2026, 12, 4), state.Value);

        Type(state, "x/ ");                     // not in the pattern: refused, but used
        Assert.True(state.Handle(KeyEvent.Char('q')));
        Assert.Equal("2026-12-04", state.Text);

        state.Handle(new KeyEvent(KeyCode.Backspace));
        Assert.False(state.IsValid);            // "2026-12-0"
        Assert.Equal(new DateOnly(2026, 12, 4), state.Value);   // the last valid date
        state.Commit();
        Assert.Equal("2026-12-04", state.Text);
        Assert.True(state.IsValid);

        state.Handle(ClearLine);
        Assert.True(state.IsValid);
        Assert.Null(state.Value);
        state.Commit();
        Assert.Equal("", state.Text);

        Type(state, "2026-02-30");              // no such day
        Assert.False(state.IsValid);
        state.Handle(ClearLine);
        Type(state, "2025-06-01");              // before MinDate
        Assert.False(state.IsValid);
        Assert.Null(state.Value);               // emptied before: no date was the last valid one
    }

    [Fact]
    public void The_pattern_sets_the_separators()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4), "dd.MM.yyyy");
        Assert.Equal("04.12.2026", state.Text);
        state.Handle(ClearLine);
        Type(state, "05-12.2026");              // '-' isn't in this pattern
        Assert.Equal("0512.2026", state.Text);
        state.Handle(ClearLine);
        Type(state, "05.12.2026");
        Assert.Equal(new DateOnly(2026, 12, 5), state.Value);

        var named = new DateInputState(null, "dd MMM yyyy");
        Type(named, "04 Dec 2026");
        Assert.Equal(new DateOnly(2026, 12, 4), named.Value);
        Assert.Throws<ArgumentException>(() => new DateInputState(null, ""));
    }

    [Fact]
    public void Paste_goes_in_whole_or_not_at_all()
    {
        var state = new DateInputState(null);
        Assert.False(state.Insert("next tuesday"));
        Assert.Equal("", state.Text);
        Assert.True(state.Insert("  2026-12-24 \n"));
        Assert.Equal(new DateOnly(2026, 12, 24), state.Value);
    }

    [Fact]
    public void Enter_opens_the_calendar_on_the_date_and_picks_its_day()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.True(state.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 4), state.Calendar.Selected);
        CellBuffer buffer = Draw(state);
        Assert.Equal("‹  December 2026   ›", buffer.RowText(2)[3..23]);   // in its border, under the field
        Assert.Equal('▴', buffer.RowText(0)[15]);

        Assert.True(state.Handle(new KeyEvent(KeyCode.Right)));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Down)));      // the calendar takes ↑/↓ while open
        Assert.True(state.Handle(KeyEvent.Char('7')));              // and every other key
        Assert.Equal("2026-12-04", state.Text);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.False(state.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 12), state.Value);
        Assert.Equal("2026-12-12", state.Text);
        Assert.True(state.Input.Undo());                            // a pick is one undo step
        Assert.Equal("2026-12-04", state.Input.Text);
    }

    [Fact]
    public void Escape_and_tab_close_without_picking()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Down, modifiers: Modifiers.Alt)));
        state.Handle(new KeyEvent(KeyCode.PageDown));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Escape)));
        Assert.False(state.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 4), state.Value);

        state.Open();
        Assert.False(state.Handle(new KeyEvent(KeyCode.Tab)));      // closes, and the app moves focus
        Assert.False(state.IsOpen);

        // Closed, ↑/↓ are the app's; so is Enter while the text isn't a date (there's nothing to show).
        Assert.False(state.Handle(new KeyEvent(KeyCode.Down)));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Up)));
        state.Handle(new KeyEvent(KeyCode.Backspace));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.False(state.IsOpen);
        state.Open();
        Assert.False(state.IsOpen);
    }

    [Fact]
    public void Without_a_date_the_calendar_opens_on_today_within_the_limits()
    {
        var state = new DateInputState(null);
        Draw(state);                                                // the render passes Today
        state.Handle(new KeyEvent(KeyCode.Enter));
        Assert.Equal(Today, state.Calendar.Selected);
        state.Handle(new KeyEvent(KeyCode.Enter));
        Assert.Equal(Today, state.Value);

        var later = new DateInputState(null, minDate: new DateOnly(2027, 3, 1));
        Draw(later);
        later.Open();
        Assert.Equal(new DateOnly(2027, 3, 1), later.Calendar.Selected);
        later.Handle(new KeyEvent(KeyCode.PageUp));                 // the limits hold in the popup
        Assert.Equal(new DateOnly(2027, 3, 1), later.Calendar.Selected);
    }

    [Fact]
    public void The_mouse_opens_picks_and_closes()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4), maxDate: new DateOnly(2026, 12, 20));
        Draw(state);
        Assert.True(state.HandleMouse(Click(15, 0)));               // ▾
        Assert.True(state.IsOpen);
        Draw(state);
        Assert.Equal(new Rect(2, 1, 22, 10), state.Popup);           // the calendar and its border, under the field
        Rect days = state.Calendar.Area;
        Assert.Equal(new Rect(3, 2, 20, 8), days);

        Assert.True(state.HandleMouse(Click(days.X + 6 * 3, days.Y + 6)));   // the 27th: after MaxDate, refused
        Assert.True(state.IsOpen);
        Assert.True(state.HandleMouse(Click(days.X + 19, days.Y)));          // ›: pages, stays open
        Assert.Equal(new DateOnly(2027, 1, 1), state.Calendar.Month);
        Assert.True(state.HandleMouse(Click(days.X, days.Y)));
        Assert.True(state.HandleMouse(Click(days.X + 3 * 3, days.Y + 3)));   // the 10th
        Assert.False(state.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 10), state.Value);

        Draw(state);
        state.Open();
        Draw(state);
        Assert.False(state.HandleMouse(Click(28, 12)));             // outside: closes, and the app can act on it
        Assert.False(state.IsOpen);
        state.Open();
        Draw(state);
        Assert.True(state.HandleMouse(Click(15, 0)));               // ▾ again: closes
        Assert.False(state.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 10), state.Value);
    }

    [Fact]
    public void The_wheel_moves_the_date_and_a_click_places_the_caret()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 31), maxDate: new DateOnly(2027, 1, 1));
        Draw(state);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollUp, MouseButton.None, 5, 0, Modifiers.None)));
        Assert.Equal(new DateOnly(2027, 1, 1), state.Value);
        state.HandleMouse(new MouseEvent(MouseKind.ScrollUp, MouseButton.None, 5, 0, Modifiers.None));
        Assert.Equal(new DateOnly(2027, 1, 1), state.Value);         // MaxDate
        state.HandleMouse(new MouseEvent(MouseKind.ScrollDown, MouseButton.None, 5, 0, Modifiers.None));
        Assert.Equal(new DateOnly(2026, 12, 31), state.Value);

        Draw(state, focused: true);
        Assert.True(state.HandleMouse(Click(6, 0)));
        Assert.Equal(4, state.Input.Caret);
        Assert.False(state.HandleMouse(Click(20, 0)));
    }

    [Fact]
    public void The_calendar_opens_above_when_there_is_no_room_below()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4));
        state.Open();
        CellBuffer buffer = Draw(state, y: 12);
        Assert.Equal(new Rect(2, 2, 22, 10), state.Popup);
        Assert.Contains("December 2026", buffer.RowText(3));
        Assert.Contains("2026-12-04", buffer.RowText(12));
    }

    [Fact]
    public void The_terminal_cursor_stays_in_the_field_only_while_closed()
    {
        var state = new DateInputState(new DateOnly(2026, 12, 4));
        Assert.True(Draw(state, focused: true).CursorVisible);
        state.Open();
        Assert.False(Draw(state, focused: true).CursorVisible);
    }
}
