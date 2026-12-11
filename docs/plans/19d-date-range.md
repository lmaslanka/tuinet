# 19d · Date range input

**Type:** missing · **Effort:** M–L · **Priority:** 2 · **Depends on:** 19c (`Calendar`, `DateInputState`) · **Used by:** —

## Problem
Reports, filters and bookings ask for a range ("from 1 Dec to 31 Dec"). Today the app has to place two
`DateInput`s, check that the start isn't after the end, and the calendar can't show the range it's picking.

## Design
```csharp
public readonly record struct DateRange(DateOnly Start, DateOnly End)   // Start <= End, both days included
{
    public int Days { get; }                 // End − Start + 1
    public bool Contains(DateOnly day);
}

public struct CalendarState                  // 19c, extended
{
    public int Months { get; set; }          // 1 (default) or 2 months side by side; moving the cursor past the
                                             // last one shown scrolls by a month
}

public readonly ref struct Calendar          // 19c, extended
{
    public DateRange? Range { get; init; }   // days in it drawn in RangeStyle, its ends in SelectedStyle
    public Style RangeStyle { get; init; }
    public static Size SizeFor(int months);  // 20 × 8 for one, 42 × 8 for two (two columns between them)
}

public sealed class DateRangeInputState
{
    public DateRangeInputState(DateRange? value, string pattern = "yyyy-MM-dd",
                               DateOnly minDate = default, DateOnly maxDate = default, int maxDays = 0);
    public DateRange? Value { get; set; }    // the last valid range, or null for none; setting it replaces the text
    public bool IsValid { get; }             // both parts empty, or both dates valid, Start <= End, within the limits
    public DateRangePart Part { get; }       // Start or End: the part the caret is in
    public bool IsOpen { get; }
    public bool IsPicking { get; }           // open, start picked, end not yet
    public CalendarState Calendar { get; }
    public Rect Area, Button, Popup { get; private set; }
    public bool Handle(KeyEvent key);
    public bool Insert(ReadOnlySpan<char> text);   // paste "2026-12-01 – 2026-12-31" or one date into the part
    public bool HandleMouse(MouseEvent ev);
    public void Open(); public void Close();
    public void Commit();
}

public readonly ref struct DateRangeInput : IStatefulWidget<DateRangeInputState>
{
    public bool Focused { get; init; }
    public Style Style, FocusedStyle, InvalidStyle, SelectionStyle, ButtonStyle, PlaceholderStyle { get; init; }
    public ReadOnlySpan<char> Separator { get; init; } = " – ";   // drawn, never typed
    public Calendar Calendar { get; init; }  // the popup's options, Range and RangeStyle included
    public Popup Popup { get; init; }
    public void RenderPopup(Rect anchor, CellBuffer buffer, ref DateRangeInputState state);
}
```

### The field
`[2026-12-01 – 2026-12-31 ▾]`: one field with two parts, each a `TextInputState` that takes what `Pattern` can
contain, as in `DateInputState`. The separator is drawn between them and can't be edited.
- The caret moves between the parts. → at the end of the start part goes to the end part, and ← or Backspace at
  the start of the end part goes back. Typing a space in the start part jumps to the end part. The start part
  also moves on by itself once it holds a full valid date: its length reaches the pattern's longest formatted
  length, which is worked out once per pattern.
- Each part is checked on its own. A bad part shows `InvalidStyle` on that part only. A start after the end, a
  date outside `MinDate..MaxDate`, or more than `MaxDays` days marks both parts invalid. `Value` keeps the last
  good range, and `Commit` puts it back.
- Both parts empty is a valid "no range" (`Value` null). One part empty is invalid: open-ended ranges are a
  non-goal.
- Tab is left for the app, as in every other field. The parts aren't focus stops.

### The popup
Alt+↓, Enter on a valid range, or a click on ▾ opens a calendar of two months side by side. It falls back to one
month when the screen is too narrow. Placement and drawing work as in `DateInput` (`Rect.PlaceNear`, `Popup`).
- **Keys:** the arrows and paging work as in `CalendarState`. The first Enter picks the start (`IsPicking`).
  Moving the cursor then previews the range from the start to the cursor in `RangeStyle`. The second Enter picks
  the end and closes. An end before the start swaps the two, and a range longer than `MaxDays` is refused.
  Picking writes both parts as one undo step. Esc while picking drops the start, and a second Esc closes. Tab
  closes and is left for the app.
- **Mouse:** click the start, then click the end. A drag from one day to another picks the range in one go. A
  click outside closes and goes on, as in `DateInput`.
- **Opens on** the current range's start, or on `Today` without one. The current range is shown until a new
  start is picked.

- **`Calendar.Range` works without `DateRangeInput`**, e.g. a sidebar that shows a report's period. The calendar
  stays stateless about ranges: the input passes `Range` each frame (the preview while picking, otherwise
  `Value`).
- **Allocation-free frames:** the separator and day numbers are drawn from spans. Both parts are parsed with
  `DateOnly.TryParseExact(ReadOnlySpan<char>, …)`. `DateRange` is a value type.

## Showcase
A **due date filter**. "Filter by due date…" in the menu and the palette opens a small dialog with a
`DateRangeInput` (limited to `MaxDays = 366`). Applying it shows only the items due in the range. The status bar
shows `due 2026-12-01 – 2026-12-31 · Esc clears`, and "Clear due filter" is in the menu and the palette. While
a filter is on, the details panel's calendar shades the filter's range with `Calendar.Range`.

## Files
`Widgets/DateRange.cs`, `Widgets/DateRangeInput.cs` (new), `Widgets/Calendar.cs` (`Months`, `Range`,
`RangeStyle`, `SizeFor`), Showcase `ShowcaseApp.cs`/`CommandPalette.cs` and a filter dialog,
`PublicAPI.Unshipped.txt`, `docs/widgets.md`, README, CHANGELOG.

## Tests
- `DateRange`: `Days`, `Contains` at both ends, and a start after the end throws.
- `Calendar`: `Range` styling inside one month, across the month edge, and with the range's ends outside the
  month on screen. Two months side by side: the cursor scrolls past the right month and back past the left.
  `SizeFor`.
- Field: typing moves on to the end part, → ← and Backspace cross the separator, a space jumps, per-part
  invalid styling, start > end, `MinDate`/`MaxDate`, `MaxDays`, both parts empty is null, one empty is invalid,
  `Commit`, and undo of a pick is one step.
- Paste: a whole range into the start part fills both parts, and one date fills the active part.
- Popup: Enter, Enter picks; the end before the start swaps; Esc while picking drops the start; Tab closes.
  Click, click picks, and a drag picks. One month when narrow. Placed above the field when there's no room below.
- Showcase: filter by keys and by mouse, the status bar text, clearing the filter, and the shaded calendar. A
  snapshot shows the open range popup.
- `AllocationTests`: a frame with an open range popup while picking allocates 0 B.

## Non-goals
- **Time zones: we won't implement them** (see 19e). Ranges are of `DateOnly`, wall-clock days.
- Open-ended ranges ("from 1 Dec", no end) and preset buttons ("This week", "Last 30 days"). The app can set
  `Value` from its own buttons.
- Ranges with times of day. Use a `DateRangeInput` and two `TimeInput`s.
- More than two months in the popup, and ranges of whole weeks or months.
