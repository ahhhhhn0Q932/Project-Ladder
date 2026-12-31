namespace ProjectLadder.Core;

/// <summary>
/// 收集箱用例：随手收集点子（复用 TaskType.Note），之后逐条整理为待办或笔记，或直接丢弃。
/// 所有写入都通过 <see cref="TaskService"/> 走统一校验，不另建表、不绕过仓储。
/// </summary>
public sealed class InboxService
{
    private readonly ITaskRepository _repo;
    private readonly TaskService _tasks;

    public InboxService(ITaskRepository repo, TaskService tasks)
    {
        _repo = repo;
        _tasks = tasks;
    }

    /// <summary>收集一段文字：第一行作为标题（截断到 200 字），全文存笔记。空白文本抛校验异常。</summary>
    public TaskItem CaptureNote(string text, string? timeZoneId = null)
        => _tasks.Add(CreateNote(text, timeZoneId));

    private static TaskItem CreateNote(string text, string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new ValidationException(new[] { "收集内容不能为空。" });
        }

        var trimmed = text.Trim();
        var firstLine = trimmed.Split('\n', 2)[0].TrimEnd('\r');
        if (firstLine.Length == 0)
        {
            firstLine = trimmed;
        }

        if (firstLine.Length > TaskValidator.TitleMaxLength)
        {
            firstLine = firstLine[..(TaskValidator.TitleMaxLength - 1)] + "…";
        }

        return new TaskItem
        {
            Type = TaskType.Note,
            Title = firstLine,
            Notes = trimmed,
            Importance = Importance.IV,
            Status = TaskStatus.Open,
            InboxState = InboxState.Inbox,
            TimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? TimeZoneInfo.Local.Id : timeZoneId,
        };
    }

    /// <summary>多行批量收集（非空行逐行拆成多条）。返回收集成功的条数。</summary>
    public int CaptureBatch(IEnumerable<string> lines, string? timeZoneId = null)
    {
        // 先校验全部非空行，避免末行校验失败时前几行已入库、重试后重复。
        var notes = new List<TaskItem>();
        foreach (var line in lines)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            if (notes.Count >= TaskValidator.BatchListItemLimit)
                throw new ValidationException(new[] { $"一次最多收集 {TaskValidator.BatchListItemLimit} 条。" });

            var note = CreateNote(line, timeZoneId);
            TaskValidator.ThrowIfInvalid(note);
            notes.Add(note);
        }

        foreach (var note in notes) _tasks.Add(note);
        return notes.Count;
    }

    /// <summary>列出收集箱中尚未整理、未进回收站的条目（按创建时间升序，先收集的先看）。</summary>
    public IReadOnlyList<TaskItem> ListInbox()
        => _repo.ListTasks(new TaskQuery { Status = TaskStatus.Open, InboxOnly = true })
            .OrderBy(t => t.CreatedAt)
            .ToList();

    public int CountInbox()
        => ListInbox().Count;

    /// <summary>把收集条目转为正式待办（可指定重要性、截止时间、提醒时间与分组），并移出收集箱。</summary>
    public TaskItem ToTodo(string id, Importance? importance = null, DateTimeOffset? dueAt = null,
        DateTimeOffset? remindAt = null, string? groupId = null)
    {
        var task = RequireInboxItem(id);
        task.Type = TaskType.Todo;
        task.Importance = importance ?? task.Importance;
        if (dueAt is not null)
        {
            task.DueAt = dueAt;
        }

        if (remindAt is not null)
        {
            task.RemindAt = remindAt;
        }

        if (groupId is not null)
        {
            task.GroupId = groupId;
        }

        task.InboxState = InboxState.Processed;
        return _tasks.Update(task);
    }

    /// <summary>保留为正式笔记（移出收集箱，可选归组）。</summary>
    public TaskItem KeepAsNote(string id, string? groupId = null)
    {
        var task = RequireInboxItem(id);
        task.Type = TaskType.Note;
        if (groupId is not null)
        {
            task.GroupId = groupId;
        }

        task.InboxState = InboxState.Processed;
        return _tasks.Update(task);
    }

    private TaskItem RequireInboxItem(string id)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (task.InboxState != InboxState.Inbox || task.Status != TaskStatus.Open)
        {
            throw new ValidationException(new[] { $"该条目不在收集箱中：{task.Title}" });
        }

        return task;
    }
}
