using Tuinet.Widgets;

namespace Tuinet.Samples.Showcase;

/// <summary>
/// Main screen: a tabbed panel (the 20-item list, stats, the items as a tree of groups) beside a details panel, with a
/// divider to drag between them, plus the edit and progress dialogs, a context menu on the rows and a command palette
/// over every action, and a due date filter (a <see cref="DateRangeInput"/> in a small dialog). An <see cref="IApp"/>, so tests drive it with Tuinet.Testing's <c>TestTerminal</c>; Program.cs
/// wraps it to reach the terminal.
/// </summary>
public sealed class ShowcaseApp : IApp
{
    private readonly Item[] _items;
    private Item[] _shown;       // what the list and the groups show: _items, or those due in _filter, in the same order
    private DateRange? _filter;
    private ListState _list;
    private TabsState _tabs;
    private TreeState _tree = new();
    private SplitState _split = new(700);   // the list | details divider: 70 % to the list
    private readonly Ring _frameBytes = new(FrameHistory);
    private readonly Ring _frameMicroseconds = new(FrameHistory);
    private readonly Bar[] _kindBars = new Bar[Item.Kinds.Length];
    private readonly Bar[] _priorityBars = new Bar[Item.Priorities.Length];
    private EditDialog? _edit;
    private FilterDialog? _filterDialog;
    private ProgressDialog? _progress;
    private readonly Toasts _toasts = new();
    private ProgressDialog? _job;   // the dialog whose job's result is awaited, kept after it closes
    private int _jobsDone;
    private string? _copy;
    private int _sortColumn;
    private bool _sortDescending;
    private long _lastClickMs = long.MinValue;
    private int _lastClickRow = -1;
    private int _lastClickNode = -1;
    private long _nowMs;
    private bool _quit;
    private Rect _hintsArea;   // where the key hints were last drawn, for clicks
    private Rect _filterArea;  // where the status bar last showed the filter ("… · esc clears"), for clicks

    // The context menu: right-click a row, or 'm' for the selected one. Its anchor is null for "under the selected row".
    private readonly MenuItem[] _menuItems =
    [
        new("&Edit", "enter"),
        new("Disa&ble", "space"),      // relabeled for the selected item before each use
        new("&Copy name", "y"),
        MenuItem.Separator,
        new("Sort by &number"),
        new("Sort by n&ame"),
        new("Sort by k&ind"),
        new("Sort by &priority"),
        new("Sort by &owner"),
        new("Sort by d&ue"),
        MenuItem.Separator,
        new("&Filter by due date…", "f"),
        new("C&lear due filter", "esc"),         // enabled while a filter is on
        MenuItem.Separator,
        new("&Delete", "del", Enabled: false),   // nothing is deleted in a demo: shows the disabled style
    ];

    private const int MenuFilter = 11;
    private const int MenuClearFilter = 12;

    private MenuState _menu;
    private bool _menuOpen;
    private Rect? _menuAnchor;

    private readonly CommandPalette _palette;

    /// <param name="now">The time overdue is judged by, on the day the sample items are due around; default
    /// <see cref="DemoNow"/>, so tests and screenshots stay the same from day to day. Program.cs passes the real local
    /// time.</param>
    public ShowcaseApp(DateTime? now = null)
    {
        Now = now ?? DemoNow;
        Today = DateOnly.FromDateTime(Now);
        _items = Item.Samples(Today);
        _shown = _items;
        Command[] commands =
        [
            new("Edit item", "enter", app => app.EditSelected(), app => app.SelectedItem is not null),
            new("Toggle enabled", "space", app => app.ToggleSelected(), app => app.SelectedItem is not null),
            new("Copy name", "y", app => app.CopySelected(), app => app.SelectedItem is not null),
            new("Sort by number", "", app => app.SortBy(0)),
            new("Sort by name", "", app => app.SortBy(1)),
            new("Sort by kind", "", app => app.SortBy(2)),
            new("Sort by priority", "", app => app.SortBy(3)),
            new("Sort by owner", "", app => app.SortBy(4)),
            new("Sort by due", "", app => app.SortBy(5)),
            new("Filter by due date…", "f", app => app.OpenFilter()),
            new("Clear due filter", "esc", app => app.DueFilter = null, app => app.DueFilter is not null),
            new("Show the list", "alt+1", app => app.ShowPage(ListPage)),
            new("Show the stats", "alt+2", app => app.ShowPage(StatsPage)),
            new("Show the groups", "alt+3", app => app.ShowPage(GroupsPage)),
            new("Next tab", "]", app => app.ShowPage((app.Page + 1) % Pages.Length)),
            new("Widen the list", ">", app => app.Resize(NudgeCells)),
            new("Narrow the list", "<", app => app.Resize(-NudgeCells)),
            new("Reset the split", "=", app => app.ResetSplit()),
            new("Open the context menu", "m", app => app.OpenMenu(null)),
            new("Open the progress dialog", "p", app => app.OpenProgress()),
            new("Quit", "q", app => app.Quit()),
        ];
        _palette = new CommandPalette(commands);

        // Kind groups start open and priority groups closed, so both expanders show on the Groups tab.
        for (int kind = 0; kind < Item.Kinds.Length; kind++)
        {
            _tree.Expand(ItemTree.KindGroup + kind);
        }
    }

    /// <summary>Every item, in the list's order.</summary>
    public IReadOnlyList<Item> Items => _items;

    /// <summary>The items the list and the groups show: all of them, or those due in <see cref="DueFilter"/>. <see cref="Selected"/> indexes these.</summary>
    public IReadOnlyList<Item> Shown => _shown;

    /// <summary>The selected item, or null when the filter leaves none.</summary>
    public Item? SelectedItem => (uint)_list.Selected < (uint)_shown.Length ? _shown[_list.Selected] : null;

    /// <summary>
    /// Only items due in this range are shown (items without a date are hidden); null shows them all. The selected item
    /// stays selected if it's still shown, otherwise the next one shown after it is.
    /// </summary>
    public DateRange? DueFilter
    {
        get => _filter;
        set
        {
            _filter = value;
            Refilter(SelectedItem);
            if (Page == GroupsPage && SelectedItem is Item selected)
            {
                _tree.Select(ItemTree.NodeOf(selected), new ItemTree(_shown));   // the tree follows the list, as on opening the tab
            }
        }
    }

    /// <summary>The day the sample items are due around: <see cref="Now"/>'s date.</summary>
    public DateOnly Today { get; }

    /// <summary>The time overdue is judged by: an item is overdue once its date and time have passed.</summary>
    public DateTime Now { get; }

    /// <summary>The fixed "today" of tests and screenshots.</summary>
    public static readonly DateOnly DemoToday = new(2026, 11, 30);

    /// <summary>The fixed "now" of tests and screenshots: 14:00 on <see cref="DemoToday"/>.</summary>
    public static readonly DateTime DemoNow = DemoToday.ToDateTime(new TimeOnly(14, 0));
    public int Selected => _list.Selected;
    public int Page => _tabs.Selected;

