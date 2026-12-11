using System.Text;
using Tuinet.Widgets;

namespace Tuinet.Samples.Showcase;

public enum DialogResult
{
    Open,
    Saved,
    Closed,
}

/// <summary>
/// Edits one <see cref="Item"/>: two text boxes, a multi-line description, a dropdown for the kind and a radio group for
/// the priority (a long list and a short one), a slider for the progress, a number input for the estimate, a date input
/// with a calendar popup for the due date and a time input for the due time, two checkboxes, Save / Close.
/// Ctrl+C / Ctrl+X copy or cut the selection in a text field.
/// </summary>
public sealed class EditDialog
{
    public const int Name = 0;
    public const int Owner = 1;
    public const int Description = 2;
    public const int Kind = 3;
    public const int Priority = 4;
    public const int Progress = 5;
    public const int Estimate = 6;
    public const int Due = 7;
    public const int Time = 8;
    public const int Enabled = 9;
    public const int Notify = 10;
    public const int Save = 11;
    public const int Close = 12;
    private const int FocusCount = 13;

    private readonly Item _item;
    private readonly Rect[] _targets = new Rect[FocusCount];   // where each control was last drawn, for clicks
    private FocusRing _focus = new(FocusCount);
    private TextInputState _name;
    private TextInputState _owner;
    private TextAreaState _description;
    private string? _copy;
    private DropdownState _kind;
    private RadioState _priority;
    private SliderState _progress;
    private NumberInputState _estimate;
    private DateInputState _due;
    private TimeInputState _dueTime;
    private readonly DateOnly _today;
    private bool _enabled;
    private bool _notify;
    private string _status = "";
    private bool _nameMissing;

    public EditDialog(Item item, DateOnly today)
    {
        _item = item;
        _today = today;
        _due = new DateInputState(item.Due);
        _dueTime = new TimeInputState(item.DueTime);
        _name = new TextInputState(item.Name);
        _owner = new TextInputState(item.Owner);
        _description = new TextAreaState(item.Description);
        _kind = new DropdownState(item.Kind);
        _priority = new RadioState(item.Priority);
        _progress = new SliderState(item.Progress, 0, 100, step: 5);
        _estimate = new NumberInputState(item.Estimate, min: 0, max: Item.MaxEstimate);
        _enabled = item.Enabled;
        _notify = item.Notify;
    }

    public int Focus => _focus.Current;

    /// <summary>The item being edited.</summary>
    public Item Item => _item;

    /// <summary>The due date's field and its calendar popup.</summary>
    public DateInputState DueDate => _due;

    /// <summary>The due time's field.</summary>
    public TimeInputState DueTime => _dueTime;

    /// <summary>The last save dropped a due time that had no date to go with.</summary>
    public bool DroppedTime { get; private set; }

    /// <summary>Text is selected in the focused field, so Ctrl+C copies it instead of quitting.</summary>
    public bool HasSelection => FocusedText()?.HasSelection == true;

    /// <summary>Text to put on the clipboard after Ctrl+C or Ctrl+X, taken once.</summary>
    public string? TakeCopy()
    {
        string? text = _copy;
        _copy = null;
        return text;
    }

    public DialogResult Handle(Event ev)
    {
        bool estimating = _focus.Is(Estimate);
        bool dating = _focus.Is(Due);
        bool timing = _focus.Is(Time);
        DialogResult result = HandleEvent(ev);
        if (estimating && !_focus.Is(Estimate))
        {
            _estimate.Commit();   // leaving the field: back to the last valid number
        }

        if (dating && !_focus.Is(Due))
        {
            _due.Commit();        // and to the last valid date
        }

        if (timing && !_focus.Is(Time))
        {
            _dueTime.Commit();    // a valid time written as HH:mm, or the last valid one back
        }

        return result;
    }

