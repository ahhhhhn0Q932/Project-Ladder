namespace ProjectLadder.Core;

/// <summary>重复任务完成范围：仅本次（写一条实例记录）或整个系列（结束当前系列并结束主任务）。</summary>
public enum RepeatCompleteScope
{
    /// <summary>只完成这一次出现；主任务保持未完成，其他实例不受影响。</summary>
    ThisOnly = 0,
    /// <summary>完成这一系列：主任务标记完成，后续不再重复。</summary>
    Series = 1,
}

/// <summary>阶段 2：重复任务的实例完成/跳过语义与下一次出现计算。</summary>
public sealed partial class TaskService
{
    /// <summary>任务的“本次出现时刻”：优先截止时间，其次开始时间。</summary>
    public static DateTimeOffset? OccurrenceAtOf(TaskItem task) => task.DueAt ?? task.StartAt;

    /// <summary>把重复任务当前出现时刻推进到下一次（按任务时区与规则），供“仅本次”完成后更新主任务锚点。</summary>
    public TaskItem AdvanceRepeatOnce(string id)
    {
        var task = _repo.GetTask(id) ?? throw new ValidationException(new[] { $"任务不存在：{id}。" });
        if (task.RepeatRule is null) return task;
        var anchor = OccurrenceAtOf(task);
        if (anchor is null) return task;
        var next = task.RepeatRule.NextAfter(anchor.Value, anchor.Value, task.TimeZoneId);
        if (next is null) return task;

        var shift = next.Value - anchor.Value;
        if (task.DueAt is not null) task.DueAt = next;
        if (task.StartAt is not null) task.StartAt = task.StartAt.Value + shift;
        if (task.RemindAt is not null) task.RemindAt = task.RemindAt.Value + shift;
        return SaveWithoutNewValidation(task, "repeat-advance");
    }

    /// <summary>为某个重复任务的一次出现记录完成状态（ThisOnly 用）。</summary>
    public TaskOccurrence CompleteOccurrence(string taskId, DateTimeOffset occurrenceAt)
    {
        var task = _repo.GetTask(taskId) ?? throw new ValidationException(new[] { $"任务不存在：{taskId}。" });
        var existing = _repo.ListOccurrences(taskId)
            .FirstOrDefault(o => o.OccurrenceAt == occurrenceAt);
        var now = _clock.UtcNow;
        if (existing is not null)
        {
            existing.Status = OccurrenceStatus.Done;
            existing.UpdatedAt = now;
            existing.Version = _repo.CurrentVersion() + 1;
            _repo.UpsertOccurrence(existing);
            _repo.AppendChange("occurrence", existing.Id, "complete", null, existing.Version);
            return existing;
        }

        var occurrence = new TaskOccurrence
        {
            TaskId = task.Id,
            OccurrenceAt = occurrenceAt,
            Status = OccurrenceStatus.Done,
            CreatedAt = now,
            UpdatedAt = now,
            Version = _repo.CurrentVersion() + 1,
        };
        _repo.UpsertOccurrence(occurrence);
        _repo.AppendChange("occurrence", occurrence.Id, "complete", null, occurrence.Version);
        return occurrence;
    }

    /// <summary>“仅本次”完成：写一条实例完成记录；非重复任务直接走普通 Complete。</summary>
    public TaskItem CompleteThisOccurrenceOnly(string taskId)
    {
        var task = _repo.GetTask(taskId) ?? throw new ValidationException(new[] { $"任务不存在：{taskId}。" });
        if (task.RepeatRule is null) return Complete(taskId);
        var at = OccurrenceAtOf(task) ?? _clock.UtcNow;
        CompleteOccurrence(taskId, at);
        // 主任务这次出现算完成 → 推进到下一次，仍保持 Open
        if (task.Status == TaskStatus.Trashed) throw new ValidationException(new[] { "回收站中的任务不能标记完成，请先恢复。" });
        return AdvanceRepeatOnce(taskId);
    }

    /// <summary>“整个系列”完成：主任务置 Done，系列结束。</summary>
    public TaskItem CompleteWholeSeries(string taskId, bool force = false) => Complete(taskId, force);

    /// <summary>取消某一次出现的完成记录（撤销“仅本次”完成）；返回是否找到并撤销。</summary>
    public bool ReopenOccurrence(string taskId, DateTimeOffset occurrenceAt)
    {
        var existing = _repo.ListOccurrences(taskId).FirstOrDefault(o => o.OccurrenceAt == occurrenceAt);
        if (existing is null) return false;
        existing.Status = OccurrenceStatus.Pending;
        existing.UpdatedAt = _clock.UtcNow;
        existing.Version = _repo.CurrentVersion() + 1;
        _repo.UpsertOccurrence(existing);
        _repo.AppendChange("occurrence", existing.Id, "reopen", null, existing.Version);
        return true;
    }

    /// <summary>当前重复任务的下一次出现时间（不做写入）。</summary>
    public DateTimeOffset? PeekNextOccurrence(string taskId)
    {
        var task = _repo.GetTask(taskId) ?? throw new ValidationException(new[] { $"任务不存在：{taskId}。" });
        if (task.RepeatRule is null) return null;
        var anchor = OccurrenceAtOf(task);
        if (anchor is null) return null;
        return task.RepeatRule.NextAfter(anchor.Value, anchor.Value, task.TimeZoneId);
    }

    /// <summary>列出任务的全部重复实例完成记录。</summary>
    public IReadOnlyList<TaskOccurrence> ListOccurrences(string taskId) => _repo.ListOccurrences(taskId);

    /// <summary>某个时间点是否已被标记为完成（“仅本次”实例）。</summary>
    public bool IsOccurrenceDone(string taskId, DateTimeOffset occurrenceAt)
        => _repo.ListOccurrences(taskId).Any(o => o.OccurrenceAt == occurrenceAt && o.Status == OccurrenceStatus.Done);
}