    public const int ListPage = 0;
    public const int StatsPage = 1;
    public const int GroupsPage = 2;
    private static readonly string[] Pages = ["List", "Stats", "Groups"];

    /// <summary>The Groups tab's tree: its selection follows the list's, and selecting an item there selects it in the list.</summary>
    public TreeState Groups => _tree;
    public EditDialog? Edit => _edit;
    public FilterDialog? FilterDialog => _filterDialog;
    public bool ProgressOpen => _progress is not null;
    public bool MenuOpen => _menuOpen;
    public int MenuSelected => _menu.Selected;
    public CommandPalette Palette => _palette;
    public int SortColumn => _sortColumn;
    public bool SortDescending => _sortDescending;

    /// <summary>The divider between the list and the details: drag it, or press &lt;/&gt; to move it and = to reset it.</summary>
    public SplitState Split => _split;

    /// <summary>What &lt; and &gt; move the divider by.</summary>
    public const int NudgeCells = 2;

    /// <summary>The details panel keeps at least this many columns.</summary>
    public const int DetailsMinWidth = 30;

    /// <summary>Two clicks on the same row within this long open the edit dialog.</summary>
    public const int DoubleClickMs = 400;

    /// <summary>Text to put on the clipboard (the loop sends it with <see cref="Terminal.CopyToClipboard"/>), taken once.</summary>
    public string? TakeCopy()
    {
        string? text = _copy;
        _copy = null;
        return text;
    }

    /// <summary>Frames kept for the stats page's sparklines.</summary>
    public const int FrameHistory = 120;

    /// <summary>Five bars of 7 columns with 1-column gaps: every kind's name fits under its bar.</summary>
    private const int KindChartWidth = 39;

    /// <summary>
    /// The terminal moves scrolled bands narrower than the screen itself (left/right margins; see
    /// <see cref="Terminal.LeftRightMarginsActive"/>): the table scrolls beside the details panel for a fraction of the
    /// bytes. Shown on the stats page.
    /// </summary>
    public bool LeftRightMargins { get; set; }

    /// <summary>
    /// The terminal repeats glyphs itself (REP; see <see cref="Terminal.RepeatSequencesActive"/>): the borders and rules
    /// cost a few bytes each instead of a glyph per cell. Shown on the stats page.
    /// </summary>
    public bool RepeatSequences { get; set; }

    /// <summary>What a frame cost, charted on the stats page (the loop reports it after each <see cref="Terminal.Present"/>).</summary>
    public void RecordFrame(long bytes, TimeSpan time)
    {
        _frameBytes.Add(bytes);
        _frameMicroseconds.Add(time.TotalMicroseconds);
    }

    /// <summary>The loop redraws on a timer only while something animates; otherwise it sleeps until input.</summary>
    public bool IsAnimating(long nowMs) => _progress?.IsAnimating(nowMs) == true;

    /// <summary>Messages ("saved · …", "copied · …", how the progress job went), stacked over the bottom-right corner.</summary>
    public Toasts Toasts => _toasts;

    /// <summary>The progress dialog whose job is running or last ran, if any.</summary>
    public ProgressDialog? Job => _job;

    /// <summary>
    /// Sends a message to the loop from any thread (<see cref="Terminal.Post"/>): the progress dialog's job reports how it
    /// went with it. Null in tests, which post the result themselves.
    /// </summary>
    public Action<object>? Post { get; set; }

    /// <summary>When the next toast expires: the loop wakes then with a tick, even when idle.</summary>
    public long NextDueMs => _toasts.DueMs;

    long IApp.NextDueMs(long nowMs) => NextDueMs;

    /// <summary>Returns false when the app should exit.</summary>
    public bool Handle(Event ev, long nowMs)
    {
        _toasts.Update(nowMs);
        int page = Page;
        bool running = HandleEvent(ev, nowMs);
        if (Page == GroupsPage && page != GroupsPage && SelectedItem is Item selected)
        {
            // Opening the Groups tab: show the list's selected item there (opening its group if needed).
            _tree.Select(ItemTree.NodeOf(selected), new ItemTree(_shown));
        }

        return running;
    }

    private bool HandleEvent(Event ev, long nowMs)
    {
        _nowMs = nowMs;

        // Toasts are drawn over everything, dialogs too, so they get the first look at a click.
        if (ev.Kind == EventKind.Mouse && _toasts.HandleMouse(ev.Mouse))
        {
            return true;
        }

        if (ev.Kind == EventKind.Message && ev.Message is ProgressDialog.JobDone done)
        {
            JobDone(done);
            return true;
        }

        // Ctrl+C quits, unless it copies text selected in the edit dialog.
        if (ev.Kind == EventKind.Key && ev.Key.IsCtrl('c') && _edit?.HasSelection != true)
        {
            return false;
        }

        if (_edit is not null)
        {
            DialogResult result = _edit.Handle(ev);
            _copy = _edit.TakeCopy() ?? _copy;
            if (result != DialogResult.Open)
            {
                if (result == DialogResult.Saved)
                {
                    Saved(_edit.Item, _edit.DroppedTime, nowMs);
                }

                _edit = null;
            }

            return true;
        }

        if (_filterDialog is not null)
        {
            DialogResult result = _filterDialog.Handle(ev);
            if (result == DialogResult.Saved)
            {
                DueFilter = _filterDialog.Range.Value;
            }

            if (result != DialogResult.Open)
            {
                _filterDialog = null;
            }

            return true;
        }

        if (_progress is not null)
        {
            if (_progress.Handle(ev, nowMs) != DialogResult.Open)
            {
                _progress = null;
            }

            return true;
        }

        if (_palette.IsOpen)
        {
            if (_palette.Handle(ev) is Command command && command.IsAvailable?.Invoke(this) != false)
            {
                command.Run(this);
            }

            return !_quit;
        }

        if (_menuOpen && HandleMenu(ev))
        {
            return !_quit;
        }

        if (ev.Kind == EventKind.Mouse)
        {
            // A click on the filter's "esc clears" presses Esc, and one on a key hint presses its key.
            if (ev.Mouse.IsClick && ev.Mouse.IsIn(_filterArea) && _filter is not null)
            {
                return HandleEvent(Event.FromKey(KeyCode.Escape), nowMs);
            }

            int hint = ev.Mouse.IsClick ? PageHints().HintAt(ev.Mouse.X, ev.Mouse.Y, _hintsArea) : -1;
            if (hint >= 0)
            {
                return HandleEvent(Page == GroupsPage ? GroupHintKeys[hint] : ListHintKeys[hint], nowMs);
            }

            HandleMouse(ev.Mouse, nowMs);
            return true;
        }

        if (ev.Kind != EventKind.Key)
        {
            return true;
        }

        KeyEvent key = ev.Key;
        int count = _shown.Length;
        if (key.IsChar('q'))
        {
            return false;
        }

        if (SwitchPage(key)) { }
        else if (key.IsChar('>')) Resize(NudgeCells);
        else if (key.IsChar('<')) Resize(-NudgeCells);
        else if (key.IsChar('=')) ResetSplit();
        else if (key.IsChar('p')) OpenProgress();
        else if (key.IsCtrl('p') || key.IsChar(':')) _palette.Open(this);
        else if (key.IsChar('m')) OpenMenu(null);
        else if (key.IsChar('f')) OpenFilter();
        else if (key.Is(KeyCode.Escape) && _filter is not null) DueFilter = null;   // nothing else in the main view takes Esc
        else if (Page == ListPage)
        {
            if (key.IsChar('j') || key.Is(KeyCode.Down)) _list.Next(count);
            else if (key.IsChar('k') || key.Is(KeyCode.Up)) _list.Previous(count);
            else if (key.IsChar('g') || key.Is(KeyCode.Home)) _list.First(count);
            else if (key.IsChar('G') || key.Is(KeyCode.End)) _list.Last(count);
            else if (key.Is(KeyCode.PageDown)) _list.PageDown(count);
            else if (key.Is(KeyCode.PageUp)) _list.PageUp(count);
            else if (key.Is(KeyCode.Enter) || key.IsChar('e')) EditSelected();
            else if (key.IsChar(' ')) ToggleSelected();
            else if (key.IsChar('y')) CopySelected();
        }
        else if (Page == GroupsPage)
        {
            HandleGroupsKey(key);
        }

        return true;
    }

