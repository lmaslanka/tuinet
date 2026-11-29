using Tuinet.Widgets;

namespace Tuinet.Tests;

public class NumberInputTests
{
    private static readonly Style Body = new(Color.White, Color.Default);
    private static readonly Style Invalid = new(Color.Red, Color.Default);

    private static void Type(NumberInputState state, string text)
    {
        foreach (char c in text)
        {
            state.Handle(KeyEvent.Char(c));
        }
    }

    private static MouseEvent Click(int x, int y = 0) => new(MouseKind.Down, MouseButton.Left, x, y, Modifiers.None);

    [Fact]
    public void Draws_right_aligned_with_a_column_for_the_caret()
    {
        var buffer = new CellBuffer(8, 1);
        var state = new NumberInputState(42);
        buffer.Render(new NumberInput { Style = Body }, buffer.Area, ref state);
        Assert.Equal("     42 ", buffer.RowText(0));
        Assert.Equal(Body, buffer[0, 0].Style);    // the whole row is erased with the style

        buffer.Render(new NumberInput { Focused = true }, buffer.Area, ref state);
        Assert.True(buffer.CursorVisible);
        Assert.Equal(7, buffer.CursorX);           // after the last digit

        buffer.Render(new NumberInput { Alignment = Alignment.Left }, buffer.Area, ref state);
        Assert.Equal("42      ", buffer.RowText(0));
        buffer.Render(new NumberInput { Alignment = Alignment.Center }, buffer.Area, ref state);
        Assert.Equal("  42    ", buffer.RowText(0));   // the digits and the caret column, centered
    }

    [Fact]
    public void Takes_digits_and_refuses_other_characters()
    {
        var state = new NumberInputState(0, min: 0, max: 999);
        state.Handle(new KeyEvent(KeyCode.Backspace));
        Assert.False(state.IsValid);                       // empty
        Type(state, "1a2.3");
        Assert.Equal("123", state.Text);
        Assert.True(state.IsValid);
        Assert.Equal(123, state.Value);
        Assert.True(state.Handle(KeyEvent.Char('q')));     // refused, but used: no shortcut fires
        Assert.False(state.Handle(new KeyEvent(KeyCode.Enter)));
        Assert.False(state.Handle(new KeyEvent(KeyCode.Tab)));
    }

    [Fact]
    public void A_minus_only_at_the_start_and_only_when_the_range_is_negative()
    {
        var positive = new NumberInputState(5, min: 0);
        positive.Input.MoveCaret(0);
        Type(positive, "-");
        Assert.Equal("5", positive.Text);

        var signed = new NumberInputState(5, min: -10, max: 10);
        Type(signed, "-");                                 // the caret is at the end
        Assert.Equal("5", signed.Text);
        signed.Input.MoveCaret(0);
        Type(signed, "-");
        Assert.Equal("-5", signed.Text);
        Assert.Equal(-5, signed.Value);
        signed.Input.MoveCaret(0);
        Type(signed, "-1");                                // no second minus, no digit before it
        Assert.Equal("-5", signed.Text);

        signed.Input.SelectAll();
        Type(signed, "-");
        Assert.Equal("-", signed.Text);
        Assert.False(signed.IsValid);
        Assert.Equal(-5, signed.Value);                    // the last valid one
    }

    [Fact]
    public void Out_of_range_text_is_invalid_until_commit()
    {
        var state = new NumberInputState(50, min: 0, max: 100);
        Type(state, "0");
        Assert.Equal("500", state.Text);
        Assert.False(state.IsValid);
        Assert.Equal(50, state.Value);

        var buffer = new CellBuffer(6, 1);
        buffer.Render(new NumberInput { Style = Body, InvalidStyle = Invalid }, buffer.Area, ref state);
        Assert.Equal(Body.Patch(Invalid), buffer[3, 0].Style);

        state.Commit();
        Assert.Equal("50", state.Text);
        Assert.True(state.IsValid);
        buffer.Render(new NumberInput { Style = Body, InvalidStyle = Invalid }, buffer.Area, ref state);
        Assert.Equal(Body, buffer[3, 0].Style);

        state.Input.MoveCaret(0);
        Type(state, "00");
        Assert.Equal("0050", state.Text);
        Assert.True(state.IsValid);
        state.Commit();                                    // written plainly
        Assert.Equal("50", state.Text);
    }

