namespace Tuinet.Widgets;

public enum ToastKind : byte
{
    Info,
    Success,
    Warning,
    Error,
}

/// <summary>A corner of an area, e.g. where a <see cref="ToastStack"/> is drawn.</summary>
public enum Corner : byte
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>One message in <see cref="Toasts"/>: <paramref name="DueMs"/> is when it expires (<see cref="long.MaxValue"/> for never).</summary>
public readonly record struct Toast(string Message, ToastKind Kind, long DueMs);

/// <summary>
/// App-owned queue of short messages that expire ("saved", "copied", "upload failed"), drawn with a
/// <see cref="ToastStack"/>. Fixed capacity: create it once, and showing a message never allocates (it keeps a reference
/// to your string). Expiry works like an <see cref="Alarm"/>, with no timer or thread: call <see cref="Update"/> in
/// <see cref="IApp.Handle"/> and fold <see cref="DueMs"/> into <see cref="IApp.NextDueMs"/>, so
/// <see cref="Terminal.Run"/> wakes exactly when a toast should go. Not thread-safe: show background results by
/// <see cref="Terminal.Post"/>ing them and calling <see cref="Show"/> from Handle.
/// <code>
/// toasts.Update(nowMs);                                    // first thing in Handle
/// if (ev.Kind == EventKind.Mouse &amp;&amp; toasts.HandleMouse(ev.Mouse)) return true;   // a click dismisses one
/// toasts.Show("saved", ToastKind.Success, nowMs);
/// public long NextDueMs(long nowMs) => toasts.DueMs;
/// frame.Render(new ToastStack(toasts), frame.Area);       // last, over everything
/// </code>
/// </summary>
public sealed class Toasts
{
    /// <summary>How long <see cref="Show"/> keeps a toast by default.</summary>
    public const int DefaultDurationMs = 3000;

    private readonly Entry[] _entries;
    private int _count;

