using System.Text;
using Tuinet.Widgets;

namespace Tuinet.Tests;

public class SplitPaneTests
{
    private static readonly Style Line = new(Color.BrightBlack, Color.Default);
    private static readonly Style Active = new(Color.Blue, Color.Default, Attr.Bold);

    private static MouseEvent Mouse(MouseKind kind, int x, int y = 0) =>
        new(kind, kind is MouseKind.Down or MouseKind.Drag or MouseKind.Up ? MouseButton.Left : MouseButton.None, x, y, Modifiers.None);

    private static (Rect First, Rect Second) Lay(SplitPane pane, Rect area, ref SplitState state, CellBuffer? buffer = null)
    {
        buffer ??= new CellBuffer(Math.Max(1, area.Right), Math.Max(1, area.Bottom));
        pane.Render(area, buffer, ref state, out Rect first, out Rect second);
        return (first, second);
    }

    [Theory]
    [InlineData(500, 0, 50, 51, 49)]     // 99 cells for the panes: half rounds up
    [InlineData(700, 0, 69, 70, 30)]
    [InlineData(0, 0, 1, 2, 98)]         // the minimums (1 each) win over the share
    [InlineData(1000, 0, 98, 99, 1)]
    [InlineData(250, 0, 25, 26, 74)]
    public void Side_by_side_the_share_sets_the_first_pane_width(int permille, int x, int firstWidth, int secondX, int secondWidth)
    {
        var state = new SplitState(permille);
        var (first, second) = Lay(new SplitPane(), new Rect(x, 0, 100, 5), ref state);
        Assert.Equal(new Rect(x, 0, firstWidth, 5), first);
        Assert.Equal(new Rect(secondX, 0, secondWidth, 5), second);
        Assert.Equal(new Rect(x + firstWidth, 0, 1, 5), state.Divider);
    }

    [Fact]
    public void Stacked_the_share_sets_the_first_pane_height()
    {
        var state = new SplitState(300);
        var buffer = new CellBuffer(6, 21);
        var (first, second) = Lay(new SplitPane { Direction = Direction.Vertical, DividerStyle = Line }, buffer.Area, ref state, buffer);
        Assert.Equal(new Rect(0, 0, 6, 6), first);       // 20 cells for the panes: 30 % is 6
        Assert.Equal(new Rect(0, 7, 6, 14), second);
        Assert.Equal("──────", buffer.RowText(6));
        Assert.Equal(Line, buffer[0, 6].Style);
    }

    [Fact]
    public void A_wide_divider_draws_its_line_in_the_middle_and_leaves_the_padding()
    {
        var buffer = new CellBuffer(13, 2);
        buffer.Fill(buffer.Area, Cell.Blank(new Style(Color.Default, Color.Red)));
        var state = new SplitState();
        var (first, second) = Lay(new SplitPane { DividerWidth = 3 }, buffer.Area, ref state, buffer);
        Assert.Equal(new Rect(0, 0, 5, 2), first);
        Assert.Equal(new Rect(8, 0, 5, 2), second);
        Assert.Equal("      │      ", buffer.RowText(0));
        Assert.Equal(Color.Red, buffer[6, 0].Style.Bg);    // default colors keep the ones under the line
        Assert.Equal(new Rect(5, 0, 3, 2), state.Divider);  // the whole divider is the handle
    }

