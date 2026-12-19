using System.Globalization;
using ProjectLadder.Core;
using ProjectLadder.Data;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Cli;

/// <summary>新增任务 相关命令（partial Program 的一部分）。</summary>
internal static partial class Program
{
    // ---------- add ----------

    private static int CmdAdd(LadderApp app, Args args, List<string> rest)
    {
        var title = args.Get("title") ?? rest.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ValidationException(new[] { "请提供任务标题，例如：ladder add \"买牛奶\" --due \"2026-12-19 18:00\"。" });
        }

        var task = new TaskItem
        {
            Title = title,
            Type = ParseType(args.Get("type")),
            Importance = ParseImportance(args.Get("imp") ?? args.Get("importance")),
            TimeZoneId = args.Get("tz") ?? TimeZoneInfo.Local.Id,
            Notes = args.Get("notes") ?? string.Empty,
            IsAllDay = args.Has("all-day"),
        };

        var groupRef = args.Get("group");
        if (!string.IsNullOrWhiteSpace(groupRef))
        {
            task.GroupId = ResolveGroupId(app, groupRef);
        }

        var start = ParseOptionalTime(args.Get("start"), task.TimeZoneId);
        var due = ParseOptionalTime(args.Get("due"), task.TimeZoneId);
        var remind = ParseOptionalTime(args.Get("remind"), task.TimeZoneId);
        task.StartAt = start;
        task.DueAt = due;
        task.RemindAt = remind;

        if (args.Get("duration") is { } durText)
        {
            if (!int.TryParse(durText, out var dur) || dur < 1)
            {
                throw new ValidationException(new[] { "持续时间必须是正整数（分钟）。" });
            }

            task.DurationMinutes = dur;
        }

        if (args.Get("repeat") is { } repeatText)
        {
            if (!RepeatRule.TryParse(repeatText, out var rule, out var error))
            {
                throw new ValidationException(new[] { error! });
            }

            task.RepeatRule = rule;
        }

        if (task.IsAllDay)
        {
            // --all-day 需要给 --date 或 --due 的日期部分。
            var dateSource = args.Get("date") ?? args.Get("due");
            if (dateSource is null)
            {
                throw new ValidationException(new[] { "全天任务请同时提供 --date 2026-12-19 或 --due 的日期部分。" });
            }

            var date = ParseDateOnly(dateSource, task.TimeZoneId);
            LadderApp.ApplyAllDay(task, date);
        }

        app.Tasks.Add(task);
        Console.WriteLine($"已新增[{task.Id}] {task.Title}");
        return 0;
    }
}
