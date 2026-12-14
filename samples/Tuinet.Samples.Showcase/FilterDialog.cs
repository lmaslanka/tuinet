using Tuinet.Widgets;

namespace Tuinet.Samples.Showcase;

/// <summary>
/// "Filter by due date…": a <see cref="DateRangeInput"/> of at most <see cref="MaxDays"/> days, how many items it
/// matches, and Apply / Cancel. The range is typed (the start moves on to the end by itself) or picked from a calendar
/// of two months: Alt+↓ or a click on ▾ opens it, then Enter, Enter or click, click. Enter on a valid closed field
/// applies; an empty field applies "no filter". The open calendar gets Enter and Esc first: Esc drops a picked start,
/// then closes the calendar, then cancels the dialog.
/// </summary>
public sealed class FilterDialog
{
    public const int Field = 0;
    public const int Apply = 1;
    public const int Cancel = 2;
    private const int FocusCount = 3;

    /// <summary>The longest range the filter takes: a year, leap day included.</summary>
    public const int MaxDays = 366;

    private readonly Item[] _items;
    private readonly DateOnly _today;
    private readonly Rect[] _targets = new Rect[FocusCount];   // where each control was last drawn, for clicks
    private FocusRing _focus = new(FocusCount);
    private DateRangeInputState _range;

    /// <param name="current">The filter on now, shown in the field; null for an empty field.</param>
    /// <param name="today">Marked in the calendar, and where it opens without a range.</param>
    /// <param name="items">Every item, to count the ones due in the range typed.</param>
    public FilterDialog(DateRange? current, DateOnly today, Item[] items)
    {
        _range = new DateRangeInputState(current, maxDays: MaxDays);
        _today = today;
        _items = items;
    }

    public int Focus => _focus.Current;

    /// <summary>The range's field and its calendar popup. After <see cref="DialogResult.Saved"/>, its value is the filter (null: none).</summary>
    public DateRangeInputState Range => _range;

    public DialogResult Handle(Event ev)
    {
        bool editing = _focus.Is(Field);
        DialogResult result = HandleEvent(ev);
        if (editing && !_focus.Is(Field))
        {
            _range.Commit();   // leaving the field: back to the last valid range
        }

        return result;
    }

    private DialogResult HandleEvent(Event ev)
    {
        if (ev.Kind == EventKind.Paste)
        {
            _focus.Current = Field;
            _range.Insert(ev.Paste);   // a whole range fills both parts, one date the part with the caret
            return DialogResult.Open;
        }

        if (ev.Kind == EventKind.Mouse)
        {
            return HandleMouse(ev.Mouse);
        }

        if (ev.Kind != EventKind.Key)
        {
            return DialogResult.Open;
        }

        KeyEvent key = ev.Key;

        // The open calendar owns the keyboard: Enter picks, Esc drops the start or closes it, Tab closes it and moves on.
        if (_range.IsOpen)
        {
            if (!_range.Handle(key))
            {
                _focus.Handle(key);
            }

            return DialogResult.Open;
        }

        if (key.Is(KeyCode.Escape))
        {
            return DialogResult.Closed;
        }

        if (_focus.Handle(key))   // Tab, Shift+Tab
        {
            return DialogResult.Open;
        }

        bool activate = key.Is(KeyCode.Enter) || key.IsChar(' ');
        switch (Focus)
        {
            // Enter applies a valid range (the widget would open the calendar: here Alt+↓ does); the rest edits it.
            case Field when key.Is(KeyCode.Enter):
                return TryApply();
            case Field:
                if (!_range.Handle(key) && key.Is(KeyCode.Down))
                {
                    _focus.Move(1);
                }

                break;
            case Apply when activate:
                return TryApply();
            case Cancel when activate:
                return DialogResult.Closed;
            default:
                if (key.Is(KeyCode.Left) || key.Is(KeyCode.Up))
                {
                    _focus.Move(-1);
                }
                else if (key.Is(KeyCode.Right) || key.Is(KeyCode.Down))
                {
                    _focus.Move(1);
                }

                break;
        }

        return DialogResult.Open;
    }

    private DialogResult HandleMouse(MouseEvent mouse)
    {
        // The calendar sees the mouse first: days pick, ‹ › page, a click elsewhere closes it and goes on.
        if (_range.IsOpen && _range.HandleMouse(mouse))
        {
            return DialogResult.Open;
        }

        // A drag selects in the part the press landed in; the wheel moves that end of the range by a day.
        if (mouse.Kind is MouseKind.Drag or MouseKind.Up || mouse.IsWheel)
        {
            _range.HandleMouse(mouse);
            return DialogResult.Open;
        }

        if (!_focus.HandleMouse(mouse, _targets))   // a click outside the controls does nothing: the range would be lost
        {
            return DialogResult.Open;
        }

        switch (Focus)
        {
            case Field:
                _range.HandleMouse(mouse);   // ▾ opens the calendar, a part places the caret
                break;
            case Apply:
                return TryApply();
            case Cancel:
                return DialogResult.Closed;
        }

        return DialogResult.Open;
    }

    private DialogResult TryApply()
    {
        if (!_range.IsValid)
        {
            _focus.Current = Field;   // the field already says what's wrong
            return DialogResult.Open;
        }

        return DialogResult.Saved;
    }