    [Fact]
    public void Without_a_divider_the_first_pane_edge_is_the_handle()
    {
        var buffer = new CellBuffer(10, 1);
        var state = new SplitState();
        var (first, second) = Lay(new SplitPane { DividerWidth = 0 }, buffer.Area, ref state, buffer);
        Assert.Equal(new Rect(0, 0, 5, 1), first);
        Assert.Equal(new Rect(5, 0, 5, 1), second);
        Assert.Equal(new Rect(4, 0, 1, 1), state.Divider);
        Assert.Equal("          ", buffer.RowText(0));

        // Grabbed on that column and dragged: the edge follows the pointer.
        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 4)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 6)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Up, 6)));
        (first, _) = Lay(new SplitPane { DividerWidth = 0 }, buffer.Area, ref state, buffer);
        Assert.Equal(7, first.Width);
    }

    [Fact]
    public void Minimums_win_over_the_share_without_changing_it()
    {
        var state = new SplitState(900);
        var pane = new SplitPane { MinSecond = 30 };
        var (first, second) = Lay(pane, new Rect(0, 0, 81, 3), ref state);
        Assert.Equal(50, first.Width);
        Assert.Equal(30, second.Width);
        Assert.Equal(900, state.Permille);

        // Wider again: the share applies once it leaves room for the minimum.
        (first, second) = Lay(pane, new Rect(0, 0, 401, 3), ref state);
        Assert.Equal(360, first.Width);
        Assert.Equal(40, second.Width);

        state.Permille = 50;
        (first, _) = Lay(pane with { MinFirst = 20 }, new Rect(0, 0, 101, 3), ref state);
        Assert.Equal(20, first.Width);
    }

    [Fact]
    public void A_resize_keeps_the_share()
    {
        var state = new SplitState(250);
        Assert.Equal(20, Lay(new SplitPane(), new Rect(0, 0, 81, 1), ref state).First.Width);
        Assert.Equal(40, Lay(new SplitPane(), new Rect(0, 0, 161, 1), ref state).First.Width);
        Assert.Equal(10, Lay(new SplitPane(), new Rect(0, 0, 41, 1), ref state).First.Width);
        Assert.Equal(250, state.Permille);
    }

    [Fact]
    public void Too_small_for_both_minimums_the_first_pane_gets_its_own()
    {
        var state = new SplitState(500);
        var pane = new SplitPane { MinFirst = 8, MinSecond = 8 };
        var (first, second) = Lay(pane, new Rect(0, 0, 11, 1), ref state);
        Assert.Equal(8, first.Width);
        Assert.Equal(new Rect(9, 0, 2, 1), second);

        (first, second) = Lay(pane, new Rect(0, 0, 5, 1), ref state);
        Assert.Equal(4, first.Width);    // the divider still takes its cell
        Assert.Equal(0, second.Width);

        (first, second) = Lay(pane, new Rect(0, 0, 0, 0), ref state);
        Assert.True(first.IsEmpty && second.IsEmpty);
        state.Nudge(3);                  // nothing laid out to move
        Assert.False(state.HandleMouse(Mouse(MouseKind.Down, 0)));
    }

    [Fact]
    public void A_default_state_splits_in_half()
    {
        SplitState state = default;
        Assert.Equal(500, state.Permille);
        Assert.Equal(10, Lay(new SplitPane(), new Rect(0, 0, 21, 1), ref state).First.Width);
        state.Permille = 2000;
        Assert.Equal(1000, state.Permille);
        state.Reset();
        Assert.Equal(500, state.Permille);
    }

    [Fact]
    public void Dragging_moves_the_divider_and_stops_at_the_minimums()
    {
        var state = new SplitState();
        var pane = new SplitPane { MinFirst = 5, MinSecond = 10, DividerWidth = 3 };
        var area = new Rect(2, 1, 43, 4);   // 40 cells for the panes, starting at column 2
        Lay(pane, area, ref state);
        Assert.Equal(new Rect(22, 1, 3, 4), state.Divider);

        // Grabbed on its right column: the divider doesn't jump to put that column's left edge under the pointer.
        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 24, 2)));
        Assert.True(state.IsDragging);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 30, 9)));   // off the pane vertically: still dragging
        Assert.Equal(26, Lay(pane, area, ref state).First.Width);
        Assert.Equal(650, state.Permille);

        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 200, 2)));  // past the end: stops at the minimum
        Assert.Equal(30, Lay(pane, area, ref state).First.Width);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, -50, 2)));
        Assert.Equal(5, Lay(pane, area, ref state).First.Width);
        Assert.Equal(125, state.Permille);

        Assert.True(state.HandleMouse(Mouse(MouseKind.Up, 90, 30)));    // released anywhere
        Assert.False(state.IsDragging);
        Assert.False(state.HandleMouse(Mouse(MouseKind.Drag, 30, 2)));
        Assert.Equal(5, Lay(pane, area, ref state).First.Width);

        state.Reset();
        Assert.Equal(20, Lay(pane, area, ref state).First.Width);
    }

    [Fact]
    public void Stacked_drags_follow_the_rows()
    {
        var state = new SplitState();
        var pane = new SplitPane { Direction = Direction.Vertical };
        var area = new Rect(0, 0, 10, 21);
        Lay(pane, area, ref state);
        Assert.Equal(new Rect(0, 10, 10, 1), state.Divider);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 3, 10)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 80, 4)));   // columns don't matter
        Assert.Equal(4, Lay(pane, area, ref state).First.Height);
    }

    [Fact]
    public void Presses_off_the_divider_and_other_buttons_are_ignored()
    {
        var state = new SplitState();
        Lay(new SplitPane(), new Rect(0, 0, 21, 5), ref state);
        Assert.False(state.HandleMouse(Mouse(MouseKind.Down, 9, 2)));
        Assert.False(state.HandleMouse(Mouse(MouseKind.Down, 11, 2)));
        Assert.False(state.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Right, 10, 2, Modifiers.None)));
        Assert.False(state.HandleMouse(Mouse(MouseKind.ScrollDown, 10, 2)));
        Assert.False(state.HandleMouse(Mouse(MouseKind.Drag, 15, 2)));
        Assert.False(state.IsDragging);
        Assert.Equal(500, state.Permille);
    }

    [Fact]
    public void Hovering_or_dragging_uses_the_active_style()
    {
        var buffer = new CellBuffer(21, 3);
        var state = new SplitState();
        var pane = new SplitPane { DividerStyle = Line, ActiveStyle = Active };
        Lay(pane, buffer.Area, ref state, buffer);
        Assert.Equal(Line, buffer[10, 1].Style);

        Assert.True(state.HandleMouse(Mouse(MouseKind.Move, 10, 1)));
        Assert.True(state.IsHovered);
        Lay(pane, buffer.Area, ref state, buffer);
        Assert.Equal(Line.Patch(Active), buffer[10, 1].Style);

        Assert.False(state.HandleMouse(Mouse(MouseKind.Move, 4, 1)));   // a move elsewhere isn't used, so others see it
        Assert.False(state.IsHovered);
        buffer.Clear();
        Lay(pane, buffer.Area, ref state, buffer);
        Assert.Equal(Line, buffer[10, 1].Style);

        state.HandleMouse(Mouse(MouseKind.Down, 10, 1));
        state.HandleMouse(Mouse(MouseKind.Drag, 12, 1));
        buffer.Clear();
        Lay(pane, buffer.Area, ref state, buffer);
        Assert.Equal(Line.Patch(Active), buffer[12, 1].Style);
        state.HandleMouse(Mouse(MouseKind.Up, 3, 1));                    // released off the divider: no longer active
        Assert.False(state.IsHovered);
    }

    [Fact]
    public void Nudge_moves_by_cells_from_the_last_layout()
    {
        var state = new SplitState(500);
        var pane = new SplitPane { MinFirst = 3, MinSecond = 3 };
        var area = new Rect(0, 0, 21, 1);
        Lay(pane, area, ref state);
        state.Nudge(2);
        Assert.Equal(12, Lay(pane, area, ref state).First.Width);
        state.Nudge(-1);
        Assert.Equal(11, Lay(pane, area, ref state).First.Width);
        state.Nudge(100);
        Assert.Equal(17, Lay(pane, area, ref state).First.Width);
        state.Nudge(int.MinValue);
        Assert.Equal(3, Lay(pane, area, ref state).First.Width);
    }

    [Fact]
    public void Every_cell_round_trips_through_the_share()
    {
        // Nudging one cell at a time reaches every width: the per-mille share never rounds a step away.
        foreach (int width in new[] { 7, 80, 333, 999 })
        {
            var state = new SplitState(0);
            var pane = new SplitPane { MinFirst = 0, MinSecond = 0 };
            var area = new Rect(0, 0, width + 1, 1);
            for (int expected = 0; expected <= width; expected++)
            {
                Assert.Equal(expected, Lay(pane, area, ref state).First.Width);
                state.Nudge(1);
            }
        }
    }

    [Theory]
    [InlineData(BorderType.Rounded, "╭───┬───╮", "│   │   │", "╰───┴───╯")]
    [InlineData(BorderType.Double, "╔═══╤═══╗", "║   │   ║", "╚═══╧═══╝")]
    [InlineData(BorderType.Thick, "┏━━━┯━━━┓", "┃   │   ┃", "┗━━━┷━━━┛")]
    [InlineData(BorderType.Dashed, "╭┄┄┄┬┄┄┄╮", "┆   ┆   ┆", "╰┄┄┄┴┄┄┄╯")]
    public void Inside_a_block_the_divider_joins_its_borders(BorderType type, string top, string middle, string bottom)
    {
        var buffer = new CellBuffer(9, 3);
        var state = new SplitState();
        var (first, second) = Lay(new SplitPane { Block = new Block { BorderType = type } }, buffer.Area, ref state, buffer);
        Assert.Equal(new Rect(1, 1, 3, 1), first);
        Assert.Equal(new Rect(5, 1, 3, 1), second);
        Assert.Equal(top, buffer.RowText(0));
        Assert.Equal(middle, buffer.RowText(1));
        Assert.Equal(bottom, buffer.RowText(2));
    }

    [Fact]
    public void Stacked_inside_a_block_the_divider_joins_the_sides()
    {
        var buffer = new CellBuffer(5, 5);
        var state = new SplitState();
        Lay(new SplitPane { Direction = Direction.Vertical, Block = new Block() }, buffer.Area, ref state, buffer);
        Assert.Equal(["┌───┐", "│   │", "├───┤", "│   │", "└───┘"], Enumerable.Range(0, 5).Select(buffer.RowText));
    }

    [Fact]
    public void Without_the_block_s_side_borders_there_are_no_tees()
    {
        var buffer = new CellBuffer(7, 3);
        var state = new SplitState();
        Lay(new SplitPane { Block = new Block { Borders = Borders.Left | Borders.Right } }, buffer.Area, ref state, buffer);
        Assert.Equal(["│  │  │", "│  │  │", "│  │  │"], Enumerable.Range(0, 3).Select(buffer.RowText));
    }

    [Fact]
    public void Nested_splits_are_two_calls()
    {
        var buffer = new CellBuffer(11, 5);
        var outer = new SplitState();
        var inner = new SplitState();
        new SplitPane().Render(buffer.Area, buffer, ref outer, out Rect left, out Rect right);
        new SplitPane { Direction = Direction.Vertical }.Render(right, buffer, ref inner, out Rect top, out Rect bottom);
        buffer.SetString(left.X, left.Y, "L");
        buffer.SetString(top.X, top.Y, "T");
        buffer.SetString(bottom.X, bottom.Y, "B");
        Assert.Equal(["L    │T    ", "     │     ", "     │─────", "     │B    ", "     │     "], Enumerable.Range(0, 5).Select(buffer.RowText));
    }

    [Fact]
    public void Dragging_the_divider_by_a_cell_repaints_only_what_moved()
    {
        // Lines in both panes start at the panes' left edges: moving the divider shifts the right pane's text and the
        // line, and nothing on the left pane or the rows around the split is written.
        var state = new SplitState();
        CellBuffer before = Frame(ref state);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, state.Divider.X, 3)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, state.Divider.X + 1, 3)));
        CellBuffer after = Frame(ref state);

        var renderer = new Renderer(ColorMode.TrueColor);
        renderer.AfterClear();
        var output = new VtBuffer(256);
        var screen = new VtEmulator(60, 12);
        renderer.Render(before, new CellBuffer(60, 12), output);
        screen.Feed(output.Written.ToArray());
        output.Clear();
        renderer.Render(after, before, output);
        screen.Feed(output.Written.ToArray());
        screen.AssertMatches(after, "after the drag");

        string text = Encoding.UTF8.GetString(output.Written);
        Assert.DoesNotContain("left", text);                 // the left pane is unchanged
        Assert.DoesNotContain("header", text);
        Assert.DoesNotContain("status", text);
        Assert.DoesNotContain("\u001b[2J", text);            // no clear and repaint

        static CellBuffer Frame(ref SplitState state)
        {
            var buffer = new CellBuffer(60, 12);
            buffer.SetString(0, 0, "header");
            buffer.SetString(0, 11, "status");
            new SplitPane().Render(new Rect(0, 1, 60, 10), buffer, ref state, out Rect left, out Rect right);
            for (int y = 0; y < left.Height; y++)
            {
                buffer.SetString(left.X, left.Y + y, $"left {y}", maxWidth: left.Width);
                buffer.SetString(right.X, right.Y + y, $"right {y}", maxWidth: right.Width);
            }

            return buffer;
        }
    }

    [Fact]
    public void A_list_scrolling_in_a_pane_still_moves_between_margins()
    {
        var state = new SplitState(600);
        var list = new ListState();
        CellBuffer before = Frame(ref state, ref list, 0);
        CellBuffer after = Frame(ref state, ref list, 1);
        var renderer = new Renderer(ColorMode.TrueColor) { LeftRightMargins = true };
        renderer.AfterClear();
        var output = new VtBuffer(256);
        var screen = new VtEmulator(50, 12, leftRightMargins: true);
        renderer.Render(before, new CellBuffer(50, 12), output);
        screen.Feed(output.Written.ToArray());
        output.Clear();
        renderer.Render(after, before, output);
        screen.Feed(output.Written.ToArray());
        screen.AssertMatches(after, "after the scroll");
        Assert.Contains("\u001b[?69h", Encoding.UTF8.GetString(output.Written));
        Assert.Equal(1, screen.ColumnMoves);

        static CellBuffer Frame(ref SplitState state, ref ListState list, int top)
        {
            var buffer = new CellBuffer(50, 12);
            new SplitPane { Block = new Block { BorderType = BorderType.Rounded } }
                .Render(buffer.Area, buffer, ref state, out Rect left, out Rect right);
            list.Selected = top + left.Height - 1;
            buffer.Render(new ListView<TextItems>(new TextItems(Rows)) { SelectedStyle = new Style(Color.Black, Color.White) }, left, ref list);
            for (int y = 0; y < right.Height; y++)
            {
                buffer.SetString(right.X, right.Y + y, $"detail line {y}", maxWidth: right.Width);
            }

            return buffer;
        }
    }

    private static readonly string[] Rows = [.. Enumerable.Range(0, 100).Select(i => $"branch/feature-{i * 7919 % 1000}")];
}
