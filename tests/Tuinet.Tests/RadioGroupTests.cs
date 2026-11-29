using Tuinet.Widgets;

namespace Tuinet.Tests;

public class RadioGroupTests
{
    private static readonly string[] Sizes = ["small", "medium", "large"];   // 9, 10, 9 wide with "( ) "
    private static readonly Style Body = new(Color.White, Color.Default);
    private static readonly Style Focus = new(Color.Blue, Color.Default, Attr.Bold);
    private static readonly Style Dot = new(Color.Green, Color.Default);
    private static readonly Style Empty = new(Color.Default, Color.Default, Attr.Dim);

    private static RadioGroup Group(bool horizontal = false, bool focused = false) => new(Sizes)
    {
        Direction = horizontal ? Direction.Horizontal : Direction.Vertical,
        Focused = focused,
        Style = Body,
        FocusedStyle = Focus,
        SelectedStyle = Dot,
        UnselectedStyle = Empty,
    };

    private static string[] Rows(CellBuffer buffer) => [.. Enumerable.Range(0, buffer.Height).Select(buffer.RowText)];

    private static KeyEvent Key(KeyCode code) => new(code);

    private static MouseEvent Click(int x, int y) => new(MouseKind.Down, MouseButton.Left, x, y, Modifiers.None);

    [Fact]
    public void Vertical_draws_one_option_per_row()
    {
        var buffer = new CellBuffer(12, 4);
        var state = new RadioState(1);
        buffer.Render(Group(), buffer.Area, ref state);
        Assert.Equal(
        [
            "( ) small   ",
            "(•) medium  ",
            "( ) large   ",
            "            ",
        ], Rows(buffer));
        Assert.Equal(Body.Patch(Empty), buffer[0, 0].Style);   // unselected symbol
        Assert.Equal(Body.Patch(Dot), buffer[1, 1].Style);     // selected symbol
        Assert.Equal(Body, buffer[4, 1].Style);                // labels in the plain style
        Assert.Equal(Body, buffer[4, 0].Style);
        Assert.Equal(buffer.Area, state.Area);
        Assert.Equal(10, Group().Width);
    }

    [Fact]
    public void Horizontal_draws_one_row_with_spacing()
    {
        var buffer = new CellBuffer(34, 1);
        var state = new RadioState(2);
        buffer.Render(Group(horizontal: true), buffer.Area, ref state);
        Assert.Equal("( ) small  ( ) medium  (•) large  ", buffer.RowText(0));
        Assert.Equal(32, Group(horizontal: true).Width);
        Assert.Equal(28, (Group(horizontal: true) with { Spacing = -1 }).Width);   // negative spacing is none
    }

    [Fact]
    public void Focus_styles_only_the_selected_option_or_the_first_when_none_is()
    {
        var buffer = new CellBuffer(12, 3);
        var state = new RadioState(2);
        buffer.Render(Group(focused: true), buffer.Area, ref state);
        Assert.Equal(Body.Patch(Focus), buffer[4, 2].Style);
        Assert.Equal(Body.Patch(Focus).Patch(Dot), buffer[1, 2].Style);
        Assert.Equal(Body, buffer[4, 0].Style);

        state.Selected = -1;
        buffer.Render(Group(focused: true), buffer.Area, ref state);
        Assert.Equal("( ) small   ", buffer.RowText(0));                 // nothing chosen
        Assert.Equal(Body.Patch(Focus), buffer[4, 0].Style);             // but focus shows where the keys start
        Assert.Equal(Body, buffer[4, 2].Style);
    }

    [Fact]
    public void Custom_symbols_of_different_widths()
    {
        var buffer = new CellBuffer(20, 1);
        var state = new RadioState(0);
        var group = new RadioGroup(Sizes) { Direction = Direction.Horizontal, Spacing = 1, SelectedSymbol = "●", UnselectedSymbol = "◯ ·" };
        buffer.Render(group, buffer.Area, ref state);
        Assert.Equal("● small ◯ · medium  ", buffer.RowText(0));        // "large" doesn't fit whole: dropped
        Assert.Equal(1, group.OptionAt(9, 0, state));
        Assert.Equal(-1, group.OptionAt(18, 0, state));
    }

    [Fact]
    public void Vertical_cuts_long_labels_and_leaves_out_rows_that_dont_fit()
    {
        var buffer = new CellBuffer(8, 2);
        var state = new RadioState(2);
        buffer.Render(Group(), buffer.Area, ref state);
        Assert.Equal(["( ) sma…", "( ) med…"], Rows(buffer));
        Assert.Equal(-1, Group().OptionAt(0, 2, state));
    }

    [Fact]
    public void A_selection_past_the_options_is_clamped()
    {
        var buffer = new CellBuffer(12, 3);
        var state = new RadioState(7);
        buffer.Render(Group(), buffer.Area, ref state);
        Assert.Equal(2, state.Selected);

        state.Selected = 0;
        buffer.Render(new RadioGroup([]), buffer.Area, ref state);
        Assert.Equal(-1, state.Selected);
    }

    [Theory]
    [InlineData(false, KeyCode.Down, KeyCode.Up)]
    [InlineData(true, KeyCode.Right, KeyCode.Left)]
    public void Arrows_along_the_direction_move_without_wrapping(bool horizontal, KeyCode next, KeyCode previous)
    {
        var buffer = new CellBuffer(40, 3);
        var state = new RadioState(0);
        buffer.Render(Group(horizontal), buffer.Area, ref state);

        Assert.False(state.Handle(Key(previous), 3));   // at the start: the key is left for the focus ring
        Assert.Equal(0, state.Selected);
        Assert.True(state.Handle(Key(next), 3));
        Assert.True(state.Handle(Key(next), 3));
        Assert.Equal(2, state.Selected);
        Assert.False(state.Handle(Key(next), 3));       // at the end
        Assert.Equal(2, state.Selected);
        Assert.True(state.Handle(Key(previous), 3));
        Assert.Equal(1, state.Selected);

        KeyCode across = horizontal ? KeyCode.Down : KeyCode.Right;   // the other axis isn't the group's
        Assert.False(state.Handle(Key(across), 3));
        Assert.Equal(1, state.Selected);
    }

