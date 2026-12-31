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

        if (data.Tasks is null || data.Groups is null)
        {
            result.Errors.Add("导出文件必须包含任务和分组数组。");
            return result;
        }

        result.GroupCount = data.Groups.Count;
        result.TaskCount = data.Tasks.Count;
        if (data.Tasks.Count > TaskValidator.BatchListItemLimit || data.Groups.Count > TaskValidator.BatchListItemLimit)
        {
            result.Errors.Add($"任务和分组各最多导入 {TaskValidator.BatchListItemLimit} 条。");
            return result;
        }

        if (data.Tasks.Any(t => t is null || string.IsNullOrWhiteSpace(t.Id))
            || data.Groups.Any(g => g is null || string.IsNullOrWhiteSpace(g.Id)))
        {
            result.Errors.Add("任务或分组列表包含空项，或缺少 ID。");
            return result;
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

        var byId = mode == ImportMode.Merge
            ? _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true }).ToDictionary(t => t.Id)
            : new Dictionary<string, TaskItem>();
        var localGroups = mode == ImportMode.Merge
            ? _repo.ListGroups().ToDictionary(g => g.Id)
            : new Dictionary<string, Group>();
        foreach (var group in data.Groups)
        {
            if (localGroups.TryGetValue(group.Id, out var local) && local.UpdatedAt >= group.UpdatedAt)
                result.KeptLocalCount++;
            else
                result.NewCount++;
        }

        var taskIds = new HashSet<string>();
        var pending = new List<TaskItem>();
        foreach (var task in data.Tasks)
        {
            if (!taskIds.Add(task.Id))
            {
                result.Errors.Add($"任务 ID 重复：{task.Id}");
            }

            var errors = TaskValidator.Validate(task);
            if (errors.Count > 0)
            {
                result.Errors.Add($"任务「{task.Title}」：{string.Join("；", errors)}");
            }

            // 和实际写库使用同一条规则。时间相同或本地更新时，保留本地的前置关系。
            if (byId.TryGetValue(task.Id, out var local) && local.UpdatedAt >= task.UpdatedAt)
            {
                result.KeptLocalCount++;
                continue;
            }
            byId[task.Id] = task;
            pending.Add(task);
            result.NewCount++;
        }

        // 所有待写条目已加入索引，可处理前向引用，也能查出跨本地和导入文件的环。
        foreach (var task in pending)
        {
            if (task.GroupId is not null && !groupIds.Contains(task.GroupId) && !localGroups.ContainsKey(task.GroupId))
                result.Errors.Add($"任务「{task.Title}」引用了不存在的分组：{task.GroupId}");
            if (task.RepeatSeriesId is not null && !byId.ContainsKey(task.RepeatSeriesId))
                result.Errors.Add($"任务「{task.Title}」的重复系列不存在：{task.RepeatSeriesId}");
            if (task.PredecessorId is not null && !byId.ContainsKey(task.PredecessorId))
                result.Errors.Add($"任务「{task.Title}」的前置任务不存在：{task.PredecessorId}");

            var seen = new HashSet<string> { task.Id };
            var cursor = task;
            while (cursor.PredecessorId is not null && byId.TryGetValue(cursor.PredecessorId, out var pred))
            {
                if (!seen.Add(pred.Id))
                {
                    result.Errors.Add($"任务「{task.Title}」的前置链形成了循环依赖。");
                    break;
                }

                cursor = pred;
            }
        }

        return result;
    }

    /// <summary>执行导入。覆盖模式会先自动备份当前数据库到 backupDir（若提供）。</summary>
    public ImportResult Import(LadderExport data, ImportMode mode, string? backupDir = null)
    {
        var preflight = Preflight(data, mode);
        if (!preflight.IsValid)
        {
            throw new ValidationException(preflight.Errors);
        }

        var result = new ImportResult();
        if (mode == ImportMode.Replace && backupDir is not null
            && (_repo.ListGroups().Count > 0 || _repo.ListTasks(new TaskQuery { Status = null, IncludeInbox = true }).Count > 0))
        {
            var dir = Path.GetFullPath(backupDir);
            Directory.CreateDirectory(dir);
            result.BackupPath = Path.Combine(dir, $"pre-import-{_clock.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.sqlite");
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

        // 两种模式都必须按完整依赖链写入。合并时跳过的条目已经在本地存在。
        var pending = data.Tasks.Where(task => mode != ImportMode.Merge
            || !localTasks.TryGetValue(task.Id, out var local) || local.UpdatedAt < task.UpdatedAt).ToList();
        result.TasksSkipped = data.Tasks.Count - pending.Count;
        foreach (var task in TopologicalOrder(pending))
        {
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
