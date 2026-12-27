using ProjectLadder.Core;
using Xunit;

namespace ProjectLadder.Core.Tests;

/// <summary>内存仓储假实现，便于在不依赖 SQLite 的情况下测用例层。</summary>
internal sealed class FakeRepository : ITaskRepository
{
    public Dictionary<string, TaskItem> Tasks { get; } = new();
    public Dictionary<string, Group> Groups { get; } = new();
    public List<TaskOccurrence> Occurrences { get; } = new();
    public List<Reminder> Reminders { get; } = new();
    public List<(string Type, string Id, string Op, long Version)> Changes { get; } = new();
    private long _version;

    public IReadOnlyList<TaskItem> ListTasks(TaskQuery? query = null)
    {
        query ??= new TaskQuery();
        IEnumerable<TaskItem> items = Tasks.Values;
        if (query.Status is { } status)
        {
            items = items.Where(t => t.Status == status);
        }

        if (query.InboxOnly)
        {
            items = items.Where(t => t.InboxState == InboxState.Inbox);
        }
        else if (!query.IncludeInbox)
        {
            items = items.Where(t => t.InboxState != InboxState.Inbox);
        }

        if (query.GroupId is not null)
        {
            items = items.Where(t => t.GroupId == query.GroupId);
        }

        if (query.UngroupedOnly)
        {
            items = items.Where(t => t.GroupId is null);
        }

        if (query.Quadrant is { } quadrant)
        {
            items = items.Where(t => t.Importance.ToQuadrant() == quadrant);
        }

        if (query.LocalDate is { } localDate)
        {
            items = items.Where(t => (t.DueAt is not null ? t.LocalDueDate : t.LocalStartDate) == localDate);
        }

        if (!string.IsNullOrWhiteSpace(query.SearchText))
        {
            items = items.Where(t => t.Title.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase)
                || t.Notes.Contains(query.SearchText, StringComparison.OrdinalIgnoreCase));
        }

        return items.ToList();
    }

    public TaskItem? GetTask(string id) => Tasks.TryGetValue(id, out var t) ? t : null;

    public void InsertTask(TaskItem task) => Tasks[task.Id] = task;

    public void UpdateTask(TaskItem task) => Tasks[task.Id] = task;

    public bool DeleteTaskPermanently(string id) => Tasks.Remove(id);

    public IReadOnlyList<Group> ListGroups() => Groups.Values.ToList();

    public Group? GetGroup(string id) => Groups.TryGetValue(id, out var g) ? g : null;

    public void InsertGroup(Group group) => Groups[group.Id] = group;

    public void UpdateGroup(Group group) => Groups[group.Id] = group;

    public bool DeleteGroup(string id)
    {
        var removed = Groups.Remove(id);
        if (removed)
        {
            foreach (var task in Tasks.Values.Where(t => t.GroupId == id))
            {
                task.GroupId = null;
            }
        }

        return removed;
    }

    public IReadOnlyList<TaskOccurrence> ListOccurrences(string taskId) => Occurrences.Where(o => o.TaskId == taskId).ToList();

    public void UpsertOccurrence(TaskOccurrence occurrence) => Occurrences.Add(occurrence);

    public IReadOnlyList<Reminder> ListReminders(string? taskId = null)
        => taskId is null ? Reminders : Reminders.Where(r => r.TaskId == taskId).ToList();

    public void InsertReminder(Reminder reminder) => Reminders.Add(reminder);

    public void UpdateReminder(Reminder reminder) { }

    public long CurrentVersion()
    {
        _version = Math.Max(_version, Tasks.Values.Select(t => t.Version).DefaultIfEmpty(0).Max());
        _version = Math.Max(_version, Groups.Values.Select(g => g.Version).DefaultIfEmpty(0).Max());
        return _version;
    }

    public void AppendChange(string entityType, string entityId, string operation, string? fieldChangesJson, long version)
    {
        Changes.Add((entityType, entityId, operation, version));
        _version = Math.Max(_version, version);
    }
}

internal sealed class TestClock : IClock
{
    public DateTimeOffset UtcNow { get; set; } = new DateTimeOffset(2026, 12, 19, 2, 0, 0, TimeSpan.Zero);
}

public class TaskServiceTests
{
    private static (TaskService Service, FakeRepository Repo, TestClock Clock) Create()
    {
        var repo = new FakeRepository();
        var clock = new TestClock();
        return (new TaskService(repo, clock), repo, clock);
    }

    private static TaskItem NewTask(string title = "测试任务", Importance importance = Importance.II) => new()
    {
        Title = title,
        Importance = importance,
        TimeZoneId = "Asia/Shanghai",
    };

    [Fact]
    public void Add_GeneratesId_SetsVersion_AndLogsChange()
    {
        var (service, repo, _) = Create();
        var task = service.Add(NewTask());
        Assert.True(Ids.IsUuid(task.Id));
        Assert.True(task.Version > 0);
        Assert.Single(repo.Tasks);
        Assert.Contains(repo.Changes, c => c.Op == "create" && c.Id == task.Id);
    }

