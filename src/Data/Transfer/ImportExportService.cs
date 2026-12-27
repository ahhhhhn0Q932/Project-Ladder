using Microsoft.Data.Sqlite;
using ProjectLadder.Core;

namespace ProjectLadder.Data;

/// <summary>JSON 导入导出：导出、预检、执行导入。SQLite 文件级备份见 <see cref="DbBackupService"/>。</summary>
public sealed class ImportExportService
{
    private readonly LadderDatabase _db;
    private readonly ITaskRepository _repo;
    private readonly IClock _clock;
    private readonly DbBackupService _dbBackup;

    public ImportExportService(LadderDatabase db, ITaskRepository repo, IClock? clock = null, DbBackupService? dbBackup = null)
    {
        _db = db;
        _repo = repo;
        _clock = clock ?? new SystemClock();
        _dbBackup = dbBackup ?? new DbBackupService(db, _clock);
    }

    /// <summary>收集全部任务与分组，生成可读导出对象。</summary>
    public LadderExport Export()
    {
        var all = _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true });
        return new LadderExport
        {
            ExportedAt = _clock.UtcNow,
            Groups = _repo.ListGroups().ToList(),
            Tasks = all.ToList(),
        };
    }

    /// <summary>导出为 JSON 文件（自动建目录）。</summary>
    public void ExportJson(string path)
    {
        var json = JsonTransfer.Serialize(Export());
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(path, json);
    }