    /// <summary>
    /// The tree takes the moves and folds (arrows, j/k, h/l, space on a group). Enter edits an item or folds a group,
    /// space toggles an item, y copies its name.
    /// </summary>
    private void HandleGroupsKey(KeyEvent key)
    {
        var source = new ItemTree(_shown);
        int node = _tree.SelectedNode;
        if (_tree.Handle(key, source))
        {
            FollowTree();
        }
        else if (key.Is(KeyCode.Enter) || key.IsChar('e'))
        {
            if (ItemTree.IsItem(node))
            {
                EditSelected();
            }
            else
            {
                _tree.Toggle(node);
            }
        }
        else if (key.IsChar(' ') && ItemTree.IsItem(node))
        {
            ToggleSelected();
        }
        else if (key.IsChar('y') && ItemTree.IsItem(node))
        {
            CopySelected();
        }
    }

    /// <summary>An item selected in the tree is selected in the list too, so the details panel shows it.</summary>
    private void FollowTree()
    {
        int node = _tree.SelectedNode;
        for (int i = 0; ItemTree.IsItem(node) && i < _shown.Length; i++)
        {
            if (ItemTree.NodeOf(_shown[i]) == node)
            {
                _list.Selected = i;
                return;
            }
        }
    }

    /// <summary>
    /// The open context menu gets every key, and the mouse over it. Returns false only for a click outside it: that
    /// closes the menu and goes on to whatever is under the pointer (a right-click on another row reopens it there).
    /// </summary>
    private bool HandleMenu(Event ev)
    {
        ReadOnlySpan<MenuItem> items = MenuItems();
        MenuResult result = ev.Kind switch
        {
            EventKind.Key => _menu.Handle(ev.Key, items),
            EventKind.Mouse => _menu.HandleMouse(ev.Mouse, items),
            _ => MenuResult.Unhandled,
        };

        if (result == MenuResult.Activated)
        {
            _menuOpen = false;
            RunMenuItem(_menu.Selected);
        }
        else if (result == MenuResult.Cancelled)
        {
            _menuOpen = false;
            return ev.Kind != EventKind.Mouse;
        }

        return true;
    }

    private void RunMenuItem(int index)
    {
        switch (index)
        {
            case 0: EditSelected(); break;
            case 1: ToggleSelected(); break;
            case 2: CopySelected(); break;
            case >= 4 and <= 9: SortBy(index - 4); break;
            case MenuFilter: OpenFilter(); break;
            case MenuClearFilter: DueFilter = null; break;
        }
    }

    /// <summary>
    /// The menu items, with the toggle labeled for the selected item, the item actions disabled when the filter leaves
    /// none, and "Clear due filter" enabled while there's one: struct copies, no allocation.
    /// </summary>
    private ReadOnlySpan<MenuItem> MenuItems()
    {
        Item? item = SelectedItem;
        _menuItems[0] = _menuItems[0] with { Enabled = item is not null };
        _menuItems[1] = _menuItems[1] with { Label = item?.Enabled != false ? "Disa&ble" : "Ena&ble", Enabled = item is not null };
        _menuItems[2] = _menuItems[2] with { Enabled = item is not null };
        _menuItems[MenuClearFilter] = _menuItems[MenuClearFilter] with { Enabled = _filter is not null };
        return _menuItems;
    }

    // Actions, shared by the keys, the context menu and the command palette. The item actions do nothing when the filter
    // leaves no item to act on.
    internal void EditSelected()
    {
        if (SelectedItem is Item item)
        {
            _edit = new EditDialog(item, Today);
        }
    }

    internal void ToggleSelected()
    {
        if (SelectedItem is Item item)
        {
            item.Enabled = !item.Enabled;
        }
    }

    internal void CopySelected()
    {
        if (SelectedItem is not Item item)
        {
            return;
        }

        _copy = item.Name;
        _toasts.Show($"copied · {_copy}", ToastKind.Info, _nowMs);
    }

    /// <summary>The filter dialog, showing the filter that's on (if any).</summary>
    internal void OpenFilter() => _filterDialog = new FilterDialog(_filter, Today, _items);

    /// <summary>
    /// An edit was saved: toasts say so (and that a time was dropped), and the item moves to its new group, or out of
    /// view when its new date is outside the filter.
    /// </summary>
    private void Saved(Item item, bool droppedTime, long nowMs)
    {
        _toasts.Show($"saved · {item.Name}", ToastKind.Success, nowMs);
        if (droppedTime)
        {
            _toasts.Show("time cleared · it needs a due date", ToastKind.Warning, nowMs);
        }

        Refilter(item);   // the kind or priority may have changed too: the tree is rebuilt
        if (Array.IndexOf(_shown, item) < 0)
        {
            _toasts.Show($"hidden by the due filter · {item.Name}", ToastKind.Info, nowMs);
            if (Page == GroupsPage && SelectedItem is Item next)
            {
                _tree.Select(ItemTree.NodeOf(next), new ItemTree(_shown));   // the tree follows the list to the next item
            }
        }
    }

    /// <summary>
    /// Works out <see cref="_shown"/> again after the filter, the order or an item's date changed. <paramref name="keep"/>
    /// stays selected if it's still shown; otherwise the first shown item after where it is in the list, or the last.
    /// </summary>
    private void Refilter(Item? keep)
    {
        _shown = _filter is DateRange range ? Array.FindAll(_items, item => item.Due is DateOnly due && range.Contains(due)) : _items;
        int position = keep is null ? 0 : Array.IndexOf(_items, keep);
        int next = 0;
        while (next < _shown.Length && Array.IndexOf(_items, _shown[next]) < position)
        {
            next++;
        }

        _list.Selected = _shown.Length == 0 ? -1 : Math.Min(next, _shown.Length - 1);
        _tree.Invalidate();
    }

