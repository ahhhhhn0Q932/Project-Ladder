using ProjectLadder.Core;
using Xunit;

namespace ProjectLadder.Core.Tests;

public class RepeatRuleTests
{
    private const string Shanghai = "Asia/Shanghai";

    private static DateTimeOffset Utc(string iso) => DateTimeOffset.Parse(iso);

    [Fact]
    public void Daily_NextAfter_StartsAfterAnchor()
    {
        var anchor = Utc("2026-12-19T10:00:00Z");
        var rule = new RepeatRule { Frequency = RepeatFrequency.Daily };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        Assert.Equal(anchor.AddDays(1), next);
    }

    [Fact]
    public void Daily_WithInterval_SkipsDays()
    {
        var anchor = Utc("2026-12-19T10:00:00Z");
        var rule = new RepeatRule { Frequency = RepeatFrequency.Daily, Interval = 3 };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        Assert.Equal(anchor.AddDays(3), next);
    }

    [Fact]
    public void Weekly_MultipleDays_ReturnsNextSelectedWeekday()
    {
        // 2026-12-19 是周六（UTC 10:00 = 上海 18:00）
        var anchor = Utc("2026-12-19T10:00:00Z");
        var rule = new RepeatRule
        {
            Frequency = RepeatFrequency.Weekly,
            DaysOfWeek = new[] { DayOfWeek.Monday, DayOfWeek.Friday },
        };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        // 周六之后先是周一 12-21 18:00（上海）
        Assert.Equal(Utc("2026-12-21T10:00:00Z"), next);
        var next2 = rule.NextAfter(anchor, next!.Value, Shanghai);
        Assert.Equal(Utc("2026-12-25T10:00:00Z"), next2);
    }

    [Fact]
    public void Weekly_AnchorOnSelectedDay_DoesNotReturnAnchorWhenAfterEqualsAnchor()
    {
        // 2026-12-21 周一 18:00 上海
        var anchor = Utc("2026-12-21T10:00:00Z");
        var rule = new RepeatRule
        {
            Frequency = RepeatFrequency.Weekly,
            DaysOfWeek = new[] { DayOfWeek.Monday, DayOfWeek.Friday },
        };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        Assert.Equal(Utc("2026-12-25T10:00:00Z"), next);
    }

    [Fact]
    public void Monthly_Day31_ClampsToEndOfShortMonth()
    {
        var anchor = Utc("2026-01-31T02:00:00Z");
        var rule = new RepeatRule { Frequency = RepeatFrequency.Monthly, DayOfMonth = 31 };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        Assert.Equal(Utc("2026-02-28T02:00:00Z"), next);
        var next2 = rule.NextAfter(anchor, next!.Value, Shanghai);
        Assert.Equal(Utc("2026-03-31T02:00:00Z"), next2);
    }

    [Fact]
    public void Yearly_LeapDay_ClampsToFeb28()
    {
        var anchor = Utc("2024-02-29T02:00:00Z");
        var rule = new RepeatRule { Frequency = RepeatFrequency.Yearly, Month = 2, DayOfMonth = 29 };
        var next = rule.NextAfter(anchor, anchor, Shanghai);
        Assert.Equal(Utc("2025-02-28T02:00:00Z"), next);
        var nextLeap = rule.NextAfter(anchor, Utc("2027-02-28T02:00:00Z"), Shanghai);
        Assert.Equal(Utc("2028-02-29T02:00:00Z"), nextLeap);
    }

    [Fact]
    public void Daily_AcrossDst_KeepsLocalWallClockTime()
    {
        // 纽约 2026-03-08 02:00 进入夏令时。
        var anchor = Utc("2026-03-07T13:00:00Z"); // 纽约 08:00 EST
        var rule = new RepeatRule { Frequency = RepeatFrequency.Daily };
        var next = rule.NextAfter(anchor, anchor, "America/New_York");
        // 次日仍是本地 08:00（此时为 EDT，UTC 12:00），不是 UTC 13:00
        Assert.Equal(Utc("2026-03-08T12:00:00Z"), next);
    }

    [Fact]
    public void Daily_LandingInDstGap_ShiftsForwardOneHour()
    {
        // 纽约 2026-03-08 02:30 不存在。
        var anchor = Utc("2026-03-07T07:30:00Z"); // 本地 02:30 EST
        var rule = new RepeatRule { Frequency = RepeatFrequency.Daily };
        var next = rule.NextAfter(anchor, anchor, "America/New_York");
        // 缺口顺延为 03:30 EDT = UTC 07:30
        Assert.Equal(Utc("2026-03-08T07:30:00Z"), next);
    }

    [Fact]
    public void None_ReturnsNull()
    {
        var rule = new RepeatRule { Frequency = RepeatFrequency.None };
        Assert.Null(rule.NextAfter(DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, Shanghai));
    }

    [Fact]
    public void Validate_CatchesBadRules()
    {
        Assert.NotEmpty(new RepeatRule { Frequency = RepeatFrequency.Weekly }.Validate());
        Assert.NotEmpty(new RepeatRule { Frequency = RepeatFrequency.Monthly, DayOfMonth = 32 }.Validate());
        Assert.NotEmpty(new RepeatRule { Frequency = RepeatFrequency.Daily, Interval = 0 }.Validate());
        Assert.Empty(new RepeatRule { Frequency = RepeatFrequency.Weekly, DaysOfWeek = new[] { DayOfWeek.Monday } }.Validate());
    }

    [Theory]
    [InlineData("daily", RepeatFrequency.Daily, 1)]
    [InlineData("daily:@3", RepeatFrequency.Daily, 3)]
    [InlineData("weekly:MO,WE", RepeatFrequency.Weekly, 1)]
    [InlineData("monthly:15", RepeatFrequency.Monthly, 1)]
    [InlineData("yearly:04-15", RepeatFrequency.Yearly, 1)]
    public void TryParse_AcceptsValidText(string text, RepeatFrequency expected, int interval)
    {
        Assert.True(RepeatRule.TryParse(text, out var rule, out var error), error);
        Assert.Equal(expected, rule!.Frequency);
        Assert.Equal(interval, rule.Interval);
    }

    [Theory]
    [InlineData("hourly")]
    [InlineData("weekly:XX")]
    [InlineData("monthly:0")]
    [InlineData("yearly:13-01")]
    [InlineData("daily:@0")]
    public void TryParse_RejectsInvalidText(string text)
    {
        Assert.False(RepeatRule.TryParse(text, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Json_Roundtrips()
    {
        var rule = new RepeatRule
        {
            Frequency = RepeatFrequency.Weekly,
            Interval = 2,
            DaysOfWeek = new[] { DayOfWeek.Tuesday, DayOfWeek.Thursday },
        };
        var back = RepeatRule.FromJson(rule.ToJson());
        Assert.NotNull(back);
        Assert.Equal(rule.Frequency, back!.Frequency);
        Assert.Equal(rule.Interval, back.Interval);
        Assert.Equal(rule.DaysOfWeek, back.DaysOfWeek);
    }
}
