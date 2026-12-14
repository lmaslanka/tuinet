using Tuinet.Widgets;

namespace Tuinet.Tests;

public class TimeInputTests
{
    private static readonly Style Body = new(Color.White, Color.Default);
    private static readonly Style Invalid = new(Color.Red, Color.Default);
    private static readonly Style Focus = new(Color.Default, Color.Blue);
    private static readonly Style Hint = new(Color.BrightBlack, Color.Default);
    private static readonly Style Selected = new(Color.Black, Color.Yellow);

    private static readonly KeyEvent ClearLine = KeyEvent.Char('u', Modifiers.Ctrl);

    private static void Type(TimeInputState state, string text)
    {
        foreach (char c in text)
        {
            state.Handle(KeyEvent.Char(c));
        }
    }

    private static TimeInputState Typed(string text)
    {
        var state = new TimeInputState(null);
        Type(state, text);
        Assert.Equal(text, state.Text);
        return state;
    }

    private static MouseEvent Click(int x, int y) => new(MouseKind.Down, MouseButton.Left, x, y, Modifiers.None);

    private static MouseEvent Wheel(MouseKind kind, int x, int y) => new(kind, MouseButton.None, x, y, Modifiers.None);

    [Fact]
    public void Typing_over_a_time_the_field_wrote_replaces_it()
    {
        var state = new TimeInputState(new TimeOnly(19, 0));
        Type(state, "0700");
        Assert.Equal("0700", state.Text);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.Equal("07:00", state.Text);
        Assert.Equal(new TimeOnly(7, 0), state.Value);

        Type(state, "930");                                // written by Enter: replaced again
        Assert.Equal("930", state.Text);
        state.Commit();
        state.Handle(new KeyEvent(KeyCode.Up));            // stepped: still the field's own text
        Type(state, "1");
        Assert.Equal("1", state.Text);

        state.Handle(KeyEvent.Char('z', Modifiers.Ctrl));  // undo brings the replaced time back
        Assert.Equal("09:45", state.Text);
    }

    [Fact]
    public void A_refused_character_or_a_paste_keeps_to_the_same_rule()
    {
        var state = new TimeInputState(new TimeOnly(19, 0));
        Type(state, "x");                                  // refused: nothing replaced
        Assert.Equal("19:00", state.Text);
        Assert.True(state.Insert("07:30"));
        Assert.Equal("07:30", state.Text);
        Assert.Equal(new TimeOnly(7, 30), state.Value);
    }

    [Fact]
    public void Moving_the_caret_first_edits_the_time_in_place()
    {
        var state = new TimeInputState(new TimeOnly(19, 0));
        state.Handle(new KeyEvent(KeyCode.Backspace));     // "19:0"
        Type(state, "5");
        Assert.Equal("19:05", state.Text);

        state.Value = new TimeOnly(19, 0);
        state.Handle(new KeyEvent(KeyCode.Home));
        Type(state, "0");
        Assert.Equal("019:00", state.Text);                // inserted, not replaced (and not a time)
        Assert.False(state.IsValid);
    }

    [Theory]
    [InlineData("19:00", 19, 0)]
    [InlineData("7:05", 7, 5)]
    [InlineData("07:5", 7, 5)]
    [InlineData("7:5", 7, 5)]
    [InlineData("0:0", 0, 0)]
    [InlineData("7", 7, 0)]
    [InlineData("19", 19, 0)]
    [InlineData("0", 0, 0)]
    [InlineData("930", 9, 30)]
    [InlineData("700", 7, 0)]
    [InlineData("0700", 7, 0)]
    [InlineData("1900", 19, 0)]
    [InlineData("2359", 23, 59)]
    [InlineData("00000405", 4, 5)]
    [InlineData("12345", 23, 45)]
    [InlineData("0000000000001730", 17, 30)]
    public void Typed_text_reads_as_a_time(string text, int hours, int minutes)
    {
        TimeInputState state = Typed(text);
        Assert.True(state.IsValid);
        Assert.Equal(new TimeOnly(hours, minutes), state.Value);
    }

