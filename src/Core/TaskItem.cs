namespace ProjectLadder.Core;

/// <summary>任务。对应计划报告 §3 的 Task 表；时间字段一律为 UTC 时刻，另存原始时区。</summary>
public sealed class TaskItem
{
    [System.Text.Json.Serialization.JsonRequired]
    public string Id { get; set; } = Ids.NewId();
    public TaskType Type { get; set; } = TaskType.Todo;
    public string Title { get; set; } = string.Empty;
    public string? GroupId { get; set; }
    public Importance Importance { get; set; } = Importance.IV;
    public TaskStatus Status { get; set; } = TaskStatus.Open;

    /// <summary>收集箱标记：Inbox 表示尚未整理；不进入普通列表/四象限。</summary>
    public InboxState InboxState { get; set; } = InboxState.Normal;
    public DateTimeOffset? StartAt { get; set; }
    public DateTimeOffset? DueAt { get; set; }
    public bool IsAllDay { get; set; }
    public DateTimeOffset? RemindAt { get; set; }
    public int? DurationMinutes { get; set; }

    /// <summary>原始时区（IANA，如 Asia/Shanghai）。全天任务与重复规则的“日期”都按该时区解释。</summary>
    public string TimeZoneId { get; set; } = "UTC";

    public RepeatRule? RepeatRule { get; set; }
    public string? RepeatSeriesId { get; set; }
    public string? PredecessorId { get; set; }
    public string Notes { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? DeletedAt { get; set; }
    public long Version { get; set; } = 1;

    /// <summary>非待办/已删除状态下不参与“未完成”视图。</summary>
    public bool IsActiveOpen => Status == TaskStatus.Open;

    public Quadrant Quadrant => Importance.ToQuadrant();

    /// <summary>当天对应的本地日期（按任务原始时区）。</summary>
    public DateOnly? LocalDueDate => DueAt is { } d ? TimeUtil.LocalDate(d, TimeZoneId) : null;

    public DateOnly? LocalStartDate => StartAt is { } d ? TimeUtil.LocalDate(d, TimeZoneId) : null;
}
