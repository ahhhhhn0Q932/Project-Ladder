using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;
using ProjectLadder.Core;

namespace ProjectLadder.Data;

/// <summary>可读 JSON 导出格式（版本 1）。</summary>
public sealed class LadderExport
{
    public int FormatVersion { get; set; } = 1;
    public string AppVersion { get; set; } = "0.1.0";
    public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<Group> Groups { get; set; } = new();
    public List<TaskItem> Tasks { get; set; } = new();
}

public enum ImportMode
{
    /// <summary>清空本地数据后导入（会先自动备份本地数据库）。</summary>
    Replace = 0,

    /// <summary>按 ID 合并：同一 ID 以 updatedAt 较新者为准，较旧的忽略。</summary>
    Merge = 1,
}

public sealed class ImportPreflight
{
    public int GroupCount { get; set; }
    public int TaskCount { get; set; }
    public List<string> Errors { get; set; } = new();

    /// <summary>合并模式下会被修改/新增的数量。</summary>
    public int NewCount { get; set; }

    /// <summary>合并模式下本地较新、会被保留的数量。</summary>
    public int KeptLocalCount { get; set; }

    public bool IsValid => Errors.Count == 0;
}

public sealed class ImportResult
{
    public int GroupsImported { get; set; }
    public int TasksImported { get; set; }
    public int TasksSkipped { get; set; }
    public string? BackupPath { get; set; }
}

/// <summary>导入导出与数据库备份服务。</summary>
public sealed class BackupService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly LadderDatabase _db;
    private readonly ITaskRepository _repo;
    private readonly Core.IClock _clock;

    public BackupService(LadderDatabase db, ITaskRepository repo, Core.IClock? clock = null)
    {
        _db = db;
        _repo = repo;
        _clock = clock ?? new SystemClock();
    }

    public LadderExport Export()
    {
        var all = _repo.ListTasks(new TaskQuery { Status = null });
        return new LadderExport
        {
            ExportedAt = _clock.UtcNow,
            Groups = _repo.ListGroups().ToList(),
            Tasks = all.ToList(),
        };
    }

    public void ExportJson(string path)
    {
        var json = JsonSerializer.Serialize(Export(), JsonOptions);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(path, json);
    }

    /// <summary>完整 SQLite 备份（一致性快照，不直接复制正在写入的库文件）。</summary>
    public void BackupDatabase(string destinationPath)
    {
        var full = Path.GetFullPath(destinationPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        using var source = _db.Open();
        using var destination = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = full,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
        }.ToString());
        destination.Open();
        source.BackupDatabase(destination);
    }

    /// <summary>恢复数据库备份：先校验文件是完整的 Ladder 库，再原子替换当前库。</summary>
    public void RestoreDatabase(string backupPath, string? safetyBackupPath = null)
    {
        if (!File.Exists(backupPath))
        {
            throw new ValidationException(new[] { $"备份文件不存在：{backupPath}。" });
        }

        ValidateSqliteBackup(backupPath);
        if (safetyBackupPath is not null)
        {
            BackupDatabase(safetyBackupPath);
        }

        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "-wal", "-shm" })
        {
            var side = _db.DatabasePath + suffix;
            if (File.Exists(side))
            {
                File.Delete(side);
            }
        }

        File.Copy(backupPath, _db.DatabasePath, overwrite: true);
    }

    public static void ValidateSqliteBackup(string path)
    {
        using var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        connection.Open();
        using var check = connection.CreateCommand();
        check.CommandText = "PRAGMA integrity_check;";
        var result = check.ExecuteScalar()?.ToString();
        if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException(new[] { "备份文件损坏或不是有效的 SQLite 数据库。" });
        }

        var version = LadderDatabase.CurrentSchemaVersion(connection);
        if (version < 1)
        {
            throw new ValidationException(new[] { "备份文件不是 Project-Ladder 的数据库（缺少版本标记）。" });
        }

        if (version > LadderDatabase.MigrationScripts.Count)
        {
            throw new ValidationException(new[] { $"备份文件版本 {version} 高于当前程序支持的版本，请先升级程序。" });
        }
    }

    public static LadderExport ParseJson(string json)
    {
        LadderExport? data;
        try
        {
            data = JsonSerializer.Deserialize<LadderExport>(json, JsonOptions);
        }
        catch (JsonException ex)
        {
            throw new ValidationException(new[] { $"导入文件不是有效的 JSON：{ex.Message}" });
        }

        if (data is null)
        {
            throw new ValidationException(new[] { "导入文件内容为空。" });
        }

        return data;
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
            ? _repo.ListTasks(new TaskQuery { Status = null }).ToDictionary(t => t.Id)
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
        if (mode == ImportMode.Replace && backupDir is not null && _repo.ListTasks(new TaskQuery { Status = null }).Count > 0)
        {
            var dir = Path.GetFullPath(backupDir);
            Directory.CreateDirectory(dir);
            result.BackupPath = Path.Combine(dir, $"pre-import-{_clock.UtcNow:yyyyMMdd-HHmmss}.sqlite");
            BackupDatabase(result.BackupPath);
        }

        using var connection = _db.Open();
        using var tx = connection.BeginTransaction();

        if (mode == ImportMode.Replace)
        {
            Exec(connection, tx, "DELETE FROM reminders; DELETE FROM task_occurrences; DELETE FROM tasks; DELETE FROM groups;");
        }

        var localGroups = _repo.ListGroups().ToDictionary(g => g.Id);
        var localTasks = _repo.ListTasks(new TaskQuery { Status = null }).ToDictionary(t => t.Id);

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
                    created_at, updated_at, completed_at, deleted_at, version)
                VALUES ($id, $type, $title, $group_id, $importance, $status, $start_at, $due_at, $is_all_day, $remind_at,
                    $duration_minutes, $time_zone_id, $repeat_rule, $repeat_series_id, $predecessor_id, $notes,
                    $created_at, $updated_at, $completed_at, $deleted_at, $version)
                ON CONFLICT(id) DO UPDATE SET
                    type = excluded.type, title = excluded.title, group_id = excluded.group_id,
                    importance = excluded.importance, status = excluded.status, start_at = excluded.start_at,
                    due_at = excluded.due_at, is_all_day = excluded.is_all_day, remind_at = excluded.remind_at,
                    duration_minutes = excluded.duration_minutes, time_zone_id = excluded.time_zone_id,
                    repeat_rule = excluded.repeat_rule, repeat_series_id = excluded.repeat_series_id,
                    predecessor_id = excluded.predecessor_id, notes = excluded.notes,
                    updated_at = excluded.updated_at, completed_at = excluded.completed_at,
                    deleted_at = excluded.deleted_at, version = excluded.version;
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

    private static void Exec(SqliteConnection connection, SqliteTransaction tx, string sql)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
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