/// <summary>导入预检：只校验不写库，供界面“先预检并提示覆盖/合并方式”。</summary>
    public ImportPreflight Preflight(LadderExport data, ImportMode mode)
    {
        var result = new ImportPreflight();
        if (data.FormatVersion != 1)
        {
            result.Errors.Add($"不支持的导出格式版本：{data.FormatVersion}（当前支持 1）。");
        }

        if (data.Tasks.Count > TaskValidator.BatchListItemLimit || data.Groups.Count > TaskValidator.BatchListItemLimit)
        {
            result.Errors.Add($"单次导入最多 {TaskValidator.BatchListItemLimit} 条记录。");
        }

        var groupIds = new HashSet<string>();
        foreach (var group in data.Groups)
        {
            if (string.IsNullOrWhiteSpace(group.Id) || !Ids.IsUuid(group.Id))
            {
                result.Errors.Add($"分组 ID 不合法：{group.Id}");
                continue;
            }

            if (!groupIds.Add(group.Id))
            {
                result.Errors.Add($"分组 ID 重复：{group.Id}");
            }

            var errors = TaskValidator.Validate(group);
            if (errors.Count > 0)
            {
                result.Errors.Add($"分组「{group.Name}」：{string.Join("；", errors)}");
            }
        }

        var localTasksForCheck = mode == ImportMode.Merge
            ? _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true }).ToDictionary(t => t.Id)
            : new Dictionary<string, TaskItem>();
        var localGroupsForCheck = mode == ImportMode.Merge
            ? _repo.ListGroups().Select(g => g.Id).ToHashSet()
            : new HashSet<string>();

        var taskIds = new HashSet<string>();
        foreach (var task in data.Tasks)
        {
            if (task is null)
            {
                result.Errors.Add("任务列表中有空项。");
                continue;
            }

            if (!taskIds.Add(task.Id))
            {
                result.Errors.Add($"任务 ID 重复：{task.Id}");
            }

            var errors = TaskValidator.Validate(task);
            if (errors.Count > 0)
            {
                result.Errors.Add($"任务「{task.Title}」：{string.Join("；", errors)}");
            }

            if (task.GroupId is not null && !groupIds.Contains(task.GroupId) && !localGroupsForCheck.Contains(task.GroupId))
            {
                result.Errors.Add($"任务「{task.Title}」引用了不存在的分组：{task.GroupId}");
            }

            if (task.RepeatSeriesId is not null && !taskIds.Contains(task.RepeatSeriesId) && !IdSet(data).Contains(task.RepeatSeriesId)
                && !localTasksForCheck.ContainsKey(task.RepeatSeriesId))
            {
                result.Errors.Add($"任务「{task.Title}」的重复系列 ID 在本文件内不存在：{task.RepeatSeriesId}");
            }
        }

        foreach (var task in data.Tasks.Where(t => t.PredecessorId is not null))
        {
            if (!IdSet(data).Contains(task.PredecessorId!) && !localTasksForCheck.ContainsKey(task.PredecessorId!))
            {
                result.Errors.Add($"任务「{task.Title}」的前置任务在本文件内不存在：{task.PredecessorId}");
            }
        }

        // 防环检查
        var byId = data.Tasks.Where(t => t is not null).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var task in byId.Values)
        {
            var seen = new HashSet<string>();
            var cursor = task;
            while (cursor.PredecessorId is not null && byId.TryGetValue(cursor.PredecessorId, out var pred))
            {
                if (!seen.Add(pred.Id) || pred.Id == task.Id)
                {
                    result.Errors.Add($"任务「{task.Title}」的前置链形成了循环依赖。");
                    break;
                }

                cursor = pred;
            }
        }

        result.GroupCount = data.Groups.Count;
        result.TaskCount = data.Tasks.Count;
        if (mode == ImportMode.Merge)
        {
            var localTasks = localTasksForCheck;
            var localGroups = _repo.ListGroups().ToDictionary(g => g.Id);
            foreach (var group in data.Groups)
            {
                if (!localGroups.TryGetValue(group.Id, out var local) || group.UpdatedAt > local.UpdatedAt)
                {
                    result.NewCount++;
                }
                else
                {
                    result.KeptLocalCount++;
                }
            }

            foreach (var task in data.Tasks)
            {
                if (!localTasks.TryGetValue(task.Id, out var local) || task.UpdatedAt > local.UpdatedAt)
                {
                    result.NewCount++;
                }
                else
                {
                    result.KeptLocalCount++;
                }
            }
        }
        else
        {
            result.NewCount = data.Groups.Count + data.Tasks.Count;
        }

        return result;
    }

    private static HashSet<string> IdSet(LadderExport data)
        => data.Tasks.Where(t => t is not null).Select(t => t.Id).ToHashSet();

    /// <summary>执行导入。覆盖模式会先自动备份当前数据库到 backupDir（若提供）。</summary>
    public ImportResult Import(LadderExport data, ImportMode mode, string? backupDir = null)
    {
        var preflight = Preflight(data, mode);
        if (!preflight.IsValid)
        {
            throw new ValidationException(preflight.Errors);
        }

        var result = new ImportResult();
        if (mode == ImportMode.Replace && backupDir is not null && _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true }).Count > 0)
        {
            var dir = Path.GetFullPath(backupDir);
            Directory.CreateDirectory(dir);
            result.BackupPath = Path.Combine(dir, $"pre-import-{_clock.UtcNow:yyyyMMdd-HHmmss}.sqlite");
            _dbBackup.BackupDatabase(result.BackupPath);
        }

        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();

        if (mode == ImportMode.Replace)
        {
            ExecReplaceAll(connection, tx);
        }

        var localGroups = _repo.ListGroups().ToDictionary(g => g.Id);
        var localTasks = _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true }).ToDictionary(t => t.Id);

        var maxVersion = _repo.CurrentVersion();
        var groupsToWrite = new List<Group>();
        foreach (var group in data.Groups)
        {
            if (mode == ImportMode.Merge && localGroups.TryGetValue(group.Id, out var local) && local.UpdatedAt >= group.UpdatedAt)
            {
                continue;
            }

            maxVersion++;
            group.Version = maxVersion;
            groupsToWrite.Add(group);
        }

        foreach (var group in groupsToWrite)
        {
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO groups (id, name, sort_order, color, created_at, updated_at, version)
                VALUES ($id, $name, $sort_order, $color, $created_at, $updated_at, $version)
                ON CONFLICT(id) DO UPDATE SET name = excluded.name, sort_order = excluded.sort_order,
                    color = excluded.color, updated_at = excluded.updated_at, version = excluded.version;
                """;
            cmd.Parameters.AddWithValue("$id", group.Id);
            cmd.Parameters.AddWithValue("$name", group.Name);
            cmd.Parameters.AddWithValue("$sort_order", group.SortOrder);
            cmd.Parameters.AddWithValue("$color", (object?)group.Color ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$created_at", TimeUtil.ToDbRequired(group.CreatedAt));
            cmd.Parameters.AddWithValue("$updated_at", TimeUtil.ToDbRequired(group.UpdatedAt));
            cmd.Parameters.AddWithValue("$version", group.Version);
            cmd.ExecuteNonQuery();
            result.GroupsImported++;
        }

        // 先插无前置的任务，再插有前置的任务（避免同批次外键顺序问题）；若有环，预检已经拦下。
        var ordered = data.Tasks.Where(t => t is not null)
            .OrderBy(t => t.PredecessorId is null ? 0 : 1)
            .ToList();
        if (mode == ImportMode.Merge)
        {
            // 多轮：前置任务若在本批后面出现则重复扫描。
            ordered = TopologicalOrder(ordered);
        }

        foreach (var task in ordered)
        {
            if (mode == ImportMode.Merge && localTasks.TryGetValue(task.Id, out var local) && local.UpdatedAt >= task.UpdatedAt)
            {
                result.TasksSkipped++;
                continue;
            }

            maxVersion++;
            task.Version = maxVersion;
            using var cmd = connection.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO tasks (id, type, title, group_id, importance, status, start_at, due_at, is_all_day, remind_at,
                    duration_minutes, time_zone_id, repeat_rule, repeat_series_id, predecessor_id, notes,
                    created_at, updated_at, completed_at, deleted_at, version, inbox_state)
                VALUES ($id, $type, $title, $group_id, $importance, $status, $start_at, $due_at, $is_all_day, $remind_at,
                    $duration_minutes, $time_zone_id, $repeat_rule, $repeat_series_id, $predecessor_id, $notes,
                    $created_at, $updated_at, $completed_at, $deleted_at, $version, $inbox_state)
                ON CONFLICT(id) DO UPDATE SET
                    type = excluded.type, title = excluded.title, group_id = excluded.group_id,
                    importance = excluded.importance, status = excluded.status, start_at = excluded.start_at,
                    due_at = excluded.due_at, is_all_day = excluded.is_all_day, remind_at = excluded.remind_at,
                    duration_minutes = excluded.duration_minutes, time_zone_id = excluded.time_zone_id,
                    repeat_rule = excluded.repeat_rule, repeat_series_id = excluded.repeat_series_id,
                    predecessor_id = excluded.predecessor_id, notes = excluded.notes,
                    updated_at = excluded.updated_at, completed_at = excluded.completed_at,
                    deleted_at = excluded.deleted_at, version = excluded.version,
                    inbox_state = excluded.inbox_state;
                """;
            cmd.Parameters.AddWithValue("$id", task.Id);
            cmd.Parameters.AddWithValue("$type", (int)task.Type);
            cmd.Parameters.AddWithValue("$title", task.Title);
            cmd.Parameters.AddWithValue("$group_id", (object?)task.GroupId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$importance", (int)task.Importance);
            cmd.Parameters.AddWithValue("$status", (int)task.Status);
            cmd.Parameters.AddWithValue("$start_at", (object?)TimeUtil.ToDb(task.StartAt) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$due_at", (object?)TimeUtil.ToDb(task.DueAt) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$is_all_day", task.IsAllDay ? 1 : 0);
            cmd.Parameters.AddWithValue("$remind_at", (object?)TimeUtil.ToDb(task.RemindAt) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$duration_minutes", (object?)task.DurationMinutes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$time_zone_id", task.TimeZoneId);
            cmd.Parameters.AddWithValue("$repeat_rule", (object?)task.RepeatRule?.ToJson() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$repeat_series_id", (object?)task.RepeatSeriesId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$predecessor_id", (object?)task.PredecessorId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$notes", task.Notes ?? string.Empty);
            cmd.Parameters.AddWithValue("$created_at", TimeUtil.ToDbRequired(task.CreatedAt));
            cmd.Parameters.AddWithValue("$updated_at", TimeUtil.ToDbRequired(task.UpdatedAt));
            cmd.Parameters.AddWithValue("$completed_at", (object?)TimeUtil.ToDb(task.CompletedAt) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$deleted_at", (object?)TimeUtil.ToDb(task.DeletedAt) ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$version", task.Version);
            cmd.Parameters.AddWithValue("$inbox_state", (int)task.InboxState);
            cmd.ExecuteNonQuery();
            result.TasksImported++;
        }

        using (var log = connection.CreateCommand())
        {
            log.Transaction = tx;
            log.CommandText = "INSERT INTO change_log (entity_type, entity_id, operation, field_changes, version, created_at) VALUES ('system', 'import', $op, NULL, $version, $now);";
            log.Parameters.AddWithValue("$op", mode == ImportMode.Replace ? "import-replace" : "import-merge");
            log.Parameters.AddWithValue("$version", maxVersion);
            log.Parameters.AddWithValue("$now", TimeUtil.ToDbRequired(_clock.UtcNow));
            log.ExecuteNonQuery();
        }

        tx.Commit();
        return result;
    }

    /// <summary>覆盖导入前清空业务表（不动 schema 与 sync_meta）。</summary>
    private static void ExecReplaceAll(SqliteConnection connection, SqliteTransaction tx)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM reminders; DELETE FROM task_occurrences; DELETE FROM tasks; DELETE FROM groups;";
        cmd.ExecuteNonQuery();
    }

    private static List<TaskItem> TopologicalOrder(List<TaskItem> tasks)
    {
        var byId = tasks.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var result = new List<TaskItem>();
        var emitted = new HashSet<string>();
        var pending = new List<TaskItem>(tasks);
        var progress = true;
        while (pending.Count > 0 && progress)
        {
            progress = false;
            for (var i = 0; i < pending.Count;)
            {
                var pred = pending[i].PredecessorId;
                if (pred is null || !byId.ContainsKey(pred) || emitted.Contains(pred))
                {
                    result.Add(pending[i]);
                    emitted.Add(pending[i].Id);
                    pending.RemoveAt(i);
                    progress = true;
                }
                else
                {
                    i++;
                }
            }
        }

        result.AddRange(pending);
        return result;
    }
}
