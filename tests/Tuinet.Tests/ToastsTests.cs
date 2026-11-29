using Tuinet.Testing;
using Tuinet.Widgets;

namespace Tuinet.Tests;

public class ToastsTests
{
    private static readonly Style Fill = new(Color.White, Color.Blue);
    private static readonly Style Info = new(Color.Cyan, Color.Default);
    private static readonly Style Success = new(Color.Green, Color.Default, Attr.Bold);
    private static readonly Style Warning = new(Color.Yellow, Color.Default);
    private static readonly Style Error = new(Color.Red, Color.Default);

    private static ToastStack Stack(Toasts toasts, Corner corner = Corner.BottomRight, bool shadow = false) => new(toasts)
    {
        Corner = corner,
        Shadow = shadow,
        Style = Fill,
        InfoStyle = Info,
        SuccessStyle = Success,
        WarningStyle = Warning,
        ErrorStyle = Error,
    };

    private static string[] Rows(CellBuffer buffer) => [.. Enumerable.Range(0, buffer.Height).Select(buffer.RowText)];

    [Fact]
    public void Keeps_toasts_oldest_first()
    {
        var toasts = new Toasts();
        toasts.Show("one", ToastKind.Info, 0);
        toasts.Show("two", ToastKind.Error, 10, 500);
        Assert.Equal(2, toasts.Count);
        Assert.Equal(new Toast("one", ToastKind.Info, Toasts.DefaultDurationMs), toasts[0]);
        Assert.Equal(new Toast("two", ToastKind.Error, 510), toasts[1]);
        Assert.Throws<ArgumentOutOfRangeException>(() => toasts[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Toasts(0));
    }

    [Fact]
    public void A_full_queue_drops_the_oldest()
    {
        var toasts = new Toasts(capacity: 2);
        toasts.Show("one", ToastKind.Info, 0, Timeout.Infinite);   // sticky ones too
        toasts.Show("two", ToastKind.Info, 0);
        toasts.Show("three", ToastKind.Info, 0);
        Assert.Equal(2, toasts.Count);
        Assert.Equal("two", toasts[0].Message);
        Assert.Equal("three", toasts[1].Message);
    }

    [Fact]
    public void Update_drops_exactly_the_expired_ones()
    {
        var toasts = new Toasts();
        toasts.Show("a", ToastKind.Info, 0, 1000);
        toasts.Show("b", ToastKind.Info, 0, 3000);
        toasts.Show("c", ToastKind.Info, 0, 1000);
        toasts.Show("d", ToastKind.Error, 0, Timeout.Infinite);
        Assert.Equal(1000, toasts.DueMs);

        Assert.False(toasts.Update(999));
        Assert.Equal(4, toasts.Count);
        Assert.True(toasts.Update(1000));                   // due at 1000: gone at 1000
        Assert.Equal(["b", "d"], [toasts[0].Message, toasts[1].Message]);
        Assert.Equal(3000, toasts.DueMs);

        Assert.True(toasts.Update(3000));
        Assert.Equal("d", toasts[0].Message);
        Assert.Equal(long.MaxValue, toasts.DueMs);          // sticky: nothing to wake for
        Assert.False(toasts.Update(long.MaxValue - 1));
        Assert.Equal(1, toasts.Count);
    }

    [Fact]
    public void Dismiss_and_clear()
    {
        var toasts = new Toasts();
        Assert.Equal(long.MaxValue, toasts.DueMs);
        toasts.Show("a", ToastKind.Info, 0);
        toasts.Show("b", ToastKind.Info, 0);
        toasts.Show("c", ToastKind.Info, 0);
        toasts.Dismiss(1);
        Assert.Equal(["a", "c"], [toasts[0].Message, toasts[1].Message]);
        Assert.Throws<ArgumentOutOfRangeException>(() => toasts.Dismiss(2));
        toasts.Clear();
        Assert.Equal(0, toasts.Count);
    }

    [Fact]
    public void Draws_in_the_bottom_right_corner_by_default()
    {
        var toasts = new Toasts();
        toasts.Show("saved", ToastKind.Success, 0);
        var buffer = new CellBuffer(30, 6);
        buffer.Render(Stack(toasts), buffer.Area);
        Assert.Equal(
        [
            "                              ",
            "                              ",
            "                              ",
            "                   ╭─────────╮",
            "                   │ ✓ saved │",
            "                   ╰─────────╯",
        ], Rows(buffer));
        Assert.Equal(new Rect(19, 3, 11, 3), toasts.AreaOf(0));
        Assert.Equal(Fill.Patch(Success), buffer[19, 3].Style);   // the border in the kind's style
        Assert.Equal(Fill.Patch(Success), buffer[21, 4].Style);   // the icon
        Assert.Equal(Fill, buffer[23, 4].Style);                  // the message
    }

    [Theory]
    [InlineData(Corner.TopLeft, 0, 0)]
    [InlineData(Corner.TopRight, 21, 0)]
    [InlineData(Corner.BottomLeft, 0, 4)]
    [InlineData(Corner.BottomRight, 21, 4)]
    public void Stacks_from_each_corner_newest_nearest(Corner corner, int x, int y)
    {
        var toasts = new Toasts();
        toasts.Show("old", ToastKind.Info, 0);
        toasts.Show("new", ToastKind.Warning, 0);
        var buffer = new CellBuffer(30, 7);
        buffer.Render(Stack(toasts, corner), buffer.Area);
        Assert.Equal(new Rect(x, y, 9, 3), toasts.AreaOf(1));
        int older = corner is Corner.TopLeft or Corner.TopRight ? y + 3 : y - 3;
        Assert.Equal(new Rect(x, older, 9, 3), toasts.AreaOf(0));
        Assert.Equal("│ ! new │", buffer.RowText(y + 1).Substring(x, 9));
        Assert.Equal("│ i old │", buffer.RowText(older + 1).Substring(x, 9));
    }

    [Fact]
    public void The_shadow_takes_two_columns_and_a_row()
    {
        var toasts = new Toasts();
        toasts.Show("a", ToastKind.Info, 0);
        toasts.Show("b", ToastKind.Info, 0);
        var buffer = new CellBuffer(12, 8);
        buffer.Render(Stack(toasts, shadow: true), buffer.Area);
        Assert.Equal(new Rect(3, 4, 7, 3), toasts.AreaOf(1));    // right of it and below it: shadow
        Assert.Equal(new Rect(3, 0, 7, 3), toasts.AreaOf(0));
        Assert.Equal(Color.Black, buffer[10, 5].Style.Bg);
        Assert.Equal(Color.Black, buffer[6, 7].Style.Bg);
    }

    [Fact]
    public void Long_messages_wrap_to_three_rows_and_end_in_an_ellipsis()
    {
        var toasts = new Toasts();
        toasts.Show("one two three four five six seven eight nine ten", ToastKind.Error, 0);
        var buffer = new CellBuffer(16, 5);
        buffer.Render(Stack(toasts), buffer.Area);   // 10 columns of text
        Assert.Equal(
        [
            "╭──────────────╮",
            "│ ✗ one two    │",
            "│   three four │",
            "│   five six…  │",
            "╰──────────────╯",
        ], Rows(buffer));

        toasts.Clear();
        toasts.Show("short\nlines", ToastKind.Info, 0);
        buffer.Clear();
        buffer.Render(Stack(toasts, Corner.TopLeft), buffer.Area);
        Assert.Equal("│ i short │", buffer.RowText(1)[..11]);
        Assert.Equal("│   lines │", buffer.RowText(2)[..11]);
    }

    [Fact]
    public void Max_width_caps_the_box()
    {
        var toasts = new Toasts();
        toasts.Show("a message that is long", ToastKind.Info, 0);
        var buffer = new CellBuffer(40, 6);
        buffer.Render(Stack(toasts) with { MaxWidth = 16 }, buffer.Area);
        Assert.Equal(new Rect(25, 1, 15, 5), toasts.AreaOf(0));   // 10 columns of text, then shrunk to the widest row
        Assert.Equal("│ i a message │", buffer.RowText(2)[25..]);
    }

    [Fact]
    public void A_stack_taller_than_the_area_leaves_out_the_oldest()
    {
        var toasts = new Toasts();
        toasts.Show("first", ToastKind.Info, 0);
        toasts.Show("second", ToastKind.Info, 0);
        toasts.Show("third", ToastKind.Info, 0);
        var buffer = new CellBuffer(20, 7);
        buffer.Render(Stack(toasts), buffer.Area);
        Assert.Equal(default, toasts.AreaOf(0));             // not drawn, still queued
        Assert.NotEqual(default, toasts.AreaOf(1));
        Assert.NotEqual(default, toasts.AreaOf(2));
        Assert.DoesNotContain("first", buffer.ToString());
        Assert.Equal(3, toasts.Count);

        buffer.Render(Stack(toasts), new Rect(0, 0, 5, 7));  // too narrow for any
        Assert.Equal(default, toasts.AreaOf(2));
    }

    [Fact]
    public void A_click_on_a_toast_dismisses_it_and_is_used()
    {
        var toasts = new Toasts();
        toasts.Show("old", ToastKind.Info, 0);
        toasts.Show("new", ToastKind.Info, 0);
        var buffer = new CellBuffer(30, 7);
        buffer.Render(Stack(toasts), buffer.Area);

        Assert.False(toasts.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 20, 5, Modifiers.None)));   // beside it
        Assert.False(toasts.HandleMouse(new MouseEvent(MouseKind.Move, MouseButton.None, 25, 5, Modifiers.None)));
        Assert.True(toasts.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 25, 5, Modifiers.None)));
        Assert.Equal("old", toasts[0].Message);
        Assert.Equal(1, toasts.Count);

        // Until the next frame, the place where "new" was hits nothing; "old" is still where it was drawn.
        Assert.False(toasts.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 25, 5, Modifiers.None)));
        Assert.True(toasts.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 25, 2, Modifiers.None)));
        Assert.Equal(0, toasts.Count);
    }

    [Fact]
    public void Run_wakes_when_a_toast_expires()
    {
        var tty = new TestTty();
        using var terminal = new Terminal(tty);
        var app = new ToastApp();
        app.Toasts.Show("saved", ToastKind.Success, 0, 40);

        terminal.Run(app);                                  // stops once the toast is gone

        Assert.Equal(0, app.Toasts.Count);
        Assert.InRange(tty.ReadTimeouts[0], 0, 40);         // the loop slept until the expiry, not forever
        Assert.True(app.StoppedAtMs >= 40, $"stopped at {app.StoppedAtMs} ms");
    }

    /// <summary>Handles ticks like an app would, and stops when no toast is left.</summary>
    private sealed class ToastApp : IApp
    {
        public Toasts Toasts { get; } = new();

        public long StoppedAtMs { get; private set; }

        public bool Handle(Event ev, long nowMs)
        {
            Toasts.Update(nowMs);
            StoppedAtMs = nowMs;
            return Toasts.Count > 0;
        }

        public void Render(CellBuffer frame, long nowMs) => frame.Render(new ToastStack(Toasts), frame.Area);

        public long NextDueMs(long nowMs) => Toasts.DueMs;
    }
}
