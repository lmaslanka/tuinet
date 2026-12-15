# 19e · Time of day input

**Type:** missing · **Effort:** S–M · **Priority:** 1 · **Depends on:** 19b, 19c (validation pattern) · **Used by:** —

## Problem
Times of day (a due time, a meeting start, a shift's end) have to be typed into a plain `TextInput` and parsed by
the app. People type times in a hurry and in many ways: `19:00`, `1900`, `7`, `930`. The field should take what
they type and show it back as `HH:mm`, with no picker to fight with.

## Design
```csharp
public sealed class TimeInputState
{
    public TimeInputState(TimeOnly? value, TimeOnly min = default, TimeOnly max = default, int step = 15);
    public TimeOnly? Value { get; set; }     // the last valid time, or null for none; setting it replaces the text
    public bool IsValid { get; }             // false while the text isn't a time, or is outside Min..Max
    public TimeOnly Min { get; } public TimeOnly Max { get; }   // default: 00:00..23:59
    public int Step { get; }                 // minutes for ↑/↓ and the wheel
    public string Text { get; }
    public Rect Area { get; private set; }
    public bool Handle(KeyEvent key);        // digits and ':' edit; ↑/↓ ±Step; PgUp/PgDn ±1 hour;
                                             // Enter on valid text writes it as HH:mm (and is used); other characters refused
    public bool Insert(ReadOnlySpan<char> text);   // paste: refused whole unless every character is a digit or ':'
    public bool HandleMouse(MouseEvent ev);  // caret placement, drag selects, wheel steps
    public void Commit();                    // on blur: valid text is written as HH:mm, invalid text goes back to Value
}

public readonly ref struct TimeInput : IStatefulWidget<TimeInputState>
{
    public bool Focused { get; init; }
    public Style Style, FocusedStyle, InvalidStyle, SelectionStyle, PlaceholderStyle { get; init; }
    public ReadOnlySpan<char> Placeholder { get; init; }   // e.g. "hh:mm"
}
```

### What the typed text means
Shown and committed as `HH:mm` (24-hour, always two digits each). While typing, the text is read like this, and
`Value` follows it on every keystroke:

| Typed | Rule | Time |
|---|---|---|
| `19:00`, `7:05`, `07:5` | With a `:`, the hours are before it and the minutes after it (1–2 digits each) | 19:00, 07:05, 07:05 |
| `7`, `19` | 1–2 digits are the hours | 07:00, 19:00 |
| `930`, `700` | 3 digits are `H` + `mm` | 09:30, 07:00 |
| `0700`, `1900` | 4 digits are `HH` + `mm` | 07:00, 19:00 |
| `00000405` | More than 4 digits: only the last 4 count, as `HH` + `mm` | 04:05 |
| `2400`, `0760`, `1:2:3`, `:` | Hours over 23, minutes over 59, more than one `:`, no digits | invalid |
| (empty) | No time | `Value` null, valid |

So `0700` + Enter (or `Commit` on blur) shows `07:00`, and `00000405` shows `04:05`. Text that doesn't make a time
shows `InvalidStyle` and stays editable; `Value` keeps the last good time, and `Commit` puts it back.

- **A `TextInputState` underneath** (selection, undo, paste), like `NumberInputState` and `DateInputState`. Keys
  are filtered before editing. The text is parsed by hand from the span: count the digits, find the `:`, and build
  the time from integers. Nothing is allocated per keystroke or frame. At most 16 characters.
- **Rewriting to `HH:mm` is one undo step**, done by Enter and `Commit` only, never while typing. Changing the
  text under the caret mid-typing would fight the user (`1` would become `01:00` before they type `9`).
- **↑/↓ step from `Value`** (or from `Min`, or 00:00, when there's none) and clamp to `Min..Max`, with no wrap
  past midnight. A silent jump from 23:45 to 00:00 would change the day the time belongs to. Stepping doesn't snap
  to `Step`: from 09:10, ↑ with a 15-minute step gives 09:25.
- **`Min` and `Max` bound a single day**: `Min` ≤ `Max`. A range that crosses midnight (22:00–06:00) is rejected
  by the constructor, because it needs a date to make sense.
- Pairs with `DateInput`: the app joins them with `date.ToDateTime(time)`. There's no combined date-and-time
  widget.

## Showcase
`Item` gains an optional **due time** next to the due date. The edit dialog gets a `TimeInput` beside the
`DateInput`, in the `FocusRing`, with placeholder `hh:mm`. A time without a date is cleared on save and a toast
says so. The table's due column shows `2026-12-14 17:00` when there's a time. An item counts as overdue once
its date and time have passed: `ShowcaseApp` takes the current time as well as today, and tests and screenshots
use a fixed `DemoNow`. The details panel shows "due in 3 h" on the same day.

## Files
`Widgets/TimeInput.cs` (new), Showcase `Item.cs`/`EditDialog.cs`/`ShowcaseApp.cs`/`Program.cs`,
`PublicAPI.Unshipped.txt`, `docs/widgets.md`, README, CHANGELOG.

## Tests
- Every row of the table above, plus: leading and trailing `:`, a 16-character limit, letters refused,
  paste of `07:00` accepted, paste of `7am` refused whole.
- Enter and `Commit` write valid text as `HH:mm` in one undo step. Invalid text goes back to `Value` on
  `Commit`. Empty text is a valid null.
- ↑/↓, PgUp/PgDn and the wheel step from `Value`, from `Min` without one, and clamp at `Min`/`Max` without
  wrapping. `Min > Max` throws.
- Styles: invalid, focused, placeholder, selection.
- Showcase: type `1700` into the edit dialog, save, and the table shows `17:00`. A time without a date is
  cleared with a toast. Overdue is judged by `DemoNow`. The snapshots are updated.
- `AllocationTests`: a frame with a time input, and typing into it, allocate 0 B.

## Non-goals
- **Time zones: we won't implement them, in this plan or later.** `TimeOnly` and `DateOnly` are wall-clock
  values. The library never reads a clock or a zone, and any conversion is the app's job.
- 12-hour display with AM/PM, seconds, and patterns other than `HH:mm`.
- A popup list of times. ↑/↓ cover stepping.
- Snapping typed times to `Step`, and ranges that cross midnight.
- A combined date-and-time widget. Put a `DateInput` and a `TimeInput` side by side.
