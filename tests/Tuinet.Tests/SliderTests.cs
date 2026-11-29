using Tuinet.Widgets;

namespace Tuinet.Tests;

public class SliderTests
{
    private static readonly Style Fill = new(Color.Green, Color.Default);
    private static readonly Style Track = new(Color.BrightBlack, Color.Default);
    private static readonly Style Thumb = new(Color.White, Color.Default);
    private static readonly Style Focus = new(Color.Blue, Color.Default, Attr.Bold);

    private static Slider Bar(bool focused = false) => new()
    {
        Focused = focused,
        FillStyle = Fill,
        TrackStyle = Track,
        ThumbStyle = Thumb,
        FocusedStyle = Focus,
    };

    private static MouseEvent Mouse(MouseKind kind, int x, int y = 0) =>
        new(kind, kind is MouseKind.Down or MouseKind.Drag or MouseKind.Up ? MouseButton.Left : MouseButton.None, x, y, Modifiers.None);

    private static string Draw(int value, int width = 11, int min = 0, int max = 100)
    {
        var buffer = new CellBuffer(width, 1);
        var state = new SliderState(value, min, max);
        buffer.Render(Bar(), buffer.Area, ref state);
        return buffer.RowText(0);
    }

    [Fact]
    public void The_thumb_sits_at_the_value_with_the_fill_before_it()
    {
        Assert.Equal("●──────────", Draw(0));
        Assert.Equal("━━━━━●─────", Draw(50));
        Assert.Equal("━━━━━━━━━━●", Draw(100));
        Assert.Equal("━━━●───────", Draw(33));           // 3.3 cells: rounded to the nearest
        Assert.Equal("━━━━━━━━━━●", Draw(5, min: -5, max: 5));
        Assert.Equal("●──", Draw(7, width: 3, min: 7, max: 7));   // an empty range: the thumb at the start

        var buffer = new CellBuffer(11, 1);
        var state = new SliderState(50, 0, 100);
        buffer.Render(Bar(), buffer.Area, ref state);
        Assert.Equal(Fill, buffer[0, 0].Style);
        Assert.Equal(Thumb, buffer[5, 0].Style);
        Assert.Equal(Track, buffer[6, 0].Style);
        buffer.Render(Bar(focused: true), buffer.Area, ref state);
        Assert.Equal(Thumb.Patch(Focus), buffer[5, 0].Style);
    }

    [Fact]
    public void Show_value_keeps_a_column_wide_enough_for_min_and_max()
    {
        var buffer = new CellBuffer(16, 1);
        var state = new SliderState(5, 0, 100);
        var slider = Bar() with { ShowValue = true, Suffix = "%" };
        buffer.Render(slider, buffer.Area, ref state);
        Assert.Equal("●──────────   5%", buffer.RowText(0));   // 11 track cells, a gap, then "100%" would fit
        state.Value = 100;
        buffer.Render(slider, buffer.Area, ref state);
        Assert.Equal("━━━━━━━━━━● 100%", buffer.RowText(0));

        state = new SliderState(-40, -100, 10);
        buffer.Render(Bar() with { ShowValue = true }, buffer.Area, ref state);
        Assert.Equal("━━━━━●─────  -40", buffer.RowText(0));   // "-100" sets the width
    }

