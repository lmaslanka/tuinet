using Tuinet.Widgets;
using Calendar = Tuinet.Widgets.Calendar;

namespace Tuinet.Tests;

/// <summary>Steady-state frames and input must not allocate: no GC pauses on the key→frame path.</summary>
public class AllocationTests
{
    private static readonly string[] Items = [.. Enumerable.Range(0, 200).Select(i => $"item {i}")];
    private static readonly string[] Pages = [.. Enumerable.Range(0, 12).Select(i => $"page {i}")];
    private static readonly double[] History = [.. Enumerable.Range(0, 120).Select(i => (double)(i * 37 % 101))];
    private static readonly Bar[] Bars = [new(3, "feature"), new(7.5, "bugfix", new Style(Color.Red, Color.Default)), new(1, "世界"), new(12, "docs")];
    private static readonly KeyHint[] Hints = [new("j/k", "move", 2), new("enter", "edit", 1), new("?", "help"), new("世界", "wide"), new("q", "quit", 3)];
    private static readonly TableColumn[] Columns =
    [
        new("name", Constraint.Fill()),
        new("size", Constraint.Length(8), Alignment.Right),
        new("state", Constraint.Length(6), Alignment.Center),
    ];

    [Fact]
    public void Frame_with_widgets_allocates_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var list = new ListState();
        var table = new ListState();
        var input = new TextInputState("hello");
        var tabs = new TabsState();

        for (int i = 0; i < 50; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.Equal(0, allocated);
        Assert.True(tty.Bytes > 0);
    }