    [Fact]
    public void Up_and_down_step_from_the_last_valid_value_and_clamp()
    {
        var state = new NumberInputState(8, min: 0, max: 20, step: 5);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Up)));
        Assert.Equal(13, state.Value);
        Assert.Equal("13", state.Text);
        state.Handle(new KeyEvent(KeyCode.Up));
        state.Handle(new KeyEvent(KeyCode.Up));
        Assert.Equal(20, state.Value);
        Type(state, "9");                                  // "209": invalid
        state.Handle(new KeyEvent(KeyCode.Down));
        Assert.Equal("15", state.Text);
        Assert.True(state.IsValid);
        for (int i = 0; i < 5; i++)
        {
            state.Handle(new KeyEvent(KeyCode.Down));
        }

        Assert.Equal(0, state.Value);
        Assert.True(state.Input.Undo());                   // a step is one undo; steps at the limit are none
        Assert.Equal("5", state.Text);
    }

    [Fact]
    public void Paste_is_taken_whole_or_not_at_all()
    {
        var state = new NumberInputState(1, min: 0, max: 9999);
        Assert.False(state.Insert("12abc"));
        Assert.Equal("1", state.Text);
        Assert.True(state.Insert(" 23\n"));               // surrounding white space is dropped
        Assert.Equal("123", state.Text);
        Assert.Equal(123, state.Value);
        Assert.False(state.Insert("99999999999999999"));   // too long for any int
        state.Input.SelectAll();
        Assert.True(state.Insert("7"));
        Assert.Equal(7, state.Value);
    }

    [Fact]
    public void Undo_restores_the_text_and_the_value()
    {
        var state = new NumberInputState(4, min: 0, max: 1000);
        Type(state, "25");
        Assert.Equal(425, state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Char, new System.Text.Rune('z'), Modifiers.Ctrl)));
        Assert.Equal("4", state.Text);
        Assert.Equal(4, state.Value);
        state.Handle(new KeyEvent(KeyCode.Char, new System.Text.Rune('y'), Modifiers.Ctrl));
        Assert.Equal(425, state.Value);
    }

    [Fact]
    public void Setting_the_value_clamps_and_replaces_the_text()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumberInputState(0, min: 5, max: 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new NumberInputState(0, step: 0));
        var state = new NumberInputState(-50, min: 0, max: 10);
        Assert.Equal(0, state.Value);
        state.Value = 12;
        Assert.Equal("10", state.Text);
        Assert.False(state.Input.CanUndo);
        Assert.Equal("-2147483648", new NumberInputState(int.MinValue).Text);
    }

    [Fact]
    public void A_click_left_of_the_digits_puts_the_caret_at_the_start_and_the_wheel_steps()
    {
        var buffer = new CellBuffer(10, 2);
        var state = new NumberInputState(123, min: 0, max: 200);
        buffer.Render(new NumberInput { Focused = true }, new Rect(0, 1, 10, 1), ref state);   // "      123 "
        Assert.True(state.HandleMouse(Click(1, 1)));
        Assert.Equal(0, state.Input.Caret);
        state.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 1, 1, Modifiers.None));
        Assert.True(state.HandleMouse(Click(7, 1)));
        Assert.Equal(1, state.Input.Caret);
        state.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 7, 1, Modifiers.None));
        Assert.False(state.HandleMouse(Click(3, 0)));      // above it

        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollUp, MouseButton.None, 2, 1, Modifiers.None)));
        Assert.Equal(124, state.Value);
        Assert.True(state.HandleMouse(new MouseEvent(MouseKind.ScrollDown, MouseButton.None, 2, 1, Modifiers.None)));
        Assert.Equal(123, state.Value);
    }
}
