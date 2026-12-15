using Tuinet.Widgets;

namespace Tuinet.Tests;

public class DateRangeTests
{
    [Fact]
    public void Days_count_both_ends()
    {
        Assert.Equal(31, new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)).Days);
        Assert.Equal(1, new DateRange(new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 4)).Days);
        Assert.Equal(366, new DateRange(new DateOnly(2028, 1, 1), new DateOnly(2028, 12, 31)).Days);   // a leap year
        Assert.Equal(1, default(DateRange).Days);                                                     // 1 Jan 0001, alone
    }

    [Fact]
    public void Contains_its_ends_and_nothing_past_them()
    {
        var december = new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.True(december.Contains(new DateOnly(2026, 12, 1)));
        Assert.True(december.Contains(new DateOnly(2026, 12, 15)));
        Assert.True(december.Contains(new DateOnly(2026, 12, 31)));
        Assert.False(december.Contains(new DateOnly(2026, 11, 30)));
        Assert.False(december.Contains(new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void A_start_after_the_end_throws()
    {
        Assert.Throws<ArgumentException>(() => new DateRange(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 1)));
    }

    [Fact]
    public void Is_a_value()
    {
        var a = new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31));
        Assert.Equal(new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 31)), a);
        Assert.NotEqual(new DateRange(new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 30)), a);
        (DateOnly start, DateOnly end) = a;
        Assert.Equal(new DateOnly(2026, 12, 1), start);
        Assert.Equal(new DateOnly(2026, 12, 31), end);
    }
}
