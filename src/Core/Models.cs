namespace ProjectLadder.Core;

/// <summary>扁平分组的元数据。</summary>
public sealed class Group
{
    [System.Text.Json.Serialization.JsonRequired]
    public string Id { get; set; } = Ids.NewId();
    public string Name { get; set; } = string.Empty;
    public int SortOrder { get; set; }

    /// <summary>颜色仅为辅助展示；界面必须同时显示分组名。</summary>
    public string? Color { get; set; }

    /// <summary>分组图标（emoji 或短字符，可空）；与颜色一起用于在列表中辨识分组。</summary>
    public string? Icon { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long Version { get; set; } = 1;
}

/// <summary>重复任务的单次实例（完成/跳过/覆盖字段）。阶段 2 起使用，表结构先建好。</summary>
public sealed class TaskOccurrence
{
    public string Id { get; set; } = Ids.NewId();
    public string TaskId { get; set; } = string.Empty;
    public DateTimeOffset OccurrenceAt { get; set; }
    public OccurrenceStatus Status { get; set; } = OccurrenceStatus.Pending;

    /// <summary>“仅本次”覆盖字段的 JSON；为空表示与主任务一致。</summary>
    public string? Overrides { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long Version { get; set; } = 1;
}

/// <summary>提醒记录。阶段 1 只负责登记，触发调度由平台适配层（阶段 0/2）负责。</summary>
public sealed class Reminder
{
    public string Id { get; set; } = Ids.NewId();
    public string TaskId { get; set; } = string.Empty;
    public string? OccurrenceId { get; set; }
    public DateTimeOffset TriggerAt { get; set; }
    public ReminderStatus Status { get; set; } = ReminderStatus.Pending;
    public string? NotificationId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public long Version { get; set; } = 1;
}