    /// <summary>Sort by <paramref name="column"/>; again reverses, like a header click.</summary>
    internal void SortBy(int column) => Sort(column, column == _sortColumn ? !_sortDescending : false);

    internal void ShowPage(int page) => _tabs.Select(page, Pages.Length);

    internal void Resize(int cells) => _split.Nudge(cells);

    internal void ResetSplit() => _split.Reset();

    internal void OpenProgress()
    {
        _progress = new ProgressDialog(_nowMs, Post);
        _job = _progress;
    }

    /// <summary>
    /// The progress job ended (posted from its thread): a toast says how. Every second job fails, to show an error
    /// toast; it stays until clicked. A result from a job that was restarted or replaced since is dropped.
    /// </summary>
    private void JobDone(ProgressDialog.JobDone done)
    {
        if (done.Dialog != _job || done.Run != done.Dialog.Run)
        {
            return;
        }

        if (++_jobsDone % 2 == 0)
        {
            _toasts.Show("pipeline failed · 2 tests are red in the worker. Press p to run it again.", ToastKind.Error, _nowMs, Timeout.Infinite);
        }
        else
        {
            _toasts.Show("pipeline done · all 6 tasks passed", ToastKind.Success, _nowMs);
        }
    }

    internal void Quit() => _quit = true;

    /// <summary>Open the context menu at <paramref name="anchor"/>, or under the selected row for null.</summary>
    internal void OpenMenu(Rect? anchor)
    {
        ShowPage(ListPage);
        _menuAnchor = anchor;
        _menu.Reset(MenuItems());
        _menuOpen = true;
    }

