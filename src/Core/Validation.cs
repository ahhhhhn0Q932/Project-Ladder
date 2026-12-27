namespace ProjectLadder.Core;

/// <summary>领域校验错误基类。</summary>
public class LadderException : Exception
{
    public LadderException(string message) : base(message) { }
}

/// <summary>输入或规则校验不通过；<see cref="Errors"/> 列出全部原因。</summary>
public sealed class ValidationException : LadderException
{
    public ValidationException(IReadOnlyList<string> errors)
        : base(string.Join("；", errors))
    {
        Errors = errors;
    }

    public IReadOnlyList<string> Errors { get; }
}

/// <summary>前置任务未完成时尝试完成后继任务（未强制）抛出。阶段 4 依赖链使用，模型与规则先备好。</summary>
public sealed class PredecessorNotDoneException : LadderException
{
    public PredecessorNotDoneException(string taskId, string predecessorId)
        : base($"任务 {taskId} 的前置任务 {predecessorId} 尚未完成。")
    {
        TaskId = taskId;
        PredecessorId = predecessorId;
    }

    public string TaskId { get; }
    public string PredecessorId { get; }
}

/// <summary>任务字段校验。任何写入路径（UI、导入、AI 接口）都必须先经过这里。</summary>
public static class TaskValidator
{
    public const int TitleMaxLength = 200;
    public const int NotesMaxLength = 100_000;
    public const int GroupNameMaxLength = 50;
    public const int DurationMaxMinutes = 60 * 24 * 365;
    public const int BatchListItemLimit = 1000;

    public static IReadOnlyList<string> Validate(TaskItem task)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(task.Id) || !Ids.IsUuid(task.Id))
        {
            errors.Add("任务 ID 必须是合法的 UUID。");
        }

        if (task.Title is null || string.IsNullOrWhiteSpace(task.Title))
        {
            errors.Add("标题不能为空。");
        }
        else if (task.Title.Length > TitleMaxLength)
        {
            errors.Add($"标题不能超过 {TitleMaxLength} 个字符。");
        }

        if (task.Notes is { Length: > NotesMaxLength })
        {
            errors.Add($"笔记正文不能超过 {NotesMaxLength} 个字符。");
        }

        if (!Enum.IsDefined(task.Type))
        {
            errors.Add("任务类型只能是待办或笔记。");
        }

        if (!Enum.IsDefined(task.Importance))
        {
            errors.Add("重要性必须是 I–IV 之一。");
        }

        if (!Enum.IsDefined(task.Status))
        {
            errors.Add("任务状态不合法。");
        }

        if (!Enum.IsDefined(task.InboxState))
        {
            errors.Add("收集箱状态不合法。");
        }

        if (task.PredecessorId is not null)
        {
            if (!Ids.IsUuid(task.PredecessorId))
            {
                errors.Add("前置任务 ID 必须是合法的 UUID。");
            }
            else if (task.PredecessorId == task.Id)
            {
                errors.Add("任务不能把自己设为前置任务。");
            }
        }

        if (task.DurationMinutes is < 1 or > DurationMaxMinutes)
        {
            errors.Add($"持续时间必须在 1–{DurationMaxMinutes} 分钟之间。");
        }

        if (!TimeUtil.IsKnownTimeZone(task.TimeZoneId))
        {
            errors.Add($"无法识别的时区：{task.TimeZoneId}。");
        }

        if (task.RemindAt is not null)
        {
            if (task.IsAllDay)
            {
                // 全天任务按任务时区判断：提醒落在当天 00:00 视为“用午夜零点当提醒”，应显式设置时间。
                var localRemind = TimeUtil.InZone(task.RemindAt.Value, task.TimeZoneId);
                if (localRemind.TimeOfDay == TimeSpan.Zero)
                {
                    errors.Add("全天任务不应用零点自动触发提醒；请显式设置提醒时间（如 09:00）。");
                }
            }
            else if (task.DueAt is not null && task.RemindAt.Value > task.DueAt.Value && task.RepeatRule is null)
            {
                errors.Add("提醒时间不能晚于截止时间。");
            }
        }

        if (task.RepeatRule is not null)
        {
            if (task.DueAt is null && task.StartAt is null)
            {
                errors.Add("重复任务必须设置截止时间或开始时间作为锚点。");
            }

            errors.AddRange(task.RepeatRule.Validate());
        }

        if (task.RepeatSeriesId is not null && !Ids.IsUuid(task.RepeatSeriesId))
        {
            errors.Add("重复系列 ID 必须是合法的 UUID。");
        }

        return errors;
    }

    public static IReadOnlyList<string> Validate(Group group)
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(group.Id) || !Ids.IsUuid(group.Id))
        {
            errors.Add("分组 ID 必须是合法的 UUID。");
        }

        if (string.IsNullOrWhiteSpace(group.Name))
        {
            errors.Add("分组名不能为空。");
        }
        else if (group.Name.Length > GroupNameMaxLength)
        {
            errors.Add($"分组名不能超过 {GroupNameMaxLength} 个字符。");
        }

        return errors;
    }

    public static void ThrowIfInvalid(TaskItem task)
    {
        var errors = Validate(task);
        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }

    public static void ThrowIfInvalid(Group group)
    {
        var errors = Validate(group);
        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }
    }
}
