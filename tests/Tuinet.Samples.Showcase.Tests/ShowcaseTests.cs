using Tuinet;
using Tuinet.Samples.Showcase;
using Tuinet.Testing;
using Tuinet.Widgets;

namespace Tuinet.Samples.Showcase.Tests;

public class ShowcaseTests
{
    [Fact]
    public void Main_screen_lists_twenty_items_with_details()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        string screen = term.Text;
        Assert.Equal(20, app.Items.Count);
        Assert.Contains("ITEMS · 20", screen);
        Assert.Contains("▲ #  name", screen);
        Assert.Matches("01  parse & valida…  feature  ▲ low       ada        Nov 22", screen);
        Assert.Contains("20  telemetry expo", screen);
        Assert.Contains("SELECTED · 01", screen);
    }

    [Fact]
    public void Shows_the_title()   // the testing docs' examples (this and the next), kept honest
    {
        var buffer = new CellBuffer(80, 24);
        new ShowcaseApp().Render(buffer, nowMs: 0);
        Assert.Contains("ITEMS · 20", buffer.ToString());
        Assert.Equal(Color.Hex(0xF5A623), buffer[2, 4].Style.Fg);   // the list's amber border
    }

    [Fact]
    public void Enter_edits_the_selected_item()
    {
        using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
        term.Press("jj").Key(KeyCode.Enter);
        Assert.Contains("EDIT ITEM · 03", term.Text);
        term.Click("Close");
        Assert.DoesNotContain("EDIT ITEM", term.Text);
        Assert.Equal(Color.Hex(0xF5A623), term.Screen.StyleOf("ITEMS · 20").Fg);
    }

    [Fact]
    public void Screens_match_their_snapshots()   // __snapshots__/*.txt; rerun with TUINET_ACCEPT_SNAPSHOTS=1 after a deliberate change
    {
        using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
        Snapshot.Verify(term.Screen, "main");
        term.Press("jjj").Key(KeyCode.Enter);
        Snapshot.Verify(term.Screen, "edit");
        term.Key(KeyCode.Escape).Press("]]");
        Snapshot.Verify(term.Screen, "groups", styled: false);
    }

    [Fact]
    public void J_and_k_move_the_selection()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jjjk");
        Assert.Equal(2, app.Selected);
        Assert.Contains("SELECTED · 03", term.Text);
    }

    [Fact]
    public void Enter_opens_the_edit_form_with_all_controls()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        string screen = term.Text;
        foreach (string label in (string[])["EDIT ITEM · 01", "name", "owner", "description", "kind", "priority", "enabled", "notify on finish", "Save", "Close"])
        {
            Assert.Contains(label, screen);
        }
    }

    [Fact]
    public void Focused_text_box_shows_the_real_cursor()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        CellBuffer buffer = term.Screen;
        Assert.True(buffer.CursorVisible);
        Assert.Contains("parse & validate intent", buffer.RowText(buffer.CursorY));
    }

    [Fact]
    public void Editing_all_controls_and_saving_updates_the_item()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Press('u', Modifiers.Ctrl);          // clear name
        term.Press("renamed");
        term.Key(KeyCode.Tab);
        term.Press('u', Modifiers.Ctrl);
        term.Press("zoe");
        term.Key(KeyCode.Tab);                                  // description: keep
        term.Key(KeyCode.Tab);                                  // kind dropdown
        term.Key(KeyCode.Enter);
        term.Key(KeyCode.Down);
        term.Key(KeyCode.Enter);                                // feature → bugfix
        term.Key(KeyCode.Tab);                                  // priority radio group
        term.Key(KeyCode.End);                                  // → critical
        term.Key(KeyCode.Tab);                                  // progress slider
        term.Key(KeyCode.PageUp).Key(KeyCode.Right);            // 0 → 15 %
        term.Key(KeyCode.Tab);                                  // estimate
        term.Press('u', Modifiers.Ctrl);
        term.Press("4x0");                                      // the x is refused
        term.Key(KeyCode.Tab);                                  // due
        term.Press('u', Modifiers.Ctrl);
        term.Press("2026-12-24");
        term.Key(KeyCode.Tab);                                  // time
        term.Press("930");
        term.Key(KeyCode.Tab);
        term.Press(" ");                            // enabled off
        term.Key(KeyCode.Tab);
        term.Key(KeyCode.Enter);                                // notify toggled
        term.Key(KeyCode.Tab);
        term.Key(KeyCode.Enter);                                // Save

        Item item = app.Items[0];
        Assert.Null(app.Edit);
        Assert.Equal("renamed", item.Name);
        Assert.Equal("zoe", item.Owner);
        Assert.Equal(1, item.Kind);
        Assert.Equal(3, item.Priority);
        Assert.Equal(15, item.Progress);
        Assert.Equal(40, item.Estimate);
        Assert.Equal(new DateOnly(2026, 12, 24), item.Due);
        Assert.Equal(new TimeOnly(9, 30), item.DueTime);
        Assert.False(item.Enabled);
        Assert.False(item.Notify);
        Assert.Contains("saved · renamed", term.Text);
    }

    [Fact]
    public void Close_and_escape_discard_changes()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Press("XYZ");
        term.Key(KeyCode.Escape);
        Assert.Null(app.Edit);
        Assert.Equal("parse & validate intent", app.Items[0].Name);

        term.Key(KeyCode.Enter);
        term.Press("XYZ");
        term.Key(KeyCode.Tab, Modifiers.Shift);                 // Close button
        term.Key(KeyCode.Enter);
        Assert.Null(app.Edit);
        Assert.Equal("parse & validate intent", app.Items[0].Name);
    }

    [Fact]
    public void Escape_in_an_open_dropdown_only_closes_the_dropdown()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        for (int i = 0; i < 3; i++)
        {
            term.Key(KeyCode.Tab);
        }

        term.Key(KeyCode.Enter);
        Assert.Contains("spike", term.Text);
        term.Key(KeyCode.Escape);
        Assert.NotNull(app.Edit);
        term.Key(KeyCode.Escape);
        Assert.Null(app.Edit);
    }

    [Fact]
    public void Empty_name_is_rejected()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Press('u', Modifiers.Ctrl);
        term.Press('s', Modifiers.Ctrl);
        Assert.NotNull(app.Edit);
        Assert.Equal(EditDialog.Name, app.Edit!.Focus);
        Assert.Contains("name is required", term.Text);
    }

    [Fact]
    public void Paste_goes_into_the_focused_text_box()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Press('u', Modifiers.Ctrl);
        term.Paste("pasted\nname");
        term.Press('s', Modifiers.Ctrl);
        Assert.Equal("pastedname", app.Items[0].Name);
    }

    [Fact]
    public void Description_is_multi_line()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Key(KeyCode.Tab);
        term.Key(KeyCode.Tab);                                  // description
        term.Key(KeyCode.End);
        term.Key(KeyCode.Enter);                                // a line break, not the next field
        term.Press("second line");
        term.Paste("\r\npasted");
        Assert.Equal(EditDialog.Description, app.Edit!.Focus);
        string screen = term.Text;
        Assert.Contains("second line", screen);
        Assert.Contains("pasted", screen);

        term.Press('s', Modifiers.Ctrl);
        Assert.Equal("typed intent, schema checks and invariant gates before anything runs\nsecond line\npasted", app.Items[0].Description);
    }

    [Fact]
    public void Ctrl_c_copies_a_selection_and_ctrl_x_cuts_it()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Key(KeyCode.Left, Modifiers.Ctrl | Modifiers.Shift);   // select "intent"
        term.Press('c', Modifiers.Ctrl);
        Assert.True(term.IsRunning);
        Assert.Equal("intent", app.TakeCopy());

        term.Press('x', Modifiers.Ctrl);
        Assert.Equal("intent", app.TakeCopy());
        term.Press('s', Modifiers.Ctrl);
        Assert.Equal("parse & validate", app.Items[0].Name);   // trimmed on save

        term.Key(KeyCode.Enter);
        term.Press('c', Modifiers.Ctrl);
        Assert.False(term.IsRunning);                          // nothing selected: quits
    }

    [Fact]
    public void Dragging_in_a_text_box_selects()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        (int x, int y) = Find(term.Screen, "ada");
        term.Mouse(MouseKind.Down, x, y, MouseButton.Left);
        term.Mouse(MouseKind.Drag, x + 2, y, MouseButton.Left);
        term.Mouse(MouseKind.Up, x + 2, y, MouseButton.Left);
        Assert.Equal(EditDialog.Owner, app.Edit!.Focus);
        term.Press('c', Modifiers.Ctrl);
        Assert.True(term.IsRunning);
        Assert.Equal("ad", app.TakeCopy());
    }

    [Fact]
    public void Progress_dialog_animates_and_finishes()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.NowMs = 1000;
        term.Press("p");
        Assert.True(app.ProgressOpen);
        Assert.True(app.IsAnimating(1000));

        term.Advance(1000);                                      // animating: the loop wakes with a tick
        Assert.Contains("PIPELINE · progress", term.Text);
        Assert.Contains("running", term.Text);
        Assert.Contains("░", term.Text);

        term.Advance(58_000);
        Assert.False(app.IsAnimating(60_000));
        Assert.Contains("✓ done", term.Text);
        Assert.Contains("0.92 sharp", term.Text);
        Assert.Contains("100.0%", term.Text);

        long frames = term.Terminal.Frames;
        term.Advance(10_000);                                    // done: nothing moves, so no frame
        Assert.Equal(frames, term.Terminal.Frames);

        term.Key(KeyCode.Escape);
        Assert.False(app.ProgressOpen);
    }

    [Fact]
    public void Progress_restart_resets_the_clock()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("p");
        Assert.False(app.IsAnimating(60_000));
        term.NowMs = 60_000;
        term.Press("r");
        Assert.True(app.IsAnimating(60_001));
    }

    [Fact]
    public void Tabs_sit_in_the_panel_border()
    {
        using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
        CellBuffer screen = term.Screen;
        Assert.StartsWith("  ╭─ List ─ Stats ─ Groups ───", screen.RowText(4));
        Assert.Contains("─ ITEMS · 20 ─╮", screen.RowText(4));
    }

    [Fact]
    public void Brackets_and_alt_digits_switch_pages_and_keep_the_selection()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jj]");
        Assert.Equal(ShowcaseApp.StatsPage, app.Page);
        string stats = term.Text;
        Assert.Contains("BY KIND", stats);
        Assert.DoesNotContain("▲ #  name", stats);
        Assert.Contains("SELECTED · 03", stats);                // the details panel stays

        term.Press("]");
        Assert.Equal(ShowcaseApp.GroupsPage, app.Page);
        term.Press("]");                                         // wraps
        Assert.Equal(ShowcaseApp.ListPage, app.Page);
        term.Press("[");
        Assert.Equal(ShowcaseApp.GroupsPage, app.Page);
        term.Press('2', Modifiers.Alt);
        Assert.Equal(ShowcaseApp.StatsPage, app.Page);
        term.Press('1', Modifiers.Alt);
        Assert.Equal(ShowcaseApp.ListPage, app.Page);
        term.Press('9', Modifiers.Alt);              // no ninth page
        Assert.Equal(ShowcaseApp.ListPage, app.Page);
        Assert.Equal(2, app.Selected);
        Assert.Contains("▲ #  name", term.Text);
    }

    [Fact]
    public void Clicking_a_tab_switches_pages()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "Stats");
        term.Click(x + 1, y);
        Assert.Equal(ShowcaseApp.StatsPage, app.Page);
        (x, y) = Find(term.Screen, "List");
        term.Click(x, y);
        Assert.Equal(ShowcaseApp.ListPage, app.Page);
    }

    [Fact]
    public void Stats_page_charts_the_items_and_the_frame_cost()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        app.RecordFrame(1234, TimeSpan.FromMicroseconds(56));
        term.Press("]");
        string screen = term.Text;
        foreach (string row in (string[])[@"BY KIND +FLAGS", @"   4       4       4       4       4 +■ notify +7 of 20",
            @"▅▅▅▅▅▅▅ ▅▅▅▅▅▅▅ ▅▅▅▅▅▅▅ ▅▅▅▅▅▅▅ ▅▅▅▅▅▅▅", @"feature bugfix   chore   docs    spike", @"■ enabled +17 of 20",
            @"critical ██████████████▎ 5", @"BYTES PER FRAME +last 1234 B", @"RENDER \+ DIFF \+ WRITE +last 56 µs",
            @"TERMINAL", @"■ L/R margins +off", @"■ repeat \(REP\) +off"])
        {
            Assert.Matches(row, screen);
        }
    }

    [Fact]
    public void Stats_page_says_when_the_terminal_repeats_glyphs()
    {
        var app = new ShowcaseApp { RepeatSequences = true };
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]");
        string screen = term.Text;
        Assert.Matches(@"■ repeat \(REP\) +on", screen);
        Assert.Matches(@"■ L/R margins +off", screen);
        Assert.Matches(@"BY PRIORITY", screen);   // the flag fits above the next chart
    }

    [Fact]
    public void Stats_page_says_when_the_terminal_moves_split_bands()
    {
        var app = new ShowcaseApp { LeftRightMargins = true };
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]");
        Assert.Matches(@"■ L/R margins +on", term.Text);
    }

    [Fact]
    public void Groups_page_shows_kinds_open_and_priorities_closed()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]]");
        Assert.Equal(ShowcaseApp.GroupsPage, app.Page);
        string screen = term.Text;
        foreach (string row in (string[])[@"List ─ Stats ─ Groups", @"\[-\] feature \(4\)", @" ├─ \[\+\] critical \(1\)",
            @" └─ \[\+\] low \(1\)", @"\[-\] spike \(4\)", @"←/→ fold"])
        {
            Assert.Matches(row, screen);
        }
    }

    [Fact]
    public void Opening_the_groups_page_reveals_the_lists_selected_item()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jjj");                                   // 04 verify & return diff: docs, medium
        term.Press("]]");
        Assert.Equal(3, app.Groups.SelectedNode);
        CellBuffer screen = term.Screen;
        (int x, int y) = Find(screen, "04 verify & return diff");
        Assert.Equal("▌", screen.RowText(y).Substring(x - 9, 1));   // the highlight symbol, before the guides
        Assert.Contains("├─ [-] medium (1)", screen.RowText(y - 1));    // its group was opened
    }

    [Fact]
    public void Selecting_an_item_in_the_tree_selects_it_in_the_list()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]]");                                        // item 01 (feature, low)
        term.Key(KeyCode.Down);                                      // bugfix
        term.Key(KeyCode.Right);                                     // into its first child: critical
        term.Key(KeyCode.Right);                                     // open it
        term.Key(KeyCode.Right);                                     // into its item
        Item item = app.Items[app.Selected];
        Assert.Equal("bugfix", Item.Kinds[item.Kind]);
        Assert.Equal("critical", Item.Priorities[item.Priority]);
        Assert.Equal(ItemTree.NodeOf(item), app.Groups.SelectedNode);
        Assert.Contains($"SELECTED · {item.Number:D2}", term.Text);
        term.Key(KeyCode.Left);                                      // back to its group: the list keeps the item
        Assert.Equal(item, app.Items[app.Selected]);
    }

    [Fact]
    public void Enter_folds_a_group_and_edits_an_item_and_space_toggles_an_item()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]]");
        term.Key(KeyCode.Home);                                      // feature
        term.Key(KeyCode.Enter);
        Assert.False(app.Groups.IsExpanded(ItemTree.KindGroup));
        Assert.Contains("[+] feature (4)", term.Text);
        term.Key(KeyCode.Enter);
        Assert.True(app.Groups.IsExpanded(ItemTree.KindGroup));

        app.Groups.Select(ItemTree.NodeOf(app.Items[5]), new ItemTree([.. app.Items]));
        term.Key(KeyCode.Down);                                      // through the tree, so the list follows
        term.Key(KeyCode.Up);
        Item item = app.Items[app.Selected];
        bool enabled = item.Enabled;
        term.Press(" ");
        Assert.NotEqual(enabled, item.Enabled);
        term.Key(KeyCode.Enter);
        Assert.NotNull(app.Edit);
    }

    [Fact]
    public void Clicks_fold_groups_and_select_items_and_a_double_click_edits()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]]");
        (int x, int y) = Find(term.Screen, "[+] critical (1)");     // feature's critical group
        term.Click(x, y);
        Assert.True(app.Groups.IsExpanded(ItemTree.PriorityGroup + 3));
        Assert.Null(app.Edit);

        CellBuffer screen = term.Screen;
        string name = app.Items.Single(i => i.Kind == 0 && i.Priority == 3).Name;
        (x, y) = Find(screen, name);
        term.NowMs = 1000;
        term.Click(x, y);
        Assert.Equal(name, app.Items[app.Selected].Name);
        Assert.Contains(name, term.Screen.RowText(5));               // the details panel follows
        term.NowMs = 1000 + ShowcaseApp.DoubleClickMs - 1;
        term.Click(x, y);
        Assert.NotNull(app.Edit);
    }

    [Fact]
    public void Groups_page_frames_allocate_nothing()   // the app called directly: TestTerminal copies every frame
    {
        var app = new ShowcaseApp();
        var buffer = new CellBuffer(110, 34);
        app.Handle(Event.FromChar(']'), 0);
        app.Handle(Event.FromChar(']'), 0);

        // Move through the tree, then fold and unfold a group: a rebuild reuses the rows' arrays.
        void GroupsStep(int i)
        {
            app.Handle(Event.FromKey(i % 5 == 0 ? KeyCode.Up : KeyCode.Down), 0);
            if (i % 7 == 0)
            {
                app.Handle(Event.FromChar(' '), 0);
            }

            app.Render(buffer, 0);
        }

        Allocations.AssertNone(GroupsStep);
    }

    [Fact]
    public void Stats_page_bar_charts_follow_edits()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        app.Items[0].Kind = 4;
        app.Items[1].Kind = 4;
        app.Items[0].Priority = 3;
        term.Press("]");
        string screen = term.Text;
        Assert.Contains("│                                    6      ■ enabled", screen);   // each value right above its bar
        Assert.Contains("│    3       3       4       4    ▃▃▃▃▃▃▃", screen);
        Assert.Contains("│ ▂▂▂▂▂▂▂ ▂▂▂▂▂▂▂ ▅▅▅▅▅▅▅ ▅▅▅▅▅▅▅ ███████", screen);
        Assert.Contains("low      ███████████▍ 4", screen);
        Assert.Contains("critical █████████████████▏ 6", screen);
    }

    [Fact]
    public void Stats_page_sparkline_shows_the_newest_frame_on_the_right_and_marks_the_peak()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        for (int i = 0; i < ShowcaseApp.FrameHistory + 80; i++)   // wraps the ring
        {
            app.RecordFrame(i == 0 ? 90_000 : i % 2 == 0 ? 400 : 100, TimeSpan.FromMicroseconds(50));
        }

        app.RecordFrame(5000, TimeSpan.FromMicroseconds(50));
        term.Press("]");
        CellBuffer screen = term.Screen;
        (int x, int y) = Find(screen, "last 5000 B");
        int right = x + "last 5000 B".Length - 1;
        int bottom = Find(screen, "RENDER + DIFF").Y - 2;
        Assert.Equal("█", screen[right, bottom].Text);
        Assert.Equal(Color.Hex(0xF5A623), screen[right, bottom].Style.Fg);   // the peak, in amber
        Assert.Equal("█", screen[right, y + 1].Text);                       // full height: the old 90 000 B spike scrolled out
        Assert.Equal("▁", screen[right - 1, bottom].Text);                  // 100 of 5000 rounds to 0 eighths, but shows as ▁
    }

    [Fact]
    public void List_keys_and_clicks_do_nothing_on_the_stats_page()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "05  ");             // a row of the list
        term.Press("]jj ");
        term.Click(x, y);                                        // where the row was
        Assert.Equal(0, app.Selected);
        Assert.True(app.Items[0].Enabled);
        term.Key(KeyCode.Enter);
        Assert.Null(app.Edit);
    }

    [Fact]
    public void Dialogs_cast_a_shadow()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        CellBuffer screen = term.Screen;                     // 110×34: the 70×22 box (+ shadow) starts at (19, 5)
        Color shadow = Color.Hex(0x05070B);
        Assert.Equal('╮', screen[88, 5].Rune.Value);
        Assert.NotEqual(shadow, screen[89, 5].Style.Bg);     // offset down by one
        Assert.Equal(shadow, screen[89, 6].Style.Bg);
        Assert.Equal(shadow, screen[90, 26].Style.Bg);
        Assert.Equal(shadow, screen[21, 27].Style.Bg);
        Assert.NotEqual(shadow, screen[91, 6].Style.Bg);
    }

    [Fact]
    public void A_click_outside_closes_the_progress_dialog_but_not_the_edit_dialog()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("p");
        (int x, int y) = Find(term.Screen, "PIPELINE");
        term.Click(x, y);
        Assert.True(app.ProgressOpen);
        term.Click(0, 0);
        Assert.False(app.ProgressOpen);

        term.Key(KeyCode.Enter);
        term.Click(0, 0);
        Assert.NotNull(app.Edit);
    }

    [Fact]
    public void Narrow_screen_drops_whole_columns_instead_of_squeezing_them()
    {
        using var term = new TestTerminal(new ShowcaseApp(), 80, 24);
        string screen = term.Text;
        Assert.Contains("01  parse & validate inte…  feature", screen);
        Assert.DoesNotContain("priority", screen);
        Assert.DoesNotContain("fea…", screen);
    }

    [Fact]
    public void Small_terminal_does_not_throw()
    {
        foreach ((int w, int h) in (ReadOnlySpan<(int, int)>)[(1, 1), (20, 5), (40, 12), (80, 24)])
        {
            using var term = new TestTerminal(new ShowcaseApp(), w, h);
            term.Key(KeyCode.Enter).Key(KeyCode.Escape).Press("p").Advance(500).Key(KeyCode.Escape);
            term.Resize(w + 7, h + 3);
        }
    }

    [Fact]
    public void Q_and_ctrl_c_quit()
    {
        using var q = new TestTerminal(new ShowcaseApp());
        Assert.False(q.Press("q").IsRunning);
        using var ctrlC = new TestTerminal(new ShowcaseApp());
        Assert.False(ctrlC.Press('c', Modifiers.Ctrl).IsRunning);
    }

    [Fact]
    public void Clicking_a_row_selects_it()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "05  schema");
        term.Click(x, y);
        Assert.Equal(4, app.Selected);
        Assert.Contains("SELECTED · 05", term.Text);
    }

    [Fact]
    public void Wheel_scrolls_the_table_and_keeps_the_selection()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 80, 24);                // 12 rows fit: the table can scroll
        (int x, int y) = Find(term.Screen, "01  parse");
        term.Wheel(x, y, 1);
        string screen = term.Text;
        Assert.DoesNotContain("01  parse", screen);
        Assert.Contains("04  verify", screen);
        Assert.Contains("SELECTED · 01", screen);
        Assert.Equal(0, app.Selected);
    }

    [Fact]
    public void Scrollbar_clicks_scroll_and_never_count_as_a_double_click()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 80, 24);
        (int x, int top) = Find(term.Screen, "feature█");              // the thumb, beside row 01
        (_, int bottom) = Find(term.Screen, "12  diff");
        term.NowMs = 1000;
        term.Click(x + 7, bottom);
        Assert.Contains("20  telemetry", term.Text);

        term.NowMs = 1100;
        term.Click(x + 7, top);
        term.NowMs = 1200;
        term.Click(x + 7, top);
        Assert.Null(app.Edit);
        Assert.Contains("01  parse", term.Text);
        Assert.Equal(0, app.Selected);
    }

    [Fact]
    public void Y_copies_the_selected_name_once()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("j");
        term.Press("y");
        Assert.Equal("prepare workspace", app.TakeCopy());
        Assert.Null(app.TakeCopy());
        Assert.Contains("copied · prepare workspace", term.Text);
    }

    [Fact]
    public void Saving_shows_a_toast_that_goes_after_three_seconds()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Assert.Equal(long.MaxValue, app.NextDueMs);   // nothing to wake for: the loop sleeps until input
        term.NowMs = 1000;
        term.Key(KeyCode.Enter);
        term.Click("Save");
        Assert.Equal(ToastKind.Success, app.Toasts[0].Kind);
        Assert.Equal(1000 + Toasts.DefaultDurationMs, app.NextDueMs);
        Assert.EndsWith("│ ✓ saved · parse & validate intent │", term.Screen.RowText(29).TrimEnd());   // bottom right, above the key hints

        term.Advance(2999);                           // not due yet: no tick
        Assert.Contains("saved · parse", term.Text);
        term.Advance(1);                              // a tick at NextDueMs, as Terminal.Run sends
        Assert.DoesNotContain("saved ·", term.Text);
        Assert.Equal(long.MaxValue, app.NextDueMs);
    }

    [Fact]
    public void Each_toast_keeps_its_own_clock_and_keys_leave_them_alone()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("y");
        term.NowMs = 2000;
        term.Press("jy");                             // a second one, over the first
        Assert.Equal(2, app.Toasts.Count);
        Assert.Equal(Toasts.DefaultDurationMs, app.NextDueMs);
        Assert.Contains("copied · parse", term.Text);
        Assert.Contains("copied · prepare workspace", term.Text);

        term.Advance(1000);                           // t = 3000: the first goes
        Assert.Equal(1, app.Toasts.Count);
        Assert.DoesNotContain("copied · parse", term.Text);
        Assert.Equal(2000 + Toasts.DefaultDurationMs, app.NextDueMs);
    }

    [Fact]
    public void A_click_on_a_toast_dismisses_it_and_goes_no_further()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("y").Key(KeyCode.Enter);           // a toast, then the edit dialog under it
        Assert.NotNull(app.Edit);
        term.Click("copied ·");
        Assert.Equal(0, app.Toasts.Count);
        Assert.NotNull(app.Edit);                     // the click didn't reach the dialog
    }

    [Fact]
    public void The_progress_job_reports_with_a_toast_and_every_second_one_fails()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("p");
        ProgressDialog job = Assert.IsType<ProgressDialog>(app.Job);
        term.Key(KeyCode.Escape);                     // the job goes on with the dialog closed
        term.Post(new ProgressDialog.JobDone(job, 1));   // what its thread posts through Terminal.Post
        Assert.Equal(ToastKind.Success, app.Toasts[0].Kind);
        Assert.Contains("pipeline done", term.Text);

        term.Press("p");
        term.Post(new ProgressDialog.JobDone(app.Job!, 1));
        Assert.Equal(new Toast("pipeline failed · 2 tests are red in the worker. Press p to run it again.", ToastKind.Error, long.MaxValue), app.Toasts[1]);
        Assert.Contains("pipeline failed · 2 tests are red", term.Text);   // wrapped over two rows, over the dialog
        Snapshot.Verify(term.Screen, "toasts");       // __snapshots__/toasts.txt: both kinds, stacked over the dialog
        term.Advance(60_000);
        Assert.Contains("pipeline failed", term.Text);   // errors stay until clicked
        term.Click("pipeline failed");
        Assert.DoesNotContain("pipeline failed", term.Text);
        Assert.True(app.ProgressOpen);
    }

    [Fact]
    public void A_result_from_a_restarted_or_replaced_job_is_dropped()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("p");
        ProgressDialog first = app.Job!;
        term.Press("r");                              // restart: run 2
        Assert.Equal(2, first.Run);
        term.Post(new ProgressDialog.JobDone(first, 1));
        Assert.Equal(0, app.Toasts.Count);

        term.Key(KeyCode.Escape).Press("p");          // a new dialog and job
        term.Post(new ProgressDialog.JobDone(first, 2));
        Assert.Equal(0, app.Toasts.Count);
        term.Post(new ProgressDialog.JobDone(app.Job!, 1));
        Assert.Equal(1, app.Toasts.Count);
    }

    [Fact]
    public void Subtitle_links_to_the_repository()
    {
        using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
        CellBuffer buffer = term.Screen;
        (int x, int y) = Find(buffer, "github ↗");
        Assert.Equal("https://github.com/lmaslanka/tuinet", buffer[x, y].Link);
        Assert.Null(buffer[x - 1, y].Link);
    }

    [Fact]
    public void Header_click_sorts_and_a_second_click_reverses()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "name  ");
        term.Click(x, y);
        Assert.Equal(1, app.SortColumn);
        string screen = term.Text;
        Assert.Contains("#  name ▲", screen);
        Assert.Contains("18  advisor hooks", screen);
        Assert.Contains("SELECTED · 01", screen);                       // the same item stays selected
        Assert.Equal("parse & validate intent", app.Items[app.Selected].Name);

        term.Click(x, y);
        Assert.True(app.SortDescending);
        Assert.Contains("#  name ▼", term.Text);
        Assert.Equal("verify & return diff", app.Items[0].Name);
    }

    [Fact]
    public void Double_click_on_a_row_opens_the_edit_dialog()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "03  run");
        term.NowMs = 1000;
        term.Click(x, y);
        term.NowMs = 1000 + ShowcaseApp.DoubleClickMs + 1;               // too slow: two single clicks
        term.Click(x, y);
        Assert.Null(app.Edit);
        term.NowMs += 100;                                              // 100 ms after the last one
        term.Click(x, y);
        Assert.NotNull(app.Edit);
        Assert.Contains("EDIT ITEM · 03", term.Text);
    }

    [Fact]
    public void Edit_dialog_controls_work_with_the_mouse()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);

        (int x, int y) = Find(term.Screen, "ada");                      // the owner text
        term.Click(x + 1, y);
        Assert.Equal(EditDialog.Owner, app.Edit!.Focus);
        term.Press("X");                                                // caret went between a and da

        term.Click("● feature");
        Assert.Equal(EditDialog.Kind, app.Edit.Focus);
        term.Click("● bugfix");                                         // in the open popup
        term.Click("enabled");
        term.Click("Save");

        Item item = app.Items[0];
        Assert.Null(app.Edit);
        Assert.Equal("aXda", item.Owner);
        Assert.Equal(1, item.Kind);
        Assert.False(item.Enabled);
    }

    [Fact]
    public void Priority_is_a_radio_group_picked_with_the_mouse()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);                                        // item 01: priority low
        Assert.Contains("● low  ○ medium  ○ high  ○ critical", term.Text);

        (int x, int y) = Find(term.Screen, "○ high");
        term.Click(x + 3, y);                                           // on the label
        Assert.Equal(EditDialog.Priority, app.Edit!.Focus);            // the click focuses it and picks
        Assert.Contains("○ low  ○ medium  ● high  ○ critical", term.Text);
        Assert.Equal(Color.Hex(0xF5A623), term.Screen.StyleOf("● high").Fg);   // the dot in the priority's color
        term.Click("Save");

        Assert.Equal("high", Item.Priorities[app.Items[0].Priority]);
    }

    [Fact]
    public void Arrows_pick_a_priority_and_move_on_at_the_ends()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Key(KeyCode.Tab).Key(KeyCode.Tab).Key(KeyCode.Tab).Key(KeyCode.Tab);
        Assert.Equal(EditDialog.Priority, app.Edit!.Focus);

        term.Key(KeyCode.Right).Key(KeyCode.Right);
        Assert.Contains("● high", term.Text);
        term.Press("4");
        Assert.Contains("● critical", term.Text);
        term.Key(KeyCode.Right);                                        // past the end: the next control
        Assert.Equal(EditDialog.Progress, app.Edit.Focus);
        term.Key(KeyCode.Up);                                           // the slider leaves ↑/↓ for focus
        Assert.Equal(EditDialog.Priority, app.Edit.Focus);
        term.Key(KeyCode.Home).Key(KeyCode.Left);                       // past the start: the previous one
        Assert.Equal(EditDialog.Kind, app.Edit.Focus);
        Assert.Contains("● low", term.Text);
    }

    [Fact]
    public void Progress_is_dragged_and_the_estimate_typed_then_both_show_in_the_details()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Assert.Contains("0 %  ·  2 h", term.Text);                     // item 01 in the details panel
        term.Key(KeyCode.Enter);

        Rect track = term.Screen.FindText("●──");                       // the thumb at 0 %, then the track
        int y = track.Y;
        term.Mouse(MouseKind.Down, track.X + 3, y, MouseButton.Left);
        Assert.Equal(EditDialog.Progress, app.Edit!.Focus);            // the click focused it and moved it
        term.Mouse(MouseKind.Drag, 109, y + 5, MouseButton.Left);       // dragged far past the end
        Assert.Contains("100%", term.Text);
        term.Mouse(MouseKind.Drag, track.X + 6, y, MouseButton.Left);     // 12 track cells: the 7th is 55 %
        term.Mouse(MouseKind.Up, track.X + 6, y, MouseButton.Left);
        Assert.Contains(" 55%", term.Text);

        (int x, int estimateY) = Find(term.Screen, " 2 ");             // the estimate, right-aligned in its box
        term.Click(x + 2, estimateY);                                   // just after it: the caret at the end
        Assert.Equal(EditDialog.Estimate, app.Edit.Focus);
        term.Press("0000");
        Assert.Contains("20000", term.Text);
        Assert.Contains("0–999", term.Text);                            // out of range: flagged
        term.Press('s', Modifiers.Ctrl);
        Assert.NotNull(app.Edit);                                       // not saved
        Assert.Contains("estimate: 0 to 999 hours", term.Text);

        term.Key(KeyCode.Backspace).Key(KeyCode.Backspace);
        term.Key(KeyCode.Up);                                           // 200 → 201
        term.Press('s', Modifiers.Ctrl);

        Item item = app.Items[0];
        Assert.Null(app.Edit);
        Assert.Equal(55, item.Progress);
        Assert.Equal(201, item.Estimate);
        Assert.Contains("55 %  ·  201 h", term.Text);
    }

    [Fact]
    public void Leaving_an_invalid_estimate_puts_the_last_valid_one_back()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        for (int i = 0; i < EditDialog.Estimate; i++)
        {
            term.Key(KeyCode.Tab);
        }

        term.Key(KeyCode.Backspace);                                    // empty: invalid
        term.Key(KeyCode.Tab);
        term.Key(KeyCode.Tab, Modifiers.Shift);
        Assert.Equal(EditDialog.Estimate, app.Edit!.Focus);
        term.Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);
        Assert.Equal(2, app.Items[0].Estimate);
    }

    [Fact]
    public void Clicking_outside_an_open_dropdown_closes_it()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        (int x, int y) = Find(term.Screen, "● feature");
        term.Click(x, y);
        Assert.Contains("● spike", term.Text);
        term.Click(0, 0);
        Assert.DoesNotContain("● spike", term.Text);
        Assert.Equal(0, app.Items[0].Kind);
    }

    [Fact]
    public void Right_click_on_a_row_opens_the_menu_there_and_choosing_sort_sorts()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "05  schema");
        term.Click(x + 4, y, MouseButton.Right);
        Assert.True(app.MenuOpen);
        Assert.Equal(4, app.Selected);                                   // the clicked row is selected
        CellBuffer screen = term.Screen;
        Assert.Equal((x + 4, y), Find(screen, "╭──"));                   // the menu's corner at the pointer
        Assert.Contains("│ Edit                 enter │", screen.ToString());
        (int sx, int sy) = Find(screen, "Sort by owner");
        term.Click(sx, sy);
        Assert.False(app.MenuOpen);
        Assert.Equal(4, app.SortColumn);
        Assert.Equal("ada", app.Items[0].Owner);
        Assert.Equal("schema registry", app.Items[app.Selected].Name);   // the selection follows the item
    }

    [Fact]
    public void M_opens_the_menu_under_the_selected_row_and_mnemonics_run_items()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jjm");
        CellBuffer screen = term.Screen;
        Assert.Equal(Find(screen, "03  run").Y + 1, Find(screen, "╭──").Y);
        Assert.True(screen[Find(screen, "Sort by k").X + 9, Find(screen, "Sort by k").Y].Style.Attrs.HasFlag(Attr.Underline));   // the 'i' of k&ind
        term.Press("i");
        Assert.False(app.MenuOpen);
        Assert.Equal(2, app.SortColumn);

        term.Press("m");
        term.Key(KeyCode.Escape);
        Assert.False(app.MenuOpen);
        Assert.Equal(2, app.SortColumn);
    }

    [Fact]
    public void Menu_keys_skip_separators_and_the_disabled_delete()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("m");
        term.Key(KeyCode.Up);                    // wraps past the disabled Delete, the separators and Clear due filter (no filter)
        Assert.Equal(11, app.MenuSelected);      // Filter by due date…
        term.Key(KeyCode.Down);
        Assert.Equal(0, app.MenuSelected);
        term.Press("d");                         // Delete's mnemonic does nothing while it's disabled
        Assert.True(app.MenuOpen);
        Assert.Contains("Delete", term.Text);
    }

    [Fact]
    public void The_menu_toggle_is_labeled_for_the_selected_item()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("m");
        Assert.Contains("│ Disable", term.Text);
        term.Press("b");                         // runs it: the item is now disabled
        Assert.False(app.Items[0].Enabled);
        term.Press("m");
        Assert.Contains("│ Enable ", term.Text);
    }

    [Fact]
    public void A_click_outside_the_menu_closes_it_and_still_selects_what_was_clicked()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("m");
        CellBuffer screen = term.Screen;
        (int x, int y) = Find(screen, "19  fork");
        term.Click(x, y);
        Assert.False(app.MenuOpen);
        Assert.Equal(18, app.Selected);
    }

    [Fact]
    public void Ctrl_p_then_typing_prog_and_enter_opens_the_progress_dialog()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press('p', Modifiers.Ctrl);
        Assert.True(app.Palette.IsOpen);
        Assert.Contains("COMMANDS", term.Text);
        term.Press("prog");
        Assert.Equal("Open the progress dialog", app.Palette.Match(0).Name);
        term.Key(KeyCode.Enter);
        Assert.False(app.Palette.IsOpen);
        Assert.True(app.ProgressOpen);
    }

    [Fact]
    public void Typing_in_the_palette_filters_best_first_and_highlights_the_matches()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press(":");
        Assert.Equal(20, app.Palette.MatchCount);   // an empty query lists every command available, in order (not Clear due filter)
        Assert.Equal("Edit item", app.Palette.Match(0).Name);
        term.Press("sk");
        Assert.Equal("Sort by kind", app.Palette.Match(0).Name);
        CellBuffer screen = term.Screen;
        (int x, int y) = Find(screen, "Sort by kind");
        Assert.Equal(Color.Hex(0xF5A623), screen[x, y].Style.Fg);       // S
        Assert.Equal(Color.Hex(0xF5A623), screen[x + 8, y].Style.Fg);   // k
        Assert.NotEqual(Color.Hex(0xF5A623), screen[x + 1, y].Style.Fg);
        term.Press("zzz");
        Assert.Equal(0, app.Palette.MatchCount);
        Assert.Contains("no matching commands", term.Text);
        term.Key(KeyCode.Escape);
        Assert.False(app.Palette.IsOpen);
    }

    [Fact]
    public void Clicking_a_palette_row_runs_it_and_quit_quits()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press(":stats");                    // the list is longer than the palette: filter to the row
        (int x, int y) = Find(term.Screen, "Show the stats");
        term.Click(x, y);
        Assert.False(app.Palette.IsOpen);
        Assert.Equal(ShowcaseApp.StatsPage, app.Page);

        term.Press(":quit\n");
        Assert.False(term.IsRunning);
    }

    [Fact]
    public void Open_menu_and_palette_frames_and_refiltering_allocate_nothing()
    {
        var app = new ShowcaseApp();
        var buffer = new CellBuffer(110, 34);
        app.Handle(Event.FromChar('m'), 0);

        void MenuStep(int i)
        {
            app.Handle(Event.FromKey(i % 3 == 0 ? KeyCode.Up : KeyCode.Down), 0);
            app.Handle(Event.FromMouse(new MouseEvent(MouseKind.Move, MouseButton.None, 30, 12 + i % 5, Modifiers.None)), 0);
            app.Render(buffer, 0);
        }

        Allocations.AssertNone(MenuStep);

        app.Handle(Event.FromKey(KeyCode.Escape), 0);
        app.Handle(Event.FromChar(':'), 0);

        // Type a char and undo it: the query changes, and the list is filtered again, on every key.
        void PaletteStep(int i)
        {
            if (i % 2 == 0) app.Handle(Event.FromChar("rbn"[i % 3]), 0);
            else app.Handle(Event.FromChar('z', Modifiers.Ctrl), 0);
            app.Render(buffer, 0);
        }

        Allocations.AssertNone(PaletteStep);
        Assert.True(app.Palette.IsOpen);
        Assert.Equal("", app.Palette.Query);
        Assert.Equal(20, app.Palette.MatchCount);
    }

    /// <summary>The first cell of <paramref name="text"/> (<see cref="CellBufferTesting.FindText"/> gives all the cells it covers).</summary>
    [Fact]
    public void Status_bar_shows_the_page_the_items_and_the_last_frame_time()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Assert.Matches(@"q quit +List  ·  20 items  $", term.Screen.RowText(32));
        app.RecordFrame(1234, TimeSpan.FromMicroseconds(56));
        term.Press("]]");
        Assert.Matches(@"q quit +Groups  ·  20 items  ·  56 µs  $", term.Screen.RowText(32));
    }

    [Fact]
    public void A_narrow_terminal_drops_whole_hints_and_keeps_quit()
    {
        using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
        Assert.Contains("ctrl+p commands", term.Text);
        Assert.DoesNotContain("m menu", term.Text);       // priority 0: the first to go
        term.Resize(50, 34);
        string row = term.Screen.RowText(32);
        Assert.Equal("  j/k move  ·  q quit          List  ·  20 items  ", row);
        term.Resize(30, 34);
        Assert.Equal("  q quit   List  ·  20 items  ", term.Screen.RowText(32));
    }

    [Fact]
    public void Clicking_a_key_hint_runs_its_key()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        (int x, int y) = Find(term.Screen, "ctrl+p commands");
        term.Click(x + 9, y);                              // on "commands"
        Assert.True(app.Palette.IsOpen);
        term.Key(KeyCode.Escape);

        (x, y) = Find(term.Screen, "j/k move");
        term.Click(x, y).Click(x + 7, y);
        Assert.Equal(2, app.Selected);
        term.Click(x + 9, y);                              // the separator after it: nothing
        Assert.Equal(2, app.Selected);

        term.Click("enter edit");
        Assert.Contains("EDIT ITEM · 03", term.Text);
        term.Key(KeyCode.Escape);

        Rect quit = term.FindText("q quit");
        term.Mouse(MouseKind.Down, quit.X, quit.Y, MouseButton.Left);   // the press quits: no release follows
        Assert.False(term.IsRunning);
    }

    [Fact]
    public void Clicking_fold_on_the_groups_page_folds_the_selected_group()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("]]").Key(KeyCode.Home);                          // feature
        Assert.True(app.Groups.IsExpanded(ItemTree.KindGroup));
        term.Click("←/→ fold");
        Assert.False(app.Groups.IsExpanded(ItemTree.KindGroup));
        Assert.Contains("[+] feature (4)", term.Text);
    }

    [Fact]
    public void Dragging_the_divider_resizes_the_table_and_its_columns()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Rect divider = app.Split.Divider;
        Assert.Equal(new Rect(74, 4, 3, 28), divider);   // 70 % of the 103 columns to the list
        Assert.Contains("owner", term.Text);
        Assert.Equal("│", term.Screen[75, 10].Rune.ToString());

        // Dragged 16 columns left: the table is too narrow for the owner column, so it drops it whole.
        term.Mouse(MouseKind.Down, 75, 10, MouseButton.Left).Mouse(MouseKind.Drag, 59, 3, MouseButton.Left);
        Assert.True(app.Split.IsDragging);
        Assert.DoesNotContain("owner", term.Text);
        Assert.Equal("│", term.Screen[59, 10].Rune.ToString());

        // Back right, past the details panel's minimum: it stops there, and the owner column is back.
        term.Mouse(MouseKind.Drag, 105, 10, MouseButton.Left).Mouse(MouseKind.Up, 105, 10, MouseButton.Left);
        Assert.False(app.Split.IsDragging);
        Assert.Contains("owner", term.Text);
        Assert.Equal(110 - 2 - ShowcaseApp.DetailsMinWidth - 3, app.Split.Divider.X);
        Assert.Matches("SELECTED · 01 +$", term.Screen.RowText(4).TrimEnd() + " ");
    }

    [Fact]
    public void Angle_brackets_move_the_divider_and_equals_resets_it()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        int start = app.Split.Divider.X;
        term.Press("<<<");
        Assert.Equal(start - 3 * ShowcaseApp.NudgeCells, app.Split.Divider.X);
        term.Press(">");
        Assert.Equal(start - 2 * ShowcaseApp.NudgeCells, app.Split.Divider.X);
        term.Press("=");
        Assert.Equal(start, app.Split.Divider.X);
        Assert.Equal(700, app.Split.Permille);

        // The same from the palette, and the hint: clicking "< > resize" presses '>'.
        term.Press(":narrow").Key(KeyCode.Enter);
        Assert.Equal(start - ShowcaseApp.NudgeCells, app.Split.Divider.X);
        term.Click("< > resize");
        Assert.Equal(start, app.Split.Divider.X);
    }

    [Fact]
    public void The_divider_lights_up_under_the_pointer()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Color idle = term.Screen[75, 10].Style.Fg;
        term.Mouse(MouseKind.Move, 75, 20);
        Assert.True(app.Split.IsHovered);
        Assert.NotEqual(idle, term.Screen[75, 10].Style.Fg);
        term.Mouse(MouseKind.Move, 30, 20);
        Assert.Equal(idle, term.Screen[75, 10].Style.Fg);
    }

    [Fact]
    public void The_due_column_shows_overdue_dates_in_red_and_goes_first_when_narrow()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Assert.Equal(ShowcaseApp.DemoToday, app.Today);
        Assert.Equal(Coral, term.Screen.StyleOf("Nov 22").Fg);   // item 01, 8 days before today
        Assert.Equal(Muted, term.Screen.StyleOf("Dec 03").Fg);
        Assert.Matches("05  schema registry +spike +▲ low +barbara +—", term.Text);
        Assert.Contains("Nov 22  ·  8 days overdue", term.Text);
        Assert.Equal(Coral, term.Screen.StyleOf("8 days overdue").Fg);

        term.Press("j");
        Assert.Contains("Dec 03  ·  in 3 days", term.Text);
        term.Press("jjj");
        Assert.Contains("5 · DUE", term.Text);
        Assert.Matches("5 · DUE +\\n.*│ —", term.Text.Replace("\r", ""));

        term.Resize(96, 34);                                             // the table loses the due column first
        Assert.DoesNotContain("Nov 22", term.Text);
        Assert.Contains("owner", term.Text);
    }

    [Fact]
    public void A_due_date_is_picked_from_the_calendar_and_saved()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        for (int i = 0; i < EditDialog.Due; i++)
        {
            term.Key(KeyCode.Tab);
        }

        Assert.Equal(EditDialog.Due, app.Edit!.Focus);
        Assert.Contains("2026-11-22", term.Text);
        term.Key(KeyCode.Enter);                                         // opens on the date
        Assert.True(app.Edit.DueDate.IsOpen);
        Assert.Contains("November 2026", term.Text);
        Snapshot.Verify(term.Screen, "calendar");                        // __snapshots__/calendar.txt: the popup over the dialog
        term.Key(KeyCode.Down).Key(KeyCode.Right);                       // a week and a day later
        term.Key(KeyCode.Escape);                                        // closes the calendar, not the dialog
        Assert.NotNull(app.Edit);
        Assert.Contains("2026-11-22", term.Text);

        term.Key(KeyCode.Down, Modifiers.Alt).Key(KeyCode.Down).Key(KeyCode.Right).Key(KeyCode.Enter);
        Assert.False(app.Edit.DueDate.IsOpen);
        Assert.Contains("2026-11-30", term.Text);
        term.Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);
        Assert.Equal(new DateOnly(2026, 11, 30), app.Items[0].Due);
        Assert.Contains("Nov 30  ·  today", term.Text);
    }

    [Fact]
    public void The_calendar_opens_and_picks_with_the_mouse()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        Rect button = app.Edit!.DueDate.Button;
        term.Click(button.X, button.Y);
        Assert.Equal(EditDialog.Due, app.Edit.Focus);
        Assert.True(app.Edit.DueDate.IsOpen);
        Rect days = app.Edit.DueDate.Calendar.Area;
        Assert.True(days.Bottom <= button.Y || days.Y > button.Y);       // beside the field, not over it

        term.Click(days.X + 19, days.Y);                                 // ›: December
        Assert.Contains("December 2026", term.Text);
        (int x, int y) = Find(term.Screen, "24");
        term.Click(x, y);
        Assert.False(app.Edit.DueDate.IsOpen);
        Assert.Equal(new DateOnly(2026, 12, 24), app.Edit.DueDate.Value);

        term.Click(button.X, button.Y);
        Assert.True(app.Edit.DueDate.IsOpen);
        term.Click("▐█▌ enabled");                                       // a click outside closes it and goes on
        Assert.False(app.Edit.DueDate.IsOpen);
        Assert.Equal(EditDialog.Enabled, app.Edit.Focus);
        Assert.Equal(new DateOnly(2026, 12, 24), app.Edit.DueDate.Value);
    }

    [Fact]
    public void Text_that_is_not_a_date_is_flagged_and_not_saved()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        Rect button = app.Edit!.DueDate.Button;
        term.Click(button.X - 3, button.Y);                              // on the text: the caret, not the calendar
        Assert.False(app.Edit.DueDate.IsOpen);
        term.Key(KeyCode.Backspace).Press("x");
        Assert.Contains("yyyy-mm-dd", term.Text);                        // the box says what it wants
        term.Press('s', Modifiers.Ctrl);
        Assert.NotNull(app.Edit);
        Assert.Contains("due: a date like 2026-12-04, or empty", term.Text);

        term.Key(KeyCode.End).Press('u', Modifiers.Ctrl).Press('s', Modifiers.Ctrl);   // empty: no date
        Assert.Null(app.Edit);
        Assert.Null(app.Items[0].Due);
    }

    [Fact]
    public void A_tall_screen_shows_the_due_month_under_the_details()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 46);
        Assert.Contains("November 2026", term.Text);
        Rect header = term.Screen.FindText("November 2026");
        int week = Enumerable.Range(header.Y + 2, 6).First(y => term.Screen.RowText(y).IndexOf("22", header.X - 4) >= 0);
        int x = term.Screen.RowText(week).IndexOf("22", header.X - 4);
        Assert.Equal(Coral, term.Screen.StyleAt(x, week).Bg);           // the due day, overdue
        term.Press("jjjj");                                              // item 05: no date, no calendar
        Assert.DoesNotContain("November 2026", term.Text);

        term.Resize(110, 34);
        term.Press("k");
        Assert.DoesNotContain("December 2026", term.Text);               // no room under the details
    }

    [Fact]
    public void Clicking_the_due_header_sorts_by_date_and_time_with_no_date_last()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Click("due ");
        Assert.Equal(5, app.SortColumn);
        Assert.Equal(new DateOnly(2026, 11, 22), app.Items[0].Due);
        Assert.Null(app.Items[^1].Due);
        Assert.Equal(1, app.Items[app.Selected].Number);                 // the same item stays selected
        int Position(int number) => app.Items.ToList().FindIndex(item => item.Number == number);
        Assert.True(Position(16) < Position(13));                        // the same day: 11:30 before 17:00
    }

    [Fact]
    public void A_due_time_typed_as_1700_is_saved_and_shown_after_the_date()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Click("hh:mm");                                             // item 01 has a date and no time
        Assert.Equal(EditDialog.Time, app.Edit!.Focus);
        term.Press("17x00");                                             // the x is refused
        Assert.Equal("1700", app.Edit.DueTime.Text);                     // typing never rewrites the text
        Assert.Equal(new TimeOnly(17, 0), app.Edit.DueTime.Value);
        term.Key(KeyCode.Tab);                                           // leaving writes it as HH:mm
        Assert.Equal("17:00", app.Edit.DueTime.Text);
        Assert.Contains("2026-11-22 ▾", term.Text);

        term.Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);
        Assert.Equal(new TimeOnly(17, 0), app.Items[0].DueTime);
        Assert.Matches("01  parse & valida…  feature  ▲ low       ada        Nov 22 17:00", term.Text);
        Assert.Contains("Nov 22 17:00  ·  8 days overdue", term.Text);
    }

    [Fact]
    public void A_due_time_without_a_date_is_cleared_with_a_toast()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jjjj").Key(KeyCode.Enter);                           // item 05: no date
        term.Click("hh:mm");
        term.Press("930").Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);                                           // saved, without the time
        Assert.Null(app.Items[4].Due);
        Assert.Null(app.Items[4].DueTime);
        Assert.Equal(ToastKind.Warning, app.Toasts[1].Kind);
        Assert.Contains("time cleared · it needs a due date", term.Text);
        Assert.Contains("saved · schema registry", term.Text);

        term.Press("kk").Key(KeyCode.Enter);                             // item 03: Dec 14 17:00
        Assert.Equal("17:00", app.Edit!.DueTime.Text);
        term.Click("2026-12-14");
        term.Key(KeyCode.End).Press('u', Modifiers.Ctrl).Press('s', Modifiers.Ctrl);   // the date cleared, the time left
        Assert.Null(app.Items[2].Due);
        Assert.Null(app.Items[2].DueTime);
        Assert.Equal(ToastKind.Warning, app.Toasts[app.Toasts.Count - 1].Kind);

        term.Key(KeyCode.Enter);                                         // no warning when there's no time to drop
        term.Press('s', Modifiers.Ctrl);
        Assert.Equal(ToastKind.Success, app.Toasts[app.Toasts.Count - 1].Kind);
    }

    [Fact]
    public void Typing_into_a_field_that_holds_a_time_replaces_it()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("jj").Key(KeyCode.Enter);                             // item 03, due at 17:00
        Assert.Equal("17:00", app.Edit!.DueTime.Text);
        for (int i = 0; i < EditDialog.Time; i++)
        {
            term.Key(KeyCode.Tab);
        }

        Assert.Equal(EditDialog.Time, app.Edit.Focus);
        term.Press("0700");
        Assert.Equal("0700", app.Edit.DueTime.Text);
        term.Key(KeyCode.Enter);
        Assert.Equal("07:00", app.Edit.DueTime.Text);
        Assert.Equal(new TimeOnly(7, 0), app.Edit.DueTime.Value);
    }

    [Fact]
    public void Text_that_is_not_a_time_is_flagged_and_not_saved()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Enter);
        term.Click("hh:mm");
        term.Press("2400");
        Assert.False(app.Edit!.DueTime.IsValid);
        Assert.Equal(Coral, term.Screen.StyleOf("2400").Fg);
        term.Press('s', Modifiers.Ctrl);
        Assert.NotNull(app.Edit);
        Assert.Contains("time: like 17:00 or 1700, or empty", term.Text);

        term.Key(KeyCode.Tab);                                           // leaving puts back the last valid time read
        Assert.Equal("02:40", app.Edit.DueTime.Text);                    // on the way: "240"
        Assert.True(app.Edit.DueTime.IsValid);
    }

    [Fact]
    public void Overdue_is_judged_by_the_date_and_time_against_now()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        Assert.Equal(ShowcaseApp.DemoNow, app.Now);                      // 14:00 on DemoToday
        Assert.Equal(new DateTime(2026, 11, 30, 14, 0, 0), app.Now);
        Assert.Equal(Muted, term.Screen.StyleOf("Nov 30 17:00").Fg);     // item 13: later today
        Assert.Equal(Coral, term.Screen.StyleOf("Nov 30 11:30").Fg);     // item 16: earlier today
        Assert.Equal(Coral, term.Screen.StyleOf("Nov 25 09:30").Fg);     // item 08: an earlier day

        term.Press(new string('j', 12));                                 // item 13
        Assert.Contains("Nov 30 17:00  ·  in 3 h", term.Text);
        Assert.Equal(Muted, term.Screen.StyleOf("Nov 30 17:00").Fg);
        term.Press("jjj");                                               // item 16
        Assert.Contains("Nov 30 11:30  ·  2 h overdue", term.Text);    // 2 h 30 min: whole hours
        Assert.Equal(Coral, term.Screen.StyleOf("2 h overdue").Fg);

        var later = new ShowcaseApp(ShowcaseApp.DemoNow.AddMinutes(200));   // 17:20: item 13 is overdue too
        using var lateTerm = new TestTerminal(later, 110, 34);
        Assert.Equal(Coral, lateTerm.Screen.StyleOf("Nov 30 17:00").Fg);
        lateTerm.Press(new string('j', 12));
        Assert.Contains("Nov 30 17:00  ·  20 min overdue", lateTerm.Text);

        // A date without a time is overdue only once its day has passed.
        var item = new Item { Name = "n", Owner = "o", Due = ShowcaseApp.DemoToday };
        Assert.False(item.IsOverdue(ShowcaseApp.DemoToday.ToDateTime(new TimeOnly(23, 59))));
        Assert.True(item.IsOverdue(ShowcaseApp.DemoToday.AddDays(1).ToDateTime(TimeOnly.MinValue)));
        item.DueTime = new TimeOnly(14, 0);
        Assert.False(item.IsOverdue(ShowcaseApp.DemoNow));                // due at this minute: not yet past
        Assert.True(item.IsOverdue(ShowcaseApp.DemoNow.AddSeconds(1)));
    }

    private static readonly DateRange December = new(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));

    [Fact]
    public void A_typed_range_filters_the_list_by_due_date()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("f");
        Assert.NotNull(app.FilterDialog);
        Assert.Contains("FILTER BY DUE DATE", term.Text);
        Assert.Contains("yyyy-mm-dd – yyyy-mm-dd ▾", term.Text);
        Assert.Contains("no filter", term.Text);
        term.Press("2026-12-01");                                        // a whole date: on to the end by itself
        Assert.Equal(DateRangePart.End, app.FilterDialog!.Range.Part);
        Assert.Contains("not a valid range", term.Text);
        term.Press("2026-12-31");
        Assert.Contains("2026-12-01 – 2026-12-31 ▾", term.Text);
        Assert.Contains("11 items due", term.Text);                      // counted as typed
        term.Key(KeyCode.Enter);                                         // applies, rather than open the calendar

        Assert.Null(app.FilterDialog);
        Assert.Equal(December, app.DueFilter);
        Assert.Equal(11, app.Shown.Count);
        Assert.All(app.Shown, item => Assert.True(item.Due is DateOnly due && December.Contains(due)));
        Assert.Equal(20, app.Items.Count);
        Assert.Contains("ITEMS · 11 of 20", term.Text);
        Assert.DoesNotContain("01  parse", term.Text);                   // Nov 22
        Assert.DoesNotContain("05  schema", term.Text);                  // no date
        Assert.Equal(2, app.SelectedItem!.Number);                       // 01 is hidden: the next one shown
        Assert.Matches(@"^  due 2026-12-01 – 2026-12-31 · esc clears   j/k move .* List  ·  11 of 20 items  $", term.Screen.RowText(32));
        Assert.Equal(Color.Hex(0x38BDF8), term.Screen.StyleOf("2026-12-31").Fg);
    }

    [Fact]
    public void A_range_is_picked_in_the_popup_with_two_clicks()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press(":filter");                                           // the palette has it too
        Assert.Equal("Filter by due date…", app.Palette.Match(0).Name);
        term.Key(KeyCode.Enter);
        DateRangeInputState range = app.FilterDialog!.Range;
        term.Click(range.Button.X, range.Button.Y);
        Assert.True(range.IsOpen);
        Assert.Contains("November 2026", term.Text);                     // on today, two months side by side
        Assert.Contains("December 2026", term.Text);

        (int x, int y) = DayCell(range.Calendar, new DateOnly(2026, 12, 1));
        term.Click(x, y);
        Assert.True(range.IsPicking);
        (x, y) = DayCell(range.Calendar, new DateOnly(2026, 12, 31));
        term.Click(x, y);
        Assert.False(range.IsOpen);
        Assert.Equal(December, range.Value);
        Assert.Contains("2026-12-01 – 2026-12-31 ▾", term.Text);

        term.Click("Apply");
        Assert.Null(app.FilterDialog);
        Assert.Equal(December, app.DueFilter);
        Assert.Equal(11, app.Shown.Count);
    }

    [Fact]
    public void The_open_range_popup_gets_enter_and_esc_first()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Press("f").Key(KeyCode.Down, Modifiers.Alt);
        DateRangeInputState range = app.FilterDialog!.Range;
        Assert.True(range.IsOpen);
        term.Key(KeyCode.Enter);                                         // picks the start (today), doesn't apply
        Assert.True(range.IsPicking);
        term.Key(KeyCode.Right).Key(KeyCode.Right).Key(KeyCode.Right);   // the preview runs into December
        Snapshot.Verify(term.Screen, "range");                           // __snapshots__/range.txt: the popup while picking
        term.Key(KeyCode.Escape);                                        // drops the start
        Assert.True(range.IsOpen);
        Assert.False(range.IsPicking);
        term.Key(KeyCode.Escape);                                        // closes the calendar
        Assert.False(range.IsOpen);
        Assert.NotNull(app.FilterDialog);
        term.Key(KeyCode.Escape);                                        // cancels the dialog
        Assert.Null(app.FilterDialog);
        Assert.Null(app.DueFilter);

        term.Press("f").Key(KeyCode.Down, Modifiers.Alt).Key(KeyCode.Enter).Key(KeyCode.Down).Key(KeyCode.Enter);
        Assert.Equal(new DateRange(ShowcaseApp.DemoToday, ShowcaseApp.DemoToday.AddDays(7)), app.FilterDialog!.Range.Value);
        term.Key(KeyCode.Tab).Key(KeyCode.Enter);                        // Apply
        Assert.Equal(new DateRange(ShowcaseApp.DemoToday, ShowcaseApp.DemoToday.AddDays(7)), app.DueFilter);
    }

    [Fact]
    public void Esc_the_menu_the_palette_and_a_click_on_the_status_bar_clear_the_filter()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        term.Key(KeyCode.Escape);                                        // no filter: Esc does nothing
        Assert.Null(app.DueFilter);
        Assert.Equal(0, app.Selected);

        app.DueFilter = December;
        term.Key(KeyCode.Escape);
        Assert.Null(app.DueFilter);
        Assert.Equal(20, app.Shown.Count);
        Assert.Equal(2, app.SelectedItem!.Number);                       // the item selected while filtered stays selected
        Assert.Matches(@"^  j/k move .* List  ·  20 items  $", term.Screen.RowText(32));

        term.Press(":");
        Assert.DoesNotContain("Clear due filter", term.Text);            // only while there's a filter
        term.Key(KeyCode.Escape);
        app.DueFilter = December;
        term.Press(":clear");
        Assert.Equal("Clear due filter", app.Palette.Match(0).Name);
        term.Key(KeyCode.Enter);
        Assert.Null(app.DueFilter);

        term.Press("m");
        Assert.Equal(Color.Hex(0x3A4252), term.Screen.StyleOf("Clear due filter").Fg);   // disabled without a filter
        term.Key(KeyCode.Escape);
        app.DueFilter = December;
        term.Press("ml");                                                // C&lear
        Assert.False(app.MenuOpen);
        Assert.Null(app.DueFilter);

        app.DueFilter = December;
        term.Render();
        term.Click("esc clears");
        Assert.Null(app.DueFilter);
    }

    [Fact]
    public void Sorting_and_editing_keep_to_the_filter()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        app.DueFilter = December;
        term.Press("jj");                                                // item 04
        Assert.Equal(4, app.SelectedItem!.Number);
        term.Click("due ");                                              // sorts the filtered list by date
        Assert.Equal(5, app.SortColumn);
        Assert.Equal(new DateOnly(2026, 12, 2), app.Shown[0].Due);
        Assert.Equal(new DateOnly(2026, 12, 28), app.Shown[^1].Due);
        Assert.Equal(11, app.Shown.Count);
        Assert.Equal(4, app.SelectedItem!.Number);                       // the same item stays selected
        Assert.Equal(app.Shown.Count(item => item.Due < new DateOnly(2026, 12, 25)), app.Selected);

        term.Key(KeyCode.Enter);                                         // move item 04 out of December
        term.Click("2026-12-25");
        term.Key(KeyCode.End).Press('u', Modifiers.Ctrl).Press("2027-01-15").Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);
        Assert.Equal(new DateOnly(2027, 1, 15), app.Items.Single(item => item.Number == 4).Due);
        Assert.Equal(10, app.Shown.Count);
        Assert.DoesNotContain(app.Shown, item => item.Number == 4);
        Assert.Equal(new DateOnly(2026, 12, 28), app.SelectedItem!.Due);  // the next one down
        Assert.Equal("hidden by the due filter · verify & return diff", app.Toasts[app.Toasts.Count - 1].Message);
        Assert.Equal(ToastKind.Info, app.Toasts[app.Toasts.Count - 1].Kind);
        Assert.Contains("ITEMS · 10 of 20", term.Text);

        term.Advance(5000).Press("]]");                                  // the toasts gone, the groups show the same items
        Assert.DoesNotContain("verify & return", term.Text);
        Assert.Contains("eval fixtures", term.Text);
    }

    [Fact]
    public void Saving_an_item_out_of_the_filter_on_the_groups_page_moves_the_tree_on_too()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        app.DueFilter = December;
        term.Press("]]");
        Assert.Equal(ShowcaseApp.GroupsPage, app.Page);
        Item edited = app.SelectedItem!;
        term.Key(KeyCode.Enter);
        app.Edit!.DueDate.Value = new DateOnly(2027, 1, 15);
        term.Press('s', Modifiers.Ctrl);
        Assert.Null(app.Edit);
        Assert.DoesNotContain(edited, app.Shown);
        Assert.NotNull(app.SelectedItem);
        Assert.Equal(ItemTree.NodeOf(app.SelectedItem!), app.Groups.SelectedNode);   // not the hidden item's group
    }

    [Fact]
    public void A_filter_that_matches_nothing_leaves_no_item_to_act_on()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 34);
        app.DueFilter = new DateRange(new DateOnly(2027, 2, 1), new DateOnly(2027, 2, 3));
        term.Render();
        Assert.Empty(app.Shown);
        Assert.Null(app.SelectedItem);
        Assert.Contains("nothing is due in these days", term.Text);
        Assert.Contains("SELECTED · —", term.Text);
        Assert.Contains("ITEMS · 0 of 20", term.Text);
        term.Press("jk ").Key(KeyCode.Enter).Press("y");                 // nothing to move, toggle, edit or copy
        Assert.Null(app.Edit);
        Assert.Null(app.TakeCopy());
        term.Press("m");
        Rect edit = term.FindText("Edit");
        Assert.Equal(Color.Hex(0x3A4252), term.Screen.StyleAt(edit.X + 1, edit.Y).Fg);   // disabled (the E is its mnemonic)
        term.Key(KeyCode.Escape).Press("]]");
        Assert.Equal(ShowcaseApp.GroupsPage, app.Page);
        term.Key(KeyCode.Escape);
        Assert.Equal(20, app.Shown.Count);
        Assert.Equal(1, app.SelectedItem!.Number);
    }

    [Fact]
    public void The_details_calendar_shades_the_filter()
    {
        var app = new ShowcaseApp();
        using var term = new TestTerminal(app, 110, 46);
        app.DueFilter = December;                                        // selects item 02, due Dec 03
        term.Render();
        Rect weekdays = term.Screen.FindText("Mo Tu We");
        (int X, int Y) Cell(int day) => (weekdays.X + (day % 7) * 3, weekdays.Y + 1 + day / 7);   // the grid starts on Mon Nov 30
        Color Bg((int X, int Y) cell) => term.Screen.StyleAt(cell.X, cell.Y).Bg;
        Assert.Equal(Tint, Bg(Cell(15)));                                // Dec 15: in the range
        Assert.Equal(Tint, Bg((Cell(15).X + 2, Cell(15).Y)));            // and the gap after it: a band
        Assert.Equal(Green, Bg(Cell(1)));                                // Dec 01: an end
        Assert.Equal(Green, Bg(Cell(31)));                               // Dec 31: the other end
        Assert.Equal(Green, Bg(Cell(3)));                                // Dec 03: the item's due day
        Assert.NotEqual(Tint, Bg(Cell(0)));                              // Nov 30: outside
        Assert.NotEqual(Tint, Bg(Cell(32)));                             // Jan 01

        term.Key(KeyCode.Escape);                                        // cleared: no shading
        Assert.NotEqual(Tint, Bg(Cell(15)));
        Assert.Equal(Green, Bg(Cell(3)));
    }

    [Fact]
    public void Filtered_frames_and_an_open_range_popup_allocate_nothing()   // the app called directly: TestTerminal copies every frame
    {
        var app = new ShowcaseApp();
        var buffer = new CellBuffer(110, 34);
        app.DueFilter = December;
        app.Render(buffer, 0);

        void ListStep(int i)
        {
            app.Handle(Event.FromKey(i % 3 == 0 ? KeyCode.Up : KeyCode.Down), 0);
            app.Render(buffer, 0);
        }

        Allocations.AssertNone(ListStep);

        app.Handle(Event.FromChar('f'), 0);
        app.Handle(Event.FromKey(KeyCode.Down, Modifiers.Alt), 0);
        app.Handle(Event.FromKey(KeyCode.Enter), 0);
        app.Render(buffer, 0);

        void PickingStep(int i)
        {
            app.Handle(Event.FromKey(i % 3 == 0 ? KeyCode.Left : KeyCode.Right), 0);
            app.Render(buffer, 0);
        }

        Allocations.AssertNone(PickingStep);
        Assert.True(app.FilterDialog!.Range.IsPicking);
    }

    /// <summary>The cell a day of the open popup's calendar is drawn at.</summary>
    private static (int X, int Y) DayCell(CalendarState calendar, DateOnly day)
    {
        Rect area = calendar.Area;
        for (int y = area.Y; y < area.Bottom; y++)
        {
            for (int x = area.X; x < area.Right; x++)
            {
                if (calendar.DayAt(x, y) == day)
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException($"{day} is not on screen");
    }

    private static readonly Color Coral = Color.Hex(0xF87171);   // the Showcase theme's
    private static readonly Color Muted = Color.Hex(0x7D8696);
    private static readonly Color Green = Color.Hex(0x34D399);
    private static readonly Color Tint = Color.Hex(0x1E3A5F);

    private static (int X, int Y) Find(CellBuffer buffer, string text)
    {
        Rect at = buffer.FindText(text);
        return (at.X, at.Y);
    }
}