    [Fact]
    public void Frames_with_repeat_sequences_allocate_nothing()
    {
        // The terminal names itself as kitty: borders, rules and bars are repeated with REP.
        var tty = new NullTty(120, 40) { Input = "\u001bP>|kitty(0.36.4)\u001b\\x"u8.ToArray() };
        using var terminal = new Terminal(tty);
        Assert.True(terminal.Poll(out _, 0));
        tty.Input = [];
        Assert.True(terminal.RepeatSequencesActive);
        var list = new ListState();
        var table = new ListState();
        var input = new TextInputState("hello");
        var tabs = new TabsState();
        for (int i = 0; i < 50; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Polling_terminal_replies_allocates_nothing()
    {
        // Replies to the startup queries (DECRQM, XTVERSION, kitty flags) mixed with keys.
        var tty = new NullTty(80, 24);
        using var terminal = new Terminal(tty);
        tty.Input = "j\u001b[?69;2$y\u001bP>|foot(1.18.1)\u001b\\k\u001b[?1u"u8.ToArray();
        for (int i = 0; i < 100; i++)
        {
            terminal.Poll(out _, 0);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int keys = 0;
        for (int i = 0; i < 10_000; i++)
        {
            if (terminal.Poll(out Event ev, 0) && ev.Kind == EventKind.Key)
            {
                keys++;
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(10_000, keys);
        Assert.True(terminal.RepeatSequencesActive);
    }

    [Fact]
    public void Inline_frames_and_print_above_allocate_nothing()
    {
        var tty = new NullTty(120, 40) { Input = "\u001b[30;1R"u8.ToArray() };
        using var terminal = new Terminal(tty, new TerminalOptions { Inline = new InlineOptions(10) });
        var list = new ListState();
        var table = new ListState();
        var input = new TextInputState("hello");
        var tabs = new TabsState();
        for (int i = 0; i < 50; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
            terminal.PrintAbove("downloaded part 17 of 200 · 1.2 MB/s");
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Frame(terminal, i, ref list, ref table, ref tabs, input);
            terminal.PrintAbove("downloaded part 17 of 200 · 1.2 MB/s");
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Text_area_frames_and_caret_keys_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var notes = new TextAreaState(string.Join('\n', Enumerable.Range(0, 2000).Select(i => $"line {i} 👨‍👩‍👧 世界 with enough words to wrap around the edge")));
        KeyEvent[] keys =
        [
            new(KeyCode.Down), new(KeyCode.Down, default, Modifiers.Shift), new(KeyCode.Right, default, Modifiers.Ctrl),
            new(KeyCode.End), new(KeyCode.Up), new(KeyCode.PageDown), new(KeyCode.Left, default, Modifiers.Shift),
        ];

        for (int i = 0; i < 50; i++)
        {
            notes.Handle(keys[i % keys.Length]);
            TextAreaFrame(terminal, notes);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            notes.Handle(keys[i % keys.Length]);
            TextAreaFrame(terminal, notes);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(notes.CaretLine > 100);
    }

    private static void TextAreaFrame(Terminal terminal, TextAreaState notes)
    {
        CellBuffer frame = terminal.BeginFrame();
        var box = new Block { Title = "notes", BorderType = BorderType.Rounded };
        frame.Render(box, frame.Area);
        frame.Render(new TextArea { Focused = true, LineNumbers = true }, box.Inner(frame.Area), ref notes);
        terminal.Present();
    }

    [Fact]
    public void Open_menu_frames_keys_and_mouse_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        MenuItem[] items =
        [
            new("&Edit", "Enter"), new("&Toggle", "Space"), MenuItem.Separator, new("Sort by &name"), new("Sort by k&ind"),
            MenuItem.Separator, new("&Delete", "Del", Enabled: false),
        ];
        var menu = new MenuState();
        menu.Reset(items);
        KeyEvent[] keys = [new(KeyCode.Down), new(KeyCode.Down), KeyEvent.Char('k'), new(KeyCode.End), KeyEvent.Char('n')];

        void Step(int i)
        {
            menu.Handle(keys[i % keys.Length], items);
            menu.HandleMouse(new MouseEvent(MouseKind.Move, MouseButton.None, 22, 11 + i % 7, Modifiers.None), items);
            CellBuffer frame = terminal.BeginFrame();
            frame.Fill(frame.Area, new Style(Color.Default, Color.Rgb(13, 17, 23)));
            items[1] = items[1] with { Enabled = i % 2 == 0 };
            Rect box = frame.Area.PlaceNear(new Rect(20, 10, 0, 0), Menu.Measure(items));
            frame.Render(new Menu(items) { Popup = new Popup { Shadow = true, Block = new Block { BorderType = BorderType.Rounded } } }, box, ref menu);
            terminal.Present();
        }

        for (int i = 0; i < 50; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Toasts_shown_expired_clicked_and_drawn_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var toasts = new Toasts();
        string[] messages = ["saved · parse & validate", "copied", "pipeline failed: two tests are red in the worker, retry with p", "世界 👍🏽 done"];

        void Step(int i)
        {
            long now = i * 400L;
            toasts.Update(now);
            toasts.Show(messages[i % messages.Length], (ToastKind)(i % 4), now, i % 7 == 0 ? Timeout.Infinite : 1500);
            toasts.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 110, 30 + i % 10, Modifiers.None));
            CellBuffer frame = terminal.BeginFrame();
            frame.Render(new ToastStack(toasts) { Corner = (Corner)(i % 4), Style = new Style(Color.Default, Color.Rgb(17, 23, 34)) }, frame.Area);
            terminal.Present();
            _ = toasts.DueMs;
        }

        for (int i = 0; i < 50; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(4, toasts.Count);
    }

    [Fact]
    public void Radio_groups_drawn_keyed_and_clicked_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        string[] options = ["low", "medium", "high", "critical 世界"];
        var vertical = new RadioState(0);
        var horizontal = new RadioState(-1);

        void Step(int i)
        {
            CellBuffer frame = terminal.BeginFrame();
            var down = new RadioGroup(options) { Focused = i % 2 == 0, SelectedSymbol = "●", UnselectedSymbol = "○" };
            var across = new RadioGroup(options) { Direction = Direction.Horizontal, Spacing = 1 + i % 3 };
            frame.Render(down, new Rect(0, 0, 20, 4), ref vertical);
            frame.Render(across, new Rect(0, 5, 20 + i % 30, 1), ref horizontal);
            terminal.Present();
            vertical.Handle(new KeyEvent(i % 3 == 0 ? KeyCode.Up : KeyCode.Down), options.Length);
            horizontal.Handle(KeyEvent.Char((char)('1' + i % 5)), options.Length);
            across.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, i % 40, 5, Modifiers.None), ref horizontal);
            _ = down.OptionAt(2, i % 4, vertical) + across.Width;
        }

        for (int i = 0; i < 50; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Date_inputs_and_calendars_drawn_typed_and_clicked_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var due = new DateInputState(new DateOnly(2026, 12, 4), minDate: new DateOnly(2026, 1, 1));
        var sidebar = new CalendarState(new DateOnly(2026, 12, 4));
        var format = (System.Globalization.DateTimeFormatInfo)System.Globalization.DateTimeFormatInfo.InvariantInfo.Clone();
        format.MonthNames = ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre", ""];
        KeyEvent[] keys =
        [
            new(KeyCode.Backspace), KeyEvent.Char('5'), KeyEvent.Char('x'), new(KeyCode.Left), new(KeyCode.Enter),
            new(KeyCode.Right), new(KeyCode.PageDown), new(KeyCode.Down), new(KeyCode.Enter), new(KeyCode.Down, modifiers: Modifiers.Alt),
            new(KeyCode.PageUp, modifiers: Modifiers.Shift), new(KeyCode.Escape), KeyEvent.Char('z', Modifiers.Ctrl),
        ];

        void Step(int i)
        {
            due.Handle(keys[i % keys.Length]);
            sidebar.Handle(new KeyEvent(i % 2 == 0 ? KeyCode.Right : KeyCode.PageDown));
            sidebar.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 50 + i % 20, 2 + i % 8, Modifiers.None));
            if (due.IsOpen && i % 5 == 0)
            {
                Rect days = due.Calendar.Area;
                due.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, days.X + i % 20, days.Y + i % 8, Modifiers.None));
            }

            if (i % 97 == 0)
            {
                due.Commit();
            }

            CellBuffer frame = terminal.BeginFrame();
            var input = new DateInput
            {
                Focused = true,
                InvalidStyle = new Style(Color.Red, default),
                Placeholder = "yyyy-mm-dd",
                Calendar = new Calendar { Today = new DateOnly(2026, 11, 30), Format = format },
                Popup = new Popup { Shadow = true },
            };
            var field = new Rect(2, 20, 16, 1);
            input.Render(field, frame, ref due);
            frame.Render(new Calendar { Today = new DateOnly(2026, 11, 30), MaxDate = new DateOnly(2027, 6, 1) }, new Rect(50, 2, 20, 8), ref sidebar);
            input.RenderPopup(field, frame, ref due);
            terminal.Present();
        }

        for (int i = 0; i < 2000; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Date_range_inputs_picking_in_an_open_popup_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var december = new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        var period = new DateRangeInputState(december, minDate: new DateOnly(2026, 1, 1), maxDays: 40);
        var sidebar = new CalendarState(new DateOnly(2026, 12, 4)) { Months = 2 };
        var shaded = new DateRange(new DateOnly(2026, 11, 20), new DateOnly(2027, 1, 10));
        KeyEvent[] keys =
        [
            new(KeyCode.Enter), new(KeyCode.Right), new(KeyCode.Enter), new(KeyCode.Right), new(KeyCode.Down),
            new(KeyCode.PageDown), new(KeyCode.Left), new(KeyCode.Escape), new(KeyCode.Enter), new(KeyCode.Up),
            new(KeyCode.PageUp, modifiers: Modifiers.Shift), new(KeyCode.Enter), new(KeyCode.Enter), KeyEvent.Char('5'),
            new(KeyCode.Backspace), KeyEvent.Char('z', Modifiers.Ctrl), KeyEvent.Char('y', Modifiers.Ctrl), new(KeyCode.Left),
            new(KeyCode.Left), KeyEvent.Char(' '), new(KeyCode.Right), new(KeyCode.Down, modifiers: Modifiers.Alt), new(KeyCode.Escape),
        ];
        int picking = 0;

        void Step(int i)
        {
            if (i % keys.Length == 0)
            {
                period.Value = december;   // the app resets it each round, so the undo history (grown once) stays bounded
            }

            period.Handle(keys[i % keys.Length]);
            sidebar.Handle(new KeyEvent(i % 2 == 0 ? KeyCode.Right : KeyCode.PageDown));
            if (period.IsOpen && i % 3 == 0)
            {
                Rect days = period.Calendar.Area;
                var kind = (i / 3 % 3) switch { 0 => MouseKind.Down, 1 => MouseKind.Drag, _ => MouseKind.Up };
                period.HandleMouse(new MouseEvent(kind, MouseButton.Left, days.X + i % 42, days.Y + 2 + i % 6, Modifiers.None));
            }

            if (i % 89 == 0)
            {
                period.Insert("2026-12-01 – 2026-12-31");
            }

            if (i % 97 == 0)
            {
                period.Commit();
            }

            CellBuffer frame = terminal.BeginFrame();
            var input = new DateRangeInput
            {
                Focused = true,
                InvalidStyle = new Style(Color.Red, default),
                Placeholder = "yyyy-mm-dd",
                Calendar = new Calendar { Today = new DateOnly(2026, 11, 30), RangeStyle = new Style(default, Color.Blue) },
                Popup = new Popup { Shadow = true },
            };
            var field = new Rect(2, 20, 28, 1);
            input.Render(field, frame, ref period);
            frame.Render(new Calendar { Range = shaded, Today = new DateOnly(2026, 11, 30) }, new Rect(60, 2, 42, 8), ref sidebar);
            input.RenderPopup(field, frame, ref period);
            picking += period.IsPicking ? 1 : 0;
            terminal.Present();
        }

        for (int i = 0; i < 2000; i++)
        {
            Step(i);
        }

        picking = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(picking > 100, $"{picking} frames picking");
    }

    [Fact]
    public void Split_panes_drawn_dragged_and_nudged_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var outer = new SplitState(700);
        var inner = new SplitState();

        void Step(int i)
        {
            int x = outer.Divider.X;
            outer.HandleMouse(new MouseEvent(MouseKind.Move, MouseButton.None, x, 5, Modifiers.None));
            outer.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, x, 5, Modifiers.None));
            outer.HandleMouse(new MouseEvent(MouseKind.Drag, MouseButton.Left, 30 + i % 60, 5, Modifiers.None));
            outer.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 30 + i % 60, 5, Modifiers.None));
            inner.Nudge(i % 3 - 1);
            if (i % 100 == 0)
            {
                inner.Reset();
            }

            CellBuffer frame = terminal.BeginFrame();
            new SplitPane
            {
                MinSecond = 20,
                DividerWidth = 3,
                ActiveStyle = new Style(Color.Blue, default),
                Block = new Block { BorderType = BorderType.Rounded, Title = "split" },
            }.Render(frame.Area, frame, ref outer, out Rect left, out Rect right);
            new SplitPane { Direction = Direction.Vertical }.Render(right, frame, ref inner, out Rect top, out Rect bottom);
            frame.SetString(left.X, left.Y, "left", maxWidth: left.Width);
            frame.SetString(top.X, top.Y, "top", maxWidth: top.Width);
            frame.SetString(bottom.X, bottom.Y, "bottom", maxWidth: bottom.Width);
            terminal.Present();
        }

        for (int i = 0; i < 2000; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Sliders_and_number_inputs_drawn_and_typed_into_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var slider = new SliderState(40, 0, 100, step: 5);
        var number = new NumberInputState(12, min: -50, max: 999);
        KeyEvent[] keys =
        [
            KeyEvent.Char('7'), KeyEvent.Char('x'), new(KeyCode.Backspace), new(KeyCode.Up), new(KeyCode.Down),
            KeyEvent.Char('9'), new(KeyCode.Left), new(KeyCode.Backspace), new(KeyCode.Home), KeyEvent.Char('-'),
            new(KeyCode.Delete), new(KeyCode.End), KeyEvent.Char('z', Modifiers.Ctrl),
        ];

        void Step(int i)
        {
            slider.Handle(new KeyEvent(i % 3 == 0 ? KeyCode.Left : KeyCode.Right));
            slider.HandleMouse(new MouseEvent(i % 4 == 0 ? MouseKind.Down : MouseKind.Drag, MouseButton.Left, i % 50, 0, Modifiers.None));
            number.Handle(keys[i % keys.Length]);
            if (i % 50 == 0)
            {
                number.Insert("42");
                number.Commit();
            }

            CellBuffer frame = terminal.BeginFrame();
            frame.Render(new Slider { Focused = true, ShowValue = true, Suffix = "%" }, new Rect(0, 0, 40, 1), ref slider);
            frame.Render(new NumberInput { Focused = i % 2 == 0, InvalidStyle = new Style(Color.Red, default) }, new Rect(0, 2, 12, 1), ref number);
            terminal.Present();
            number.HandleMouse(new MouseEvent(MouseKind.ScrollUp, MouseButton.None, 3, 2, Modifiers.None));
        }

        for (int i = 0; i < 2000; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Time_inputs_drawn_typed_and_stepped_allocate_nothing()
    {
        var tty = new NullTty(120, 40);
        using var terminal = new Terminal(tty);
        var start = new TimeInputState(new TimeOnly(9, 0), min: new TimeOnly(6, 0), max: new TimeOnly(22, 0), step: 30);
        var end = new TimeInputState(null);
        KeyEvent[] keys =
        [
            KeyEvent.Char('7'), KeyEvent.Char('x'), KeyEvent.Char(':'), KeyEvent.Char('3'), new(KeyCode.Enter),
            new(KeyCode.Backspace), new(KeyCode.Up), new(KeyCode.PageDown), new(KeyCode.Left), KeyEvent.Char('0'),
            new(KeyCode.Home), new(KeyCode.Delete), new(KeyCode.End), KeyEvent.Char('u', Modifiers.Ctrl),
            KeyEvent.Char('9'), KeyEvent.Char('3'), KeyEvent.Char('0'), new(KeyCode.Down), KeyEvent.Char('z', Modifiers.Ctrl),
        ];

        void Step(int i)
        {
            start.Handle(keys[i % keys.Length]);
            end.Handle(keys[(i + 7) % keys.Length]);
            if (i % 50 == 0)
            {
                start.Insert(" 1730 ");
                start.Commit();
                end.Commit();
            }

            CellBuffer frame = terminal.BeginFrame();
            var input = new TimeInput { InvalidStyle = new Style(Color.Red, default), Placeholder = "hh:mm" };
            frame.Render(input with { Focused = i % 2 == 0 }, new Rect(0, 2, 8, 1), ref start);
            frame.Render(input with { Focused = i % 2 == 1 }, new Rect(10, 2, 8, 1), ref end);
            terminal.Present();
            start.HandleMouse(new MouseEvent(i % 3 == 0 ? MouseKind.ScrollUp : MouseKind.ScrollDown, MouseButton.None, 3, 2, Modifiers.None));
            end.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 10 + i % 8, 2, Modifiers.None));
            end.HandleMouse(new MouseEvent(MouseKind.Up, MouseButton.Left, 10 + i % 8, 2, Modifiers.None));
        }

        for (int i = 0; i < 2000; i++)
        {
            Step(i);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++)
        {
            Step(i);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    [Fact]
    public void Fuzzy_scoring_allocates_nothing()
    {
        string[] names = [.. Enumerable.Range(0, 500).Select(i => $"command number {i} · toggle the thing")];
        Span<int> matched = stackalloc int[8];
        int total = 0;
        foreach (string name in names)
        {
            total += Fuzzy.Score("tgl", name, matched);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int round = 0; round < 20; round++)
        {
            foreach (string name in names)
            {
                total += Fuzzy.Score("nTh", name) + Fuzzy.Score("tgl", name, matched);
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(total > 0);
    }

    [Fact]
    public void Polling_keys_allocates_nothing()
    {
        var tty = new NullTty(80, 24);
        using var terminal = new Terminal(tty);
        tty.Input = "jjjj\u001b[A\u001b[1;5B"u8.ToArray();
        for (int i = 0; i < 100; i++)
        {
            terminal.Poll(out _, 0);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        int keys = 0;
        for (int i = 0; i < 10_000; i++)
        {
            if (terminal.Poll(out Event ev, 0) && ev.Kind == EventKind.Key)
            {
                keys++;
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(10_000, keys);
    }

    private static void Frame(Terminal terminal, int tick, ref ListState list, ref ListState table, ref TabsState tabs, TextInputState input)
    {
        CellBuffer frame = terminal.BeginFrame();
        Span<Rect> rows = stackalloc Rect[3];
        Layout.Vertical(frame.Area, [Constraint.Length(3), Constraint.Fill(), Constraint.Length(1)], rows);

        var header = new Block { Title = "header", BorderType = BorderType.Rounded };
        frame.Render(header, rows[0]);
        frame.Render(new TextInput { Focused = true }, header.Inner(rows[0]), ref input);

        Span<Rect> panes = stackalloc Rect[2];
        Layout.Horizontal(rows[1], [Constraint.Fill(), Constraint.Fill()], panes);
        list.Selected = tick % Items.Length;
        frame.Render(new ListView<TextItems>(new TextItems(Items)) { SelectedStyle = new Style(Color.Black, Color.White), Scrollbar = ScrollbarMode.Always }, panes[0], ref list);
        table.Selected = tick % Items.Length;
        frame.Render(new Table<Files>(new Files(Items), Columns)
        {
            HeaderStyle = new Style(Color.Default, Color.Default, Attr.Bold),
            HeaderSeparator = true,
            ColumnSeparator = '│',
            AlternateRowStyle = new Style(Color.Default, Color.Rgb(20, 20, 20)),
            SelectedStyle = new Style(Color.Black, Color.White),
            HighlightSymbol = "> ",
            SortColumn = 1,
            Scrollbar = ScrollbarMode.Always,
        }, panes[1], ref table);

        // A tab bar too narrow for its titles (scrolls to follow the selection), and a shadowed popup on top.
        tabs.Selected = tick % Pages.Length;
        var bar = new Tabs(Pages) { SelectedStyle = new Style(Color.Black, Color.White), DividerStyle = new Style(Color.Blue, Color.Default) };
        frame.Render(bar, new Rect(2, rows[0].Y, 40, 1), ref tabs);
        bar.HandleMouse(new MouseEvent(MouseKind.Down, MouseButton.Left, 10, rows[0].Y, Modifiers.None), ref tabs);
        var popup = new Popup
        {
            Block = new Block { Title = "popup", BorderType = BorderType.Rounded, Style = new Style(Color.Default, Color.Rgb(20, 24, 32)) },
            Shadow = true,
            Padding = 1,
        };
        Rect dialog = frame.Area.Centered(popup.Outer(30, 3));
        frame.Render(popup, dialog);
        Rect inner = popup.Inner(dialog);
        frame.SetString(inner.X, inner.Y, "inside");

        // Charts with value labels formatted on the stack, and a sparkline over a ring buffer's two halves.
        frame.Render(new BarChart(Bars) { ValueFormat = "F1", BarStyle = new Style(Color.Blue, Color.Default) }, new Rect(60, rows[1].Y, 20, 8));
        frame.Render(new BarChart(Bars) { Direction = Direction.Horizontal, Gap = 0 }, new Rect(60, rows[1].Y + 9, 30, 4));
        int head = tick % History.Length;
        frame.Render(new Sparkline(History.AsSpan(head), History.AsSpan(0, head)) { MaxStyle = new Style(Color.Red, Color.Default) }, new Rect(60, rows[1].Y + 14, 40, 3));

        // Styled text: a builder with a formatted number, markup, and a styled paragraph.
        var status = new StyledTextBuilder(stackalloc char[48], stackalloc StyledRun[6]);
        status.Append("frame ", new Style(Color.BrightBlack, Color.Default));
        status.Append(tick, new Style(Color.Green, Color.Default, Attr.Bold));
        var statusRow = new Rect(0, rows[2].Y, 40, 1);
        frame.Render(new StatusBar { Center = "center", Right = status.Build(), Style = new Style(Color.White, Color.Blue) }, statusRow);
        var hints = new KeyHints(Hints) { KeyStyle = new Style(Color.Blue, Color.Default, Attr.Bold) };
        var room = new Rect(0, rows[2].Y, 10 + tick % 30, 1);   // the hints drop and come back as the room changes
        frame.Render(hints, room);
        hints.HintAt(tick % 40, rows[2].Y, room);
        frame.SetText(60, rows[2].Y, status.Build(), 20);
        frame.SetMarkup(80, rows[2].Y, "[b fg=#F5A623]q[/] quit  [u]?[/] help", default, 20);
        frame.Render(new Paragraph(status.Build()) { Wrap = TextWrap.Word, Scrollbar = ScrollbarMode.Auto }, new Rect(100, rows[2].Y, 10, 1));

        // Grapheme clusters are interned on first sight; after warm-up they cost nothing.
        frame.SetString(40, rows[2].Y, "👨‍👩‍👧 e\u0301 🇵🇱 ❤️ 👍🏽", default, 20);

        Span<char> counter = stackalloc char[32];
        tick.TryFormat(counter, out int written);
        frame.SetString(0, rows[2].Y, counter[..written], new Style(Color.Rgb(200, 210, (byte)tick), Color.Default));
        terminal.Present();
    }

    /// <summary>A name column straight from the array plus a size formatted into scratch.</summary>
    private readonly struct Files(string[] names) : ITableSource
    {
        public int RowCount => names.Length;

        public ReadOnlySpan<char> Cell(int row, int column, Span<char> scratch, out Style style)
        {
            style = default;
            switch (column)
            {
                case 0:
                    return names[row];
                case 1:
                    (row * 1024).TryFormat(scratch, out int written);
                    return scratch[..written];
                default:
                    style = new Style(row % 3 == 0 ? Color.Red : Color.Green, Color.Default);
                    return row % 3 == 0 ? "dirty" : "ok";
            }
        }
    }

    internal sealed class NullTty(int width, int height) : ITty
    {
        private int _inputPos;

        public byte[] Input { get; set; } = [];
        public long Bytes { get; private set; }
        public Size Size { get; } = new(width, height);

        public void Write(ReadOnlySpan<byte> bytes) => Bytes += bytes.Length;

        public int Read(Span<byte> buffer, int timeoutMs)
        {
            if (Input.Length == 0)
            {
                return 0;
            }

            int n = Math.Min(buffer.Length, Input.Length - _inputPos);
            Input.AsSpan(_inputPos, n).CopyTo(buffer);
            _inputPos = (_inputPos + n) % Input.Length;
            return n;
        }

        public void Wake()
        {
        }

        public void Restore()
        {
        }

        public void Dispose()
        {
        }
    }
}
