using System.Globalization;

namespace ProjectLadder.Core;

/// <summary>时间工具：数据库统一存 UTC ISO-8601 字符串；界面按任务原始时区解释日期。</summary>
public static class TimeUtil
{
    public static TimeZoneInfo ResolveZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Utc;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.Utc;
        }
        catch (InvalidTimeZoneException)
        {
            return TimeZoneInfo.Utc;
        }
    }

    public static bool IsKnownTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return true;
        }

        try
        {
            _ = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
            return true;
        }
        catch (TimeZoneNotFoundException)
        {
            return false;
        }
        catch (InvalidTimeZoneException)
        {
            return false;
        }
    }

    public static DateTimeOffset InZone(DateTimeOffset value, string? timeZoneId)
        => TimeZoneInfo.ConvertTime(value, ResolveZone(timeZoneId));

    public static DateOnly LocalDate(DateTimeOffset value, string? timeZoneId)
        => DateOnly.FromDateTime(InZone(value, timeZoneId).DateTime);

    /// <summary>按任务所在时区的日历日期加减天数（用于重复任务生成下一次）；夏令时缺口顺延 1 小时。</summary>
    public static DateTimeOffset AddCalendarDays(DateTimeOffset value, string? timeZoneId, int days)
    {
        var zone = ResolveZone(timeZoneId);
        var local = TimeZoneInfo.ConvertTime(value, zone).DateTime;
        var target = DateTime.SpecifyKind(local.AddDays(days), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(target))
        {
            target = target.AddHours(1);
        }

        return new DateTimeOffset(target, zone.GetUtcOffset(target));
    }

    /// <summary>把本地日期 + 小时/分钟组合成带偏移的时间（用于 CLI 解析与重复任务）。</summary>
    public static DateTimeOffset FromLocalDate(DateOnly date, TimeSpan timeOfDay, string? timeZoneId)
    {
        var zone = ResolveZone(timeZoneId);
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).Add(timeOfDay), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    public static string? ToDb(DateTimeOffset? value)
        => value?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public static string ToDbRequired(DateTimeOffset value)
        => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    public static DateTimeOffset? FromDb(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    }

    public static string ToDb(DateOnly value) => value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static DateOnly FromDbDate(string value)
        => DateOnly.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
}