    public void Render(CellBuffer buffer)
    {
        var popup = new Popup
        {
            Block = new Block
            {
                BorderType = BorderType.Rounded,
                BorderStyle = Theme.Accent(Theme.Blue),
                Title = " FILTER BY DUE DATE ",
                TitleStyle = Theme.Heading(Theme.Blue),
                Footer = " alt+↓ calendar · enter apply · esc cancel ",
                FooterAlignment = Alignment.Right,
                Style = Theme.Dialog,
            },
            Shadow = true,
            ShadowStyle = Theme.Shadow,
            Padding = 1,
        };
        Rect dialog = buffer.Area.Centered(popup.Outer(48, 5));
        buffer.Render(popup, dialog);
        Rect inner = popup.Inner(dialog);

        Span<Rect> rows = stackalloc Rect[3];
        Layout.Vertical(inner, [Constraint.Length(3), Constraint.Length(1), Constraint.Length(1)], rows);

        // The field in its box, and beside it what the range matches.
        Span<Rect> columns = stackalloc Rect[2];
        Layout.Horizontal(rows[0], [Constraint.Length(29), Constraint.Fill()], columns, spacing: 2);
        Rect box = columns[0];
        _targets[Field] = box;
        bool focused = _focus.Is(Field);
        var outline = new Block
        {
            BorderType = BorderType.Rounded,
            BorderStyle = Theme.Accent(!_range.IsValid ? Theme.Coral : focused ? Theme.Blue : Theme.Faint),
            Title = " due between ",
            TitleStyle = focused ? Theme.Heading(Theme.Blue) : Theme.Dim,
        };
        buffer.Render(outline, box);
        DateRangeInput input = RangeInput();
        input.Render(outline.Inner(box).Inset(1, 0), buffer, ref _range);
        RenderMatches(buffer, new Rect(columns[1].X, columns[1].Y + 1, columns[1].Width, 1));

        int x = rows[2].X;
        _targets[Apply] = new Rect(x, rows[2].Y, 9, 1);
        _targets[Cancel] = new Rect(x + 11, rows[2].Y, 10, 1);
        Style idle = new(Theme.Text, Theme.Raised);
        buffer.Render(new Button("Apply") { Style = idle, FocusedStyle = new Style(Theme.Bg, Theme.Green, Attr.Bold), Focused = _focus.Is(Apply) }, _targets[Apply]);
        buffer.Render(new Button("Cancel") { Style = idle, FocusedStyle = new Style(Theme.Bg, Theme.Coral, Attr.Bold), Focused = _focus.Is(Cancel) }, _targets[Cancel]);

        // Last, so the calendar sits on top of the buttons.
        input.RenderPopup(new Rect(box.X, box.Bottom - 1, box.Width, 1), buffer, ref _range);
    }

    /// <summary>"7 items due", "nothing due", "no filter" for an empty field, or "not a valid range" (red).</summary>
    private void RenderMatches(CellBuffer buffer, Rect row)
    {
        if (!_range.IsValid)
        {
            buffer.SetString(row.X, row.Y, "not a valid range", Theme.Accent(Theme.Coral), row.Width, Overflow.Ellipsis);
            return;
        }

        if (_range.Value is not DateRange range)
        {
            buffer.SetString(row.X, row.Y, "no filter", Theme.Dim, row.Width, Overflow.Ellipsis);
            return;
        }

        int count = 0;
        foreach (Item item in _items)
        {
            count += item.Due is DateOnly due && range.Contains(due) ? 1 : 0;
        }

        Span<char> text = stackalloc char[24];
        var line = count == 0 ? new SpanText(text).Append("nothing due")
            : new SpanText(text).Append(count).Append(count == 1 ? " item due" : " items due");
        buffer.SetString(row.X, row.Y, line.Text, count == 0 ? Theme.Dim : Theme.Body, row.Width, Overflow.Ellipsis);
    }

    /// <summary>
    /// The range: typed, or picked from two months that mark today and shade the range; render and popup use the same
    /// one. Themed like the edit dialog's due date.
    /// </summary>
    private DateRangeInput RangeInput() => new()
    {
        Focused = _focus.Is(Field),
        Style = Theme.Body,
        InvalidStyle = Theme.Accent(Theme.Coral),
        SelectionStyle = new Style(Theme.Bg, Theme.Blue),
        Placeholder = "yyyy-mm-dd",
        PlaceholderStyle = Theme.Faded,
        ButtonStyle = Theme.Accent(Theme.Blue),
        Calendar = new Calendar
        {
            Today = _today,
            Style = new Style(Theme.Text, Theme.Raised),
            HeaderStyle = Theme.Heading(Theme.Blue),
            WeekdayStyle = Theme.Dim,
            SelectedStyle = new Style(Theme.Bg, Theme.Blue, Attr.Bold),
            RangeStyle = new Style(Theme.Text, Theme.Tint),
            TodayStyle = Theme.Heading(Theme.Amber),
            OutsideStyle = Theme.Faded,
        },
        Popup = new Popup
        {
            Block = new Block { BorderType = BorderType.Rounded, BorderStyle = new Style(Theme.Blue, Theme.Raised), Style = new Style(Theme.Text, Theme.Raised) },
            Shadow = true,
            ShadowStyle = Theme.Shadow,
        },
    };
}