    [Fact]
    public void Vim_keys_follow_the_direction()
    {
        var buffer = new CellBuffer(40, 3);
        var vertical = new RadioState(0);
        buffer.Render(Group(), buffer.Area, ref vertical);
        Assert.True(vertical.Handle(KeyEvent.Char('j'), 3));
        Assert.False(vertical.Handle(KeyEvent.Char('l'), 3));
        Assert.True(vertical.Handle(KeyEvent.Char('k'), 3));
        Assert.Equal(0, vertical.Selected);

        var horizontal = new RadioState(0);
        buffer.Render(Group(horizontal: true), buffer.Area, ref horizontal);
        Assert.True(horizontal.Handle(KeyEvent.Char('l'), 3));
        Assert.False(horizontal.Handle(KeyEvent.Char('j'), 3));
        Assert.True(horizontal.Handle(KeyEvent.Char('h'), 3));
        Assert.Equal(0, horizontal.Selected);
    }

    [Fact]
    public void Home_end_and_digits_jump()
    {
        var state = new RadioState(1);
        Assert.True(state.Handle(Key(KeyCode.End), 3));
        Assert.Equal(2, state.Selected);
        Assert.True(state.Handle(Key(KeyCode.Home), 3));
        Assert.Equal(0, state.Selected);
        Assert.True(state.Handle(KeyEvent.Char('2'), 3));
        Assert.Equal(1, state.Selected);
        Assert.False(state.Handle(KeyEvent.Char('4'), 3));   // no fourth option
        Assert.False(state.Handle(KeyEvent.Char('0'), 3));
        Assert.False(state.Handle(KeyEvent.Char('3', Modifiers.Alt), 3));
        Assert.Equal(1, state.Selected);
    }

    [Fact]
    public void Nothing_selected_starts_at_the_first_option()
    {
        var state = new RadioState(-1);
        Assert.False(state.Handle(Key(KeyCode.Up), 3));
        Assert.Equal(-1, state.Selected);
        Assert.True(state.Handle(Key(KeyCode.Down), 3));
        Assert.Equal(0, state.Selected);
    }

    [Fact]
    public void No_options_selects_nothing()
    {
        var state = new RadioState(1);
        Assert.False(state.Handle(Key(KeyCode.Down), 0));
        Assert.Equal(-1, state.Selected);
    }

    [Fact]
    public void A_click_on_a_symbol_or_label_selects_that_option()
    {
        var buffer = new CellBuffer(34, 2);
        var state = new RadioState(0);
        RadioGroup group = Group(horizontal: true);
        buffer.Render(group, new Rect(0, 1, 34, 1), ref state);   // "( ) small  ( ) medium  (•) large"

        Assert.Equal(0, group.OptionAt(0, 1, state));
        Assert.Equal(0, group.OptionAt(8, 1, state));
        Assert.Equal(-1, group.OptionAt(9, 1, state));              // the gap
        Assert.Equal(1, group.OptionAt(11, 1, state));
        Assert.Equal(2, group.OptionAt(31, 1, state));
        Assert.Equal(-1, group.OptionAt(32, 1, state));             // past the last
        Assert.Equal(-1, group.OptionAt(11, 0, state));             // outside the area

        Assert.True(group.HandleMouse(Click(20, 1), ref state));
        Assert.Equal(1, state.Selected);
        Assert.False(group.HandleMouse(Click(10, 1), ref state));
        Assert.False(group.HandleMouse(new MouseEvent(MouseKind.Move, MouseButton.None, 25, 1, Modifiers.None), ref state));
        Assert.Equal(1, state.Selected);
    }

    [Fact]
    public void Vertical_clicks_hit_the_drawn_option_only()
    {
        var buffer = new CellBuffer(14, 4);
        var state = new RadioState(0);
        RadioGroup group = Group();
        buffer.Render(group, new Rect(2, 0, 12, 4), ref state);
        Assert.Equal(2, group.OptionAt(2, 2, state));
        Assert.Equal(2, group.OptionAt(10, 2, state));
        Assert.Equal(-1, group.OptionAt(11, 2, state));   // right of "( ) large"
        Assert.Equal(-1, group.OptionAt(2, 3, state));    // below the last option
        Assert.Equal(-1, group.OptionAt(1, 0, state));    // left of the area

        Assert.True(group.HandleMouse(Click(6, 1), ref state));
        Assert.Equal(1, state.Selected);
    }

    [Fact]
    public void A_horizontal_group_too_narrow_drops_trailing_options()
    {
        var buffer = new CellBuffer(24, 1);
        var state = new RadioState(0);
        RadioGroup group = Group(horizontal: true);
        buffer.Render(group, buffer.Area, ref state);
        Assert.Equal("(•) small  ( ) medium   ", buffer.RowText(0));
        Assert.Equal(-1, group.OptionAt(23, 0, state));
        Assert.False(group.HandleMouse(Click(23, 0), ref state));

        buffer.Clear();
        buffer.Render(group, new Rect(0, 0, 6, 1), ref state);    // even the first doesn't fit: it is cut
        Assert.Equal("(•) s…", buffer.RowText(0)[..6]);
        Assert.Equal(0, group.OptionAt(5, 0, state));
    }
}