    [Theory]
    [InlineData("2400")]
    [InlineData("0760")]
    [InlineData("24")]
    [InlineData("960")]
    [InlineData("1:2:3")]
    [InlineData(":")]
    [InlineData("::")]
    [InlineData(":30")]     // a leading ':' has no hours
    [InlineData("7:")]      // a trailing ':' has no minutes
    [InlineData("123:00")]  // 1–2 digits each side of a ':'
    [InlineData("12:005")]
    [InlineData("25:00")]
    [InlineData("7:60")]
    public void Text_that_is_not_a_time_is_invalid_and_keeps_the_last_value(string text)
    {
        Assert.False(Typed(text).IsValid);

        var state = new TimeInputState(new TimeOnly(8, 15));
        state.Input.SelectAll();
        Assert.True(state.Insert(text));           // whole, so no prefix of it counts as a time on the way
        Assert.Equal(text, state.Text);
        Assert.False(state.IsValid);
        Assert.Equal(new TimeOnly(8, 15), state.Value);
    }

    [Fact]
    public void Empty_text_is_a_valid_null()
    {
        var state = new TimeInputState(null);
        Assert.True(state.IsValid);
        Assert.Null(state.Value);
        Assert.Equal("", state.Text);

        state.Value = new TimeOnly(9, 0);
        state.Handle(ClearLine);
        Assert.True(state.IsValid);
        Assert.Null(state.Value);
        state.Commit();
        Assert.Equal("", state.Text);
        Assert.Null(state.Value);
    }

    [Fact]
    public void Only_digits_and_colons_are_taken_up_to_16_characters()
    {
        var state = new TimeInputState(null);
        Type(state, "7a:m 3.0");
        Assert.Equal("7:30", state.Text);
        Assert.True(state.Handle(KeyEvent.Char('q')));     // refused, but used: no shortcut fires
        Assert.Equal(new TimeOnly(7, 30), state.Value);

        state.Handle(ClearLine);
        Type(state, "00000000000014560789");
        Assert.Equal("0000000000001456", state.Text);      // 16 characters
        Assert.Equal(new TimeOnly(14, 56), state.Value);   // the last four digits
        Assert.False(state.Insert("1"));
        state.Input.MoveCaret(4);
        state.Input.MoveCaret(8, extend: true);
        Assert.True(state.Insert("0000"));                 // in place of a selection, it still fits
        Assert.False(state.Handle(new KeyEvent(KeyCode.Tab)));
    }

    [Fact]
    public void Paste_goes_in_whole_or_not_at_all()
    {
        var state = new TimeInputState(null);
        Assert.False(state.Insert("7am"));
        Assert.Equal("", state.Text);
        Assert.False(state.Insert("07:00 pm"));
        Assert.False(state.Insert("   "));
        Assert.True(state.Insert("  07:00\n"));            // surrounding white space is dropped
        Assert.Equal("07:00", state.Text);
        Assert.Equal(new TimeOnly(7, 0), state.Value);
        Assert.True(state.Input.Undo());                   // a paste is one undo step
        Assert.Equal("", state.Text);
    }

