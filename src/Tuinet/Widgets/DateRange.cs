namespace Tuinet.Widgets;

/// <summary>
/// The days from <paramref name="Start"/> to <paramref name="End"/>, both included: a report's period, a filter, a
/// booking. A value type, so passing one around (e.g. <see cref="Calendar.Range"/> every frame) costs nothing on the heap.
/// </summary>
/// <param name="Start">The first day.</param>
/// <param name="End">The last day: the same as <paramref name="Start"/> or after it.</param>
/// <exception cref="ArgumentException"><paramref name="Start"/> is after <paramref name="End"/>.</exception>
public readonly record struct DateRange(DateOnly Start, DateOnly End)
{
    /// <summary>The first day.</summary>
    public DateOnly Start { get; } = Start <= End ? Start : throw new ArgumentException("The start is after the end.", nameof(Start));

    /// <summary>The last day.</summary>
    public DateOnly End { get; } = End;

    /// <summary>How many days the range holds, its ends included: 1 for a single day.</summary>
    public int Days => End.DayNumber - Start.DayNumber + 1;

    /// <summary>Whether <paramref name="day"/> is in the range, its ends included.</summary>
    public bool Contains(DateOnly day) => day >= Start && day <= End;
}