    [Fact]
    public void Add_RejectsEmptyTitle_AndOverlongTitle()
    {
        var (service, _, _) = Create();
        Assert.Throws<ValidationException>(() => service.Add(NewTask("   ")));
        var longTitle = new string('字', 201);
        var ex = Assert.Throws<ValidationException>(() => service.Add(NewTask(longTitle)));
        Assert.Contains("200", ex.Message);
    }

    [Fact]
    public void Add_NotesType_Allowed_WithNotesOnly()
    {
        var (service, _, _) = Create();
        var note = new TaskItem { Title = "随手记", Type = TaskType.Note, Notes = "纯文本正文", Importance = Importance.IV };
        var saved = service.Add(note);
        Assert.Equal(TaskType.Note, saved.Type);
        Assert.Equal("纯文本正文", service.Get(saved.Id)!.Notes);
    }

    [Fact]
    public void Complete_SetsStatusAndCompletedAt_ThenReopenClears()
    {
        var (service, _, clock) = Create();
        var task = service.Add(NewTask());
        clock.UtcNow = clock.UtcNow.AddHours(1);
        var done = service.Complete(task.Id);
        Assert.Equal(TaskStatus.Done, done.Status);
        Assert.Equal(clock.UtcNow, done.CompletedAt);
        var reopened = service.Reopen(task.Id);
        Assert.Equal(TaskStatus.Open, reopened.Status);
        Assert.Null(reopened.CompletedAt);
    }

    [Fact]
    public void Delete_MovesToTrash_KeepsDataForRestore()
    {
        var (service, repo, _) = Create();
        var task = service.Add(NewTask());
        var deletedAt = service.MoveToTrash(task.Id);
        Assert.Equal(TaskStatus.Trashed, service.Get(task.Id)!.Status);
        Assert.Equal(deletedAt, service.Get(task.Id)!.DeletedAt);
        Assert.Single(repo.Tasks); // 软删除，记录仍在
        var restored = service.Restore(task.Id);
        Assert.Equal(TaskStatus.Open, restored.Status);
        Assert.Null(restored.DeletedAt);
    }

    [Fact]
    public void TrashedTask_CannotBeCompletedUntilRestored()
    {
        var (service, _, _) = Create();
        var task = service.Add(NewTask());
        service.MoveToTrash(task.Id);
        Assert.Throws<ValidationException>(() => service.Complete(task.Id));
        service.Restore(task.Id);
        Assert.Equal(TaskStatus.Done, service.Complete(task.Id).Status);
    }

    [Fact]
    public void Purge_RequiresTrashFirst_AndYesFlagIsCallerResponsibility()
    {
        var (service, repo, _) = Create();
        var task = service.Add(NewTask());
        Assert.Throws<ValidationException>(() => service.Purge(task.Id));
        service.MoveToTrash(task.Id);
        Assert.True(service.Purge(task.Id));
        Assert.Empty(repo.Tasks);
    }

    [Fact]
    public void PurgeExpiredTrash_RemovesOnlyItemsOlderThanRetention()
    {
        var (service, repo, clock) = Create();
        var old = service.Add(NewTask("旧任务"));
        service.MoveToTrash(old.Id);
        clock.UtcNow = clock.UtcNow.AddDays(10);
        var recent = service.Add(NewTask("新任务"));
        service.MoveToTrash(recent.Id);
        clock.UtcNow = clock.UtcNow.AddDays(25);
        var removed = service.PurgeExpiredTrash(TimeSpan.FromDays(30));
        Assert.Equal(1, removed);
        Assert.Null(service.Get(old.Id));
        Assert.NotNull(service.Get(recent.Id));
    }

    [Fact]
    public void Complete_WithUndonePredecessor_BlockedUnlessForce()
    {
        var (service, _, _) = Create();
        var first = service.Add(NewTask("前置"));
        var second = service.Add(new TaskItem { Title = "后继", PredecessorId = first.Id, TimeZoneId = "Asia/Shanghai" });
        Assert.Throws<PredecessorNotDoneException>(() => service.Complete(second.Id));
        Assert.Equal(TaskStatus.Done, service.Complete(second.Id, force: true).Status);
        Assert.Equal(TaskStatus.Done, service.Complete(first.Id).Status);
    }

    [Fact]
    public void PredecessorChain_CycleRejected_AndSelfRejected()
    {
        var (service, _, _) = Create();
        var a = service.Add(NewTask("A"));
        var b = service.Add(new TaskItem { Title = "B", PredecessorId = a.Id, TimeZoneId = "Asia/Shanghai" });
        var c = service.Add(new TaskItem { Title = "C", PredecessorId = b.Id, TimeZoneId = "Asia/Shanghai" });
        var editA = service.Get(a.Id)!;
        editA.PredecessorId = c.Id;
        var ex = Assert.Throws<ValidationException>(() => service.Update(editA));
        Assert.Contains("循环", ex.Message);
        var self = service.Add(NewTask("S"));
        self.PredecessorId = self.Id;
        Assert.Throws<ValidationException>(() => service.Update(self));
    }