    [Fact]
    public void Enter_writes_valid_text_as_hh_mm_in_one_undo_step()
    {
        var state = new TimeInputState(null);
        Type(state, "0700");
        Assert.Equal("0700", state.Text);                  // never rewritten while typing
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.Equal("07:00", state.Text);
        Assert.Equal(new TimeOnly(7, 0), state.Value);
        Assert.True(state.Input.Undo());
        Assert.Equal("0700", state.Text);
        Assert.True(state.Input.Undo());                   // the typing, as before
        Assert.Equal("", state.Text);

        state = Typed("00000405");
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.Equal("04:05", state.Text);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Enter)));   // already HH:mm: still used, no new undo step
        Assert.True(state.Input.Undo());
        Assert.Equal("00000405", state.Text);

        state = Typed("7");
        state.Handle(new KeyEvent(KeyCode.Enter));
        Assert.Equal("07:00", state.Text);

        // Invalid or empty text: nothing to write, so Enter is left for the app.
        state = Typed("2400");
        Assert.False(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.Equal("2400", state.Text);
        Assert.False(new TimeInputState(null).Handle(new KeyEvent(KeyCode.Enter)));
    }

    [Fact]
    public void Commit_writes_valid_text_and_puts_invalid_text_back()
    {
        TimeInputState state = Typed("930");
        state.Commit();
        Assert.Equal("09:30", state.Text);
        Assert.True(state.Input.Undo());                   // one undo step
        Assert.Equal("930", state.Text);
        state.Input.Redo();
        state.Handle(new KeyEvent(KeyCode.End));           // the caret moved: typing adds to the time

        Type(state, "9");                                  // "09:309"
        Assert.False(state.IsValid);
        Assert.Equal(new TimeOnly(9, 30), state.Value);
        state.Commit();
        Assert.Equal("09:30", state.Text);
        Assert.True(state.IsValid);
        Assert.True(state.Input.Undo());
        Assert.Equal("09:309", state.Text);

        state = new TimeInputState(null);
        state.Insert("2400");                              // no valid time since it was empty
        state.Commit();
        Assert.Equal("", state.Text);
        Assert.True(state.IsValid);
        Assert.Null(state.Value);

        state = new TimeInputState(new TimeOnly(10, 0));
        state.Commit();                                    // already HH:mm: nothing to undo
        Assert.False(state.Input.CanUndo);
    }

    [Fact]
    public void Out_of_range_times_are_invalid()
    {
        var state = new TimeInputState(null, min: new TimeOnly(9, 0), max: new TimeOnly(17, 30));
        Type(state, "830");
        Assert.False(state.IsValid);
        Assert.Null(state.Value);
        state.Handle(ClearLine);
        Type(state, "1731");
        Assert.False(state.IsValid);
        state.Handle(new KeyEvent(KeyCode.Backspace));
        Type(state, "0");
        Assert.True(state.IsValid);
        Assert.Equal(new TimeOnly(17, 30), state.Value);
    }

    [Fact]
    public void Up_and_down_step_from_the_value_and_clamp_without_wrapping()
    {
        var state = new TimeInputState(new TimeOnly(9, 10));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Up)));
        Assert.Equal(new TimeOnly(9, 25), state.Value);   // no snapping to the step
        Assert.Equal("09:25", state.Text);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Down)));
        state.Handle(new KeyEvent(KeyCode.Down));
        Assert.Equal(new TimeOnly(8, 55), state.Value);

        Assert.True(state.Handle(new KeyEvent(KeyCode.PageUp)));
        Assert.Equal(new TimeOnly(9, 55), state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.PageDown)));
        state.Handle(new KeyEvent(KeyCode.PageDown));
        Assert.Equal(new TimeOnly(7, 55), state.Value);

        state.Value = new TimeOnly(23, 45);
        state.Handle(new KeyEvent(KeyCode.Up));
        Assert.Equal(new TimeOnly(23, 59), state.Value);  // Max, not 00:00
        state.Handle(new KeyEvent(KeyCode.PageUp));
        Assert.Equal(new TimeOnly(23, 59), state.Value);

        state.Value = new TimeOnly(0, 10);
        state.Handle(new KeyEvent(KeyCode.Down));
        Assert.Equal(new TimeOnly(0, 0), state.Value);    // Min, not 23:55
        state.Handle(new KeyEvent(KeyCode.PageDown));
        Assert.Equal(new TimeOnly(0, 0), state.Value);
        Assert.Equal("00:00", state.Text);
        Assert.True(state.Input.Undo());                   // a step is one undo; steps at the limit are none
        Assert.Equal("00:10", state.Text);
    }

    [Fact]
    public void Steps_start_from_min_without_a_value_and_from_the_last_good_one_while_invalid()
    {
        var state = new TimeInputState(null, min: new TimeOnly(8, 0), max: new TimeOnly(18, 0), step: 30);
        state.Handle(new KeyEvent(KeyCode.Up));
        Assert.Equal(new TimeOnly(8, 30), state.Value);
        Assert.True(state.IsValid);

        state = new TimeInputState(null, min: new TimeOnly(8, 0), max: new TimeOnly(18, 0), step: 30);
        state.Handle(new KeyEvent(KeyCode.Down));
        Assert.Equal(new TimeOnly(8, 0), state.Value);

        state = new TimeInputState(null);
        state.Handle(new KeyEvent(KeyCode.PageUp));
        Assert.Equal(new TimeOnly(1, 0), state.Value);     // from 00:00

        state.Value = new TimeOnly(12, 0);
        state.Handle(new KeyEvent(KeyCode.End));
        Type(state, "9");                                  // "12:009": invalid
        state.Handle(new KeyEvent(KeyCode.Down));
        Assert.Equal("11:45", state.Text);
        Assert.True(state.IsValid);
    }

    [Fact]
    public void The_constructor_checks_the_range_and_the_step()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeInputState(null, min: new TimeOnly(22, 0), max: new TimeOnly(6, 0)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TimeInputState(null, step: 0));
        var state = new TimeInputState(null);
        Assert.Equal(new TimeOnly(0, 0), state.Min);
        Assert.Equal(new TimeOnly(23, 59), state.Max);
        Assert.Equal(15, state.Step);
    }

    [Fact]
    public void Setting_the_value_drops_seconds_clamps_and_replaces_the_text()
    {
        var state = new TimeInputState(new TimeOnly(6, 0), min: new TimeOnly(8, 0), max: new TimeOnly(18, 0));
        Assert.Equal(new TimeOnly(8, 0), state.Value);
        Assert.Equal("08:00", state.Text);
        state.Value = new TimeOnly(12, 34, 56);
        Assert.Equal(new TimeOnly(12, 34), state.Value);
        Assert.Equal("12:34", state.Text);
        Assert.False(state.Input.CanUndo);
        state.Value = null;
        Assert.Equal("", state.Text);
        Assert.True(state.IsValid);
    }

    [Fact]
    public void Undo_restores_the_text_and_the_value()
    {
        var state = new TimeInputState(null);
        Type(state, "17");
        Type(state, "30");
        Assert.Equal(new TimeOnly(17, 30), state.Value);
        Assert.True(state.Handle(KeyEvent.Char('z', Modifiers.Ctrl)));
        Assert.Equal("", state.Text);
        Assert.Null(state.Value);
        state.Handle(KeyEvent.Char('y', Modifiers.Ctrl));
        Assert.Equal(new TimeOnly(17, 30), state.Value);
    }

    [Fact]
    public void Draws_the_text_with_its_styles()
    {
        var buffer = new CellBuffer(10, 1);
        var state = new TimeInputState(new TimeOnly(7, 5));
        buffer.Render(new TimeInput { Style = Body }, buffer.Area, ref state);
        Assert.Equal("07:05     ", buffer.RowText(0));
        Assert.Equal(Body, buffer[0, 0].Style);
        Assert.Equal(Body, buffer[9, 0].Style);           // the whole row is erased with the style
        Assert.False(buffer.CursorVisible);
        Assert.Equal(new Rect(0, 0, 10, 1), state.Area);

        buffer.Render(new TimeInput { Style = Body, FocusedStyle = Focus, Focused = true }, buffer.Area, ref state);
        Assert.Equal(Body.Patch(Focus), buffer[0, 0].Style);
        Assert.Equal(Body.Patch(Focus), buffer[9, 0].Style);
        Assert.True(buffer.CursorVisible);
        Assert.Equal(5, buffer.CursorX);

        state.Handle(new KeyEvent(KeyCode.End));
        Type(state, "9");
        buffer = new CellBuffer(10, 1);
        buffer.Render(new TimeInput { Style = Body, InvalidStyle = Invalid }, buffer.Area, ref state);
        Assert.Equal("07:059    ", buffer.RowText(0));
        Assert.Equal(Body.Patch(Invalid), buffer[0, 0].Style);
        Assert.Equal(Body.Patch(Invalid), buffer[9, 0].Style);
        state.Commit();
        buffer = new CellBuffer(10, 1);
        buffer.Render(new TimeInput { Style = Body, InvalidStyle = Invalid }, buffer.Area, ref state);
        Assert.Equal("07:05     ", buffer.RowText(0));
        Assert.Equal(Body, buffer[0, 0].Style);
    }

    [Fact]
    public void Draws_the_placeholder_and_the_selection()
    {
        var buffer = new CellBuffer(8, 1);
        var state = new TimeInputState(null);
        buffer.Render(new TimeInput { Style = Body, Placeholder = "hh:mm", PlaceholderStyle = Hint }, buffer.Area, ref state);
        Assert.Equal("hh:mm   ", buffer.RowText(0));
        Assert.Equal(Body.Patch(Hint), buffer[0, 0].Style);

        state.Value = new TimeOnly(12, 0);
        state.Input.Select(0, 2);
        buffer.Render(new TimeInput { Style = Body, SelectionStyle = Selected, Focused = true }, buffer.Area, ref state);
        Assert.Equal("12:00   ", buffer.RowText(0));
        Assert.Equal(Body.Patch(Selected), buffer[0, 0].Style);
        Assert.Equal(Body.Patch(Selected), buffer[1, 0].Style);
        Assert.Equal(Body, buffer[2, 0].Style);
    }

    [Fact]
    public void A_click_places_the_caret_a_drag_selects_and_the_wheel_steps()
    {
        var buffer = new CellBuffer(12, 2);
        var state = new TimeInputState(new TimeOnly(10, 30), max: new TimeOnly(10, 45));
        buffer.Render(new TimeInput { Focused = true }, new Rect(2, 1, 8, 1), ref state);
        Assert.True(state.HandleMouse(Click(3, 1)));
        Assert.Equal(1, state.Input.Caret);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.Drag, MouseButton.Left, 6, 1, Modifiers.None)));
        Assert.Equal(1, state.Input.SelectionStart);
        Assert.Equal(4, state.Input.SelectionEnd);
        state.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 6, 1, Modifiers.None));
        Assert.True(state.HandleMouse(Click(9, 1)));
        Assert.Equal(5, state.Input.Caret);                // past the text: at its end
        state.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 9, 1, Modifiers.None));
        Assert.False(state.HandleMouse(Click(3, 0)));      // above it

        Assert.True(state.HandleMouse(Wheel(MouseKind.ScrollUp, 4, 1)));
        Assert.Equal(new TimeOnly(10, 45), state.Value);
        state.HandleMouse(Wheel(MouseKind.ScrollUp, 4, 1));
        Assert.Equal(new TimeOnly(10, 45), state.Value);   // Max
        Assert.True(state.HandleMouse(Wheel(MouseKind.ScrollDown, 4, 1)));
        Assert.Equal(new TimeOnly(10, 30), state.Value);
        Assert.False(state.HandleMouse(Wheel(MouseKind.ScrollDown, 4, 0)));
        Assert.Equal(new TimeOnly(10, 30), state.Value);

        var empty = new TimeInputState(null, min: new TimeOnly(9, 0));
        buffer.Render(new TimeInput(), new Rect(2, 1, 8, 1), ref empty);
        empty.HandleMouse(Wheel(MouseKind.ScrollUp, 4, 1));
        Assert.Equal(new TimeOnly(9, 15), empty.Value);    // from Min
    }
}
