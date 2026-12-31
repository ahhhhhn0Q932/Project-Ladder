namespace ProjectLadder.Core;

/// <summary>任务用例层：所有新增/编辑/完成/删除/恢复都经这里校验并写变更日志。UI、导入、AI 接口共用。</summary>
public sealed partial class TaskService
{
    private readonly ITaskRepository _repo;
    private readonly IClock _clock;

    public TaskService(ITaskRepository repo, IClock? clock = null)
    {
        _repo = repo;
        _clock = clock ?? new SystemClock();
    }

    public IReadOnlyList<TaskItem> List(TaskQuery? query = null) => _repo.ListTasks(query ?? new TaskQuery());

    public TaskItem? Get(string id) => _repo.GetTask(id);

    public IReadOnlyList<Group> ListGroups() => _repo.ListGroups();

    /// <summary>新建任务。未给 ID 时自动生成；重复任务的系列 ID 会自动补上。</summary>
    public TaskItem Add(TaskItem task)
    {
        if (string.IsNullOrWhiteSpace(task.Id))
        {
            task.Id = Ids.NewId();
        }

        if (task.GroupId is not null && _repo.GetGroup(task.GroupId) is null)
        {
            throw new ValidationException(new[] { $"分组不存在：{task.GroupId}。" });
        }

        if (task.PredecessorId is not null)
        {
            ValidatePredecessor(task, task.PredecessorId);
        }

        Normalize(task);
        TaskValidator.ThrowIfInvalid(task);
        var now = _clock.UtcNow;
        task.CreatedAt = now;
        task.UpdatedAt = now;
        task.Version = _repo.CurrentVersion() + 1;
        _repo.InsertTask(task);
        _repo.AppendChange("task", task.Id, "create", null, task.Version);
        return task;
    }

    /// <summary>保存修改（整对象更新），版本号递增。已删除的任务不能直接改。</summary>
    public TaskItem Update(TaskItem task)
    {
        var existing = _repo.GetTask(task.Id) ?? throw new ValidationException(new[] { $"任务不存在：{task.Id}。" });
        if (existing.Status == TaskStatus.Trashed && task.Status == TaskStatus.Trashed && task.DeletedAt is null)
        {
            throw new ValidationException(new[] { "回收站中的任务请先恢复再修改。" });
        }

        if (task.GroupId is not null && _repo.GetGroup(task.GroupId) is null)
        {
            throw new ValidationException(new[] { $"分组不存在：{task.GroupId}。" });
        }

        if (task.PredecessorId is not null)
        {
            ValidatePredecessor(task, task.PredecessorId);
        }

        Normalize(task);
        TaskValidator.ThrowIfInvalid(task);
        task.CreatedAt = existing.CreatedAt;
        task.UpdatedAt = _clock.UtcNow;
        task.Version = _repo.CurrentVersion() + 1;
        _repo.UpdateTask(task);
        _repo.AppendChange("task", task.Id, "update", null, task.Version);
        return task;
    }

    /// <summary>标记完成。若配置了前置任务且尚未完成，默认阻止（阶段 4 接入用例）。</summary>
    public TaskItem Complete(string id, bool force = false)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (task.Status == TaskStatus.Done)
        {
            return task;
        }

        if (task.Status == TaskStatus.Trashed)
        {
            throw new ValidationException(new[] { "回收站中的任务不能标记完成，请先恢复。" });
        }

        if (task.PredecessorId is not null && task.PredecessorId != id)
        {
            var predecessor = _repo.GetTask(task.PredecessorId);
            if (predecessor is not null && predecessor.Status != TaskStatus.Done && !force)
            {
                throw new PredecessorNotDoneException(task.Id, task.PredecessorId);
            }
        }