    public Toasts(int capacity = 4)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _entries = new Entry[capacity];
    }

    /// <summary>Toasts showing, oldest first.</summary>
    public int Count => _count;

    public int Capacity => _entries.Length;

    /// <summary>Toast <paramref name="index"/>, oldest first.</summary>
    public Toast this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_count, nameof(index));
            Entry entry = _entries[index];
            return new Toast(entry.Message, entry.Kind, entry.DueMs);
        }
    }

    /// <summary>The earliest expiry, or <see cref="long.MaxValue"/> when nothing will expire (combine with <see cref="Math.Min(long, long)"/>).</summary>
    public long DueMs
    {
        get
        {
            long due = long.MaxValue;
            for (int i = 0; i < _count; i++)
            {
                due = Math.Min(due, _entries[i].DueMs);
            }

            return due;
        }
    }

    /// <summary>
    /// Show <paramref name="message"/> until <paramref name="durationMs"/> after <paramref name="nowMs"/>;
    /// <see cref="Timeout.Infinite"/> keeps it until it is dismissed (e.g. an error the user should read). When the
    /// queue is full, the oldest toast is dropped.
    /// </summary>
    public void Show(string message, ToastKind kind, long nowMs, int durationMs = DefaultDurationMs)
    {
        ArgumentNullException.ThrowIfNull(message);
        if (_count == _entries.Length)
        {
            Dismiss(0);
        }

        long due = durationMs < 0 ? long.MaxValue : nowMs + durationMs;
        _entries[_count++] = new Entry { Message = message, Kind = kind, DueMs = due };
    }

    /// <summary>Drop the toasts that have expired by <paramref name="nowMs"/>. Returns whether any were dropped.</summary>
    public bool Update(long nowMs)
    {
        int kept = 0;
        for (int i = 0; i < _count; i++)
        {
            if (_entries[i].DueMs > nowMs)
            {
                _entries[kept++] = _entries[i];
            }
        }

        bool dropped = kept < _count;
        _entries.AsSpan(kept, _count - kept).Clear();   // let the strings go
        _count = kept;
        return dropped;
    }

    /// <summary>Remove toast <paramref name="index"/> (oldest first).</summary>
    public void Dismiss(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_count, nameof(index));
        _entries.AsSpan(index + 1, _count - index - 1).CopyTo(_entries.AsSpan(index));
        _entries[--_count] = default;
    }

    public void Clear()
    {
        _entries.AsSpan(0, _count).Clear();
        _count = 0;
    }

    /// <summary>
    /// A click on a toast, where the last <see cref="ToastStack"/> drew it, dismisses it. Returns whether the event was
    /// used, so the click doesn't reach whatever is underneath.
    /// </summary>
    public bool HandleMouse(MouseEvent ev)
    {
        if (!ev.IsClick)
        {
            return false;
        }

        for (int i = _count - 1; i >= 0; i--)
        {
            if (_entries[i].Area.Contains(ev.X, ev.Y))
            {
                Dismiss(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>The toast <paramref name="index"/>'s box as last drawn (empty when it wasn't), for hit-testing.</summary>
    public Rect AreaOf(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_count, nameof(index));
        return _entries[index].Area;
    }

    internal ref Entry EntryAt(int index) => ref _entries[index];

    internal struct Entry
    {
        public string Message;
        public ToastKind Kind;
        public long DueMs;
        public Rect Area;   // the box drawn last frame, without its shadow
    }
}

/// <summary>
/// Draws <see cref="Toasts"/> stacked in a corner of the area, the newest nearest the corner: a bordered box per toast,
/// with an icon in the kind's style and the message wrapped to at most <see cref="MaxLines"/> rows (cut with an
/// ellipsis). A stack taller than the area leaves out the oldest. Render it last, after any dialogs; it records where
/// each toast went, for <see cref="Toasts.HandleMouse"/>.
/// </summary>
public readonly ref struct ToastStack : IWidget
{
    /// <summary>Rows a message wraps to, at most.</summary>
    public const int MaxLines = 3;

    private readonly Toasts _toasts;

    public ToastStack(Toasts toasts) => _toasts = toasts;

    public Corner Corner { get; init; } = Corner.BottomRight;

    /// <summary>Widest box, borders included (the shadow is extra). Short messages get a narrower one.</summary>
    public int MaxWidth { get; init; } = 40;

    /// <summary>The box's fill and the message.</summary>
    public Style Style { get; init; }

    /// <summary>The border and icon of each kind, layered over <see cref="Style"/>.</summary>
    public Style InfoStyle { get; init; }

    public Style SuccessStyle { get; init; }
    public Style WarningStyle { get; init; }
    public Style ErrorStyle { get; init; }

    public bool Shadow { get; init; } = true;

    /// <summary>Layered over the cells under the shadow.</summary>
    public Style ShadowStyle { get; init; } = new(Color.Default, Color.Black, Attr.Dim);

    public void Render(Rect area, CellBuffer buffer)
    {
        area = area.Intersect(buffer.Area);
        for (int i = 0; i < _toasts.Count; i++)
        {
            _toasts.EntryAt(i).Area = default;
        }

        int shadowWidth = Shadow ? 2 : 0;
        int shadowHeight = Shadow ? 1 : 0;
        int maxText = Math.Min(MaxWidth, area.Width - shadowWidth) - Chrome;
        if (maxText < 1)
        {
            return;
        }

        bool bottom = Corner is Corner.BottomLeft or Corner.BottomRight;
        bool right = Corner is Corner.TopRight or Corner.BottomRight;
        int used = 0;   // rows taken from the corner's edge
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            ref Toasts.Entry entry = ref _toasts.EntryAt(i);
            int lines = Measure(entry.Message, maxText, out int textWidth);
            int width = textWidth + Chrome;
            int height = lines + 2;
            if (used + height + shadowHeight > area.Height)
            {
                break;   // older toasts don't fit either: newer ones are nearer the corner
            }

            int x = right ? area.Right - width - shadowWidth : area.X;
            int y = bottom ? area.Bottom - used - height - shadowHeight : area.Y + used;
            used += height + shadowHeight;

            Style accent = Style.Patch(KindStyle(entry.Kind));
            var popup = new Popup
            {
                Block = new Block { BorderType = BorderType.Rounded, BorderStyle = accent, Style = Style },
                Shadow = Shadow,
                ShadowStyle = ShadowStyle,
            };
            var box = new Rect(x, y, width + shadowWidth, height + shadowHeight);
            buffer.Render(popup, box);
            entry.Area = popup.Frame(box);
            buffer.SetString(x + 2, y + 1, Icon(entry.Kind), accent, 1);
            RenderMessage(buffer, entry.Message, new Rect(x + Chrome - 2, y + 1, textWidth, lines));
        }
    }

    /// <summary>Border (2), padding (2), the icon and its gap (2).</summary>
    private const int Chrome = 6;

    private Style KindStyle(ToastKind kind) => kind switch
    {
        ToastKind.Success => SuccessStyle,
        ToastKind.Warning => WarningStyle,
        ToastKind.Error => ErrorStyle,
        _ => InfoStyle,
    };

    private static ReadOnlySpan<char> Icon(ToastKind kind) => kind switch
    {
        ToastKind.Success => "✓",
        ToastKind.Warning => "!",
        ToastKind.Error => "✗",
        _ => "i",
    };

    /// <summary>Rows the message takes at <paramref name="maxWidth"/> (at most <see cref="MaxLines"/>), and the widest of them.</summary>
    private static int Measure(ReadOnlySpan<char> message, int maxWidth, out int width)
    {
        width = 1;
        int lines = 0;
        var enumerator = new Paragraph.LineEnumerator(message, maxWidth, TextWrap.Word);
        while (lines < MaxLines && enumerator.MoveNext())
        {
            width = Math.Max(width, TextWidth.Of(enumerator.Current));
            lines++;
        }

        if (enumerator.MoveNext())
        {
            width = maxWidth;   // cut: the last row ends in an ellipsis at the full width
        }

        return Math.Max(1, lines);
    }

    private void RenderMessage(CellBuffer buffer, ReadOnlySpan<char> message, Rect area)
    {
        var lines = new Paragraph.LineEnumerator(message, area.Width, TextWrap.Word);
        for (int row = 0; row < area.Height && lines.MoveNext(); row++)
        {
            ReadOnlySpan<char> line = lines.Current;
            int y = area.Y + row;
            if (row == area.Height - 1 && HasMore(lines))
            {
                int end = buffer.SetString(area.X, y, line, Style, area.Width - 1);
                buffer.SetString(end, y, "…", Style, 1);
            }
            else
            {
                buffer.SetString(area.X, y, line, Style, area.Width);
            }
        }
    }

    /// <summary>Whether another visual line follows (on a copy: the caller's enumerator doesn't move).</summary>
    private static bool HasMore(Paragraph.LineEnumerator lines) => lines.MoveNext();
}