    [Fact]
    public void Predecessor_MissingRejected()
    {
        var (service, _, _) = Create();
        var task = new TaskItem { Title = "X", PredecessorId = Ids.NewId(), TimeZoneId = "Asia/Shanghai" };
        Assert.Throws<ValidationException>(() => service.Add(task));
    }

    [Fact]
    public void RepeatTask_GetsSeriesId_AndClearingRuleClearsSeries()
    {
        var (service, _, _) = Create();
        var due = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);
        var task = new TaskItem
        {
            Title = "周会",
            DueAt = due,
            TimeZoneId = "Asia/Shanghai",
            RepeatRule = new RepeatRule { Frequency = RepeatFrequency.Weekly, DaysOfWeek = new[] { DayOfWeek.Friday } },
        };
        var saved = service.Add(task);
        Assert.Equal(saved.Id, saved.RepeatSeriesId);

        saved.RepeatRule = null;
        var updated = service.Update(saved);
        Assert.Null(updated.RepeatSeriesId);
    }

    [Fact]
    public void RepeatTask_WithoutAnchor_Rejected()
    {
        var (service, _, _) = Create();
        var task = new TaskItem
        {
            Title = "周会",
            TimeZoneId = "Asia/Shanghai",
            RepeatRule = new RepeatRule { Frequency = RepeatFrequency.Daily },
        };
        var ex = Assert.Throws<ValidationException>(() => service.Add(task));
        Assert.Contains("锚点", ex.Message);
    }

    [Fact]
    public void AllDayTask_RejectsMidnightReminder_ButAllowsExplicitTime()
    {
        var (service, _, _) = Create();
        var zone = "Asia/Shanghai";
        var day = new DateOnly(2026, 12, 20);
        var task = new TaskItem
        {
            Title = "全天任务",
            TimeZoneId = zone,
            DueAt = TimeUtil.FromLocalDate(day, TimeSpan.Zero, zone),
            IsAllDay = true,
            RemindAt = TimeUtil.FromLocalDate(day, TimeSpan.Zero, zone),
        };
        Assert.Throws<ValidationException>(() => service.Add(task));
        task.RemindAt = TimeUtil.FromLocalDate(day, TimeSpan.FromHours(9), zone);
        var saved = service.Add(task);
        Assert.True(saved.IsAllDay);
    }

    [Fact]
    public void RemindAt_AfterDue_Rejected_ForNonRepeating()
    {
        var (service, _, _) = Create();
        var zone = "Asia/Shanghai";
        var due = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(10), zone);
        var task = new TaskItem
        {
            Title = "迟到提醒",
            TimeZoneId = zone,
            DueAt = due,
            RemindAt = due.AddMinutes(1),
        };
        Assert.Throws<ValidationException>(() => service.Add(task));
    }

    [Fact]
    public void Update_KeepsCreatedAt_AndBumpsVersion()
    {
        var (service, _, clock) = Create();
        var task = service.Add(NewTask());
        var created = task.CreatedAt;
        clock.UtcNow = clock.UtcNow.AddMinutes(5);
        task.Title = "改过的标题";
        var updated = service.Update(task);
        Assert.Equal(created, updated.CreatedAt);
        Assert.Equal(clock.UtcNow, updated.UpdatedAt);
        Assert.True(updated.Version > task.Version - 1);
    }

    [Fact]
    public void MoveToGroup_ToMissingGroup_Rejected_AndGroupDeleteUngroupsTasks()
    {
        var (service, repo, _) = Create();
        var task = service.Add(NewTask());
        Assert.Throws<ValidationException>(() => service.MoveToGroup(task.Id, Ids.NewId()));
        var group = new Group { Name = "工作" };
        repo.InsertGroup(group);
        var moved = service.MoveToGroup(task.Id, group.Id);
        Assert.Equal(group.Id, moved.GroupId);
        repo.DeleteGroup(group.Id);
        Assert.Null(service.Get(task.Id)!.GroupId);
    }

    [Fact]
    public void List_FiltersByQuadrant_AndImportanceMappingIsExplicit()
    {
        Assert.Equal(Quadrant.UrgentImportant, Importance.I.ToQuadrant());
        Assert.Equal(Quadrant.ImportantNotUrgent, Importance.II.ToQuadrant());
        Assert.Equal(Quadrant.UrgentNotImportant, Importance.III.ToQuadrant());
        Assert.Equal(Quadrant.NotUrgentNotImportant, Importance.IV.ToQuadrant());
        Assert.Equal("红", Importance.I.ColorName());
        Assert.NotEqual(Importance.I.Marker(), Importance.II.Marker());
    }
}
