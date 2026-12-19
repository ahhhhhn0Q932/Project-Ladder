using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectLadder.Core;

/// <summary>结构化重复规则：每日/每周（可多选星期）/每月/每年，支持间隔。</summary>
public sealed record RepeatRule
{
    public RepeatFrequency Frequency { get; init; } = RepeatFrequency.None;

    /// <summary>间隔，≥ 1。例如每 2 天 = Daily + 2。</summary>
    public int Interval { get; init; } = 1;

    /// <summary>每周重复时的星期集合；其他频率必须为空。</summary>
    public IReadOnlyList<DayOfWeek>? DaysOfWeek { get; init; }

    /// <summary>每月/每年重复时的几号（1–31）；为空时取锚定日期的日。</summary>
    public int? DayOfMonth { get; init; }

    /// <summary>每年重复时的月份（1–12）；为空时取锚定日期的月。</summary>
    public int? Month { get; init; }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    public static RepeatRule? FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        return JsonSerializer.Deserialize<RepeatRule>(json, JsonOptions);
    }

    /// <summary>校验规则自身是否合法；返回错误信息列表（空列表表示通过）。</summary>
    public IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Frequency == RepeatFrequency.None)
        {
            errors.Add("重复频率不能为空（不重复的任务请不要设置重复规则）。");
            return errors;
        }

        if (Interval < 1)
        {
            errors.Add("重复间隔必须大于等于 1。");
        }

        switch (Frequency)
        {
            case RepeatFrequency.Daily:
                if (DaysOfWeek is { Count: > 0 })
                {
                    errors.Add("每日重复不能指定星期。");
                }

                break;
            case RepeatFrequency.Weekly:
                if (DaysOfWeek is null || DaysOfWeek.Count == 0)
                {
                    errors.Add("每周重复至少要选择一天星期。");
                }
                else if (DaysOfWeek.Distinct().Count() != DaysOfWeek.Count)
                {
                    errors.Add("每周重复的星期不能重复选择。");
                }

                break;
            case RepeatFrequency.Monthly:
                if (DayOfMonth is < 1 or > 31)
                {
                    errors.Add("每月重复的日期必须在 1–31 之间。");
                }

                if (Month is not null)
                {
                    errors.Add("每月重复不能指定月份。");
                }

                break;
            case RepeatFrequency.Yearly:
                if (DayOfMonth is < 1 or > 31)
                {
                    errors.Add("每年重复的日期必须在 1–31 之间。");
                }

                if (Month is < 1 or > 12)
                {
                    errors.Add("每年重复的月份必须在 1–12 之间。");
                }

                break;
        }

        return errors;
    }

    /// <summary>下一次出现时间：严格晚于 <paramref name="after"/>，以锚定时间在任务时区中的日期为起点。</summary>
    /// <param name="anchor">任务锚定的 UTC 时刻（到期时间或开始时间）。</param>
    /// <param name="after">找“之后”的时刻。</param>
    /// <param name="timeZoneId">任务原始时区。</param>
    /// <returns>下一次出现；规则为不重复或找不到时返回 null。</returns>
    public DateTimeOffset? NextAfter(DateTimeOffset anchor, DateTimeOffset after, string? timeZoneId)
    {
        if (Frequency == RepeatFrequency.None || Interval < 1)
        {
            return null;
        }

        var interval = Math.Max(1, Interval);
        var zone = TimeUtil.ResolveZone(timeZoneId);
        var anchorLocal = TimeZoneInfo.ConvertTime(anchor, zone);
        var anchorDate = DateOnly.FromDateTime(anchorLocal.DateTime);
        var timeOfDay = anchorLocal.TimeOfDay;
        const int guard = 20000;

        switch (Frequency)
        {
            case RepeatFrequency.Daily:
                for (var n = 0; n < guard; n++)
                {
                    var date = anchorDate.AddDays(n * interval);
                    var candidate = TimeUtil.FromLocalDate(date, timeOfDay, timeZoneId);
                    if (candidate > after)
                    {
                        return candidate;
                    }
                }

                return null;

            case RepeatFrequency.Weekly:
            {
                if (DaysOfWeek is null || DaysOfWeek.Count == 0)
                {
                    return null;
                }

                var days = DaysOfWeek.Distinct().OrderBy(OrdinalOf).ToArray();
                var anchorMonday = StartOfWeekMonday(anchorDate);
                for (var n = 0; n < guard; n++)
                {
                    var monday = anchorMonday.AddDays(n * interval * 7);
                    foreach (var dow in days)
                    {
                        var date = monday.AddDays(OrdinalOf(dow));
                        if (date < anchorDate)
                        {
                            continue;
                        }

                        var candidate = TimeUtil.FromLocalDate(date, timeOfDay, timeZoneId);
                        if (candidate > after)
                        {
                            return candidate;
                        }
                    }
                }

                return null;
            }

            case RepeatFrequency.Monthly:
            {
                var anchorMonthIndex = anchorDate.Year * 12 + (anchorDate.Month - 1);
                for (var n = 0; n < guard; n++)
                {
                    var monthIndex = anchorMonthIndex + n * interval;
                    var year = monthIndex / 12;
                    var month = monthIndex % 12 + 1;
                    var day = Math.Min(DayOfMonth ?? anchorDate.Day, DateTime.DaysInMonth(year, month));
                    var date = new DateOnly(year, month, day);
                    if (date < anchorDate)
                    {
                        continue;
                    }

                    var candidate = TimeUtil.FromLocalDate(date, timeOfDay, timeZoneId);
                    if (candidate > after)
                    {
                        return candidate;
                    }
                }

                return null;
            }

            case RepeatFrequency.Yearly:
            {
                var month = Month ?? anchorDate.Month;
                var day = DayOfMonth ?? anchorDate.Day;
                for (var n = 0; n < guard; n++)
                {
                    var year = anchorDate.Year + n * interval;
                    var actualDay = Math.Min(day, DateTime.DaysInMonth(year, month));
                    var date = new DateOnly(year, month, actualDay);
                    if (date < anchorDate)
                    {
                        continue;
                    }

                    var candidate = TimeUtil.FromLocalDate(date, timeOfDay, timeZoneId);
                    if (candidate > after)
                    {
                        return candidate;
                    }
                }

                return null;
            }
        }

        return null;
    }

    /// <summary>Mon=0 … Sun=6。</summary>
    private static int OrdinalOf(DayOfWeek day) => ((int)day + 6) % 7;

    private static DateOnly StartOfWeekMonday(DateOnly date) => date.AddDays(-OrdinalOf(date.DayOfWeek));

    /// <summary>供 CLI 解析：daily / weekly:MO,WE / monthly:15 / yearly:04-15，可加 @N 间隔。</summary>
    public static bool TryParse(string text, out RepeatRule? rule, out string? error)
    {
        rule = null;
        error = null;
        var parts = text.Trim().Split(':', 2);
        var freqText = parts[0].Trim().ToLowerInvariant();
        int interval = 1;
        var spec = parts.Length > 1 ? parts[1].Trim() : string.Empty;
        if (spec.StartsWith('@'))
        {
            if (!int.TryParse(spec[1..], out interval) || interval < 1)
            {
                error = "重复间隔写法应为 @数字，例如 weekly:MO,WE@2。";
                return false;
            }

            spec = string.Empty;
        }

        switch (freqText)
        {
            case "daily":
                rule = new RepeatRule { Frequency = RepeatFrequency.Daily, Interval = interval };
                return true;
            case "weekly":
            {
                var map = new Dictionary<string, DayOfWeek>(StringComparer.OrdinalIgnoreCase)
                {
                    ["MO"] = DayOfWeek.Monday, ["TU"] = DayOfWeek.Tuesday, ["WE"] = DayOfWeek.Wednesday,
                    ["TH"] = DayOfWeek.Thursday, ["FR"] = DayOfWeek.Friday, ["SA"] = DayOfWeek.Saturday,
                    ["SU"] = DayOfWeek.Sunday, ["日"] = DayOfWeek.Sunday,
                };
                var days = new List<DayOfWeek>();
                foreach (var raw in spec.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!map.TryGetValue(raw, out var day))
                    {
                        error = $"无法识别的星期：{raw}（可用 MO,TU,WE,TH,FR,SA,SU，例 weekly:MO,WE）。";
                        return false;
                    }

                    days.Add(day);
                }

                rule = new RepeatRule { Frequency = RepeatFrequency.Weekly, Interval = interval, DaysOfWeek = days };
                return true;
            }
            case "monthly":
                if (!int.TryParse(spec, out var dom) || dom < 1 || dom > 31)
                {
                    error = "每月重复请写日期数字，例如 monthly:15。";
                    return false;
                }

                rule = new RepeatRule { Frequency = RepeatFrequency.Monthly, Interval = interval, DayOfMonth = dom };
                return true;
            case "yearly":
            {
                var mParts = spec.Split('-', StringSplitOptions.TrimEntries);
                if (mParts.Length != 2 || !int.TryParse(mParts[0], out var month) || month < 1 || month > 12
                    || !int.TryParse(mParts[1], out var day) || day < 1 || day > 31)
                {
                    error = "每年重复请写 月-日，例如 yearly:04-15。";
                    return false;
                }

                rule = new RepeatRule { Frequency = RepeatFrequency.Yearly, Interval = interval, Month = month, DayOfMonth = day };
                return true;
            }
            default:
                error = "重复频率只支持 daily / weekly / monthly / yearly。";
                return false;
        }
    }
}