    /// <summary>] and [ step through the tabs (wrapping); Alt+1…9 jump to one.</summary>
    private bool SwitchPage(KeyEvent key)
    {
        if (key.IsChar(']'))
        {
            _tabs.Next(Pages.Length);
        }
        else if (key.IsChar('['))
        {
            _tabs.Previous(Pages.Length);
        }
        else if (key.Code == KeyCode.Char && key.Modifiers == Modifiers.Alt && key.Kind != KeyKind.Release
            && (uint)(key.Rune.Value - '1') < (uint)Pages.Length)
        {
            _tabs.Select(key.Rune.Value - '1', Pages.Length);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// The divider drags; a header click sorts by that column (again: reverses); a row click selects; a double-click
    /// edits.
    /// </summary>
    private void HandleMouse(MouseEvent mouse, long nowMs)
    {
        if (_split.HandleMouse(mouse) || PageTabs().HandleMouse(mouse, ref _tabs))
        {
            return;
        }

        if (Page == GroupsPage)
        {
            HandleGroupsMouse(mouse, nowMs);
            return;
        }

        if (Page != ListPage)
        {
            return;   // the list isn't drawn on other pages, so it must not hit-test its last position
        }

        if (mouse.Kind == MouseKind.Down && mouse.Button == MouseButton.Right)
        {
            int clicked = _list.RowAt(mouse.X, mouse.Y, _shown.Length);
            if (clicked >= 0)
            {
                _list.Selected = clicked;
                OpenMenu(new Rect(mouse.X, mouse.Y, 0, 0));   // a point: the menu opens at the pointer
            }

            return;
        }

        int column = mouse.IsClick ? ItemTable(_list.Area.Width).HeaderColumnAt(mouse.X, mouse.Y, _list) : -1;
        if (column >= 0)
        {
            Sort(column, column == _sortColumn ? !_sortDescending : false);
            return;
        }

        // Only clicks on rows count toward a double-click, not ones on the scrollbar.
        bool onRow = mouse.IsClick && _list.RowAt(mouse.X, mouse.Y, _shown.Length) >= 0;
        if (!_list.HandleMouse(mouse, _shown.Length) || !onRow)
        {
            return;
        }

        if (_list.Selected == _lastClickRow && nowMs - _lastClickMs <= DoubleClickMs)
        {
            EditSelected();
            _lastClickRow = -1;
            return;
        }

        _lastClickRow = _list.Selected;
        _lastClickMs = nowMs;
    }

    /// <summary>A click on [+]/[-] folds a group, a click on a row selects it, a double-click on an item edits it.</summary>
    private void HandleGroupsMouse(MouseEvent mouse, long nowMs)
    {
        bool onRow = mouse.IsClick && _tree.List.RowAt(mouse.X, mouse.Y, _tree.Count) >= 0;
        if (!_tree.HandleMouse(mouse, new ItemTree(_shown)) || !onRow)
        {
            return;
        }

        FollowTree();
        int node = _tree.SelectedNode;
        if (ItemTree.IsItem(node) && node == _lastClickNode && nowMs - _lastClickMs <= DoubleClickMs)
        {
            EditSelected();
            _lastClickNode = -1;
            return;
        }

        _lastClickNode = node;
        _lastClickMs = nowMs;
    }

    /// <summary>Sort the items by <paramref name="column"/>, keeping the same item selected.</summary>
    public void Sort(int column, bool descending)
    {
        Item? selected = SelectedItem;
        _sortColumn = column;
        _sortDescending = descending;
        Array.Sort(_items, (a, b) =>
        {
            int order = column switch
            {
                1 => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
                2 => a.Kind.CompareTo(b.Kind),
                3 => a.Priority.CompareTo(b.Priority),
                4 => string.Compare(a.Owner, b.Owner, StringComparison.OrdinalIgnoreCase),
                5 => DueKey(a).CompareTo(DueKey(b)),   // no date last
                _ => 0,
            };
            order = order != 0 ? order : a.Number.CompareTo(b.Number);
            return descending ? -order : order;
        });
        Refilter(selected);   // the filtered items in the new order; the tree's groups keep it too
    }

    /// <summary>When an item is due, for sorting: a date without a time at the end of its day, no date after all.</summary>
    private static DateTime DueKey(Item item) =>
        item.Due is DateOnly due ? due.ToDateTime(item.DueTime ?? TimeOnly.MaxValue) : DateTime.MaxValue;

    public void Render(CellBuffer buffer, long nowMs)
    {
        buffer.Fill(buffer.Area, Theme.Screen);
        Rect area = buffer.Area.Inset(2, 1);

        Span<Rect> rows = stackalloc Rect[4];
        Layout.Vertical(area, [Constraint.Length(1), Constraint.Length(2), Constraint.Fill(), Constraint.Length(1)], rows);
        buffer.SetString(rows[0].X, rows[0].Y, "TUINET SHOWCASE", Theme.Heading(Theme.Text), rows[0].Width);
        RenderSubtitle(buffer, rows[1]);

        new SplitPane
        {
            MinFirst = 30,
            MinSecond = DetailsMinWidth,
            DividerWidth = 3,
            DividerStyle = Theme.Faded,
            ActiveStyle = Theme.Accent(Theme.Blue),
        }.Render(rows[2], buffer, ref _split, out Rect panel, out Rect details);
        RenderPanel(buffer, panel);
        RenderDetails(buffer, details);
        RenderStatus(buffer, rows[3]);

        if (_menuOpen)
        {
            RenderMenu(buffer);
        }

        _palette.Render(buffer);
        _edit?.Render(buffer);
        _filterDialog?.Render(buffer);
        _progress?.Render(buffer, nowMs);

        // Last, over the dialogs too: the corner above the key hints.
        buffer.Render(new ToastStack(_toasts)
        {
            Style = Theme.Dialog,
            InfoStyle = Theme.Accent(Theme.Blue),
            SuccessStyle = Theme.Accent(Theme.Green),
            WarningStyle = Theme.Accent(Theme.Amber),
            ErrorStyle = Theme.Accent(Theme.Coral),
            ShadowStyle = Theme.Shadow,
        }, new Rect(area.X, area.Y, area.Width, area.Height - 1));
    }

    private void RenderMenu(CellBuffer buffer)
    {
        ReadOnlySpan<MenuItem> items = MenuItems();
        Rect box = buffer.Area.PlaceNear(_menuAnchor ?? SelectedRowAnchor(), Menu.Measure(items));
        buffer.Render(new Menu(items)
        {
            Popup = new Popup
            {
                Block = new Block { BorderType = BorderType.Rounded, BorderStyle = Theme.Accent(Theme.Blue), Style = Theme.Dialog },
                Shadow = true,
                ShadowStyle = Theme.Shadow,
            },
            SelectedStyle = Theme.RowSelected,
            ShortcutStyle = Theme.Dim,
            DisabledStyle = Theme.Faded,
            MnemonicStyle = new Style(Theme.Amber, default, Attr.Underline),
        }, box, ref _menu);
    }

    /// <summary>Under the selected row's name, as the table last drew it (below its header and separator).</summary>
    private Rect SelectedRowAnchor()
    {
        const int HeaderRows = 2;
        int y = _list.Area.Y + HeaderRows + _list.Selected - _list.Offset;
        return new Rect(_list.Area.X + 7, y, 0, 1);
    }

    private static void RenderSubtitle(CellBuffer buffer, Rect row)
    {
        var subtitle = new StyledTextBuilder(stackalloc char[80], stackalloc StyledRun[5]);
        subtitle.Append("immediate mode", Theme.Dim);
        subtitle.Append(" → ", Theme.Faded);
        subtitle.Append("zero allocations per frame", Theme.Dim);
        subtitle.Append(" → ", Theme.Faded);
        subtitle.Append("one write per frame", Theme.Dim);
        int end = buffer.SetText(row.X, row.Y, subtitle.Build(), row.Width);

        // A hyperlink (OSC 8): Ctrl+click (or click) opens it in terminals that support links.
        const string Repo = "github ↗";
        int x = row.Right - TextWidth.Of(Repo);
        if (x > end + 1)
        {
            buffer.SetString(x, row.Y, Repo, Theme.Accent(Theme.Blue).With(Attr.Underline));
            buffer.SetLink(new Rect(x, row.Y, row.Right - x, 1), "https://github.com/lmaslanka/tuinet");
        }
    }

    /// <summary>
    /// The left panel: tabs in its top border, the count on the right of it ("5 of 20" while filtered), and the selected
    /// page inside.
    /// </summary>
    private void RenderPanel(CellBuffer buffer, Rect box)
    {
        Span<char> title = stackalloc char[24];
        var count = new SpanText(title).Append(" ITEMS · ");
        count = _filter is null ? count.Append(_items.Length) : count.Append(_shown.Length).Append(" of ").Append(_items.Length);
        int length = count.Append(' ').Text.Length;
        var block = new Block
        {
            BorderType = BorderType.Rounded,
            BorderStyle = Theme.Accent(Theme.Amber),
            Title = title[..length],
            TitleStyle = Theme.Heading(Theme.Amber),
            TitleAlignment = Alignment.Right,
        };
        buffer.Render(block, box);

        // Between the corner and the title, leaving a ─ on each side.
        var bar = new Rect(box.X + 2, box.Y, box.Width - 5 - TextWidth.Of(title[..length]), 1);
        buffer.Render(PageTabs(), bar, ref _tabs);

        Rect inner = block.Inner(box).Inset(1, 1);
        if (Page == StatsPage)
        {
            RenderStats(buffer, inner);
        }
        else if (Page == GroupsPage)
        {
            buffer.Render(new TreeView<ItemTree>(new ItemTree(_shown))
            {
                GuideStyle = Theme.Faded,
                ExpanderStyle = Theme.Accent(Theme.Amber),
                SelectedStyle = Theme.RowSelected,
                HighlightSymbol = "▌",
                HighlightSymbolStyle = Theme.Accent(Theme.Blue),
                Scrollbar = ScrollbarMode.Auto,
                ScrollbarThumbStyle = Theme.Accent(Theme.Muted),
                ScrollbarTrackStyle = Theme.Faded,
            }, inner, ref _tree);
        }
        else
        {
            buffer.Render(ItemTable(inner.Width), inner, ref _list);
            if (_shown.Length == 0 && inner.Height > 2)
            {
                buffer.SetString(inner.X + 1, inner.Y + 2, "nothing is due in these days", Theme.Dim, inner.Width - 1);   // under the header
            }
        }
    }

    /// <summary>The page tabs; render and clicks use the same one.</summary>
    private static Tabs PageTabs() => new(Pages)
    {
        Style = Theme.Dim,
        SelectedStyle = new Style(Theme.Amber, Theme.Raised, Attr.Bold),
        Divider = "─",
        DividerStyle = Theme.Accent(Theme.Amber),
        ArrowStyle = Theme.Accent(Theme.Amber),
    };

    /// <summary>Charts of the items per kind and priority, the flags, and what recent frames cost.</summary>
    private void RenderStats(CellBuffer buffer, Rect area)
    {
        Span<int> kinds = stackalloc int[Item.Kinds.Length];
        Span<int> priorities = stackalloc int[Item.Priorities.Length];
        int enabled = 0;
        int notify = 0;
        foreach (Item item in _items)
        {
            kinds[item.Kind]++;
            priorities[item.Priority]++;
            enabled += item.Enabled ? 1 : 0;
            notify += item.Notify ? 1 : 0;
        }

        for (int k = 0; k < kinds.Length; k++)
        {
            _kindBars[k] = new Bar(kinds[k], Item.Kinds[k], Theme.Accent(Theme.KindColor(k)));
        }

        for (int p = 0; p < priorities.Length; p++)
        {
            _priorityBars[p] = new Bar(priorities[p], Item.Priorities[p], Theme.Accent(Theme.PriorityColor(p)));
        }

        // Top to bottom; on a short screen the sections at the bottom are cut.
        Span<Rect> top = stackalloc Rect[2];
        Layout.Horizontal(new Rect(area.X, area.Y, area.Width, 7), [Constraint.Length(KindChartWidth), Constraint.Fill()], top, spacing: 3);
        Heading(buffer, top[0], top[0].Y, "BY KIND", Theme.Blue);
        buffer.Render(new BarChart(_kindBars)
        {
            Max = _items.Length / 2.0,   // a kind with half the items fills the chart
            BarWidth = 7,
            LabelStyle = Theme.Dim,
            ValueStyle = Theme.Strong,
        }, Clip(top[0].X, top[0].Y + 1, top[0].Width, 5, area));

        Span<char> value = stackalloc char[48];
        int y = Heading(buffer, top[1], top[1].Y, "FLAGS", Theme.Coral);
        int length = new SpanText(value).Append(enabled, width: 2).Append(" of ").Append(_items.Length).Text.Length;
        y = Flag(buffer, top[1], y, "enabled", value[..length]);
        length = new SpanText(value).Append(notify, width: 2).Append(" of ").Append(_items.Length).Text.Length;
        y = Flag(buffer, top[1], y, "notify", value[..length]);
        y = Heading(buffer, top[1], y + 1, "TERMINAL", Theme.Blue);
        y = Flag(buffer, top[1], y, "L/R margins", LeftRightMargins ? "on" : "off");
        Flag(buffer, top[1], y, "repeat (REP)", RepeatSequences ? "on" : "off");

        y = Heading(buffer, area, area.Y + 7, "BY PRIORITY", Theme.Violet);
        buffer.Render(new BarChart(_priorityBars)
        {
            Direction = Direction.Horizontal,
            Max = _items.Length,         // each bar is its share of all items
            Gap = 0,
            LabelStyle = Theme.Dim,
            ValueStyle = Theme.Strong,
        }, Clip(area.X, y, area.Width, _priorityBars.Length, area));
        y += _priorityBars.Length + 1;

        // The two sparklines share what's left, each under a heading.
        int rest = Math.Max(2, area.Bottom - y - 3);
        int sparkline = (rest + 1) / 2;
        length = new SpanText(value).Append("last ").Append(_frameBytes.Last, "F0").Append(" B").Text.Length;
        ChartHeading(buffer, Clip(area.X, y, area.Width, 1, area), "BYTES PER FRAME", Theme.Green, _frameBytes.Count > 0 ? value[..length] : "");
        buffer.Render(new Sparkline(_frameBytes.Older, _frameBytes.Newer)
        {
            Style = Theme.Accent(Theme.Green),
            MaxStyle = Theme.Accent(Theme.Amber),
        }, Clip(area.X, y + 1, area.Width, sparkline, area));
        y += sparkline + 2;
        sparkline = rest / 2;

        length = new SpanText(value).Append("last ").Append(_frameMicroseconds.Last, "F0").Append(" µs").Text.Length;
        ChartHeading(buffer, Clip(area.X, y, area.Width, 1, area), "RENDER + DIFF + WRITE", Theme.Blue, _frameMicroseconds.Count > 0 ? value[..length] : "");
        buffer.Render(new Sparkline(_frameMicroseconds.Older, _frameMicroseconds.Newer)
        {
            Style = Theme.Accent(Theme.Blue),
            MaxStyle = Theme.Accent(Theme.Amber),
        }, Clip(area.X, y + 1, area.Width, sparkline, area));
    }

    private static Rect Clip(int x, int y, int width, int height, Rect area) => new Rect(x, y, width, height).Intersect(area);

    /// <summary>A chart's heading, with <paramref name="detail"/> on the right when it fits.</summary>
    private static void ChartHeading(CellBuffer buffer, Rect row, ReadOnlySpan<char> title, Color color, ReadOnlySpan<char> detail)
    {
        if (row.IsEmpty)
        {
            return;
        }

        int end = buffer.SetString(row.X, row.Y, title, Theme.Heading(color), row.Width);
        int x = row.Right - TextWidth.Of(detail);
        if (x > end + 1)
        {
            buffer.SetString(x, row.Y, detail, Theme.Dim);
        }
    }

    private static int Flag(CellBuffer buffer, Rect area, int y, ReadOnlySpan<char> label, ReadOnlySpan<char> value)
    {
        if (y < area.Bottom)
        {
            int x = buffer.SetString(area.X, y, "■ ", Theme.Accent(Theme.Green), area.Width);
            x = buffer.SetString(x, y, label, Theme.Body, area.Right - x);
            int valueX = Math.Max(x + 1, area.Right - TextWidth.Of(value));
            buffer.SetString(valueX, y, value, Theme.Strong, area.Right - valueX);
        }

        return y + 1;
    }

    private static int Heading(CellBuffer buffer, Rect area, int y, ReadOnlySpan<char> text, Color color)
    {
        if (y < area.Bottom)
        {
            buffer.SetString(area.X, y, text, Theme.Heading(color), area.Width);
        }

        return y + 1;
    }

    /// <summary>The item table for an area <paramref name="width"/> wide; render and header clicks use the same one.</summary>
    private Table<ItemRows> ItemTable(int width) =>
        new(new ItemRows(_shown, Now), ItemColumns.AsSpan(0, FittingColumns(width - 2)))   // the highlight symbol and the scrollbar
        {
            HeaderStyle = Theme.Heading(Theme.Muted),
            HeaderSeparator = true,
            SeparatorStyle = Theme.Faded,
            ColumnSpacing = ColumnSpacing,
            SortColumn = _sortColumn,
            SortDescending = _sortDescending,
            SelectedStyle = Theme.RowSelected,
            HighlightSymbol = "▌",
            HighlightSymbolStyle = Theme.Accent(Theme.Blue),
            Scrollbar = ScrollbarMode.Auto,
            ScrollbarThumbStyle = Theme.Accent(Theme.Muted),
            ScrollbarTrackStyle = Theme.Faded,
        };

    private void RenderDetails(CellBuffer buffer, Rect area)
    {
        if (SelectedItem is not Item item)
        {
            RenderNoneSelected(buffer, area);
            return;
        }

        int y = area.Y;

        Span<char> heading = stackalloc char[24];
        int length = new SpanText(heading).Append("SELECTED · ").Append(item.Number, "D2").Text.Length;
        buffer.SetString(area.X, y++, heading[..length], Theme.Heading(Theme.Green), area.Width);
        buffer.SetString(area.X, y++, item.Name, Theme.Strong, area.Width, Overflow.Ellipsis);
        int lines = Paragraph.LineCount(item.Description, area.Width, TextWrap.Word);
        buffer.Render(new Paragraph(item.Description, Theme.Dim) { Wrap = TextWrap.Word }, new Rect(area.X, y, area.Width, lines));
        y += lines + 1;

        y = Field(buffer, area, y, "1 · OWNER", Theme.Amber, item.Owner, Theme.Body);
        y = Field(buffer, area, y, "2 · KIND", Theme.Blue, Item.Kinds[item.Kind], Theme.Accent(Theme.KindColor(item.Kind)));
        y = Field(buffer, area, y, "3 · PRIORITY", Theme.Violet, Item.Priorities[item.Priority], Theme.Accent(Theme.PriorityColor(item.Priority)));
        y = Progress(buffer, area, y, item);
        y = Due(buffer, area, y, item);

        buffer.SetString(area.X, y++, "6 · FLAGS", Theme.Heading(Theme.Coral), area.Width);
        int x = Flag(buffer, area.X, y, area.Right, "enabled", item.Enabled);
        Flag(buffer, x + 2, y, area.Right, "notify", item.Notify);

        // The due month, on a screen tall enough for it under the rest.
        if (item.Due is DateOnly due)
        {
            DueMonth(buffer, area, y + 2, due, item.IsOverdue(Now) ? Theme.Coral : Theme.Green);
        }
    }

    /// <summary>The filter leaves no item: says so, and shows the filter's first month.</summary>
    private void RenderNoneSelected(CellBuffer buffer, Rect area)
    {
        buffer.SetString(area.X, area.Y, "SELECTED · —", Theme.Heading(Theme.Green), area.Width);
        const string Text = "No item is due in the filter's days. Press f for other days, or esc to show every item.";
        int lines = Paragraph.LineCount(Text, area.Width, TextWrap.Word);
        buffer.Render(new Paragraph(Text, Theme.Dim) { Wrap = TextWrap.Word }, new Rect(area.X, area.Y + 2, area.Width, lines));
        if (_filter is DateRange range)
        {
            DueMonth(buffer, area, area.Y + lines + 3, range.Start, Theme.Blue);
        }
    }

    /// <summary>
    /// The month of <paramref name="day"/> at <paramref name="y"/>, if the area has room for it below there: the day
    /// marked in <paramref name="color"/>, today in amber, and the filter's days shaded, its first and last marked too.
    /// </summary>
    private void DueMonth(CellBuffer buffer, Rect area, int y, DateOnly day, Color color)
    {
        if (area.Bottom - y < Calendar.Size.Height || area.Width < Calendar.Size.Width)
        {
            return;
        }

        var month = new CalendarState(day);
        buffer.Render(new Calendar
        {
            Today = Today,
            Range = _filter,
            Style = Theme.Dim,
            HeaderStyle = Theme.Heading(Theme.Muted),
            WeekdayStyle = Theme.Faded,
            SelectedStyle = new Style(Theme.Bg, color, Attr.Bold),
            RangeStyle = new Style(Theme.Text, Theme.Tint),
            TodayStyle = Theme.Heading(Theme.Amber),
            OutsideStyle = Theme.Faded,
        }, new Rect(area.X, y, Calendar.Size.Width, Calendar.Size.Height), ref month);
    }

    /// <summary>
    /// "5 · DUE", then "Dec 04  ·  in 4 days", "today" or "3 days overdue" (red), or a dash; the year when it isn't this
    /// one. A due time follows the date, and on its day the line counts the hours: "Nov 30 17:00  ·  in 3 h",
    /// "in 40 min" or "2 h overdue" (whole hours from an hour up).
    /// </summary>
    private int Due(CellBuffer buffer, Rect area, int y, Item item)
    {
        buffer.SetString(area.X, y, "5 · DUE", Theme.Heading(Theme.Blue), area.Width);
        if (item.Due is not DateOnly due)
        {
            buffer.SetString(area.X, y + 1, "—", Theme.Faded, area.Width);
            return y + 3;
        }

        Span<char> text = stackalloc char[48];
        var line = new SpanText(text).Append(due, due.Year == Today.Year ? "MMM dd" : "MMM dd yyyy");
        if (item.DueTime is TimeOnly time)
        {
            line = line.Append(' ').Append(time, "HH:mm");
        }

        line = line.Append("  ·  ");
        int days = due.DayNumber - Today.DayNumber;
        bool overdue = item.IsOverdue(Now);
        if (days == 0 && item.DueTime is TimeOnly at)
        {
            TimeSpan left = due.ToDateTime(at) - Now;
            if (overdue)
            {
                line = Duration(line, Math.Max(1, (int)-left.TotalMinutes)).Append(" overdue");
            }
            else
            {
                line = left > TimeSpan.Zero ? Duration(line.Append("in "), (int)Math.Ceiling(left.TotalMinutes)) : line.Append("now");
            }
        }
        else
        {
            line = days switch
            {
                0 => line.Append("today"),
                1 => line.Append("tomorrow"),
                > 1 => line.Append("in ").Append(days).Append(" days"),
                -1 => line.Append("1 day overdue"),
                _ => line.Append(-days).Append(" days overdue"),
            };
        }

        buffer.SetString(area.X, y + 1, line.Text, overdue ? Theme.Accent(Theme.Coral) : Theme.Body, area.Width, Overflow.Ellipsis);
        return y + 3;
    }

    /// <summary>"45 min", or from an hour up the whole hours: "3 h".</summary>
    private static SpanText Duration(SpanText line, int minutes) =>
        minutes < 60 ? line.Append(minutes).Append(" min") : line.Append(minutes / 60).Append(" h");

    private static int Field(CellBuffer buffer, Rect area, int y, ReadOnlySpan<char> label, Color color, ReadOnlySpan<char> value, Style valueStyle)
    {
        buffer.SetString(area.X, y, label, Theme.Heading(color), area.Width);
        buffer.SetString(area.X, y + 1, value.IsEmpty ? "—" : value, valueStyle, area.Width, Overflow.Ellipsis);
        return y + 3;
    }

    /// <summary>"4 · PROGRESS", then a bar, "40 %" and the estimate: "▇▇▇▇░░░░░  40 %  ·  12 h".</summary>
    private static int Progress(CellBuffer buffer, Rect area, int y, Item item)
    {
        buffer.SetString(area.X, y, "4 · PROGRESS", Theme.Heading(Theme.Green), area.Width);
        Span<char> text = stackalloc char[32];
        int length = new SpanText(text).Append(item.Progress, "D").Append(" %  ·  ").Append(item.Estimate, "D").Append(" h").Text.Length;
        int bar = Math.Clamp(area.Width - length - 2, 0, 16);
        buffer.Render(new ProgressBar(item.Progress / 100.0)
        {
            FilledStyle = Theme.Accent(Theme.Green),
            EmptyStyle = Theme.Faded,
        }, new Rect(area.X, y + 1, bar, 1));
        int x = bar > 0 ? area.X + bar + 2 : area.X;
        buffer.SetString(x, y + 1, text[..length], Theme.Body, area.Right - x, Overflow.Ellipsis);
        return y + 3;
    }

    private static int Flag(CellBuffer buffer, int x, int y, int right, ReadOnlySpan<char> label, bool on)
    {
        x = buffer.SetString(x, y, on ? "■ " : "□ ", on ? Theme.Accent(Theme.Green) : Theme.Faded, right - x);
        return buffer.SetString(x, y, label, on ? Theme.Body : Theme.Dim, right - x);
    }

    // The bottom row's hints, with the key each one presses when clicked. When the row is narrow the lowest priorities
    // go first: quit, move and edit stay longest, and the palette (which reaches every action) next.
    private static readonly KeyHint[] ListHints =
    [
        new("j/k", "move", 3), new("enter", "edit", 3), new("space", "toggle", 1), new("m", "menu"),
        new("[ ]", "tabs", 2), new("< >", "resize", 2), new("ctrl+p", "commands", 2), new("q", "quit", 4),
    ];

    private static readonly Event[] ListHintKeys =
    [
        Event.FromChar('j'), Event.FromKey(KeyCode.Enter), Event.FromChar(' '), Event.FromChar('m'),
        Event.FromChar(']'), Event.FromChar('>'), Event.FromChar('p', Modifiers.Ctrl), Event.FromChar('q'),
    ];

    // Here folding matters more than resizing, so "< >" goes first.
    private static readonly KeyHint[] GroupHints =
    [
        new("j/k", "move", 3), new("←/→", "fold", 1), new("enter", "edit", 3), new("space", "toggle", 1),
        new("[ ]", "tabs", 2), new("< >", "resize", 1), new("ctrl+p", "commands", 2), new("q", "quit", 4),
    ];

    private static readonly Event[] GroupHintKeys =
    [
        Event.FromChar('j'), Event.FromKey(KeyCode.Left), Event.FromKey(KeyCode.Enter), Event.FromChar(' '),   // ←: fold, or up to the group
        Event.FromChar(']'), Event.FromChar('>'), Event.FromChar('p', Modifiers.Ctrl), Event.FromChar('q'),
    ];

    /// <summary>The page's key hints; render and clicks use the same one.</summary>
    private KeyHints PageHints() => new(Page == GroupsPage ? GroupHints : ListHints)
    {
        KeyStyle = Theme.Heading(Theme.Blue),
        ActionStyle = Theme.Dim,
        SeparatorStyle = Theme.Faded,
    };

    /// <summary>
    /// The bottom row: "page · 20 items · 312 µs" on the right ("5 of 20 items" while filtered), the filter on the left
    /// ("due 2026-12-01 – 2026-12-31 · esc clears"), and the key hints that fit in the room between.
    /// </summary>
    private void RenderStatus(CellBuffer buffer, Rect row)
    {
        var status = new StyledTextBuilder(stackalloc char[64], stackalloc StyledRun[10]);
        status.Append(Pages[Page], Theme.Dim);
        status.Append("  ·  ", Theme.Faded);
        if (_filter is not null)
        {
            status.Append(_shown.Length, Theme.Body);
            status.Append(" of ", Theme.Dim);
        }

        status.Append(_items.Length, Theme.Body);
        status.Append(" items", Theme.Dim);
        if (_frameMicroseconds.Count > 0)
        {
            status.Append("  ·  ", Theme.Faded);
            status.Append(_frameMicroseconds.Last, Theme.Body, "F0");
            status.Append(" µs", Theme.Dim);
        }

        var filter = new StyledTextBuilder(stackalloc char[64], stackalloc StyledRun[8]);
        if (_filter is DateRange range)
        {
            filter.Append("due ", Theme.Dim);
            filter.Append(range.Start, Theme.Accent(Theme.Blue), "yyyy-MM-dd");
            filter.Append(" – ", Theme.Faded);
            filter.Append(range.End, Theme.Accent(Theme.Blue), "yyyy-MM-dd");
            filter.Append(" · ", Theme.Faded);
            filter.Append("esc", Theme.Heading(Theme.Blue));   // like a key hint
            filter.Append(" clears", Theme.Dim);
        }

        StyledText right = status.Build();
        StyledText left = filter.Build();
        buffer.Render(new StatusBar { Left = left, Right = right }, row);
        int room = Math.Max(0, row.Width - TextWidth.Of(right) - 3);
        int leftWidth = Math.Min(TextWidth.Of(left), room);
        _filterArea = new Rect(row.X, row.Y, leftWidth, leftWidth > 0 ? 1 : 0);
        int hintsX = leftWidth > 0 ? Math.Min(row.X + leftWidth + 3, row.X + room) : row.X;
        _hintsArea = new Rect(hintsX, row.Y, row.X + room - hintsX, 1);
        buffer.Render(PageHints(), _hintsArea);
    }

    private const int ColumnSpacing = 2;

    private static readonly TableColumn[] ItemColumns =
    [
        new("#", Constraint.Length(4), Alignment.Right),
        new("name", Constraint.Min(14)),       // the only growing column
        new("kind", Constraint.Length(7)),
        new("priority", Constraint.Length(10)),
        new("owner", Constraint.Length(9)),
        new("due", Constraint.Length(12)),     // "Dec 14 17:00"; the first to go on a narrow screen
    ];

    /// <summary>How many leading columns fit at their set widths: narrow screens drop whole columns from the end.</summary>
    private static int FittingColumns(int width)
    {
        int used = -ColumnSpacing;
        for (int i = 0; i < ItemColumns.Length; i++)
        {
            used += ColumnSpacing + ItemColumns[i].Width.Value;
            if (used > width)
            {
                return Math.Max(1, i);
            }
        }

        return ItemColumns.Length;
    }

    /// <summary>Columns of <see cref="ItemColumns"/>; disabled items are dimmed, overdue dates are red.</summary>
    private readonly struct ItemRows(Item[] items, DateTime now) : ITableSource
    {
        public int RowCount => items.Length;

        public ReadOnlySpan<char> Cell(int row, int column, Span<char> scratch, out Style style)
        {
            Item item = items[row];
            int written;
            switch (column)
            {
                case 0:
                    style = Theme.Faded;
                    written = new SpanText(scratch).Append(item.Number, "D2").Text.Length;
                    return scratch[..written];
                case 1:
                    style = item.Enabled ? Theme.Body : Theme.Faded;
                    return item.Name;
                case 2:
                    style = Theme.Accent(Theme.KindColor(item.Kind));
                    return Item.Kinds[item.Kind];
                case 3:
                    style = Theme.Accent(Theme.PriorityColor(item.Priority));
                    written = new SpanText(scratch).Append("▲ ").Append(Item.Priorities[item.Priority]).Text.Length;
                    return scratch[..written];
                case 4:
                    style = Theme.Dim;
                    return item.Owner;
                default:
                    if (item.Due is not DateOnly due)
                    {
                        style = Theme.Faded;
                        return "—";
                    }

                    style = item.IsOverdue(now) ? Theme.Accent(Theme.Coral) : Theme.Dim;
                    var text = new SpanText(scratch).Append(due, "MMM dd");
                    if (item.DueTime is TimeOnly time)
                    {
                        text = text.Append(' ').Append(time, "HH:mm");
                    }

                    return scratch[..text.Text.Length];
            }
        }
    }
}
