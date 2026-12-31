using ProjectLadder.Core;
using ProjectLadder.Core.Platform;

namespace ProjectLadder.Data;

/// <summary>
/// 应用服务：本地任务管理全部用例的唯一入口。阶段 1 的 CLI 与后续 UI/API 共用这一层。
/// 组装规则：UI/平台层创建 <see cref="LadderApp"/> 时注入平台能力实现（提醒调度、通知）；
/// 业务与数据层不直接依赖任何平台 API，插件化时以本类为能力注册表。
/// </summary>
public sealed class LadderApp : IDisposable
{
    public LadderApp(
        string databasePath,
        IClock? clock = null,
        IReminderScheduler? reminderScheduler = null,
        INotifier? notifier = null,
        IFilePicker? files = null)
    {
        Clock = clock ?? new SystemClock();
        Database = new LadderDatabase(databasePath);
        Repository = new SqliteTaskRepository(Database, Clock);
        Tasks = new TaskService(Repository, Clock);
        Inbox = new InboxService(Repository, Tasks);
        Backups = new ImportExportService(Database, Repository, Clock);
        DbBackup = new DbBackupService(Database, Clock);
        Reminders = reminderScheduler ?? new NullReminderScheduler();
        Notifier = notifier ?? new NullNotifier();
        Files = files ?? new NullFilePicker();
        ReminderSync = new ReminderService(Repository, Clock, Reminders, Notifier);
    }

    public string DatabasePath => Database.DatabasePath;
    public IClock Clock { get; }
    public LadderDatabase Database { get; }
    public SqliteTaskRepository Repository { get; }
    public TaskService Tasks { get; }

    /// <summary>收集箱用例（快速收集、未整理列表、转待办/留笔记/丢弃）。</summary>
    public InboxService Inbox { get; }

    /// <summary>JSON 导入导出（预检、合并/覆盖导入）。</summary>
    public ImportExportService Backups { get; }

    /// <summary>SQLite 数据库文件级备份与恢复。</summary>
    public DbBackupService DbBackup { get; }

    /// <summary>平台提醒调度（Android/Windows 各自实现；未注入时为空实现）。</summary>
    public IReminderScheduler Reminders { get; }

    /// <summary>平台通知呈现（未注入时为空实现）。</summary>
    public INotifier Notifier { get; }
    public IFilePicker Files { get; }

    /// <summary>提醒记录、平台闹钟与通知的统一协调入口。</summary>
    public ReminderService ReminderSync { get; }

    public Group AddGroup(string name, string? color = null, string? icon = null)
    {
        var group = new Group { Name = name.Trim(), Color = color, Icon = icon, CreatedAt = Clock.UtcNow, UpdatedAt = Clock.UtcNow };
        var errors = TaskValidator.Validate(group);
        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        group.Version = Repository.CurrentVersion() + 1;
        Repository.InsertGroup(group);
        Repository.AppendChange("group", group.Id, "create", null, group.Version);
        return group;
    }

    /// <summary>更新分组的外观（颜色/图标）与名称，保持版本号递增。</summary>
    public Group UpdateGroupAppearance(string id, string? color, string? icon)
    {
        var group = Repository.GetGroup(id) ?? throw new ValidationException(new[] { $"分组不存在：{id}。" });
        group.Color = color;
        group.Icon = icon;
        group.UpdatedAt = Clock.UtcNow;
        group.Version = Repository.CurrentVersion() + 1;
        Repository.UpdateGroup(group);
        Repository.AppendChange("group", group.Id, "update", null, group.Version);
        return group;
    }

    public Group RenameGroup(string id, string name)
    {
        var group = Repository.GetGroup(id) ?? throw new ValidationException(new[] { $"分组不存在：{id}。" });
        group.Name = name.Trim();
        group.UpdatedAt = Clock.UtcNow;
        var errors = TaskValidator.Validate(group);
        if (errors.Count > 0)
        {
            throw new ValidationException(errors);
        }

        group.Version = Repository.CurrentVersion() + 1;
        Repository.UpdateGroup(group);
        Repository.AppendChange("group", group.Id, "update", null, group.Version);
        return group;
    }

    /// <summary>删除分组；该分组下的任务变为“无分组”，任务本身不删除。</summary>
    public bool DeleteGroup(string id)
    {
        var version = Repository.CurrentVersion() + 1;
        var deleted = Repository.DeleteGroup(id);
        if (deleted)
        {
            Repository.AppendChange("group", id, "delete", null, version);
        }

        return deleted;
    }

    /// <summary>把到期/开始时间对齐为全天任务（按任务时区当天 00:00）。</summary>
    public static void ApplyAllDay(TaskItem task, DateOnly localDate)
    {
        task.IsAllDay = true;
        task.DueAt = TimeUtil.FromLocalDate(localDate, TimeSpan.Zero, task.TimeZoneId);
    }

    public void Dispose() => Database.Dispose();

    /// <summary>构造一个默认测试用内存时钟，便于脚本演示。</summary>
    public static FixedClock At(DateTimeOffset utcNow) => new(utcNow);
}

public sealed class FixedClock : IClock
{
    public FixedClock(DateTimeOffset now) => UtcNow = now;
    public DateTimeOffset UtcNow { get; set; }
}
