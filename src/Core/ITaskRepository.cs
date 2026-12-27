namespace ProjectLadder.Core;

/// <summary>任务查询条件。状态为 null 时不限（回收站查询请显式传 Trashed）。</summary>
public sealed class TaskQuery
{
    public TaskStatus? Status { get; set; } = TaskStatus.Open;
    public string? GroupId { get; set; }

    /// <summary>只看“无分组”任务（与 GroupId 互斥）。</summary>
    public bool UngroupedOnly { get; set; }

    public string? SearchText { get; set; }

    /// <summary>任务原始时区下的本地日期等于该日的任务（按截止时间，其次开始时间）。</summary>
    public DateOnly? LocalDate { get; set; }

    public Quadrant? Quadrant { get; set; }

    /// <summary>是否包含笔记型任务（默认包含）。</summary>
    public bool IncludeNotes { get; set; } = true;

    /// <summary>只列出收集箱中未整理的条目（优先级高于 IncludeInbox）。</summary>
    public bool InboxOnly { get; set; }

    /// <summary>普通列表是否包含收集中条目（默认 false，避免和主页任务混在一起）。</summary>
    public bool IncludeInbox { get; set; }

    /// <summary>默认视图：收集中的条目不算正式任务，默认不计入。</summary>
    public static TaskQuery DefaultOpen() => new() { Status = TaskStatus.Open, IncludeInbox = false };
}

/// <summary>仓储层契约。UI、导入导出、AI 接口只通过它读写；禁止在仓储之外拼 SQL。</summary>
public interface ITaskRepository
{
    IReadOnlyList<TaskItem> ListTasks(TaskQuery? query = null);
    TaskItem? GetTask(string id);
    void InsertTask(TaskItem task);
    void UpdateTask(TaskItem task);
    bool DeleteTaskPermanently(string id);

    IReadOnlyList<Group> ListGroups();
    Group? GetGroup(string id);
    void InsertGroup(Group group);
    void UpdateGroup(Group group);
    bool DeleteGroup(string id);

    IReadOnlyList<TaskOccurrence> ListOccurrences(string taskId);
    void UpsertOccurrence(TaskOccurrence occurrence);

    IReadOnlyList<Reminder> ListReminders(string? taskId = null);
    void InsertReminder(Reminder reminder);
    void UpdateReminder(Reminder reminder);

    /// <summary>当前最大版本号（用于新写入的版本递增；空库返回 0）。</summary>
    long CurrentVersion();

    /// <summary>写一条变更日志；供同步和排查使用。</summary>
    void AppendChange(string entityType, string entityId, string operation, string? fieldChangesJson, long version);
}

/// <summary>时钟抽象，便于测试固定时间。</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
