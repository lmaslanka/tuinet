# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and the project uses
[Semantic Versioning](https://semver.org/spec/v2.0.0.html). Before 1.0, minor versions may break the API;
every public API change is recorded in `src/Tuinet/PublicAPI.*.txt`.

## [Unreleased]

### Added
- `KeyHints` and `KeyHint`: a row of key hints that drops whole hints when narrow (lowest `Priority` first, ties
  from the end) instead of cutting one, with `HintAt` for clicks and `Measure` for right-alignment.
- `StatusBar`: one filled row with `Left`, `Center` and `Right` styled segments; the right one wins a collision,
  the others are cut with an ellipsis.
- `Toasts` and `ToastStack`: messages that expire (`Info`, `Success`, `Warning`, `Error`), stacked in a `Corner`
  and wrapped to three rows. A fixed-size queue: `Show` never allocates, `Update` and `DueMs` fit the
  `IApp.NextDueMs` loop like an `Alarm`, `Timeout.Infinite` keeps a toast until it's clicked, and `HandleMouse`
  dismisses the one clicked.
- `RadioGroup` and `RadioState`: one choice out of a few, vertical or horizontal. Arrows along the group pick
  without wrapping (so focus can move on at the ends), plus Home/End and the digits 1–9; `HandleMouse` and
  `OptionAt` for clicks. A horizontal group too narrow for every option leaves out the trailing ones.
- `Slider` and `SliderState`: an int along a range with a fill, a thumb and an optional value and suffix. ←/→ step,
  PageUp/PageDown take a tenth, Home/End go to the ends; a click sets the value by position and a drag follows the
  pointer until release.
- `NumberInput` and `NumberInputState`: an int typed into a text box (selection, undo and paste from
  `TextInputState`). Only digits and a leading '-' go in, ↑/↓ and the wheel step, out-of-range text is shown with
  `InvalidStyle` while `Value` keeps the last valid number, and `Commit` puts it back. Typing allocates nothing.
- `SplitPane` and `SplitState`: two panes side by side or stacked, with a divider to drag (`HandleMouse`) or move
  with keys the app picks (`Nudge`, `Reset`). A layout helper: it returns the panes' rects and draws only the divider.
  The share is kept in thousandths so a resize keeps the proportions; `MinFirst`/`MinSecond` apply at layout time,
  `DividerWidth` pads the line or (0) hides it, `ActiveStyle` shows while hovered or dragged, and an optional `Block`
  around both panes is joined to the divider with tees.
- `Calendar` and `CalendarState`: a month grid (20 × 8) with ‹ › in the header, weekdays from `FirstDayOfWeek` and six
  weeks. Arrows move a day or a week, PageUp/PageDown a month, Shift+PageUp/PageDown a year, Home/End to the month's
  ends; a click selects a day, ‹ › and the wheel page the months. `Today` is passed in (the library never reads the
  clock), `MinDate`/`MaxDate` dim and refuse the days outside, and names come from a `DateTimeFormatInfo` without
  allocating.
- `DateInput` and `DateInputState`: a date typed in a pattern (`yyyy-MM-dd` by default) or picked from a `Calendar`
  popup that opens with Enter, Alt+↓ or a click on ▾, placed below the field or above it. Built on `TextInputState`:
  only the pattern's characters go in, empty text is a valid "no date", invalid text shows `InvalidStyle` while
  `Value` keeps the last valid date, and `Commit` puts it back.
- `TimeInput` and `TimeInputState`: a time of day typed the way people type it (`19:00`, `7`, `930`, `1900`) and
  written as `HH:mm` by Enter or `Commit`, never while typing. Typing over a time the field wrote (`0700` over
  `19:00`) replaces it, unless the caret was moved first. Built on `TextInputState`: only digits and `:` go in,
  empty text is a valid "no time", invalid text shows `InvalidStyle` while `Value` keeps the last valid time, and
  `Commit` puts it back. ↑/↓ and the wheel step by `Step` minutes, PageUp/PageDown by an hour, within `Min`..`Max`
  and never past midnight. Typing allocates nothing.
- `DateRange`, `DateRangeInput` and `DateRangeInputState`: a range of whole days (a value type with `Start`, `End`,
  `Days` and `Contains`) typed as two dates in a pattern around a drawn separator, or picked from a calendar popup of
  two months side by side (one when narrow). Each part is a `TextInputState`: the caret crosses the separator, a space
  or a whole start date moves on to the end, each part is flagged with `InvalidStyle` on its own, and a start after
  the end, a day outside `MinDate`..`MaxDate` or more than `MaxDays` days flags both. Both parts empty is a valid "no
  range"; `Value` keeps the last valid range and `Commit` puts it back. A pasted range fills both parts. The popup picks
  by Enter, Enter, by click, click or by a drag, previewing the range in `RangeStyle`, and writes both parts as one
  undo step. Frames allocate nothing.
- `Calendar`: `CalendarState.Months` = 2 draws two months side by side (`Calendar.SizeFor(2)`, 42 × 8), scrolling by
  a month as the cursor leaves them; `Range` shades a `DateRange` in `RangeStyle`, its ends in `SelectedStyle`.
- Showcase: saving and copying show toasts (replacing the message under the details panel), and the progress
  dialog runs a background job that posts its result for a success or error toast.
- Showcase: the bottom row is a `StatusBar` (page, item count, last frame time) with `KeyHints` beside it; clicking
  a hint presses its key.
- Showcase: the edit dialog picks the priority with a horizontal `RadioGroup` (the kind stays a dropdown).
- Showcase: items have a progress (a `Slider` in the edit dialog, a `ProgressBar` in the details panel) and an
  estimate in hours (a `NumberInput`; saving refuses one out of range).
- Showcase: the list and details panels are a `SplitPane` (70 % to the list, the details at least 30 columns): drag
  the divider, or press `<`/`>` to move it and `=` to reset it; the palette and the key hints have them too.
- Showcase: items have an optional due date. The table has a due column (red when overdue, dropped first when
  narrow, sortable), the details panel says how far off it is and shows the due month on a tall screen, and the edit
  dialog sets it with a `DateInput`. The app takes today's date, so tests and screenshots use a fixed one.
- Showcase: items can have a due time beside the due date, set with a `TimeInput` in the edit dialog (a time without
  a date is cleared on save, with a toast). The table shows `Dec 14 17:00`, an item is overdue once its date and time
  have passed, and on the day the details panel says "in 3 h" or "2 h overdue". The app takes the current time
  instead of today's date, so tests and screenshots use a fixed `DemoNow`.
- Showcase: a due date filter. "Filter by due date…" (`f`, the menu and the palette) opens a dialog with a
  `DateRangeInput` of at most 366 days; applying it shows only the items due in the range, in the list and the groups.
  The status bar shows `due 2026-12-01 – 2026-12-31 · esc clears`, and Esc, a click there or "Clear due filter" (in the
  menu and the palette while a filter is on) clears it. The due month under the details shades the range with
  `Calendar.Range`, and an item edited out of the range leaves the list with a toast.

### Fixed
- `TextInputState.Clear()`, and `Set` with empty text (on `TextAreaState` too), left the cached `Text` string and
  `Version` as they were, so `Text` still returned the old text.

## [0.1.0] - 2026-10-14

The first release.

### Security
- Terminal size reports (start-up, resize, resume) are clamped to `Terminal.MaxWidth` × `Terminal.MaxHeight`
  (4096 × 1024): a hostile or absurd size from an SSH peer or `stty` can no longer overflow or allocate gigabytes.
- Bracketed paste is bounded: a paste is cut at `Terminal.MaxPasteBytes` (16 MB), one whose end marker never
  arrives is delivered after `TerminalOptions.PasteTimeoutMs` (2 s) of silence instead of swallowing every later
  key, and the paste start marker is ignored unless `BracketedPaste` was requested.
- Input parser: cursor position replies are clamped to the screen (a huge row no longer scrolls the scrollback
  away in inline mode); C1 control code points are never delivered as `Char` keys; a terminal reply (DCS) cut off
  by a slow link is dropped instead of being re-typed as keystrokes.
- `TextInputState` and `TextAreaState` drop invisible format characters (bidi controls, zero-width space, BOM…)
  on insertion, as the display already did; joiners inside clusters are kept.
- `Markup.Parse` is linear on bracket-heavy text (a tag is at most 128 chars between the brackets).
- `UnixTty.Read` throws on a persistent `poll()` error instead of spinning.
- The grapheme cluster intern table is capped at 64 K entries (was 1 M), so untrusted text can't make the process
  keep a hundred MB of clusters.
- CI: actions pinned to commit SHAs, tag-derived values passed to shell through the environment, a vulnerable-package
  scan on every build, and a `global.json` SDK pin.

### Added
- Immediate-mode kernel: draw into a `CellBuffer` every frame; the renderer diffs it against the screen
  and sends only what changed, in one synchronized write per frame.
- Renderer optimizations: vectorized skipping of unchanged rows, relative cursor jumps over gaps inside a
  row, scroll detection with scroll margins + insert/delete line, and minimal style deltas.
- Zero allocations per steady-state frame and per input poll, enforced by tests.
- Truecolor with automatic fallback to 256 or 16 colors.
- Input: keys with Ctrl/Alt/Shift, F1–F12, PgUp/PgDn; SGR 1006 mouse; bracketed paste; focus events;
  thread-safe `Post` for background results.
- Constraint layout.
- Widgets: `Block`, `Paragraph`, `ListView<T>`, `Table<T>`, `TextInput`, `Dropdown<T>`, `Checkbox`,
  `Button`, `ProgressBar`, `Spinner` and `Clear`.
- Mixed-style text (`StyledText`) in paragraphs and block titles.
- Unicode 17 width tables for wide CJK and emoji glyphs; grapheme clusters (combining marks, Indic and
  Thai syllables, emoji sequences, flags) occupy one cell, with rows aligned on terminals with or
  without grapheme support.
- Safety: control characters in text never reach the terminal; the terminal is restored on exit, on an
  unhandled exception and on SIGINT/SIGTERM/SIGHUP.
- Backends: Linux and macOS (termios, `poll(2)`, `SIGWINCH`) and Windows 10+ (console VT mode).
- Fewer bytes for blanks: runs of blank cells are cleared with EL (to the end of the row) or ECH (n cells)
  instead of spaces when that is shorter; erased cells keep their background (BCE). A dialog closing over a
  themed screen goes from 2.2 KB to 313 bytes, and list and table scroll frames shrink by 53–71%.
  `TerminalOptions.EraseSequences` turns it off.
- Optional main loop: `Terminal.Run(IApp)` draws a frame, sleeps until input, handles every event already waiting
  and draws once. While `IApp.IsAnimating` it draws about 30 frames a second (`frameMs`), with an `EventKind.Tick`
  for each frame no input caused, and `IApp.NextDueMs` wakes an idle app at a given time. In inline mode the last
  frame is drawn again after the app stops. It allocates nothing per frame. `FocusRing` is a value type for the
  focused control: Tab/Shift+Tab wrap around, a click focuses the control under it, and `Is(i)` feeds `Focused`.
  `Alarm` is a one-shot "at this time" check for timed changes, with no timer or callback.
  `Terminal.LastFrameTime` is the time from `BeginFrame` to the end of `Present`. All three samples run on `Run`,
  the edit dialog's focus is a `FocusRing`, and the Showcase's "saved"/"copied" message hides itself after 3 s.
- Tree view: `TreeView<TSource>` over an `ITreeSource` (integer node ids, children asked for only once a node is
  expanded) with `TreeState`: `[+]`/`[-]` expanders, `├─`/`└─`/`│` guides, cached visible rows (a frame draws only
  the rows on screen; rows are rebuilt only when the tree's shape changes), a selection that follows its node,
  `Select` to open the path to a node, `Invalidate` for changed data. Keys (arrows, h/j/k/l, PageUp/PageDown,
  Home/End, Space), a click on the expander, wheel and scrollbar drag. A frame takes ~7 µs at any scroll position in
  a 109,000-row tree. The Showcase has a Groups tab: the items by kind and priority, in sync with the list.
- Split scrolling: on terminals with left/right margins (DECLRMM/DECSLRM, asked with DECRQM at startup), a band
  narrower than the screen that scrolls, such as a list beside a panel, is moved by the terminal too. A 150-column
  list scrolling beside a 50-column panel goes from 10.3 KB to 459 bytes per frame. `Terminal.LeftRightMarginsActive`
  reports whether the terminal has them; elsewhere nothing changes. `TerminalOptions.ScrollRegions` gates it.
- Repeated glyphs: on terminals that name themselves in reply to XTVERSION (asked at startup) as xterm, kitty, foot,
  WezTerm or Ghostty, a glyph followed by more of the same cell (a border, a rule, a bar, a highlighted blank row) is
  drawn once and repeated with REP (`CSI n b`) when that is shorter: from 5 more ASCII cells, 3 more 2-byte or 2 more
  box-drawing ones. At 200×60 a screen with a rule every third row goes from 14.9 KB to 3.1 KB, a bar chart from
  19.8 KB to 3.1 KB, a dialog opening from 2.0 KB to 1.5 KB and a list's first frame from 3.7 KB to 2.6 KB; in the
  Showcase the edit dialog opens in 4.1 KB instead of 5.5 KB. Clusters, wide glyphs and links are never repeated.
  `Terminal.RepeatSequencesActive` reports it; elsewhere the output is unchanged. `TerminalOptions.RepeatSequences`
  turns it off.
- Inline mode: `TerminalOptions.Inline = new InlineOptions(height)` draws in a band under the shell prompt
  instead of on the alternate screen; the band stays in the scrollback after exit. `Terminal.PrintAbove`
  prints log lines above the band. The band is placed with a cursor position query and follows resizes.
- Mouse in widgets: `ListState.HandleMouse` (click selects, wheel scrolls lists and tables),
  `ListState.RowAt`, `Table.HeaderColumnAt` (click a header to sort), `DropdownState.HandleMouse` and
  `TextInputState.HandleMouse` (click places the caret), plus `MouseEvent.IsClick`, `IsWheel`,
  `WheelDelta`, `IsIn` and `IsClickIn`. Hit-testing uses where each widget was drawn on the last frame.
- Scrollbars: `ListView`, `Table` and `Paragraph` take `Scrollbar = ScrollbarMode.Auto` (or `Always`) and
  draw one in their rightmost column, with eighth-block thumb ends. `ListState.HandleMouse` scrolls on a click
  or drag on it. The standalone `Scrollbar` widget (vertical or horizontal) and `Scrollbar.PositionAt` cover
  everything else.
- Terminal extras: `Terminal.SetTitle` (OSC 2, the shell's title restored on exit), `Terminal.CopyToClipboard`
  (OSC 52, works over SSH), cursor shapes (`CellBuffer.SetCursor(x, y, CursorShape)`, DECSCUSR, sent on change and
  reset on exit; `TextInput` shows a blinking bar) and hyperlinks (`CellBuffer.SetLink`, OSC 8, `Cell.Link`).
  The title and shape resets are added to the exit sequence only once used.
- Kitty keyboard protocol (opt-in, `TerminalOptions.KittyKeyboard`): Ctrl+I, Ctrl+M, Ctrl+[ and Ctrl+Shift+letter
  arrive distinct from Tab, Enter, Esc and Ctrl+letter, and Esc needs no timeout. `KeyReleaseEvents` adds key
  repeats and releases (`KeyEvent.Kind`); keypad keys map to their keys. `Terminal.KittyKeyboardActive` reports
  whether the terminal confirmed it.
- Suspend and resume (Unix): `Terminal.Suspend()` and `TerminalOptions.SuspendOnCtrlZ` stop the app
  the way Ctrl+Z stops a shell command; `fg` resumes with a full repaint. `kill -TSTP` suspends cleanly
  and the app recovers from `kill -STOP`.
- Multi-line text editing: `TextArea` / `TextAreaState` with soft wrap at word boundaries (or sideways scroll),
  line numbers, a placeholder, ↑/↓ and PageUp/PageDown by screen row keeping the column, and click, drag and
  wheel. The text is a gap buffer with a lazily shifted line index, and frames only measure visible lines: a
  100,000-line text renders in 60 µs at 200×60 with zero allocations.
- Selection and undo/redo in both text editors, from a shared core (`EditableText`): Shift+movement and mouse
  drags select, `Selection` feeds `Terminal.CopyToClipboard`, typing replaces the selection, and Ctrl+Z / Ctrl+Y
  (also Ctrl+/ and Ctrl+Shift+Z) undo and redo a word of typing at a time, restoring replaced selections.
  `TextInputState` offsets (`Caret`, `Scroll`, `Length`) are now UTF-16 chars, not runes; `Runes` and
  `DisplayRune` are gone (use `Text`).
- `CellBuffer.Erase` is vectorized: erasing a 200×60 area went from 156 µs to 21 µs, which every widget that
  erases its area (`TextInput`, `Button`, `TextArea`) benefits from.
- `Popup`: a drop shadow (restyles the cells underneath, keeping their glyphs), a fill and a `Block` in one call,
  with `Frame`/`Inner`/`Outer` to size and hit-test it. `Rect.PlaceNear(anchor, size)` places a popup by an anchor
  (below, else above, else the roomier side; a 0×0 anchor is a point) and `Rect.Centered(Size)`. `Dropdown` uses
  both and takes `PopupShadow`.
- `Tabs` / `TabsState`: a one-row tab bar with dividers that scrolls to keep the selected tab visible, with `‹` `›`
  when the titles don't fit. It draws only the tabs, so it fits in a block's border. `Next`/`Previous` wrap;
  `HandleMouse` selects on click and scrolls on the arrows and wheel; `TabAt` hit-tests.
- `Sparkline` and `BarChart`: a value over time in eighth-block columns (several rows stack into 8 levels each,
  newest on the right, scaled to the largest visible value, and drawn from a ring buffer's two halves without a
  copy), and vertical or horizontal bars with eighth-block ends, labels and values formatted on the stack. Both
  allocate nothing per frame. The showcase's stats page charts items per kind and priority and the bytes and time
  of recent frames; the stress sample's status bar ends in a frame-time sparkline.
- `Menu` / `MenuState` / `MenuItem`: a popup action list with `&` mnemonics, right-aligned shortcuts, separators
  joined to the border (with tees that match it) and disabled items. Up/Down and j/k skip separators and disabled
  items and wrap; Enter, Space, a click or a mnemonic activates; Esc or a press outside cancels, and the caller can
  still act on that click. With `MouseMotion`, the item under the pointer is highlighted. `Menu.Measure` sizes it
  for `Rect.PlaceNear`; a menu taller than its area scrolls.
- `Fuzzy.Score`: fzf-style fuzzy matching (word starts, camelCase, runs; smart case), optionally with the matched
  positions for highlighting. 28 ns per name, 0 B. `TextInputState.CopyTo` / `TextAreaState.CopyTo` read the text
  without allocating.
- The showcase gets a context menu on the rows (right-click or `m`) and a command palette (Ctrl+P or `:`) over
  every action, filtered as you type with the matches highlighted.
- `CellBuffer.SetStyle` and `SetLink` no longer throw for an area entirely to the right of the buffer.
- `TestTty` for driving a `Terminal` in tests.
- `Tuinet.Testing`, a test-helper package for apps (any test framework; failures throw `ScreenAssertionException`):
  `TestTerminal` runs an `IApp` over a real `Terminal` on a `TestTty` with a test clock (`Press("jj")`, `Key`,
  `Click(x, y)` or `Click("Save")`, `Wheel`, `Mouse`, `Paste`, `Resize`, `Post`, raw `Input`, `Advance`), a frame
  after each input and `Screen` as a stable copy. `buffer.ToStyledString()` writes a frame as markup
  (`[fg=#F5A623 b]ITEMS[/]`) that `Snapshot.Parse` reads back; `ToAnsi()` prints it in color.
  `Snapshot.Verify(buffer, name)` compares with `__snapshots__/name.txt` next to the test, writes
  `name.received.txt` on a mismatch, and `TUINET_ACCEPT_SNAPSHOTS=1` accepts. `FindText`, `StyleAt`, `StyleOf` and
  `Allocations.AssertNone` (the steady-state zero-allocation check). The sample tests use it, with styled snapshots
  of the Showcase screens and every Gallery page.
- `CellBuffer.CopyTo`: an exact copy of the cells, links and cursor, allocating only when the destination grows.
- `ParagraphState`: an optional, app-owned cache of a `Paragraph`'s line layout (`buffer.Render(paragraph, area,
  ref state)`), so a long text renders in O(visible rows) at any scroll and `Scrollbar.Auto` doesn't re-measure it.
  It checks the text each frame with a vectorized compare and can't go stale; `VerifyText = false` with
  `Invalidate()` skips even that. `LineCount` measures from the cache. 2,000 lines scrolled to the end: 701 µs → 20 µs
  a frame (2 µs without the check). Without a state, line enumeration is now linear (a 1 M-char line counts in
  1.2 ms, was 1.2 s) and styled runs are no longer re-walked per line.
- Text fast paths for every script: letters without combining marks (Cyrillic, Greek, Hebrew, Arabic, Thai, Indic,
  CJK…) are measured and written in runs like ASCII, not segmented one cluster at a time. A full Cyrillic repaint at
  200×60 goes from 563 µs to 133 µs; a wrapped `TextArea` frame from 309 µs to 39 µs (ASCII 55 → 17 µs).
- Shorter cursor moves: the renderer picks the cheapest of CR, CUF, BS, CUB, CHA, LF, CUD and CUU over a full CUP,
  so a caret moving left is 1 byte instead of 6, and a closing dialog goes from 313 to 152 bytes.
- On terminals that report synchronized output (DEC 2026, asked with DECRQM at startup), frames no longer hide and
  re-show a visible cursor around the paint: a keystroke in a focused input is 17 bytes instead of 29.
  `Terminal.SynchronizedOutputActive` reports it.
- Word wrap uses a line's full width: a space landing exactly on the right edge ends the line after the word before
  it instead of wrapping that word early (as `TextArea` already did).
- Smaller per-frame costs: screens taller than 256 rows no longer allocate per frame, `SetLink` skips re-encoding
  plain ASCII URLs (5.7 → 3.3 µs per 100 calls), `Tabs` follows the selection in linear time, and `TreeView` and
  `Popup` drop repeated work.
- Docs site: topic pages and the API reference for `Tuinet` and `Tuinet.Testing`, built with docfx (pinned as a local
  dotnet tool), checked in CI with warnings as errors and published to GitHub Pages.
- Gallery sample: every widget live beside the code that draws it. `tools/screenshots` regenerates the README and docs
  images from the Showcase and Gallery, and CI checks they are deterministic and up to date.
- Comparison benchmarks against Spectre.Console and Terminal.Gui (`bench/Tuinet.Comparisons`), with the
  methodology and results in the README.
- Native AOT and trimming compatible.

[Unreleased]: https://github.com/lmaslanka/tuinet/compare/v0.1.0...HEAD
[0.1.0]: https://github.com/lmaslanka/tuinet/releases/tag/v0.1.0