    [Fact]
    public void The_constructor_checks_the_range_and_clamps()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new SliderState(0, 10, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SliderState(0, 0, 10, step: 0));
        var state = new SliderState(500, 0, 100);
        Assert.Equal(100, state.Value);
        state.Value = -3;
        Assert.Equal(0, state.Value);
        Assert.Equal(10, state.LargeStep);
        Assert.Equal(5, new SliderState(0, 0, 20, step: 5).LargeStep);   // never less than a step
        Assert.Equal(25, (new SliderState(0, 0, 1000) with { LargeStep = 25 }).LargeStep);
    }

    [Fact]
    public void Keys_step_and_clamp()
    {
        var state = new SliderState(50, 0, 100, step: 5);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Right)));
        Assert.Equal(55, state.Value);
        Assert.True(state.Handle(KeyEvent.Char('h')));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Left)));
        Assert.Equal(45, state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.PageUp)));
        Assert.Equal(55, state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.PageDown)));
        Assert.Equal(45, state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.End)));
        Assert.Equal(100, state.Value);
        Assert.True(state.Handle(KeyEvent.Char('l')));            // at the end: used, still 100
        Assert.Equal(100, state.Value);
        Assert.True(state.Handle(new KeyEvent(KeyCode.Home)));
        Assert.True(state.Handle(new KeyEvent(KeyCode.Left)));
        Assert.Equal(0, state.Value);

        Assert.False(state.Handle(new KeyEvent(KeyCode.Up)));     // for the app's focus
        Assert.False(state.Handle(new KeyEvent(KeyCode.Down)));
        Assert.False(state.Handle(KeyEvent.Char('x')));

        var wide = new SliderState(int.MaxValue - 1, int.MinValue, int.MaxValue, step: 10);
        Assert.True(wide.Handle(new KeyEvent(KeyCode.PageUp)));   // no overflow
        Assert.Equal(int.MaxValue, wide.Value);
    }

    [Fact]
    public void A_click_maps_the_position_to_a_value_rounded_to_the_step()
    {
        var buffer = new CellBuffer(15, 1);
        var state = new SliderState(0, 0, 100);
        buffer.Render(Bar(), new Rect(2, 0, 11, 1), ref state);      // track cells 2..12

        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 7)));
        Assert.Equal(50, state.Value);
        state.HandleMouse(Mouse(MouseKind.Up, 7));
        state.HandleMouse(Mouse(MouseKind.Down, 12));
        Assert.Equal(100, state.Value);
        state.HandleMouse(Mouse(MouseKind.Up, 12));
        state.HandleMouse(Mouse(MouseKind.Down, 3));
        Assert.Equal(10, state.Value);
        state.HandleMouse(Mouse(MouseKind.Up, 3));
        Assert.False(state.HandleMouse(Mouse(MouseKind.Down, 13)));   // beside it
        Assert.Equal(10, state.Value);

        var stepped = new SliderState(0, 0, 100, step: 25);
        buffer.Render(Bar(), new Rect(2, 0, 11, 1), ref stepped);
        stepped.HandleMouse(Mouse(MouseKind.Down, 4));                 // 20 → 25
        Assert.Equal(25, stepped.Value);
    }

    [Fact]
    public void A_drag_follows_the_pointer_past_the_ends_until_release()
    {
        var buffer = new CellBuffer(20, 3);
        var state = new SliderState(0, 0, 100);
        buffer.Render(Bar() with { ShowValue = true }, new Rect(2, 1, 15, 1), ref state);   // track 2..12, value after
        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 4, 1)));
        Assert.Equal(20, state.Value);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 19, 2)));   // off the slider: still dragging
        Assert.Equal(100, state.Value);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 0, 0)));
        Assert.Equal(0, state.Value);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Drag, 9, 1)));
        Assert.Equal(70, state.Value);
        Assert.True(state.HandleMouse(Mouse(MouseKind.Up, 9, 1)));
        Assert.False(state.HandleMouse(Mouse(MouseKind.Drag, 2, 1)));   // released
        Assert.Equal(70, state.Value);

        Assert.True(state.HandleMouse(Mouse(MouseKind.Down, 15, 1)));   // on the value: the nearest end of the track
        Assert.Equal(100, state.Value);
    }

    [Fact]
    public void The_wheel_over_it_steps()
    {
        var buffer = new CellBuffer(11, 2);
        var state = new SliderState(50, 0, 100, step: 5);
        buffer.Render(Bar(), buffer.Area, ref state);
        Assert.True(state.HandleMouse(Mouse(MouseKind.ScrollUp, 3)));
        Assert.Equal(55, state.Value);
        Assert.True(state.HandleMouse(Mouse(MouseKind.ScrollDown, 3)));
        Assert.True(state.HandleMouse(Mouse(MouseKind.ScrollLeft, 3)));
        Assert.Equal(45, state.Value);
        Assert.False(state.HandleMouse(Mouse(MouseKind.ScrollUp, 3, 1)));   // the slider is one row
        Assert.Equal(new Rect(0, 0, 11, 1), state.Area);
    }
}