        task.Status = TaskStatus.Done;
        task.CompletedAt = _clock.UtcNow;
        return SaveWithoutNewValidation(task, "complete");
    }

    /// <summary>取消完成，回到未完成状态。</summary>
    public TaskItem Reopen(string id)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        task.Status = TaskStatus.Open;
        task.CompletedAt = null;
        return SaveWithoutNewValidation(task, "reopen");
    }

    /// <summary>软删除（进回收站并记墓碑），返回删除时间。</summary>
    public DateTimeOffset MoveToTrash(string id)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (task.Status == TaskStatus.Trashed)
        {
            return task.DeletedAt ?? _clock.UtcNow;
        }

        if (task.PredecessorId is not null)
        {
            // 不需要级联处理；后继任务在前置被删除后会因前置不存在而提示断链。
        }

        task.Status = TaskStatus.Trashed;
        task.DeletedAt = _clock.UtcNow;
        SaveWithoutNewValidation(task, "trash");
        return task.DeletedAt.Value;
    }

    /// <summary>从回收站恢复；恢复到未完成状态。</summary>
    public TaskItem Restore(string id)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (task.Status != TaskStatus.Trashed)
        {
            return task;
        }

        task.Status = TaskStatus.Open;
        task.DeletedAt = null;
        task.CompletedAt = null;
        return SaveWithoutNewValidation(task, "restore");
    }

    /// <summary>永久删除（需显式确认）。</summary>
    public bool Purge(string id)
    {
        var task = _repo.GetTask(id);
        if (task is null)
        {
            return false;
        }

        if (task.Status != TaskStatus.Trashed)
        {
            throw new ValidationException(new[] { "只能永久删除回收站中的任务。" });
        }

        var version = _repo.CurrentVersion() + 1;
        var removed = _repo.DeleteTaskPermanently(id);
        if (removed)
        {
            _repo.AppendChange("task", id, "purge", null, version);
        }

        return removed;
    }

    /// <summary>把任务移到某分组（groupId 为 null 表示无分组）。</summary>
    public TaskItem MoveToGroup(string id, string? groupId)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (groupId is not null && _repo.GetGroup(groupId) is null)
        {
            throw new ValidationException(new[] { $"分组不存在：{groupId}。" });
        }

        task.GroupId = groupId;
        return SaveWithoutNewValidation(task, "move");
    }

    /// <summary>清理超过保留期的回收站任务（默认 30 天），返回清理数量。</summary>
    public int PurgeExpiredTrash(TimeSpan retention)
    {
        var now = _clock.UtcNow;
        var removed = 0;
        foreach (var task in _repo.ListTasks(new TaskQuery { Status = TaskStatus.Trashed, IncludeInbox = true }))
        {
            if (task.DeletedAt is { } deletedAt && now - deletedAt >= retention)
            {
                if (Purge(task.Id))
                {
                    removed++;
                }
            }
        }

        return removed;
    }

    private TaskItem SaveWithoutNewValidation(TaskItem task, string operation)
    {
        task.UpdatedAt = _clock.UtcNow;
        task.Version = _repo.CurrentVersion() + 1;
        _repo.UpdateTask(task);
        _repo.AppendChange("task", task.Id, operation, null, task.Version);
        return task;
    }

    private void ValidatePredecessor(TaskItem task, string predecessorId)
    {
        var predecessor = _repo.GetTask(predecessorId);
        if (predecessor is null)
        {
            throw new ValidationException(new[] { $"前置任务不存在：{predecessorId}。" });
        }

        if (predecessor.Id == task.Id)
        {
            throw new ValidationException(new[] { "任务不能把自己设为前置任务。" });
        }

        // 防环：沿前置链向上走，若回到自己则拒绝。
        var seen = new HashSet<string> { task.Id };
        var cursor = predecessor;
        while (cursor is not null)
        {
            if (!seen.Add(cursor.Id))
            {
                throw new ValidationException(new[] { "前置任务形成了循环依赖。" });
            }

            cursor = cursor.PredecessorId is { } pid ? _repo.GetTask(pid) : null;
        }
    }

    private static void Normalize(TaskItem task)
    {
        task.Title = task.Title?.Trim() ?? string.Empty;
        if (task.RepeatRule is null)
        {
            task.RepeatSeriesId = null;
            return;
        }

        if (string.IsNullOrWhiteSpace(task.RepeatSeriesId))
        {
            task.RepeatSeriesId = task.Id;
        }
    }
}
