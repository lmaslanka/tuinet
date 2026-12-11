<div align="center">

# ▐█▌ TUI.NET

**Immediate-mode terminal UIs for .NET, built for speed.**

Redraw everything every frame and let TUI.NET send only what changed.<br>
Zero allocations per frame · one `write` per frame · Native AOT

[![CI](https://github.com/lmaslanka/tuinet/actions/workflows/ci.yml/badge.svg)](https://github.com/lmaslanka/tuinet/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![Native AOT](https://img.shields.io/badge/Native_AOT-ready-34D399)
![Allocations](https://img.shields.io/badge/allocations-0_B%2Fframe-38BDF8)
![License](https://img.shields.io/badge/license-Apache--2.0-F5A623)

<img src="https://raw.githubusercontent.com/lmaslanka/tuinet/main/docs/images/showcase-main.png" width="860" alt="TUI.NET showcase: a themed list with a details panel">

</div>

---

## ✨ Highlights

- **Immediate mode.** There is no widget tree to keep in sync. Each frame, your app draws its state into a cell buffer. TUI.NET diffs that buffer against the screen and writes the difference.
- **Fast by design.**
  - Unchanged rows are skipped with a vectorized memcmp.
  - Gaps inside a row are jumped with relative cursor moves, and every cursor move is the shortest sequence there is (a caret moving one cell is one byte).
  - Runs of blanks are erased (to the end of the row, or n cells) instead of written as spaces.
  - On terminals with REP (xterm, kitty, foot, WezTerm, Ghostty), borders, rules and bars are drawn as one glyph and a repeat count.
  - When a band of rows scrolls, the terminal moves it (scroll margins + insert/delete line) and only the new rows are painted.
    On terminals with left/right margins (DECLRMM) this works for a band narrower than the screen too, such as a list beside a panel.
  - Style changes are sent as minimal deltas.
  - Each frame goes out in a single synchronized write; on terminals that report synchronized output, the cursor isn't hidden and shown around it.
  - Text in any script without combining marks (Cyrillic, Greek, Hebrew, Arabic, CJK…) is written as fast as ASCII, from a generated table; only grapheme clusters are segmented.
- **Zero allocations.** Steady-state rendering and input polling allocate nothing. Tests enforce this, so there are no GC pauses between a key press and the frame it produces.
- **Batteries included.**
  - Widgets: blocks, paragraphs, virtualized lists, tables and trees, scrollbars, text inputs, multi-line text areas, dropdowns, checkboxes, buttons, progress bars, spinners, toasts, key hints and a status bar.
  - A constraint layout.
  - Truecolor with automatic fallback to 256 or 16 colors.
  - Inline mode: a live band under the shell prompt (progress, spinners, prompts) with logs printed above
    it, instead of the alternate screen.
  - Window title, clipboard copy over SSH (OSC 52), cursor shapes and clickable hyperlinks (OSC 8).
  - An optional main loop (`Terminal.Run`) that sleeps when idle and coalesces input bursts, plus `FocusRing`
    for Tab-order focus and `Alarm` for timed changes. All of them are plain values, with no widget tree.
- **Full input.**
  - Keys with Ctrl/Alt/Shift, F1–F12, PgUp/PgDn.
  - Opt-in kitty keyboard protocol: Ctrl+I apart from Tab, Esc with no delay, key releases.
  - Mouse (SGR 1006), bracketed paste and focus events.
  - Thread-safe `Post` for background results.
- **Safe by default.**
  - Control characters in your text can never reach the terminal as escape sequences.
  - The terminal is restored on exit, on an unhandled exception, and on SIGINT/SIGTERM/SIGHUP.
  - Ctrl+Z suspends and `fg` resumes with a full repaint (opt-in, Unix).
  - Wide CJK and emoji glyphs are handled from Unicode 17 width tables.
  - Grapheme clusters are one cell: accented letters written with combining marks, Indic and Thai
    syllables, emoji sequences (👨‍👩‍👧, 👍🏽, ❤️) and flags (🇵🇱). Rows stay aligned on terminals with
    or without grapheme support.
- **Native AOT.** No reflection. The stress sample publishes to a 1.3 MB native binary.

<table>
  <tr>
    <td><img src="https://raw.githubusercontent.com/lmaslanka/tuinet/main/docs/images/showcase-edit.png" alt="Edit dialog with text inputs, dropdown and checkboxes"></td>
    <td><img src="https://raw.githubusercontent.com/lmaslanka/tuinet/main/docs/images/showcase-progress.png" alt="Progress dialog with animated bars and spinners"></td>
  </tr>
  <tr>
    <td align="center"><sub>Text inputs, dropdowns, checkboxes and buttons</sub></td>
    <td align="center"><sub>Progress bars, segmented meters and spinners</sub></td>
  </tr>
</table>

## 🚀 Quick start

**Requirements:** the .NET 10 SDK and a terminal with VT support. That covers essentially every modern terminal on Linux and macOS, plus Windows Terminal and conhost on Windows 10+.

Add the package (the package and namespace are `Tuinet`):

```sh
dotnet add package Tuinet
```

To build from source instead, pack it locally:

```sh
git clone https://github.com/lmaslanka/tuinet.git
dotnet pack tuinet/src/Tuinet -c Release -o ./packages
dotnet add package Tuinet --source ./packages
```

A complete program:

```csharp
using Tuinet;
using Tuinet.Widgets;

using var term = Terminal.Open();
while (true)
{
    CellBuffer frame = term.BeginFrame();
    var block = new Block { Title = " hello ", BorderType = BorderType.Rounded };
    frame.Render(block, frame.Area);
    frame.SetString(2, 2, "Press q to quit", new Style(Color.Cyan, default, Attr.Bold));
    term.Present();

    if (term.Poll(out Event ev, Timeout.Infinite) && ev.Key.IsChar('q'))
    {
        break;
    }
}
```

To see what the library can do, run the samples:

```sh
./run           # the showcase in the screenshots: list, stats charts, menu, palette, edit form, progress dialog
./run inline    # inline mode: a download with live progress bars under the prompt
./run stress    # latency harness: hold j on 100k items, or press n for full-screen noise
```

## 🧠 How it works

```
  Poll ──▶ Handle ──▶ BeginFrame ──▶ Render ──▶ Present
   ▲      (update       (cleared       (draw the     (diff vs screen,
   │       your state)   back buffer)   whole UI)     one write, swap)
   └──────────────────────────────────────────────────────┘
```

Your app owns its state. Each frame it renders that state into a `CellBuffer`, the same way a game
engine draws a frame. `Present()` compares the new buffer with what's on screen, encodes the
difference as VT bytes, and sends it in a single `write`, wrapped in synchronized-update markers so
the terminal never shows half a frame.

The recommended loop handles every input event that's already waiting before it draws. That way a
burst of key repeats costs one frame instead of dozens, and the UI never builds a backlog:

```csharp
bool running = true;
while (running)
{
    Render(term.BeginFrame());   // draw everything, every frame
    term.Present();              // diff + one write

    if (!term.Poll(out Event ev, Timeout.Infinite))
    {
        continue;
    }

    do
    {
        running = Handle(ev);
    }
    while (running && term.Poll(out ev, 0));   // drain the burst, then draw once
}
```

`term.Run(app)` is this loop, written once. Your app implements `IApp`: `Handle` returns false to quit, and
`Render` draws the whole UI. While `IsAnimating` returns true, the loop draws about 30 frames a second, with an
`EventKind.Tick` before each frame that no input caused. `NextDueMs` wakes an idle app at a given time. The
`nowMs` arguments are milliseconds since `Run` started. `Run` allocates nothing per frame, and you can still
write your own loop when you need something else.

```csharp
using var term = Terminal.Open();
term.Run(new Counter());

sealed class Counter : IApp
{
    private int _count;

    public bool Handle(Event ev, long nowMs)
    {
        if (ev.Key.IsChar('+')) _count++;
        return !ev.Key.IsChar('q');
    }

    public void Render(CellBuffer frame, long nowMs)
    {
        Span<char> text = stackalloc char[40];
        text.TryWrite($"count: {_count}  (+ adds, q quits)", out int length);   // no string per frame
        frame.SetString(0, 0, text[..length], default);
    }
}
```

In inline mode, `Run` draws the last frame again after the app stops, since that frame stays on screen.
`Terminal.LastFrameBytes` and `LastFrameTime` (from `BeginFrame` to the end of `Present`) give the cost of the
last frame, for a stats overlay.

## 📚 Guide

### Layout

`Layout` splits a `Rect` along one axis. The constraints are a collection expression and the results
go into a `stackalloc`'d span, so nothing reaches the heap.

```csharp
Span<Rect> rows = stackalloc Rect[3];
Layout.Vertical(frame.Area, [Constraint.Length(1), Constraint.Fill(), Constraint.Length(1)], rows);

Span<Rect> cols = stackalloc Rect[2];
Layout.Horizontal(rows[1], [Constraint.Percent(30), Constraint.Fill()], cols, spacing: 1);
// rows[0] = header, cols[0] = sidebar, cols[1] = content, rows[2] = status bar
```

| Constraint | Meaning |
|---|---|
| `Length(n)` | Exactly `n` cells |
| `Percent(p)` | `p`% of the available space |
| `Fill(weight)` | A share of what's left, in proportion to `weight` |
| `Min(n)` / `Max(n)` | At least / at most `n`; they grow into leftover space when there's no `Fill` |

`Rect` also has `Inset`, `Intersect`, `Centered(w, h)` (handy for dialogs) and `Row(i)`.

#### Split panes

`SplitPane` puts two panes side by side (or stacked) with a divider the user can drag. It's a layout helper, not a
container: it hands back the two rects and draws only the divider, so you render into the panes as usual, and nesting
is a second call inside one of them.

```csharp
var split = new SplitState(700);   // state, kept across frames: 70 % to the first pane (a default state is half)

// Render:
new SplitPane { MinSecond = 30, DividerWidth = 3, DividerStyle = dim, ActiveStyle = accent }
    .Render(area, frame, ref split, out Rect list, out Rect details);

// Handle:
if (ev.Kind == EventKind.Mouse && split.HandleMouse(ev.Mouse)) return true;   // press on the divider, drag, release
if (ev.Key.IsChar('>')) split.Nudge(2);                                         // the keys are yours
if (ev.Key.IsChar('=')) split.Reset();
```

The share is kept in thousandths, so a resized terminal keeps the proportions. `MinFirst` and `MinSecond` apply when
laying out without changing it, and when both don't fit the first pane gets its own. `DividerWidth = 3` draws ` │ `
with padding; 0 draws no line, and the first pane's edge is still the handle. With `MouseMotion` on, the divider takes
`ActiveStyle` under the pointer as well as while it's dragged. Give it a `Block` and the block is drawn around both
panes, with the divider joined to its borders by tees: `┬`/`┴` (`╤`/`╧` in a double border), or `├`/`┤` when stacked.
A pane is an ordinary rect, so a list scrolling in one still gets the terminal's left/right-margin scrolling.

### Styles and colors

A `Style` is a foreground color, a background color and attributes (`Bold`, `Dim`, `Italic`,
`Underline`, `Blink`, `Reverse`, `Hidden`, `Strike`). A `Color` is the terminal default,
a palette index (`Color.Red`, `Color.Indexed(208)`), or RGB (`Color.Rgb(…)`, `Color.Hex(0x34D399)`).

Text **layers**: a default color in the style keeps whatever color the cell already has. Fill a
panel once, and every piece of text on it keeps the panel's background without repeating it.

```csharp
var panel = new Style(Color.Hex(0xE2E8F0), Color.Hex(0x111722));
var accent = new Style(Color.Hex(0x34D399), default, Attr.Bold);

frame.Fill(area, panel);                                       // background
int x = frame.SetString(area.X, area.Y, "build ", accent);     // default bg keeps the panel color
x = frame.SetString(x, area.Y, "passing", new Style(Color.Green, default));
frame.SetString(x + 1, area.Y, "· 14/14", new Style(Color.BrightBlack, default, Attr.Italic));
```

`SetString` returns the column after the text it wrote, so styled segments chain naturally. Text is
clipped to the buffer, or to `maxWidth`, optionally ending in `…` (`Overflow.Ellipsis`).

#### Mixed-style text

`StyledText` is text plus style runs, as one value: `SetText` writes it, and `Paragraph` and block
titles (`StyledTitle`, `StyledFooter`) accept it. It points at your memory, so it never allocates. Build
one from runs, with `StyledTextBuilder`, or from markup:

```csharp
// Runs: lengths in chars, each style layered over the base style (and over the cells underneath).
frame.SetText(x, y, new StyledText("j/k move", [new(3, key), new(5, dim)]));

// A builder over stack memory: merges equal styles, formats numbers in place, never throws when full.
var status = new StyledTextBuilder(stackalloc char[64], stackalloc StyledRun[8]);
status.Append("build ", accent);
status.Append(passed, ok);
status.Append("/", dim);
status.Append(total, dim);
frame.SetText(area.X, area.Y, status.Build(), area.Width, Overflow.Ellipsis);

// Markup: [b] [dim] [i] [u] [s] [reverse], fg=/bg= with a name, #RRGGBB or 0-255; [/] closes the latest tag.
frame.SetMarkup(x, y, "[b fg=#38BDF8]q[/] quit  [u]?[/] help");
frame.Render(new Paragraph(Markup.Parse(help, chars, runs)) { Wrap = TextWrap.Word }, area);
```

A run boundary never splits a character, clipping stops at the first glyph that doesn't fit, and an
ellipsis takes the style of the text it replaces. Unknown tags stay as text, so `[1/3]` needs no
escaping (`[[` is a literal `[`). `SetMarkup` parses on every call: for text drawn every frame in a
hot path, parse once with `Markup.Parse` into arrays you keep, or use the builder.

TUI.NET detects the terminal's color depth from `COLORTERM`, `TERM`, `TERM_PROGRAM`, `WT_SESSION` and
`NO_COLOR`. It maps RGB down to 256 or 16 colors as needed, so a truecolor theme still looks right
on a basic terminal.

### Lists

`ListView` is virtualized: it asks your `IListSource` to draw only the rows that are visible. It
handles selection, highlighting and keeping the selected row in view. The selection lives in a
`ListState` that you own.

```csharp
readonly struct Files(FileInfo[] files) : IListSource
{
    public int Count => files.Length;

    public void RenderItem(int index, Rect area, CellBuffer buffer, bool selected)
    {
        Span<char> size = stackalloc char[20];
        files[index].Length.TryFormat(size, out int n);
        buffer.SetString(area.X, area.Y, files[index].Name, default, area.Width - n - 1, Overflow.Ellipsis);
        buffer.SetString(area.Right - n, area.Y, size[..n], new Style(Color.BrightBlack, default));
    }
}
```

```csharp
var state = new ListState();   // keep this across frames

// render
frame.Render(new ListView<Files>(new Files(files))
{
    SelectedStyle = new Style(default, Color.Hex(0x1C2433), Attr.Bold),
    HighlightSymbol = "▌",
    HighlightSymbolStyle = new Style(Color.Cyan, default),
}, area, ref state);

// input
if (ev.Key.IsChar('j')) state.Next(files.Length);
if (ev.Key.IsChar('k')) state.Previous(files.Length);
if (ev.Key.Is(KeyCode.PageDown)) state.PageDown(files.Length);
if (ev.Kind == EventKind.Mouse) state.HandleMouse(ev.Mouse, files.Length);   // click selects, wheel scrolls
```

The view scrolls to the selected row whenever the selection changes. In between, it can scroll on its
own (the mouse wheel, or `state.Scroll(rows, count)`) and leave the selection off screen.

For plain strings, use the built-in `TextItems` source: `new ListView<TextItems>(new TextItems(names))`.

### Scrollbars

`ListView`, `Table` and `Paragraph` draw a scrollbar in their rightmost column with
`Scrollbar = ScrollbarMode.Auto` (only while the content is longer than the view) or `Always`. The
content gets one column less while it shows. The thumb's ends use eighth-blocks, so it moves in
eighths of a cell.

```csharp
frame.Render(new ListView<Files>(new Files(files))
{
    Scrollbar = ScrollbarMode.Auto,
    ScrollbarThumbStyle = new Style(Color.BrightBlack, default),
    ScrollbarTrackStyle = new Style(Color.Hex(0x3A4252), default),   // '│' track
}, area, ref state);
```

For lists and tables, `state.HandleMouse` also scrolls when you click or drag the scrollbar, and the
drag keeps going when the pointer leaves it. For anything else, render a `Scrollbar` yourself and map
the pointer back with `Scrollbar.PositionAt`:

```csharp
var bar = new Rect(area.Right - 1, area.Y, 1, area.Height);
frame.Render(new Scrollbar(content: lines, viewport: area.Height, position: scroll), bar);

// input: a press on the bar starts a drag that lasts until the button comes up
if (ev.Mouse.IsClickIn(bar)) dragging = true;
if (ev.Mouse.Kind == MouseKind.Up) dragging = false;
if (dragging) scroll = Scrollbar.PositionAt(bar, ev.Mouse.X, ev.Mouse.Y, lines, area.Height);
```

`Orientation = Direction.Horizontal` draws it along a row instead. A custom `ThumbChar` (or
`Smooth = false`) moves the thumb in whole cells.

### Tables

`Table` is a virtualized list with a header and columns. Column widths are layout constraints.
Each column aligns its header and cells left, center or right. Your `ITableSource` returns the text
of each visible cell: either a string you already hold, or text formatted into the `scratch` span
it is given. The table measures, aligns and clips the text, so formatting numbers stays allocation-free.
Selection uses the same `ListState` as `ListView`.

```csharp
static readonly TableColumn[] Columns =
[
    new("name", Constraint.Fill()),
    new("size", Constraint.Length(10), Alignment.Right),
    new("state", Constraint.Length(7), Alignment.Center),
];

readonly struct Files(FileInfo[] files) : ITableSource
{
    public int RowCount => files.Length;

    public ReadOnlySpan<char> Cell(int row, int column, Span<char> scratch, out Style style)
    {
        style = default;
        switch (column)
        {
            case 0:
                return files[row].Name;
            case 1:
                files[row].Length.TryFormat(scratch, out int n);
                return scratch[..n];
            default:
                style = new Style(files[row].IsReadOnly ? Color.Yellow : Color.Green, default);
                return files[row].IsReadOnly ? "ro" : "rw";
        }
    }
}

frame.Render(new Table<Files>(new Files(files), Columns)
{
    HeaderStyle = new Style(Color.BrightBlack, default, Attr.Bold),
    HeaderSeparator = true,                 // ─── under the header
    ColumnSeparator = '│',                  // drawn in the gap, joined with ┼ on the rule
    AlternateRowStyle = new Style(default, Color.Hex(0x111722)),   // zebra stripes
    SortColumn = 1, SortDescending = true,  // ▼ on "size"; the sorting itself is yours
    SelectedStyle = new Style(default, Color.Hex(0x1C2433), Attr.Bold),
    HighlightSymbol = "▌",
}, area, ref state);
```

`Table.Measure(source, column, header)` returns the widest cell in a column. Call it when the data
changes and cache the result as `Constraint.Length(width)` to size a column to its content. For rows
of strings, use the built-in `TextRows` source: `new Table<TextRows>(new TextRows(rows), columns)`.

### Trees

`TreeView` shows a hierarchy: a file tree, grouped items, an outline. Your `ITreeSource` addresses nodes by
integer ids you choose, and is asked for a node's children only once it's expanded, so a file tree can read a
directory the first time it opens. `TreeState` (a class you keep across frames) holds the expanded nodes and
caches the visible rows. They're rebuilt only when the tree's shape changes, so a frame draws only the rows on
screen, however far down a 100,000-row tree it's scrolled.

```csharp
readonly struct Folders(Folder[] folders) : ITreeSource   // ids: folder i is i, file j of folder i is 1000 * (i + 1) + j
{
    public int ChildCount(int node) => node == TreeState.Root ? folders.Length : node < 1000 ? folders[node].Files.Length : 0;
    public int Child(int node, int index) => node == TreeState.Root ? index : 1000 * (node + 1) + index;
    public bool HasChildren(int node) => node >= 0 && node < 1000;
    public int Parent(int node) => node < 1000 ? TreeState.Root : node / 1000 - 1;

    public void RenderLabel(int node, Rect area, CellBuffer buffer, bool selected) =>
        buffer.SetString(area.X, area.Y, node < 1000 ? folders[node].Name : folders[node / 1000 - 1].Files[node % 1000],
            default, area.Width, Overflow.Ellipsis);
}
```

```csharp
var tree = new TreeState();   // keep this across frames
var source = new Folders(folders);

// render
frame.Render(new TreeView<Folders>(source)
{
    GuideStyle = new Style(Color.BrightBlack, default),
    SelectedStyle = new Style(default, Color.Hex(0x1C2433), Attr.Bold),
}, area, ref tree);

// input: arrows or j/k move, → opens (then steps in), ← closes (then steps out), space toggles
if (ev.Kind == EventKind.Key && !tree.Handle(ev.Key, source) && ev.Key.Is(KeyCode.Enter)) Open(tree.SelectedNode);
if (ev.Kind == EventKind.Mouse) tree.HandleMouse(ev.Mouse, source);   // click [+]/[-] to fold, click selects
```

```
[-] src
 ├─ [+] Internal
 ├─ [-] Widgets
 │   ├─ ListView.cs
 │   └─ TreeView.cs
 └─ Terminal.cs
[+] tests
```

Nodes with children get `[+]` when collapsed and `[-]` when expanded (`CollapsedSymbol`, `ExpandedSymbol`; e.g.
`"▸ "` and `"▾ "`). `Guides = false` drops the lines. The selection follows its node when rows above it open or
close; if its parent closes, the parent is selected. `tree.Select(node, source)` opens the path to a node (with
`Parent`) and selects it, and `tree.Invalidate()` picks up data that changed or arrived later. Highlight symbol,
scrollbar, wheel and scrollbar drag work as in `ListView`, through `tree.List`.

### Forms

Interactive widgets keep their state in objects you own, so focus is just a value in your app.
There's no focus manager to fight. `FocusRing` is that value with the usual keys: Tab and Shift+Tab move it
(wrapping around), a click focuses the control under it, and `Is(i)` feeds each widget's `Focused`.

```csharp
// state, kept across frames
var focus = new FocusRing(5);                 // name, priority, notify, Save, notes (below)
var targets = new Rect[5];                    // where each control was drawn, for clicks
var name = new TextInputState("TUI.NET");
var priority = new DropdownState(selected: 1);
string[] priorities = ["low", "medium", "high"];
bool notify = true;

// render
var box = new Block { Title = " name ", BorderType = BorderType.Rounded };
frame.Render(box, nameArea);
frame.Render(new TextInput { Focused = focus.Is(0) }, box.Inner(nameArea), ref name);   // places the real cursor

var dropdown = new Dropdown<TextItems>(new TextItems(priorities))
{
    SelectedStyle = new Style(Color.Black, Color.Cyan),
    PopupBordered = true,
};
frame.Render(dropdown, pickArea, ref priority);
frame.Render(new Checkbox("notify me", notify) { Focused = focus.Is(2) }, checkArea);
frame.Render(new Button("Save") { Focused = focus.Is(3), FocusedStyle = new Style(Color.Black, Color.Green) }, buttonArea);
dropdown.RenderPopup(pickArea, frame, ref priority);   // last, so it draws on top
(targets[0], targets[1], targets[2], targets[3]) = (nameArea, pickArea, checkArea, buttonArea);

// input
if (ev.Kind == EventKind.Mouse && focus.HandleMouse(ev.Mouse, targets)) { /* clicked: focused, now use it */ }
if (ev.Kind == EventKind.Key && focus.Handle(ev.Key)) return;   // Tab, Shift+Tab
switch (focus.Current)
{
    case 0: name.Handle(ev.Key); break;                          // editing, Ctrl+W, Alt+B/F, …
    case 1: priority.Handle(ev.Key, priorities.Length); break;   // Enter opens, ↑/↓ moves, Enter picks
    case 2 when ev.Key.IsChar(' '): notify = !notify; break;
}
```

`TextInputState` supports the usual editing keys: Home/End, Ctrl+A/E, Ctrl+U/K, Ctrl+W, Ctrl/Alt+←/→,
Alt+B/F/D and Delete. It also does masking (`mask: '•'` for passwords) and paste (`Insert(string)`).
For a complete form with validation, see [`EditDialog.cs`](https://github.com/lmaslanka/tuinet/blob/main/samples/Tuinet.Samples.Showcase/EditDialog.cs).

#### Radio groups

`RadioGroup` is for one choice out of a few, all visible: priority, environment, yes/no/ask. Use a `Dropdown`
when the list is long. The options go one per row, or on one row with `Direction.Horizontal`.

```csharp
string[] environments = ["dev", "staging", "prod"];
var environment = new RadioState(selected: 0);               // state, kept across frames

var group = new RadioGroup(environments) { Direction = Direction.Horizontal, Focused = focused };
frame.Render(group, envArea, ref environment);               // "(•) dev  ( ) staging  ( ) prod"

// input
if (ev.Kind == EventKind.Mouse && group.HandleMouse(ev.Mouse, ref environment)) return;   // a click picks
if (ev.Kind == EventKind.Key && focused && environment.Handle(ev.Key, environments.Length)) return;   // else: focus.Move
```

The arrow keys along the group change the selection directly, as native radio buttons do, and so do Home/End and
the digits 1–9. Arrows don't wrap: past either end `Handle` returns false, so the key can move focus on.
A horizontal group too narrow for every option leaves out the trailing ones whole, and `OptionAt` agrees with
what was drawn. The style properties match `Checkbox` (`SelectedStyle` and `UnselectedStyle` for the symbols,
`FocusedStyle` for the selected option), and `SelectedSymbol`/`UnselectedSymbol` replace `(•)` and `( )`.
The showcase's edit dialog picks the priority this way and the kind with a dropdown.

#### Sliders and number inputs

`Slider` drags an int along a range: a percentage, a limit, a volume. `NumberInput` is a text field that only takes
an int. Both keep their value in state you own, with a minimum, a maximum and a step.

```csharp
var progress = new SliderState(40, min: 0, max: 100, step: 5);     // state, kept across frames
var estimate = new NumberInputState(8, min: 0, max: 999);

frame.Render(new Slider { Focused = focus.Is(6), ShowValue = true, Suffix = "%" }, progressArea, ref progress);
frame.Render(new NumberInput { Focused = focus.Is(7), InvalidStyle = new Style(Color.Red, default) }, estimateArea, ref estimate);

// input
if (ev.Kind == EventKind.Mouse && (progress.HandleMouse(ev.Mouse) || estimate.HandleMouse(ev.Mouse))) return;
if (ev.Kind == EventKind.Key && focus.Is(6) && progress.Handle(ev.Key)) return;   // ←/→, PageUp/PageDown, Home/End
if (ev.Kind == EventKind.Key && focus.Is(7) && estimate.Handle(ev.Key)) return;   // digits, ↑/↓ steps, editing keys
if (ev.Kind == EventKind.Paste && focus.Is(7)) estimate.Insert(ev.Paste);         // all digits, or nothing
// when focus leaves the estimate: estimate.Commit();
```

The slider draws the fill up to a one-cell thumb, then the track. `ShowValue` puts the value on the right in a column
wide enough for both ends of the range, so the track doesn't jump as the value changes. A click sets the value by
position (the first cell is the minimum, the last the maximum, rounded to `Step`), a drag follows the pointer until
release (past the ends too), and the wheel steps. ↑/↓ are left for your focus ring.

The number input is a `TextInputState` underneath, so selection, undo and the editing keys work as in a text box.
It refuses anything that wouldn't leave a number's text (letters, a second '-', a '-' when `Min` isn't negative),
and a paste goes in whole or not at all. Text that is empty or out of range stays editable: `IsValid` is false, the
text shows `InvalidStyle`, and `Value` keeps the last valid number. `Commit()` puts that number back. Typing parses
the text in place, so it allocates nothing. The showcase's edit dialog has a progress slider and an estimate in hours.

#### Dates

`DateInput` is a date field you can type into or open as a calendar. `Calendar` is the month grid on its own, for
a sidebar date filter or a schedule. Both keep the date in state you own; the library never reads the clock, so pass
`Today` to mark it (and keep tests and snapshots the same from day to day).

```csharp
var due = new DateInputState(item.Due, minDate: today);   // state, kept across frames: null is "no date"
var input = new DateInput
{
    Focused = focus.Is(8),
    InvalidStyle = new Style(Color.Red, default),
    Placeholder = "yyyy-mm-dd",
    Calendar = new Calendar { Today = today, SelectedStyle = accent },   // the popup's options
    Popup = new Popup { Shadow = true },
};

input.Render(dueArea, frame, ref due);
// … the rest of the form …
input.RenderPopup(dueArea, frame, ref due);   // last, so the calendar sits on top

// input
if (ev.Kind == EventKind.Mouse && due.HandleMouse(ev.Mouse)) return;     // ▾, a day, ‹ ›; a click outside closes
if (ev.Kind == EventKind.Key && focus.Is(8) && due.Handle(ev.Key)) return;   // typing; Enter or Alt+↓ opens
if (ev.Kind == EventKind.Paste && focus.Is(8)) due.Insert(ev.Paste);
// when focus leaves: due.Commit();
```

The field is a `TextInputState` underneath, like the number input: it takes digits and the separators of its
pattern (`"yyyy-MM-dd"` by default, parsed with the invariant culture), and empty text is a valid "no date". Text that
isn't a date in range shows `InvalidStyle` while `Value` keeps the last valid date. Enter (on a valid date) or Alt+↓
opens the calendar on the date, or on today without one. While it's open it takes the keys: arrows move by a day or a
week, PageUp/PageDown by a month, Shift+PageUp/PageDown by a year, Home/End to the month's ends, Enter picks and Esc
closes. ↑/↓ while closed are left for your focus ring.

The calendar is 20 × 8 (`Calendar.Size`): the month between ‹ and ›, the weekdays from `FirstDayOfWeek`, and six weeks
with the days around the month in `OutsideStyle`. Days outside `MinDate`..`MaxDate` use `DisabledStyle` and can't be
picked. Month and day names come from `Format` (a `DateTimeFormatInfo`, invariant by default) without allocating.
With `CalendarState.Months = 2` it draws two months side by side, 42 × 8 (`Calendar.SizeFor(2)`), or one when the area
is narrower than that; moving the cursor past the last month shown scrolls by a month. `Range` shades a `DateRange`
in `RangeStyle`, its first and last day in `SelectedStyle`. The calendar keeps no range of its own: pass it each frame
(a report's period beside the report, say). The showcase's items have a due date: a column in the table (red when
overdue), a field in the edit dialog, and the due month under the details on a tall enough screen.

`Calendar` shares its name with `System.Globalization.Calendar`. In a file that imports both namespaces, add
`using Calendar = Tuinet.Widgets.Calendar;`.

#### Times of day

`TimeInput` is a field for a time of day: a due time, a meeting start, a shift's end. There's no picker; it reads
the time the way people type it in a hurry and shows it back as `HH:mm` (24-hour). Pair it with a `DateInput` and
join the two with `date.ToDateTime(time)`.

```csharp
var at = new TimeInputState(item.DueTime, step: 15);   // state, kept across frames: null is "no time"
frame.Render(new TimeInput
{
    Focused = focus.Is(9),
    InvalidStyle = new Style(Color.Red, default),
    Placeholder = "hh:mm",
}, timeArea, ref at);

// input
if (ev.Kind == EventKind.Mouse && at.HandleMouse(ev.Mouse)) return;     // caret, drag selects, the wheel steps
if (ev.Kind == EventKind.Key && focus.Is(9) && at.Handle(ev.Key)) return;   // digits, ':', ↑/↓, Enter writes HH:mm
if (ev.Kind == EventKind.Paste && focus.Is(9)) at.Insert(ev.Paste);
// when focus leaves: at.Commit();
```

| Typed | Time |
|---|---|
| `19:00`, `7:05`, `07:5` | Hours before the `:`, minutes after it: 19:00, 07:05, 07:05 |
| `7`, `19` | 1–2 digits are the hours: 07:00, 19:00 |
| `930`, `0700`, `1900` | 3 digits are `H` + `mm`, 4 are `HH` + `mm`: 09:30, 07:00, 19:00 |
| `00000405` | More than 4 digits: the last 4 count, 04:05 |
| `2400`, `0760`, `1:2:3` | Not a time: `InvalidStyle`, and `Value` keeps the last valid time |
| (empty) | No time: `Value` is null, and valid |

Like the number and date inputs it's a `TextInputState` underneath that takes only digits and `:`, and `Value`
follows the text on every keystroke. Typing never rewrites the text (`1` doesn't become `01:00` before you type the
`9`): Enter on a valid time and `Commit()` write it as `HH:mm`, as one undo step, and `Commit()` puts invalid text
back to `Value`. ↑/↓ step by `Step` minutes and PageUp/PageDown by an hour, from `Value` (or `Min` without one), and
stop at `Min`..`Max` (default 00:00..23:59) rather than wrap past midnight. The library never reads the clock and has
no time zones: `TimeOnly` is a wall-clock time, and anything else is the app's job. The showcase's items can have a
due time beside the due date: the table shows `Dec 14 17:00`, and an item is overdue once its date and time have
passed.

#### Date ranges

`DateRangeInput` is a field for a span of days: a report's period, a filter, a booking. Its value is a `DateRange`,
a value type with `Start` and `End` (both included), `Days` and `Contains(day)`. You type the two dates with a
separator drawn between them, or open a calendar of two months side by side and pick the range there.

```csharp
var period = new DateRangeInputState(null, maxDays: 366);   // state, kept across frames: null is "no range"
var input = new DateRangeInput
{
    Focused = focus.Is(3),
    InvalidStyle = new Style(Color.Red, default),
    Placeholder = "yyyy-mm-dd",
    Calendar = new Calendar { Today = today, SelectedStyle = accent, RangeStyle = shaded },   // the popup's options
    Popup = new Popup { Shadow = true },
};

input.Render(periodArea, frame, ref period);
// … the rest of the form …
input.RenderPopup(periodArea, frame, ref period);   // last, so the calendar sits on top

// input
if (ev.Kind == EventKind.Mouse && period.HandleMouse(ev.Mouse)) return;     // ▾, the start then the end, ‹ ›
if (ev.Kind == EventKind.Key && focus.Is(3) && period.Handle(ev.Key)) return;   // typing; Enter or Alt+↓ opens
if (ev.Kind == EventKind.Paste && focus.Is(3)) period.Insert(ev.Paste);       // "2026-12-01 – 2026-12-31" fills both
// when focus leaves: period.Commit();
```

Each part is a `TextInputState` that takes what the pattern can contain, as in `DateInput`. ← and → cross the
separator, and Backspace at the start of the end part deletes back into the start. A space in the start part jumps to
the end part, and so does a whole date typed there. Each part shows `InvalidStyle` on its own; a start after the end, a
day outside `MinDate`..`MaxDate` or more than `MaxDays` days marks both. Both parts empty is a valid "no range"
(`Value` null), one part empty is not: open-ended ranges aren't supported. `Value` keeps the last valid range, and
`Commit()` puts it back. Tab is your focus ring's; the parts aren't focus stops.

Alt+↓, Enter on a valid range or a click on ▾ opens the calendar on the range's start, or on `Today` without one (one
month when the screen is too narrow for two). The keys move as in `DateInput`'s calendar. The first Enter picks the
start, and the range from it to the cursor is previewed in `RangeStyle`; the second Enter picks the end and closes. An
end before the start swaps them, and a range longer than `MaxDays` is refused. Esc while picking drops the start, and
the next Esc closes; Tab closes and is left for you. With the mouse, click the start and then the end, or drag from one
day to the other; a click outside closes. Picking writes both parts as one undo step.

The showcase filters its items by due date this way: `f`, or "Filter by due date…" in the menu and the palette, opens
a dialog with a `DateRangeInput` of at most 366 days, where Enter applies the range (Alt+↓ opens the calendar). While
the filter is on, the list and the groups show only the items due in it, the status bar says
`due 2026-12-01 – 2026-12-31 · esc clears`, and the due month under the details shades it with `Calendar.Range`.

#### Multi-line text

`TextArea` edits multi-line text: descriptions, commit messages, notes. Long lines wrap at word boundaries
(or scroll sideways with `SoftWrap = false`), and it can show line numbers.

```csharp
var notes = new TextAreaState("first line\nsecond line");    // state, kept across frames

frame.Render(new TextArea { Focused = focus.Is(4), LineNumbers = true, Placeholder = "notes…" }, notesArea, ref notes);

// input
switch (ev.Kind)
{
    case EventKind.Key when ev.Key.IsCtrl('c') && notes.HasSelection: term.CopyToClipboard(notes.Selection); break;
    case EventKind.Key when focus.Is(4): notes.Handle(ev.Key); break;   // Enter is a line break; Tab is yours
    case EventKind.Mouse: notes.HandleMouse(ev.Mouse); break;           // click, drag to select, wheel
    case EventKind.Paste: notes.Insert(ev.Paste); break;                // keeps line breaks
}
```

Both editors share one editing core (`EditableText`), so both have:

- **Selection.** Shift with any movement key selects. `Selection` is the selected text, ready for
  `CopyToClipboard`; `DeleteSelection()` cuts. Typing or pasting replaces it. Dragging the mouse selects.
- **Undo and redo.** Ctrl+Z (or Ctrl+/, which also works when `SuspendOnCtrlZ` takes Ctrl+Z) and Ctrl+Y
  (or Ctrl+Shift+Z). Runs of typing undo a word at a time; undo restores the selection an edit replaced.
  The last 1000 steps are kept. `Set` and `Clear` start a new history.
- **Grapheme clusters.** The caret moves and deletes by cluster, and by word with Ctrl or Alt
  (←/→, Backspace, Delete). Offsets (`Caret`, `SelectionStart`, …) are UTF-16 indexes into `Text`.

On top of that, the text area has ↑/↓ and PageUp/PageDown by screen row (keeping the column), Home/End for the
line (Ctrl+Home/End for the text) and Ctrl+A to select all. The text lives
in a gap buffer with a line index, and a frame only measures the lines on screen, so a 100,000-line text draws
as fast as a short one. It allocates only when the text or the undo history outgrows its buffers.

### Popups and dialogs

`Popup` draws a box over whatever is already on screen: an optional drop shadow, a fill and a `Block`, in one
call. The area you give it includes the shadow, and `Outer` turns a content size into that area, so centering
on the content works:

```csharp
var popup = new Popup
{
    Block = new Block { Title = " confirm ", BorderType = BorderType.Rounded, Style = new Style(Color.Default, Color.Hex(0x111722)) },
    Shadow = true,       // darkens the cells below and right of the box, keeping their glyphs
    Padding = 1,         // one blank row and two blank columns inside the border
};
Rect dialog = frame.Area.Centered(popup.Outer(40, 3));   // 40×3 of content
frame.Render(popup, dialog);
frame.SetString(popup.Inner(dialog).X, popup.Inner(dialog).Y, "Delete 3 files?");

// input: click outside to close
if (ev.Mouse.IsClick && !ev.Mouse.IsIn(popup.Frame(dialog))) open = false;
```

`frame.Area.PlaceNear(anchor, size)` places a popup next to something instead: below it if it fits, else
above, else on the side with more room, moved left to stay on screen. Pass a 0×0 anchor for a point, such
as the mouse pointer for a context menu. `Dropdown` lists use the same rule and take `PopupShadow = true`.

### Tabs

```csharp
string[] pages = ["Files", "Search", "Settings"];
var tabs = new TabsState();                                  // state, kept across frames

var bar = new Tabs(pages)
{
    SelectedStyle = new Style(Color.Black, Color.Cyan, Attr.Bold),
    DividerStyle = new Style(Color.BrightBlack, default),   // '│' between titles
};
frame.Render(bar, new Rect(area.X + 2, area.Y, area.Width - 4, 1), ref tabs);   // e.g. in a block's top border

// input
if (ev.Kind == EventKind.Key && ev.Key.IsChar(']')) tabs.Next(pages.Length);   // wraps
if (ev.Kind == EventKind.Mouse) bar.HandleMouse(ev.Mouse, ref tabs);           // click a title, ‹ ›, wheel
```

The bar draws only the tabs and leaves the rest of the row alone, so it can sit in a `Block`'s border.
When the titles don't fit, it scrolls to keep the selected one visible and shows `‹` `›` where tabs are hidden.
`TabsState.Handle` takes ←/→ and Home/End for when the bar itself has focus. Shortcuts that switch tabs from
anywhere are yours: the showcase uses `[`/`]` and Alt+1…9, because terminals don't report Ctrl+Tab without the
kitty keyboard protocol.

### Key hints and status bar

```csharp
// Built once. When the row is narrow, the lowest priority goes first (ties: from the end).
static readonly KeyHint[] Hints =
    [new("j/k", "move", 2), new("enter", "edit", 2), new("space", "toggle"), new("ctrl+p", "commands", 1), new("q", "quit", 3)];

var hints = new KeyHints(Hints)
{
    KeyStyle = new Style(Color.Cyan, default, Attr.Bold),
    ActionStyle = new Style(Color.BrightBlack, default),
    Separator = "  ·  ",                                   // the default
};

// The bottom row: a status on the right, the hints in the room left of it.
StyledText status = "NORMAL · 3 files";
frame.Render(new StatusBar { Right = status, Style = new Style(Color.Default, Color.Hex(0x1C2433)) }, row);
Rect room = new(row.X, row.Y, row.Width - TextWidth.Of(status) - 2, 1);
frame.Render(hints, room);

// input: a click on a hint does what its key does
if (ev.Kind == EventKind.Mouse && ev.Mouse.IsClick && hints.HintAt(ev.Mouse.X, ev.Mouse.Y, room) is >= 0 and int hit)
    RunKey(Hints[hit]);
```

`KeyHints` drops whole hints when they don't fit, never cutting one mid-word, and keeps the order of the rest: give
quit and the moves the highest priority and they survive the narrowest screen. A hint wider than the row on its own
is never shown. `HintAt` works the fit out again from the same hints and area, so nothing is stored between frames;
`Measure(width)` gives the columns the fitted hints take, to right-align them.

`StatusBar` fills a row with its `Style` and places three `StyledText` segments in it: `Right` first, then `Left`
in the room before it, then `Center` (centered on the row if it fits there, otherwise in the gap). A segment that
doesn't fit is cut with an ellipsis, wide glyphs included, and neighbors keep a blank column apart. Both widgets
measure with `TextWidth` and allocate nothing.

### Toasts

```csharp
var toasts = new Toasts();                                   // once, in your state: 4 at a time, then the oldest goes

// IApp
public bool Handle(Event ev, long nowMs)
{
    toasts.Update(nowMs);                                    // drops the expired ones
    if (ev.Kind == EventKind.Mouse && toasts.HandleMouse(ev.Mouse)) return true;   // a click dismisses one
    …
    toasts.Show("saved", ToastKind.Success, nowMs);          // 3 s by default
    toasts.Show("upload failed", ToastKind.Error, nowMs, Timeout.Infinite);   // stays until clicked
}

public long NextDueMs(long nowMs) => toasts.DueMs;           // Run wakes when the next one expires

public void Render(CellBuffer frame, long nowMs)
{
    …                                                        // the UI and any dialogs first
    frame.Render(new ToastStack(toasts)
    {
        Style = new Style(Color.Default, Color.Hex(0x111722)),
        SuccessStyle = new Style(Color.Green, default),      // border and icon per kind
        ErrorStyle = new Style(Color.Red, default),
    }, frame.Area);
}
```

`Toasts` is a fixed-size queue you create once; `Show` keeps a reference to your string and never allocates. Expiry
works like an `Alarm`, with no timer or thread: `Update` in `Handle`, and `DueMs` from `NextDueMs` (with
`Math.Min` if you have other alarms). `ToastStack` draws them in a `Corner` (bottom right by default), the newest
nearest it, each in a bordered box no wider than `MaxWidth` (40) with an icon (`i` `✓` `!` `✗`) and the message
wrapped to three rows. A stack taller than the area leaves out the oldest. It records where each toast went, so
`HandleMouse` can dismiss the one clicked and report the click as used.

### Menus and the command palette

```csharp
// Built once; '&' marks the mnemonic letter. Swap an item with `with` to change it: a struct copy, no allocation.
MenuItem[] items = [new("&Edit", "enter"), new("&Copy", "y"), MenuItem.Separator, new("&Delete", "del", Enabled: false)];
var menu = new MenuState();

// open: at the pointer (a 0×0 point) or under a row
menu.Reset(items);
Rect box = frame.Area.PlaceNear(new Rect(mouse.X, mouse.Y, 0, 0), Menu.Measure(items));

// render last, so it sits on top
frame.Render(new Menu(items) { Popup = new Popup { Shadow = true } }, box, ref menu);

// input
MenuResult result = ev.Kind == EventKind.Key ? menu.Handle(ev.Key, items) : menu.HandleMouse(ev.Mouse, items);
if (result == MenuResult.Activated) Run(menu.Selected);   // Enter, Space, a click or a mnemonic
// Cancelled: Esc, or a press outside the menu; the caller can still act on that click
```

Up/Down (and j/k) skip separators and disabled items and wrap. With `TerminalOptions.MouseMotion`, the item under
the pointer is highlighted. A menu taller than its area scrolls.

`Fuzzy.Score(pattern, text)` filters a list by what was typed: the pattern's chars must appear in order. It's -1
for no match, and higher for matches at word starts, camelCase humps and in runs. Case is ignored unless the
pattern has an uppercase letter. An overload writes the matched positions, for highlighting. Scoring 10,000 command
names takes about 0.3 ms and allocates nothing, so filter on every keystroke, only when the query changed
(`TextInputState.CopyTo` reads it without allocating). The showcase's
[`CommandPalette.cs`](https://github.com/lmaslanka/tuinet/blob/main/samples/Tuinet.Samples.Showcase/CommandPalette.cs)
puts this together with a `Popup`, a `TextInput` and a `ListView` in about 250 lines.

### Progress and animation

```csharp
var clock = Stopwatch.StartNew();

frame.Render(new ProgressBar(done / (double)total)
{
    FilledStyle = new Style(Color.Green, default),
    EmptyStyle = new Style(Color.BrightBlack, default),   // ░ remainder; eighth-blocks at the edge
}, barArea);

char spinner = Spinner.Frame(Spinner.Dots, clock.ElapsedMilliseconds);
frame.SetRune(barArea.Right + 1, barArea.Y, new Rune(spinner));

// Wake ~30×/s only while something animates; otherwise sleep until input.
bool animating = done < total;
term.Poll(out Event ev, animating ? 33 : Timeout.Infinite);
```

Base animation on elapsed time, not frame count, so it runs at the same speed whatever the frame
rate. With `Terminal.Run`, return `animating` from `IApp.IsAnimating` instead of choosing the timeout.

For something that happens once, later (hide a "saved" message after 3 seconds, run a search once typing
pauses), keep an `Alarm` in your state. It's a plain value: no timer thread, no callback. For messages
that hide themselves, [`Toasts`](#toasts) does this for you.

```csharp
flash = "saved";
flashAlarm.Start(nowMs, 3000);

// IApp
public bool Handle(Event ev, long nowMs)
{
    if (flashAlarm.Fire(nowMs)) flash = "";   // true once, at the first event at or after the time
    …
}

public long NextDueMs(long nowMs) => flashAlarm.DueMs;   // Run wakes then with a Tick; long.MaxValue when not set
```
 For a segmented meter like `■■□□`, use a `ProgressBar` with `FilledChar = '■'` and `EmptyChar = '□'`.

### Charts

```csharp
// A value over time: one value per column, newest on the right. The two spans draw your own ring
// buffer without a copy (older part, then newer part); h rows give 8h levels.
frame.Render(new Sparkline(times.AsSpan(head), times.AsSpan(0, head))
{
    Style = new Style(Color.Blue, default),
    MaxStyle = new Style(Color.Yellow, default),   // the peak column
}, new Rect(x, y, 40, 3));

// Bars that compare values: vertical (labels under, values above) or horizontal (label column, values after).
Bar[] bars = [new(12, "feature", new Style(Color.Green, default)), new(7, "bugfix"), new(3, "docs")];
frame.Render(new BarChart(bars) { BarWidth = 7, ValueFormat = "0" }, chartArea);
frame.Render(new BarChart(bars) { Direction = Direction.Horizontal, Gap = 0, Max = 20 }, listArea);
```

With `Max` left at NaN, a sparkline scales to the largest *visible* value, so an old spike stops squashing
the chart once it scrolls out. Zero draws nothing, NaN and negative values leave a gap, and any other positive
value shows at least `▁`. Bar charts drop bars that don't fit instead of squashing them; values are formatted
on the stack with `ValueFormat` (`null` hides them). Keep the `Bar[]` in a field and refill it each frame:
a frame with both charts allocates nothing.

### Background work

`Post` is thread-safe and wakes a blocked `Poll`. The message comes back as `EventKind.Message`
on the UI thread.

```csharp
record Loaded(string[] Items);
```

```csharp
_ = Task.Run(() => term.Post(new Loaded(LoadItems())));   // any thread; wakes Poll

// in the loop
if (ev.Message is Loaded loaded)
{
    items = loaded.Items;
    toasts.Show($"loaded {items.Length} items", ToastKind.Success, nowMs);   // see Toasts
}
```

A `Toasts` queue is the usual place for background results: `Show` it from `Handle` (it isn't thread-safe), and
the loop wakes again when the toast should go. The showcase's progress dialog runs a job on a pool thread that
posts its result, and shows a success toast, or an error that stays until clicked.

### Keys, mouse and paste

```csharp
using var term = Terminal.Open(new TerminalOptions { Mouse = true, BracketedPaste = true, FocusEvents = true });
```

```csharp
switch (ev.Kind)
{
    case EventKind.Key when ev.Key.Is(KeyCode.Up, Modifiers.Ctrl): /* Ctrl+↑ */ break;
    case EventKind.Key when ev.Key.IsCtrl('s'): /* Ctrl+S */ break;
    case EventKind.Mouse when ev.Mouse.IsClickIn(saveButton): Save(); break;
    case EventKind.Paste: input.Insert(ev.Paste); break;   // one event, not a key per char
    case EventKind.Resize: break;                         // the next BeginFrame already has the new size
}
```

**Mouse.** There is no retained widget tree to route clicks, so hit-testing uses where things were
drawn on the last frame. Stateful widgets record it in their state. For stateless ones (buttons,
checkboxes), keep the `Rect` you rendered into and test it with `ev.Mouse.IsClickIn(rect)`. Every
`HandleMouse` returns whether it used the event, so you can try one control after another.

| Call | Does |
|---|---|
| `ListState.HandleMouse(ev, count)` | Click selects the row under the pointer, wheel scrolls, click or drag on the scrollbar scrolls there (lists and tables) |
| `ListState.RowAt(x, y, count)` | Item drawn at a cell, or -1 |
| `table.HeaderColumnAt(x, y, state)` | Column whose header is at a cell, or -1 (e.g. click to sort) |
| `Scrollbar.PositionAt(area, x, y, content, viewport)` | Scroll position for a click or drag on a scrollbar you drew |
| `DropdownState.HandleMouse(ev, count)` | Click opens; click an item to pick it; wheel scrolls the list; click elsewhere cancels |
| `tabs.HandleMouse(ev, ref state)` | Click selects a tab; click on `‹` `›` or the wheel scrolls the bar |
| `tabs.TabAt(x, y, state)` | Tab drawn at a cell, or -1 |
| `group.HandleMouse(ev, ref state)` | Click on a radio option's symbol or label selects it |
| `group.OptionAt(x, y, state)` | Radio option drawn at a cell, or -1 (the gaps between options too) |
| `SliderState.HandleMouse(ev)` | Click sets the value by position, a drag follows the pointer until release, the wheel steps |
| `NumberInputState.HandleMouse(ev)` | Click places the caret (left of the digits: the start), drag selects, the wheel steps |
| `SplitState.HandleMouse(ev)` | A press on the divider starts a drag, a drag moves it within the minimums, a release anywhere ends it; motion sets `IsHovered` |
| `CalendarState.HandleMouse(ev)` | Click a day to select it (out-of-range days are refused), ‹ › or the wheel to page the months; `DayAt(x, y)` for your own clicks |
| `DateInputState.HandleMouse(ev)` | Click ▾ to open, a day to pick it, ‹ › and the wheel to page; a click outside closes; on the closed field the wheel moves the date |
| `DateRangeInputState.HandleMouse(ev)` | Click ▾ to open, a day for the start and one for the end (or drag from one to the other), ‹ › and the wheel to page; a click outside closes; on the closed field a click places the caret in a part and the wheel moves that end by a day |
| `TimeInputState.HandleMouse(ev)` | Click places the caret (anywhere in the field), drag selects, the wheel steps by `Step` minutes |
| `hints.HintAt(x, y, area)` | Key hint drawn at a cell when rendered into `area`, or -1 (separators too) |
| `toasts.HandleMouse(ev)` | A click on a toast dismisses it (and is used, so it goes no further) |
| `popup.Frame(area)` | The box without its shadow, for click-outside tests |
| `TextInputState.HandleMouse(ev)` | Click puts the caret on the clicked character (wide glyphs and clusters included); Shift+click or drag selects |
| `TextAreaState.HandleMouse(ev)` | The same on wrapped rows, plus the wheel scrolls and a drag past the edge scrolls |
| `MouseEvent.IsClick` / `IsWheel` / `WheelDelta` / `IsIn(rect)` / `IsClickIn(rect)` | Conveniences |

Widgets act on the press (`MouseKind.Down`), as most terminal apps do. The showcase uses all of these:
click rows, double-click to edit, wheel-scroll the table, drag its scrollbar, drag the divider beside it, click a header to sort,
click a tab or a key hint, click every control in the edit dialog, pick a due filter's range in its calendar, and click
outside the progress dialog to close it.

| `TerminalOptions` | Default | |
|---|---|---|
| `Mouse` / `MouseMotion` | off | Clicks, drags and wheel (SGR 1006) / also motion with no button held |
| `BracketedPaste` | off | Pastes arrive as one `Paste` event, cut at `Terminal.MaxPasteBytes` (16 MB) |
| `FocusEvents` | off | `FocusGained` / `FocusLost` |
| `ColorMode` | detected | `TrueColor`, `Indexed256`, `Basic16` or `None` |
| `EscapeTimeoutMs` | 20 | How long a lone ESC waits before it counts as the Escape key |
| `PasteTimeoutMs` | 2000 | How long a paste may go quiet before what arrived is delivered as the paste |
| `ScrollRegions` | on | Let the terminal move rows that scrolled, instead of repainting them: full-width bands, and narrower ones where the terminal reports left/right margins (`term.LeftRightMarginsActive`) |
| `EraseSequences` | on | Clear runs of blanks with EL/ECH instead of spaces (needs background color erase, which modern terminals have) |
| `RepeatSequences` | on | Draw a run of one glyph as the glyph and REP (`CSI n b`) on terminals that name themselves (XTVERSION) as having it (`term.RepeatSequencesActive`) |
| `SuspendOnCtrlZ` | off | Ctrl+Z suspends the app inside `Poll` (see below) instead of arriving as a key |
| `KittyKeyboard` | off | Kitty keyboard protocol where the terminal has it (see below) |
| `KeyReleaseEvents` | off | With `KittyKeyboard`: also key repeats and releases (`KeyEvent.Kind`) |
| `Inline` | null | A band of `InlineOptions.Height` rows under the prompt instead of the alternate screen (see below) |

Every mode is switched off again on exit, on a crash, or on a signal.

**Kitty keyboard.** The keyboard encoding terminals inherited from the 1970s sends some keys as the same
bytes: Ctrl+I is Tab, Ctrl+M is Enter, Ctrl+[ is Esc, and Ctrl+Shift+A is Ctrl+A. Esc is also the first byte
of every escape sequence, so a lone Esc waits `EscapeTimeoutMs` in case more is coming. With
`KittyKeyboard = true`, terminals that support the [kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/)
(kitty, Ghostty, foot, WezTerm, recent Alacritty and iTerm2) send those keys unambiguously, and Esc arrives at
once. Other terminals ignore the request and nothing changes. `term.KittyKeyboardActive` turns true once the
terminal confirms it, during the first polls. `KeyReleaseEvents` adds key repeats and releases
(`KeyEvent.Kind`), e.g. for hold-to-move. Releases never match `Is`, `IsChar` or `IsCtrl`, so existing key
bindings don't fire twice.

### Title, clipboard, cursor and links

```csharp
term.SetTitle(file.Name);                       // OSC 2; only changes are sent, so call it every frame
term.CopyToClipboard(selection);                // OSC 52: the user's clipboard, even over SSH

frame.SetCursor(x, y, CursorShape.Bar);         // DECSCUSR, sent only when the shape changes

int end = frame.SetString(x, y, "docs", new Style(Color.Blue, default, Attr.Underline));
frame.SetLink(new Rect(x, y, end - x, 1), "https://example.com/docs");   // OSC 8: Ctrl+click opens it
```

- **Title.** Control characters are dropped. On exit the terminal's own title comes back (title stack,
  `CSI 22 t` / `CSI 23 t`).
- **Clipboard.** Up to `Terminal.MaxClipboardBytes` of UTF-8. Terminals may ignore OSC 52 or ask the user
  first, and in tmux it needs `set-clipboard on`. There is no reply saying whether it worked. Paste already
  arrives as a `Paste` event with `BracketedPaste`.
- **Cursor shape.** Block, underline or bar, blinking or steady. A focused `TextInput` shows a blinking bar
  (its `CursorShape` property). The user's shape comes back on exit, but only if the app changed it.
- **Links.** Terminals without OSC 8 show plain text. Text drawn over a linked cell later replaces the link,
  as it does attributes. `SetStyle` keeps it. URLs with control characters are refused; spaces and non-ASCII
  are percent-encoded. A process can link up to 4095 distinct URLs, and after that new links show as plain
  text.

The showcase uses all four: the window title names the selected item, `y` copies its name, the subtitle has a
link to this repository, and text fields show a bar caret.

### Suspend (Ctrl+Z)

Raw mode turns Ctrl+Z into an ordinary key. To let users background the app as they would a shell
command, set `SuspendOnCtrlZ`, or call `Suspend` yourself:

```csharp
case EventKind.Key when ev.Key.IsCtrl('z'): term.Suspend(); break;
```

`Suspend` leaves the screen, restores the terminal and stops the process. When the user types `fg`, it
returns with the alternate screen back, and the next `Poll` returns a `Resize` event so the app draws a
frame, which repaints everything. A `kill -TSTP` from outside suspends the same way on the next `Poll`,
and the app also recovers from `kill -STOP`. On Windows, `Suspend` returns false and does nothing.

### Inline mode

CLI tools often want a live area under the prompt, not a full screen: progress bars, a spinner, a prompt, a
live table. With `Inline`, the terminal draws the frame in a band of that many rows under the cursor, and the
band stays in the terminal (and its scrollback) after exit. Everything else is the same: `BeginFrame`
returns a buffer the size of the band, and only changes are written.

```csharp
using var term = Terminal.Open(new TerminalOptions { Inline = new InlineOptions(height: 4) });

term.PrintAbove($"✓ {file.Name}");    // a log line above the band; it stays in the scrollback
CellBuffer frame = term.BeginFrame();  // 4 rows, full width
frame.Render(new ProgressBar(done / (double)total), new Rect(0, 0, frame.Width, 1));
term.Present();
```

- **Start.** The band starts on the cursor's line (the next one if that line has text). Near the bottom of
  the screen, the screen scrolls up to make room. To find the cursor, the terminal is asked for its
  position (`CSI 6n`); with no reply within `CursorReportTimeoutMs`, the band goes at the bottom.
- **`PrintAbove`** prints wrapped, sanitized text (plain or `StyledText`) where the band was, moves the band
  down (scrolling once it reaches the bottom) and repaints it, in one write.
- **Exit** keeps the last frame and continues on the line after its last non-blank row, so a final
  one-line summary frame reads like ordinary output.
- **Resize** reports a `Resize` with the band's size, asks the terminal where the band went and repaints
  it there. Taller, shorter and wider are seamless. When a terminal that reflows long lines gets
  narrower, the band's old rows can be rewrapped in ways that leave a stale copy above it (tmux does
  this).

The `Tuinet.Samples.Inline` sample is a complete example.

### Custom widgets

A widget is any type that implements `IWidget` (or `IStatefulWidget<TState>`). Make it a
`readonly ref struct` and it can hold spans, such as text formatted on the stack, at zero cost.

```csharp
readonly ref struct Badge : IWidget
{
    private readonly ReadOnlySpan<char> _text;
    private readonly Color _color;

    public Badge(ReadOnlySpan<char> text, Color color)
    {
        _text = text;
        _color = color;
    }

    public void Render(Rect area, CellBuffer buffer)
    {
        int x = buffer.SetString(area.X, area.Y, "▐", new Style(_color, default));
        x = buffer.SetString(x, area.Y, _text, new Style(Color.Black, _color, Attr.Bold));
        buffer.SetString(x, area.Y, "▌", new Style(_color, default));
    }
}
```

```csharp
Span<char> text = stackalloc char[16];
text.TryWrite($"{count} new", out int length);           // formatted on the stack: no string
frame.Render(new Badge(text[..length], Color.Red), area);
```

### Testing your app

UI code is just a function from state to cells, so you can test it without a terminal. Render
into a `CellBuffer` and assert on its text and styles:

```csharp
[Fact]
public void Shows_the_title()
{
    var buffer = new CellBuffer(80, 24);
    new ShowcaseApp().Render(buffer, nowMs: 0);
    Assert.Contains("ITEMS · 20", buffer.ToString());
    Assert.Equal(Color.Hex(0xF5A623), buffer[2, 4].Style.Fg);   // the list's amber border
}
```

The `Tuinet.Testing` package (`dotnet add package Tuinet.Testing`, released next to `Tuinet`) drives whole apps and
snapshots their screens. It works with any test framework: a failed check throws `ScreenAssertionException`.
`TestTerminal` runs an `IApp` the way `Terminal.Run` does, over a real `Terminal` on the in-memory `TestTty`,
with a frame after each input and a clock the test sets. Calls chain, and `Click("Close")` clicks wherever
that text is on screen:

```csharp
using Tuinet.Testing;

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
public void Main_screen_matches_its_snapshot()
{
    using var term = new TestTerminal(new ShowcaseApp(), 110, 34);
    Snapshot.Verify(term.Screen, "main");   // __snapshots__/main.txt next to this file
}
```

| Helper | Does |
|---|---|
| `term.Press("jj")`, `Press('s', Modifiers.Ctrl)`, `Key(KeyCode.Tab, Modifiers.Shift)` | Key presses, a frame after each (`\n` is Enter, `\t` Tab, `\u001b` Esc) |
| `term.Click(x, y)`, `Click("Save")`, `Wheel(x, y, notches)`, `Mouse(kind, x, y, button)` | Mouse reports |
| `term.Paste(text)`, `Resize(w, h)`, `Post(message)`, `Input("\u001b[1;5C")` | Paste, resize and message events; raw bytes through the input parser |
| `term.NowMs`, `Advance(ms)` | The clock; `Advance` sends a tick only when `Run` would wake (animating, or `NextDueMs` due) |
| `term.Screen`, `Text`, `IsRunning`, `Terminal`, `Tty` | The last frame (a copy), its text, whether `Handle` returned false, frame and byte counters |
| `buffer.FindText("Save")`, `StyleAt(x, y)`, `StyleOf("Save")` | Where text is (the cells it covers; the screen is shown when it isn't there) and styles |
| `buffer.ToStyledString()`, `ToAnsi()` | The frame as markup, one line per row (`[fg=#F5A623 b]ITEMS[/] · 20`), or in color for your terminal |
| `Snapshot.Verify(buffer, "name")` | Compare with `__snapshots__/name.txt` next to the test file |
| `Allocations.AssertNone(i => { app.Handle(…); app.Render(buffer, 0); })` | Some round of 500 steps must allocate nothing (call the app directly: `TestTerminal` copies every frame) |

A missing or different snapshot fails the test and writes `name.received.txt` beside it (add `*.received.txt`
to your ignore file). To accept the new output, rename that file, or run `TUINET_ACCEPT_SNAPSHOTS=1 dotnet test`,
then review the diff. Trailing spaces and blank lines don't count; `styled: false` compares the plain text, and
`Snapshot.Parse` reads a snapshot back into a `CellBuffer`. Hyperlinks and the cursor aren't in snapshots: assert
those with `buffer[x, y].Link` and `buffer.CursorX`/`CursorY`.

To test the bytes themselves, use a `Terminal` over a `TestTty` directly:

```csharp
[Fact]
public void Key_in_frame_out()
{
    var tty = new TestTty(80, 24);
    using var term = new Terminal(tty);
    tty.Enqueue("j");

    Assert.True(term.Poll(out Event ev, 0));
    Assert.True(ev.Key.IsChar('j'));

    term.BeginFrame().SetString(0, 0, "moved");
    term.Present();
    Assert.Contains("moved", tty.WrittenText);
    Assert.Equal(1, tty.WriteCount);
}
```

## 🧩 Widgets

| Widget | State | What it does |
|---|---|---|
| `Block` | | Borders (plain, rounded, double, thick, dashed), plain or styled title and footer with alignment, background, `Inner(area)` |
| `SplitPane` | `SplitState` | Two panes side by side or stacked with a divider to drag or nudge; a share that survives resizes, minimums, tees into a `Block` |
| `Paragraph` | | Multi-line plain or styled text with word/char wrapping, alignment and scroll; optional scrollbar; `LineCount` |
| `ListView<T>` | `ListState` | Virtualized, selectable, scrolls to follow the selection, highlight symbol, optional scrollbar; click, wheel and scrollbar drag |
| `TreeView<T>` | `TreeState` | Hierarchy with `[+]`/`[-]` expanders and `├─`/`└─` guides, lazy children, cached rows (a frame draws only what's visible), selection that follows its node; keys, click on the expander, wheel and scrollbar drag |
| `Table<T>` | `ListState` | Header and columns with constraint widths, left/center/right alignment, per-cell styles, separators, zebra stripes, sort arrow, optional scrollbar; click, wheel, scrollbar drag and header hit-testing |
| `Scrollbar` | | Vertical or horizontal, eighth-block thumb ends, `PositionAt` for clicks and drags |
| `TextInput` | `TextInputState` | Single-line editing, emacs keys, selection, undo/redo, masking, horizontal scroll, real terminal cursor; click or drag |
| `TextArea` | `TextAreaState` | Multi-line editing: soft wrap or sideways scroll, line numbers, selection, undo/redo, placeholder; click, drag and wheel; only visible lines are measured |
| `Dropdown<T>` | `DropdownState` | Select box with a popup list that flips above when there's no room below, optional shadow; click to open and pick |
| `Tabs` | `TabsState` | One-row tab bar, dividers, scrolls with `‹` `›` when the titles don't fit, fits in a block border; click and wheel |
| `KeyHints` | | A row of key hints that drops whole hints by priority when narrow, never cutting one; `HintAt` for clicks |
| `StatusBar` | | One row with left, center and right styled segments: right first, the rest cut with an ellipsis |
| `ToastStack` | `Toasts` | Messages that expire, stacked in a corner: info/success/warning/error styles, wrapping, sticky errors; click to dismiss |
| `Popup` | | Shadow + fill + `Block` over existing content; `Outer` sizes it from its content, `Rect.PlaceNear` places it by an anchor |
| `Menu` | `MenuState` | Popup action list: mnemonics, right-aligned shortcuts, separators joined to the border, disabled items; keys, click and hover |
| `Checkbox` | your `bool` | One-row symbol + label, or a large `Boxed` square |
| `RadioGroup` | `RadioState` | One of a few options, all visible, vertical or on one row; arrows pick without wrapping, digits, click |
| `Slider` | `SliderState` | An int along a range: fill, thumb, optional value and suffix; keys step, click and drag set it |
| `NumberInput` | `NumberInputState` | An int in a text box: digits only, ↑/↓ steps, invalid text flagged until `Commit` |
| `Calendar` | `CalendarState` | A month grid, or two side by side: header with ‹ ›, weekdays, six weeks; today, selected, outside and disabled styles, a shaded `Range`; keys, click and wheel |
| `DateInput` | `DateInputState` | A date typed in a pattern or picked from a calendar popup; invalid text flagged until `Commit`; empty is no date |
| `DateRangeInput` | `DateRangeInputState` | A `DateRange` (a value type: `Start`, `End`, `Days`, `Contains`) typed as two dates or picked from a two-month popup; each part flagged on its own; empty is no range |
| `TimeInput` | `TimeInputState` | A time of day typed as people do (`1900`, `7`, `9:30`) and shown as `HH:mm`; ↑/↓ steps, invalid text flagged until `Commit` |
| `Button` | | Padded label with idle and focused styles |
| `ProgressBar` | | Eighth-block precision, custom fill/empty glyphs (segmented meters) |
| `Sparkline` | | Values over time in eighth-block columns, several rows tall, newest on the right; draws a ring buffer's two halves without a copy |
| `BarChart` | | Vertical or horizontal bars with eighth-block ends, labels and formatted values; per-bar styles |
| `Spinner` | | Time-based frames: `Line`, `Dots`, `Arc` |
| `Clear` | | Blanks an area (`Popup` does this for you) |

## ⚡ Performance

200×60 screen, .NET 10, Ryzen 9 7950X. Every scenario allocates **0 bytes**.

| Scenario | Time | Bytes written |
|---|---:|---:|
| Frame with no changes | 4.5 µs | 0 |
| One cell changed | 4.5 µs | 59 |
| Full repaint, a different truecolor style on every row | 34 µs | 13.3 KB |
| The same repaint in Cyrillic (two UTF-8 bytes per glyph) | 49 µs | 23.1 KB |
| Scroll by one row, every row different | 7.7 µs | 271 |
| Scroll by one row beside a 50-column panel, terminal without left/right margins | 31 µs | 10.3 KB |
| The same, terminal with left/right margins (DECLRMM) | 13.6 µs | 392 |
| An 80×24 dialog closes over a themed background | 8.6 µs | 152 |
| Every row gets shorter (text, then blanks to the right edge) | 12 µs | 293 |
| A vertical border changes color on every row | 6.1 µs | 648 |
| First paint of a screen with a rule every third row, terminal without REP | 33 µs | 14.9 KB |
| The same, terminal with REP | 17 µs | 3.1 KB |
| App frame, scrolling: layout + block + 5,000-item list + diff + write | 14 µs | 165 |
| App frame, scrolling: layout + block + 5,000-row, 4-column table + diff + write | 21 µs | 233 |
| `SetString`, 60 rows: ASCII / ASCII with explicit colors / Cyrillic / CJK | 6.8 / 3.8 / 14 / 6.7 µs | |
| `TextArea` over a 100,000-line text, wrapped / unwrapped, with line numbers | 53 / 28 µs | |
| `Paragraph` of 2,000 lines scrolled to its end: wrapping from the top / with a `ParagraphState` | 356 / 10 µs | |
| `TreeView` frame, 109,000 rows open in a 1,000,000-node tree, at row 0 / 50,000 / 99,000 | 6.8 / 7.0 / 6.6 µs | |
| Rebuilding those 109,000 rows after a node opens or closes | 0.47 ms | |
| Caret down / a keystroke in that text area, then its frame | 54 / 64 µs | |
| Parse 9,000 input events (keys, CSI, mouse, UTF-8) | 121 µs | |
| `Fuzzy.Score`, a 3-char pattern against one command name (10,000 names: 0.28 ms) | 28 ns | |

Compared with the original kernel this library grew out of, unchanged and sparse frames are about **9× faster**, and full repaints are **3.3× faster**.

### Compared with other .NET TUI libraries

One scenario in three libraries: a 200×60 truecolor screen, a bordered 5,000-row list with a status line, and
the selection moving down one row per frame, so every frame also scrolls the list. All three draw the same
screen (checked by replaying their output through a VT emulator).

| Library | Time / frame | Allocated / frame | Bytes / frame | Writes / frame |
|---|---:|---:|---:|---:|
| Tuinet | 14.1 µs | 0 B | 254 | 1 |
| Tuinet, scroll regions off | 24.8 µs | 0 B | 2,548 | 1 |
| Spectre.Console 0.57.2, live display | 5,194 µs | 3.1 MB | 17,098 | 639 |
| Terminal.Gui 2.5.0 | 9,707 µs | 25.7 MB | 15,992 | 118 |

Most of Tuinet's lead in bytes comes from moving the scrolled rows with a scroll region; with that off it is a
plain cell diff. Spectre.Console's live display has no diffing and rewrites the whole region on every refresh,
and Terminal.Gui marks every list row dirty, so both send the whole list every frame. Measured on one machine
(Ryzen 9 7950X, .NET 10, BenchmarkDotNet `ShortRun`); the methodology, how each library's output is captured,
and the caveats are in [bench/Tuinet.Comparisons](bench/Tuinet.Comparisons/README.md). To reproduce:

```sh
dotnet run -c Release --project bench/Tuinet.Comparisons -- --filter '*' --job short   # time, allocations
dotnet run -c Release --project bench/Tuinet.Comparisons -- bytes                      # bytes, writes
```

```sh
dotnet run -c Release --project bench/Tuinet.Benchmarks -- --filter '*'   # BenchmarkDotNet suite
dotnet run -c Release --project bench/Tuinet.Benchmarks -- bytes          # bytes on the wire per scenario
```

Tests guard these properties too:

| Test | Guards |
|---|---|
| `AllocationTests` | 1,000 frames with widgets, charts, key hints and a status bar, 1,000 text area frames with caret keys, 1,000 open-menu frames with keys and pointer moves, 1,000 toast frames with shows, expiries and clicks, fuzzy scoring, and 10,000 key polls allocate 0 bytes |
| `RendererFuzzTests` | Random frames, replayed through a VT emulator, must reproduce the buffer exactly: every glyph, color and attribute, plus the cursor |
| `TerminalTests` | Exact bytes for a one-cell change; control characters in text never reach the terminal |

> **Tip:** publish with Native AOT (`-p:PublishAot=true`) for instant startup and the steadiest
> latency. Under the JIT, code that hasn't been optimized yet can box values while formatting.

## 🖥️ Platforms

| Platform | Backend | Status |
|---|---|---|
| Linux | termios raw mode, `poll(2)` + self-pipe wake, `SIGWINCH`, job control (`SIGTSTP`/`SIGCONT`) | ✅ tested (x64), JIT and Native AOT |
| macOS | termios raw mode (macOS struct layout), arm64 variadic `ioctl` handled | ⚠️ implemented, not yet tested |
| Windows 10+ | Console VT mode, `ReadConsoleInputW`, UTF-8 code page | ⚠️ implemented, not yet tested |

All platforms share the same VT encoder and input parser.

## 🛠️ Development

```sh
dotnet build                     # warnings are errors
dotnet test                      # library + sample tests
./run                            # showcase sample
./run e2e                        # end-to-end checks in tmux (needs tmux, python3)
dotnet publish samples/Tuinet.Samples.Showcase -c Release -p:PublishAot=true
tools/gen-width/gen.py [17.0.0]  # regenerate the Unicode width table from the UCD
```

CI ([`.github/workflows/ci.yml`](https://github.com/lmaslanka/tuinet/blob/main/.github/workflows/ci.yml)) builds with warnings as errors and runs
the tests on Linux, macOS and Windows. It also checks that both samples still publish as Native AOT
with no trim or AOT warnings, then runs the end-to-end checks, and packs the library and `Tuinet.Testing` and
inspects the packages ([`tools/pack/verify.sh`](https://github.com/lmaslanka/tuinet/blob/main/tools/pack/verify.sh)).

Every public API is listed in `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` (in `src/Tuinet` and `src/Tuinet.Testing`). Adding,
changing or removing a public member fails the build (RS0016/RS0017) until the change is recorded in
`PublicAPI.Unshipped.txt`, so API changes show up in review. The IDE code fix adds the entries for you;
otherwise copy the symbol text from each RS0016 error into the file.

The end-to-end checks ([`tools/e2e`](https://github.com/lmaslanka/tuinet/tree/main/tools/e2e)) run the AOT binaries in tmux, a real terminal
implementation, and read the screen back:

- **showcase**, at 110×34 and 80×24: navigation, edit and save, the animated progress dialog, and real
  SGR mouse reports (click a row, wheel-scroll, click a header to sort, drag the divider).
- **inline**: the inline sample under an interactive bash, at 90×20, at 80×8 (the logs scroll), with Ctrl+C,
  and resized taller, shorter and wider mid-run. The history must read: the command, the 8 log lines once
  each, one summary line, then the shell, with no leftover progress bars. Terminal modes are restored.
- **suspend**: the showcase under an interactive bash. Ctrl+Z, `kill -TSTP` and `kill -STOP` each stop it,
  the shell takes commands (with the terminal modes restored, where the app could restore them), and
  `fg` brings back the whole screen with keys working.
- **stress**: bursts of scrolling; every visible row must have the right content in the right order, and
  the terminal must have received scroll-region sequences.
- **clusters**: the grapheme cluster cases in [`clusters.txt`](https://github.com/lmaslanka/tuinet/blob/main/tools/e2e/clusters.txt) must produce the
  same screen as a reference that places every cell with an explicit cursor move.

Every app must also exit with code 0, restore the terminal modes, and write nothing under `$HOME`.

### Building the docs

The docs site is built with [docfx](https://dotnet.github.io/docfx/), pinned in `dotnet-tools.json`. Sources are
`docs/*.md`, `docs/toc.yml` and the XML docs in `src/Tuinet`; the API pages and `docs/_site/` are generated and not committed.

```sh
dotnet tool restore && dotnet docfx docs/docfx.json --serve   # builds docs/_site and serves it on localhost:8080
```

### Releasing

Pushing a `v*` tag runs [`release.yml`](https://github.com/lmaslanka/tuinet/blob/main/.github/workflows/release.yml):
build, test, pack, verify, push to NuGet (with symbols), and a GitHub release with notes from
[`CHANGELOG.md`](https://github.com/lmaslanka/tuinet/blob/main/CHANGELOG.md). It publishes with nuget.org
Trusted Publishing, so no API key is stored. One-time setup:

- On nuget.org, under your name → *Trusted Publishing*, add a policy: owner `lmaslanka`, repository
  `tuinet`, workflow file `release.yml`, environment `release`.
- In GitHub, add a `NUGET_USER` secret holding your nuget.org profile name (not your email).

1. Set `<VersionPrefix>` in `Directory.Build.props` to the new version. The tag must match it.
2. In `CHANGELOG.md`, rename `## [Unreleased]` to `## [x.y.z] - YYYY-MM-DD` and add a fresh, empty
   `## [Unreleased]` above it.
3. In `src/Tuinet` and `src/Tuinet.Testing`, move the entries from `PublicAPI.Unshipped.txt` into `PublicAPI.Shipped.txt`.
4. Commit, then `git tag vx.y.z && git push origin vx.y.z`.

For a pre-release, tag `vx.y.z-rc.1` and skip steps 2 and 3. Its notes come from `## [Unreleased]`.

```
src/Tuinet/                      the library
  Widgets/                       Block, Popup, SplitPane, Menu, Tabs, KeyHints, StatusBar, Toasts, Paragraph, ListView, Table, TreeView, Scrollbar, TextInput, TextArea, Dropdown, Checkbox, RadioGroup, Slider, NumberInput, Calendar, DateInput, DateRangeInput, TimeInput, Button, ProgressBar, Sparkline, BarChart
  Internal/                      renderer, VT parser, width tables, crash guard
  Platform/                      Unix and Windows backends
  Testing/                       TestTty
src/Tuinet.Testing/              test helpers package: TestTerminal, Snapshot, FindText, ToStyledString, Allocations
samples/Tuinet.Samples.Gallery   every widget, live, beside the code that draws it
samples/Tuinet.Samples.Showcase  list, stats charts, context menu, command palette, edit form and progress dialog (the screenshots)
samples/Tuinet.Samples.Inline    inline mode: download progress under the prompt, logs above it
samples/Tuinet.Samples.Stress    latency and throughput harness
bench/Tuinet.Benchmarks          BenchmarkDotNet suite
tests/                           unit, widget, allocation, renderer fuzz, test-helper and sample tests (with snapshots)
tools/e2e/                       end-to-end checks in tmux
tools/gen-width/                 Unicode width table generator
tools/pack/                      package check (CI and release)
docs/                            docs site sources (docfx); docs/images/ holds the screenshots
```

## 📄 License

[Apache 2.0](https://github.com/lmaslanka/tuinet/blob/main/LICENSE)