    private DialogResult HandleEvent(Event ev)
    {
        if (ev.Kind == EventKind.Paste && _focus.Is(Estimate))
        {
            _estimate.Insert(ev.Paste);   // all digits, or nothing
            return DialogResult.Open;
        }

        if (ev.Kind == EventKind.Paste && _focus.Is(Due))
        {
            _due.Insert(ev.Paste);        // a date's characters, or nothing
            return DialogResult.Open;
        }

        if (ev.Kind == EventKind.Paste && _focus.Is(Time))
        {
            _dueTime.Insert(ev.Paste);    // digits and ':', or nothing
            return DialogResult.Open;
        }

        if (ev.Kind == EventKind.Paste && FocusedText() is { } pasteTarget)
        {
            pasteTarget.Insert(ev.Paste);   // the description keeps line breaks; one-line boxes drop them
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
        if (key.IsCtrl('s'))
        {
            return TrySave();
        }

        // An open dropdown or calendar owns the keyboard until it closes (Tab closes the calendar and moves on).
        if (_focus.Is(Kind) && _kind.IsOpen)
        {
            _kind.Handle(key, Item.Kinds.Length);
            return DialogResult.Open;
        }

        if (_focus.Is(Due) && _due.IsOpen)
        {
            if (!_due.Handle(key))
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
            CloseDropdowns();
            return DialogResult.Open;
        }

        if ((key.IsCtrl('c') || key.IsCtrl('x')) && FocusedText() is { HasSelection: true } selected)
        {
            _copy = selected.Selection.ToString();
            if (key.IsCtrl('x'))
            {
                selected.DeleteSelection();
            }

            return DialogResult.Open;
        }

        // The description takes Enter (a line break) and ↑/↓; Tab leaves it.
        if (_focus.Is(Description))
        {
            _description.Handle(key);
            return DialogResult.Open;
        }

        if (FocusedText() is TextInputState text)
        {
            if (key.Is(KeyCode.Enter) || key.Is(KeyCode.Down))
            {
                Move(1);
            }
            else if (key.Is(KeyCode.Up))
            {
                Move(-1);
            }
            else
            {
                text.Handle(key);
                if (_focus.Is(Name) && !text.IsEmpty)
                {
                    _nameMissing = false;
                }
            }

            return DialogResult.Open;
        }

        // ↑/↓ step the estimate; Enter moves on.
        if (_focus.Is(Estimate))
        {
            if (key.Is(KeyCode.Enter))
            {
                Move(1);
            }
            else
            {
                _estimate.Handle(key);
            }

            return DialogResult.Open;
        }

        // Typing edits the date, Enter or Alt+↓ opens the calendar; ↑/↓ (and Enter on text that isn't a date) move on.
        if (_focus.Is(Due))
        {
            bool used = _due.Handle(key);
            if (!used && key.Is(KeyCode.Up))
            {
                Move(-1);
            }
            else if (!used && (key.Is(KeyCode.Down) || key.Is(KeyCode.Enter)))
            {
                Move(1);
            }

            return DialogResult.Open;
        }

        // Digits and ':' edit the time, ↑/↓ step it by 15 minutes and PageUp/PageDown by an hour; Enter moves on.
        if (_focus.Is(Time))
        {
            if (key.Is(KeyCode.Enter))
            {
                Move(1);
            }
            else
            {
                _dueTime.Handle(key);
            }

            return DialogResult.Open;
        }

        // ←/→ move the progress by 5 %, PageUp/PageDown by 10, and ↑/↓ move focus.
        if (_focus.Is(Progress) && _progress.Handle(key))
        {
            return DialogResult.Open;
        }

        // ←/→ pick a priority; past either end they move focus on, like ↑/↓.
        if (_focus.Is(Priority) && _priority.Handle(key, Item.Priorities.Length))
        {
            return DialogResult.Open;
        }

        bool activate = key.Is(KeyCode.Enter) || key.IsChar(' ');
        switch (Focus)
        {
            case Kind:
                _kind.Handle(key, Item.Kinds.Length);
                break;
            case Enabled when activate:
                _enabled = !_enabled;
                break;
            case Notify when activate:
                _notify = !_notify;
                break;
            case Save when activate:
                return TrySave();
            case Close when activate:
                return DialogResult.Closed;
            default:
                if (key.Is(KeyCode.Up) || key.Is(KeyCode.Left))
                {
                    Move(-1);
                }
                else if (key.Is(KeyCode.Down) || key.Is(KeyCode.Right))
                {
                    Move(1);
                }

                break;
        }

        return DialogResult.Open;
    }

    /// <summary>Clicking a control focuses and uses it: caret placement, open/pick, toggle, Save, Close.</summary>
    private DialogResult HandleMouse(MouseEvent mouse)
    {
        // An open dropdown sees the mouse first: a click on an item commits it, a click elsewhere cancels.
        if (_kind.IsOpen && _kind.HandleMouse(mouse, Item.Kinds.Length))
        {
            return DialogResult.Open;
        }

        // So does the calendar: a click on a day picks it, a click elsewhere closes it and goes on.
        if (_due.IsOpen && _due.HandleMouse(mouse))
        {
            return DialogResult.Open;
        }

        // Drags select in the field the press landed in, or move the slider; the wheel scrolls the description and
        // steps the slider, the estimate, the date and the time under it.
        if (mouse.Kind is MouseKind.Drag or MouseKind.Up || mouse.IsWheel)
        {
            if (_progress.HandleMouse(mouse) || _estimate.HandleMouse(mouse) || _due.HandleMouse(mouse) || _dueTime.HandleMouse(mouse))
            {
                return DialogResult.Open;
            }

            switch (FocusedText())
            {
                case TextInputState input:
                    input.HandleMouse(mouse);
                    break;
                case TextAreaState area:
                    area.HandleMouse(mouse, wheelRows: 1);
                    break;
            }

            return DialogResult.Open;
        }

        if (!_focus.HandleMouse(mouse, _targets))   // a click on a control focuses it
        {
            return DialogResult.Open;
        }

        CloseDropdowns();
        switch (Focus)
        {
            case Name or Owner:
                ((TextInputState)FocusedText()!).HandleMouse(mouse);
                break;
            case Description:
                _description.HandleMouse(mouse);
                break;
            case Kind:
                _kind.Open();
                break;
            case Priority:
                PriorityGroup().HandleMouse(mouse, ref _priority);
                break;
            case Progress:
                _progress.HandleMouse(mouse);   // sets it there, and a drag follows
                break;
            case Estimate:
                _estimate.HandleMouse(mouse);
                break;
            case Due:
                _due.HandleMouse(mouse);   // ▾ opens the calendar, the text places the caret
                break;
            case Time:
                _dueTime.HandleMouse(mouse);
                break;
            case Enabled:
                _enabled = !_enabled;
                break;
            case Notify:
                _notify = !_notify;
                break;
            case Save:
                return TrySave();
            case Close:
                return DialogResult.Closed;
        }

        return DialogResult.Open;
    }

    public void Render(CellBuffer buffer)
    {
        Span<char> title = stackalloc char[24];
        int titleLength = new SpanText(title).Append(" EDIT ITEM · ").Append(_item.Number, "D2").Append(' ').Text.Length;
        var popup = new Popup
        {
            Block = new Block
            {
                BorderType = BorderType.Rounded,
                BorderStyle = Theme.Accent(Theme.Amber),
                Title = title[..titleLength],
                TitleStyle = Theme.Heading(Theme.Amber),
                Footer = " tab next · ctrl+s save · esc close ",
                FooterAlignment = Alignment.Right,
                Style = Theme.Dialog,
            },
            Shadow = true,
            ShadowStyle = Theme.Shadow,
            Padding = 1,
        };
        Rect dialog = buffer.Area.Centered(popup.Outer(64, 18));
        buffer.Render(popup, dialog);
        Rect inner = popup.Inner(dialog);

        Span<Rect> rows = stackalloc Rect[8];
        Layout.Vertical(inner,
        [
            Constraint.Length(3), Constraint.Length(5), Constraint.Length(3), Constraint.Length(3),
            Constraint.Length(1), Constraint.Length(1), Constraint.Length(1), Constraint.Length(1),
        ], rows);

        Span<Rect> names = stackalloc Rect[2];
        Layout.Horizontal(rows[0], [Constraint.Fill(), Constraint.Length(20)], names, spacing: 2);
        _targets[Name] = names[0];
        _targets[Owner] = names[1];
        _targets[Description] = rows[1];
        RenderText(buffer, names[0], " name ", ref _name, Name, _nameMissing ? "required" : null);
        RenderText(buffer, names[1], " owner ", ref _owner, Owner, null);
        RenderDescription(buffer, rows[1]);

        Span<Rect> pickers = stackalloc Rect[2];
        Layout.Horizontal(rows[2], [Constraint.Fill(), Constraint.Length(39)], pickers, spacing: 2);   // priority: 35 columns of options
        _targets[Kind] = pickers[0];
        _targets[Priority] = pickers[1];
        Rect kindBox = RenderPickerBox(buffer, pickers[0], " kind ", Kind);
        Rect priorityBox = RenderPickerBox(buffer, pickers[1], " priority ", Priority);
        Dropdown<Options> kind = Picker(Item.Kinds);
        kind.Render(kindBox, buffer, ref _kind);
        buffer.Render(PriorityGroup(), priorityBox, ref _priority);

        Span<Rect> amounts = stackalloc Rect[4];
        Layout.Horizontal(rows[3], [Constraint.Fill(), Constraint.Length(11), Constraint.Length(16), Constraint.Length(10)], amounts, spacing: 2);
        _targets[Progress] = amounts[0];
        _targets[Estimate] = amounts[1];
        _targets[Due] = amounts[2];
        _targets[Time] = amounts[3];
        RenderProgress(buffer, amounts[0]);
        RenderEstimate(buffer, amounts[1]);
        DateInput due = DueInput();
        Block dueBox = Outline(" due ", Due, _due.IsValid ? default : " yyyy-mm-dd ");
        buffer.Render(dueBox, amounts[2]);
        due.Render(dueBox.Inner(amounts[2]).Inset(1, 0), buffer, ref _due);
        RenderDueTime(buffer, amounts[3]);

        Span<Rect> checks = stackalloc Rect[2];
        Layout.Horizontal(rows[5], [Constraint.Fill(), Constraint.Fill()], checks, spacing: 2);
        _targets[Enabled] = checks[0];
        _targets[Notify] = checks[1];
        RenderCheckbox(buffer, checks[0], "enabled", _enabled, Enabled);
        RenderCheckbox(buffer, checks[1], "notify on finish", _notify, Notify);

        int x = rows[7].X;
        _targets[Save] = new Rect(x, rows[7].Y, 8, 1);
        _targets[Close] = new Rect(x + 10, rows[7].Y, 9, 1);
        Style idle = new(Theme.Text, Theme.Raised);
        buffer.Render(new Button("Save") { Style = idle, FocusedStyle = new Style(Theme.Bg, Theme.Green, Attr.Bold), Focused = _focus.Is(Save) }, _targets[Save]);
        buffer.Render(new Button("Close") { Style = idle, FocusedStyle = new Style(Theme.Bg, Theme.Coral, Attr.Bold), Focused = _focus.Is(Close) }, _targets[Close]);
        if (_status.Length > 0)
        {
            buffer.SetString(x + 21, rows[7].Y, _status, Theme.Accent(Theme.Coral), rows[7].Right - x - 21, Overflow.Ellipsis);
        }

        // The popups last, so they sit on top of everything else in the dialog.
        kind.RenderPopup(new Rect(pickers[0].X, pickers[0].Bottom - 1, pickers[0].Width, 1), buffer, ref _kind);
        due.RenderPopup(new Rect(amounts[2].X, amounts[2].Bottom - 1, amounts[2].Width, 1), buffer, ref _due);
    }

    private EditableText? FocusedText() => Focus switch
    {
        Name => _name,
        Owner => _owner,
        Description => _description,
        _ => null,
    };

    private void Move(int delta)
    {
        CloseDropdowns();
        _focus.Move(delta);
    }

    private void CloseDropdowns()
    {
        _kind.Close();
        _due.Close();
    }

    private DialogResult TrySave()
    {
        string name = _name.Text.Trim();
        if (name.Length == 0)
        {
            _nameMissing = true;
            _status = "name is required";
            _focus.Current = Name;
            return DialogResult.Open;
        }

        if (!_estimate.IsValid)
        {
            _status = "estimate: 0 to 999 hours";
            _focus.Current = Estimate;
            return DialogResult.Open;
        }

        if (!_due.IsValid)
        {
            _status = "due: a date like 2026-12-04, or empty";
            _focus.Current = Due;
            return DialogResult.Open;
        }

        if (!_dueTime.IsValid)
        {
            _status = "time: like 17:00 or 1700, or empty";
            _focus.Current = Time;
            return DialogResult.Open;
        }

        _item.Name = name;
        _item.Owner = _owner.Text.Trim();
        _item.Description = _description.Text.Trim();
        _item.Kind = _kind.Selected;
        _item.Priority = _priority.Selected;
        _item.Progress = _progress.Value;
        _item.Estimate = _estimate.Value;
        _item.Due = _due.Value;
        DroppedTime = _due.Value is null && _dueTime.Value is not null;   // a time needs a day to be on
        _item.DueTime = _due.Value is null ? null : _dueTime.Value;
        _item.Enabled = _enabled;
        _item.Notify = _notify;
        return DialogResult.Saved;
    }

    private Block Outline(ReadOnlySpan<char> label, int field, ReadOnlySpan<char> error)
    {
        bool focused = _focus.Is(field);
        Color border = !error.IsEmpty ? Theme.Coral : focused ? Theme.Blue : Theme.Faint;
        return new Block
        {
            BorderType = BorderType.Rounded,
            BorderStyle = Theme.Accent(border),
            Title = label,
            TitleStyle = focused ? Theme.Heading(Theme.Blue) : Theme.Dim,
            Footer = error,
            FooterAlignment = Alignment.Right,
        };
    }

    private void RenderText(CellBuffer buffer, Rect box, ReadOnlySpan<char> label, ref TextInputState state, int field, string? error)
    {
        Block outline = Outline(label, field, error);
        buffer.Render(outline, box);
        buffer.Render(new TextInput
        {
            Focused = _focus.Is(field),
            Style = Theme.Body,
            SelectionStyle = new Style(Theme.Bg, Theme.Blue),
            Placeholder = "…",
            PlaceholderStyle = Theme.Faded,
        }, outline.Inner(box).Inset(1, 0), ref state);
    }

    private void RenderDescription(CellBuffer buffer, Rect box)
    {
        Block outline = Outline(" description ", Description, default);
        buffer.Render(outline, box);
        buffer.Render(new TextArea
        {
            Focused = _focus.Is(Description),
            Style = Theme.Body,
            SelectionStyle = new Style(Theme.Bg, Theme.Blue),
            Placeholder = "…",
            PlaceholderStyle = Theme.Faded,
        }, outline.Inner(box).Inset(1, 0), ref _description);
    }

    private void RenderProgress(CellBuffer buffer, Rect box)
    {
        Rect inner = RenderPickerBox(buffer, box, " progress ", Progress);
        buffer.Render(new Slider
        {
            Focused = _focus.Is(Progress),
            FillStyle = Theme.Accent(Theme.Green),
            TrackStyle = Theme.Faded,
            ThumbStyle = Theme.Strong,
            FocusedStyle = Theme.Heading(Theme.Blue),
            ShowValue = true,
            Suffix = "%",
            ValueStyle = Theme.Body,
        }, inner, ref _progress);
    }

    private void RenderEstimate(CellBuffer buffer, Rect box)
    {
        Block outline = Outline(" hours ", Estimate, _estimate.IsValid ? default : " 0–999 ");
        buffer.Render(outline, box);
        buffer.Render(new NumberInput
        {
            Focused = _focus.Is(Estimate),
            Style = Theme.Body,
            InvalidStyle = Theme.Accent(Theme.Coral),
            SelectionStyle = new Style(Theme.Bg, Theme.Blue),
        }, outline.Inner(box).Inset(1, 0), ref _estimate);
    }

    private void RenderDueTime(CellBuffer buffer, Rect box)
    {
        Block outline = Outline(" time ", Time, _dueTime.IsValid ? default : " hh:mm ");
        buffer.Render(outline, box);
        buffer.Render(new TimeInput
        {
            Focused = _focus.Is(Time),
            Style = Theme.Body,
            InvalidStyle = Theme.Accent(Theme.Coral),
            SelectionStyle = new Style(Theme.Bg, Theme.Blue),
            Placeholder = "hh:mm",
            PlaceholderStyle = Theme.Faded,
        }, outline.Inner(box).Inset(1, 0), ref _dueTime);
    }

    private Rect RenderPickerBox(CellBuffer buffer, Rect box, ReadOnlySpan<char> label, int field)
    {
        Block outline = Outline(label, field, default);
        buffer.Render(outline, box);
        return outline.Inner(box).Inset(1, 0);
    }

    private void RenderCheckbox(CellBuffer buffer, Rect area, ReadOnlySpan<char> label, bool value, int field) =>
        // ▐█▌ is a filled square: 2 cells wide, 1 row tall (cells are twice as tall as wide).
        // Checked fills it green; unchecked leaves a dim slot.
        buffer.Render(new Checkbox(label, value)
        {
            Focused = _focus.Is(field),
            Style = value ? Theme.Body : Theme.Dim,
            FocusedStyle = Theme.Heading(Theme.Blue),
            CheckedSymbol = "▐█▌",
            UncheckedSymbol = "▐█▌",
            CheckedStyle = new Style(Theme.Green, default, Attr.None),
            UncheckedStyle = new Style(Theme.Faint, default, Attr.None),
        }, area);

    /// <summary>The due date: typed, or picked from a calendar that marks today; render and popup use the same one.</summary>
    private DateInput DueInput() => new()
    {
        Focused = _focus.Is(Due),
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

    /// <summary>Each priority's dot in its color when chosen; the others an empty circle.</summary>
    private RadioGroup PriorityGroup() => new(Item.Priorities)
    {
        Direction = Direction.Horizontal,
        Focused = _focus.Is(Priority),
        Style = Theme.Body,
        FocusedStyle = Theme.Heading(Theme.Blue),
        SelectedSymbol = "●",
        UnselectedSymbol = "○",
        SelectedStyle = Theme.Accent(Theme.PriorityColor(Math.Max(_priority.Selected, 0))),
        UnselectedStyle = Theme.Faded,
    };

    private static Dropdown<Options> Picker(string[] options) => new(new Options(options))
    {
        PopupStyle = new Style(Theme.Text, Theme.Raised),
        PopupBordered = true,
        PopupBorder = BorderType.Rounded,
        PopupBorderStyle = new Style(Theme.Blue, Theme.Raised),
        PopupShadow = true,
        PopupShadowStyle = Theme.Shadow,
        SelectedStyle = new Style(Theme.Bg, Theme.Blue, Attr.Bold),
    };

    /// <summary>Dropdown options, each with its kind's accent dot.</summary>
    private readonly struct Options(string[] names) : IListSource
    {
        public int Count => names.Length;

        public void RenderItem(int index, Rect area, CellBuffer buffer, bool selected)
        {
            int x = buffer.SetString(area.X, area.Y, "● ", Theme.Accent(Theme.KindColor(index)), area.Width);
            buffer.SetString(x, area.Y, names[index], Theme.Body, area.Right - x, Overflow.Ellipsis);
        }
    }
}
