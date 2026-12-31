using System.Globalization;
using Microsoft.Data.Sqlite;
using ProjectLadder.Core;
using TaskStatus = ProjectLadder.Core.TaskStatus;

namespace ProjectLadder.Data;

/// <summary>SQLite 仓储实现。所有 SQL 只出现在这一层，其他层经 <see cref="ITaskRepository"/> 访问。</summary>
public sealed class SqliteTaskRepository : ITaskRepository
{
    private readonly LadderDatabase _db;
    private readonly Core.IClock _clock;

    public SqliteTaskRepository(LadderDatabase db, Core.IClock? clock = null)
    {
        _db = db;
        _clock = clock ?? new SystemClock();
    }

    private const string TaskColumns =
        "id, type, title, group_id, importance, status, start_at, due_at, is_all_day, remind_at, " +
        "duration_minutes, time_zone_id, repeat_rule, repeat_series_id, predecessor_id, notes, " +
        "created_at, updated_at, completed_at, deleted_at, version, inbox_state";

    public IReadOnlyList<TaskItem> ListTasks(TaskQuery? query = null)
    {
        query ??= new TaskQuery();
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        var sql = $"SELECT {TaskColumns} FROM tasks WHERE 1 = 1";
        if (query.Status is { } status)
        {
            sql += " AND status = $status";
            cmd.Parameters.AddWithValue("$status", (int)status);
        }

        if (query.GroupId is not null)
        {
            sql += " AND group_id = $group";
            cmd.Parameters.AddWithValue("$group", query.GroupId);
        }
        else if (query.UngroupedOnly)
        {
            sql += " AND group_id IS NULL";
        }

        if (query.InboxOnly)
        {
            sql += " AND inbox_state = $inbox";
            cmd.Parameters.AddWithValue("$inbox", (int)InboxState.Inbox);
        }
        else if (!query.IncludeInbox)
        {
            sql += " AND inbox_state <> $inbox";
            cmd.Parameters.AddWithValue("$inbox", (int)InboxState.Inbox);
        }

        if (!query.IncludeNotes)
        {
            sql += " AND type <> $noteType";
            cmd.Parameters.AddWithValue("$noteType", (int)TaskType.Note);
        }

        if (query.Quadrant is { } quadrant)
        {
            var importance = (int)ImportanceOf(quadrant);
            sql += " AND importance = $importance";
            cmd.Parameters.AddWithValue("$importance", importance);
        }

        cmd.CommandText = sql;
        var results = new List<TaskItem>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            var task = ReadTask(reader);
            if (query.LocalDate is { } localDate)
            {
                var taskDate = task.DueAt is not null ? task.LocalDueDate : task.LocalStartDate;
                if (taskDate != localDate)
                {
                    continue;
                }
            }

            if (!string.IsNullOrWhiteSpace(query.SearchText))
            {
                var needle = query.SearchText.Trim();
                if (task.Title.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0
                    && task.Notes.IndexOf(needle, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    continue;
                }
            }

            results.Add(task);
        }

        return results
            .OrderBy(t => t.DueAt is null ? 1 : 0)
            .ThenBy(t => t.DueAt)
            .ThenBy(t => (int)t.Importance)
            .ThenBy(t => t.CreatedAt)
            .ToList();
    }

    public TaskItem? GetTask(string id)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"SELECT {TaskColumns} FROM tasks WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadTask(reader) : null;
    }

    public void InsertTask(TaskItem task)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = $"""
            INSERT INTO tasks ({TaskColumns}) VALUES (
                $id, $type, $title, $group_id, $importance, $status, $start_at, $due_at, $is_all_day, $remind_at,
                $duration_minutes, $time_zone_id, $repeat_rule, $repeat_series_id, $predecessor_id, $notes,
                $created_at, $updated_at, $completed_at, $deleted_at, $version, $inbox_state);
            """;
        BindTask(cmd, task);
        cmd.ExecuteNonQuery();
    }

    public void UpdateTask(TaskItem task)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE tasks SET
                type = $type, title = $title, group_id = $group_id, importance = $importance, status = $status,
                start_at = $start_at, due_at = $due_at, is_all_day = $is_all_day, remind_at = $remind_at,
                duration_minutes = $duration_minutes, time_zone_id = $time_zone_id, repeat_rule = $repeat_rule,
                repeat_series_id = $repeat_series_id, predecessor_id = $predecessor_id, notes = $notes,
                updated_at = $updated_at, completed_at = $completed_at, deleted_at = $deleted_at, version = $version, inbox_state = $inbox_state
            WHERE id = $id;
            """;
        BindTask(cmd, task);
        cmd.ExecuteNonQuery();
    }

    public bool DeleteTaskPermanently(string id)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM tasks WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public IReadOnlyList<Group> ListGroups()
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, name, sort_order, color, icon, created_at, updated_at, version FROM groups ORDER BY sort_order, created_at;";
        var list = new List<Group>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadGroup(reader));
        }

        return list;
    }

    public Group? GetGroup(string id)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, name, sort_order, color, icon, created_at, updated_at, version FROM groups WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? ReadGroup(reader) : null;
    }

    public void InsertGroup(Group group)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO groups (id, name, sort_order, color, icon, created_at, updated_at, version)
            VALUES ($id, $name, $sort_order, $color, $icon, $created_at, $updated_at, $version);
            """;
        BindGroup(cmd, group);
        cmd.ExecuteNonQuery();
    }

    public void UpdateGroup(Group group)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE groups SET name = $name, sort_order = $sort_order, color = $color, icon = $icon, updated_at = $updated_at, version = $version
            WHERE id = $id;
            """;
        BindGroup(cmd, group);
        cmd.ExecuteNonQuery();
    }

    public bool DeleteGroup(string id)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM groups WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    public IReadOnlyList<TaskOccurrence> ListOccurrences(string taskId)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT id, task_id, occurrence_at, status, overrides, created_at, updated_at, version
            FROM task_occurrences WHERE task_id = $task ORDER BY occurrence_at;
            """;
        cmd.Parameters.AddWithValue("$task", taskId);
        var list = new List<TaskOccurrence>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new TaskOccurrence
            {
                Id = reader.GetString(0),
                TaskId = reader.GetString(1),
                OccurrenceAt = TimeUtil.FromDb(reader.GetString(2))!.Value,
                Status = (OccurrenceStatus)reader.GetInt32(3),
                Overrides = reader.IsDBNull(4) ? null : reader.GetString(4),
                CreatedAt = TimeUtil.FromDb(reader.GetString(5))!.Value,
                UpdatedAt = TimeUtil.FromDb(reader.GetString(6))!.Value,
                Version = reader.GetInt64(7),
            });
        }

        return list;
    }

    public void UpsertOccurrence(TaskOccurrence occurrence)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO task_occurrences (id, task_id, occurrence_at, status, overrides, created_at, updated_at, version)
            VALUES ($id, $task_id, $occurrence_at, $status, $overrides, $created_at, $updated_at, $version)
            ON CONFLICT(task_id, occurrence_at) DO UPDATE SET
                status = excluded.status, overrides = excluded.overrides,
                updated_at = excluded.updated_at, version = excluded.version;
            """;
        cmd.Parameters.AddWithValue("$id", occurrence.Id);
        cmd.Parameters.AddWithValue("$task_id", occurrence.TaskId);
        cmd.Parameters.AddWithValue("$occurrence_at", TimeUtil.ToDbRequired(occurrence.OccurrenceAt));
        cmd.Parameters.AddWithValue("$status", (int)occurrence.Status);
        cmd.Parameters.AddWithValue("$overrides", (object?)occurrence.Overrides ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created_at", TimeUtil.ToDbRequired(occurrence.CreatedAt));
        cmd.Parameters.AddWithValue("$updated_at", TimeUtil.ToDbRequired(occurrence.UpdatedAt));
        cmd.Parameters.AddWithValue("$version", occurrence.Version);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<Reminder> ListReminders(string? taskId = null)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT id, task_id, occurrence_id, trigger_at, status, notification_id, created_at, updated_at, version FROM reminders"
            + (taskId is null ? " ORDER BY trigger_at;" : " WHERE task_id = $task ORDER BY trigger_at;");
        if (taskId is not null)
        {
            cmd.Parameters.AddWithValue("$task", taskId);
        }

        var list = new List<Reminder>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(new Reminder
            {
                Id = reader.GetString(0),
                TaskId = reader.GetString(1),
                OccurrenceId = reader.IsDBNull(2) ? null : reader.GetString(2),
                TriggerAt = TimeUtil.FromDb(reader.GetString(3))!.Value,
                Status = (ReminderStatus)reader.GetInt32(4),
                NotificationId = reader.IsDBNull(5) ? null : reader.GetString(5),
                CreatedAt = TimeUtil.FromDb(reader.GetString(6))!.Value,
                UpdatedAt = TimeUtil.FromDb(reader.GetString(7))!.Value,
                Version = reader.GetInt64(8),
            });
        }

        return list;
    }

    public void InsertReminder(Reminder reminder)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO reminders (id, task_id, occurrence_id, trigger_at, status, notification_id, created_at, updated_at, version)
            VALUES ($id, $task_id, $occurrence_id, $trigger_at, $status, $notification_id, $created_at, $updated_at, $version);
            """;
        BindReminder(cmd, reminder);
        cmd.ExecuteNonQuery();
    }

    public void UpdateReminder(Reminder reminder)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE reminders SET task_id = $task_id, occurrence_id = $occurrence_id, trigger_at = $trigger_at,
                status = $status, notification_id = $notification_id, updated_at = $updated_at, version = $version
            WHERE id = $id;
            """;
        BindReminder(cmd, reminder);
        cmd.ExecuteNonQuery();
    }

    public long CurrentVersion()
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT COALESCE(MAX(v), 0) FROM (
                SELECT MAX(version) AS v FROM tasks
                UNION ALL SELECT MAX(version) AS v FROM groups
                UNION ALL SELECT MAX(version) AS v FROM reminders
                UNION ALL SELECT MAX(version) AS v FROM task_occurrences
            );
            """;
        return Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public void AppendChange(string entityType, string entityId, string operation, string? fieldChangesJson, long version)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO change_log (entity_type, entity_id, operation, field_changes, version, created_at)
            VALUES ($type, $id, $op, $changes, $version, $now);
            """;
        cmd.Parameters.AddWithValue("$type", entityType);
        cmd.Parameters.AddWithValue("$id", entityId);
        cmd.Parameters.AddWithValue("$op", operation);
        cmd.Parameters.AddWithValue("$changes", (object?)fieldChangesJson ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$version", version);
        cmd.Parameters.AddWithValue("$now", TimeUtil.ToDbRequired(_clock.UtcNow));
        cmd.ExecuteNonQuery();
    }

    /// <summary>写一条 AI 审计记录（不记录敏感内容明文）。</summary>
    public void AppendAudit(string? tokenId, string operation, string? targetEntity, string? result)
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "INSERT INTO ai_audit (called_at, token_id, operation, target_entity, result) VALUES ($at, $tok, $op, $target, $result);";
        cmd.Parameters.AddWithValue("$at", TimeUtil.ToDbRequired(_clock.UtcNow));
        cmd.Parameters.AddWithValue("$tok", (object?)tokenId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$op", operation);
        cmd.Parameters.AddWithValue("$target", (object?)targetEntity ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$result", (object?)result ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<(long Version, string EntityType, string EntityId, string Operation, string CreatedAt)> ListChangeLog()
    {
        using var connection = _db.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT version, entity_type, entity_id, operation, created_at FROM change_log ORDER BY id;";
        var list = new List<(long, string, string, string, string)>();
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add((reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4)));
        }

        return list;
    }

    private static Importance ImportanceOf(Quadrant quadrant) => quadrant switch
    {
        Quadrant.UrgentImportant => Importance.I,
        Quadrant.ImportantNotUrgent => Importance.II,
        Quadrant.UrgentNotImportant => Importance.III,
        _ => Importance.IV,
    };

    private static TaskItem ReadTask(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Type = (TaskType)reader.GetInt32(1),
        Title = reader.GetString(2),
        GroupId = reader.IsDBNull(3) ? null : reader.GetString(3),
        Importance = (Importance)reader.GetInt32(4),
        Status = (TaskStatus)reader.GetInt32(5),
        StartAt = TimeUtil.FromDb(reader.IsDBNull(6) ? null : reader.GetString(6)),
        DueAt = TimeUtil.FromDb(reader.IsDBNull(7) ? null : reader.GetString(7)),
        IsAllDay = reader.GetInt32(8) != 0,
        RemindAt = TimeUtil.FromDb(reader.IsDBNull(9) ? null : reader.GetString(9)),
        DurationMinutes = reader.IsDBNull(10) ? null : reader.GetInt32(10),
        TimeZoneId = reader.GetString(11),
        RepeatRule = RepeatRule.FromJson(reader.IsDBNull(12) ? null : reader.GetString(12)),
        RepeatSeriesId = reader.IsDBNull(13) ? null : reader.GetString(13),
        PredecessorId = reader.IsDBNull(14) ? null : reader.GetString(14),
        Notes = reader.GetString(15),
        CreatedAt = TimeUtil.FromDb(reader.GetString(16))!.Value,
        UpdatedAt = TimeUtil.FromDb(reader.GetString(17))!.Value,
        CompletedAt = TimeUtil.FromDb(reader.IsDBNull(18) ? null : reader.GetString(18)),
        DeletedAt = TimeUtil.FromDb(reader.IsDBNull(19) ? null : reader.GetString(19)),
        Version = reader.GetInt64(20),
        InboxState = (InboxState)reader.GetInt32(21),
    };

    private static Group ReadGroup(SqliteDataReader reader) => new()
    {
        Id = reader.GetString(0),
        Name = reader.GetString(1),
        SortOrder = reader.GetInt32(2),
        Color = reader.IsDBNull(3) ? null : reader.GetString(3),
        Icon = reader.IsDBNull(4) ? null : reader.GetString(4),
        CreatedAt = TimeUtil.FromDb(reader.GetString(5))!.Value,
        UpdatedAt = TimeUtil.FromDb(reader.GetString(6))!.Value,
        Version = reader.GetInt64(7),
    };

    private static void BindTask(SqliteCommand cmd, TaskItem task)
    {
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
    }

    private static void BindGroup(SqliteCommand cmd, Group group)
    {
        cmd.Parameters.AddWithValue("$id", group.Id);
        cmd.Parameters.AddWithValue("$name", group.Name);
        cmd.Parameters.AddWithValue("$sort_order", group.SortOrder);
        cmd.Parameters.AddWithValue("$color", (object?)group.Color ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$icon", (object?)group.Icon ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created_at", TimeUtil.ToDbRequired(group.CreatedAt));
        cmd.Parameters.AddWithValue("$updated_at", TimeUtil.ToDbRequired(group.UpdatedAt));
        cmd.Parameters.AddWithValue("$version", group.Version);
    }

    private static void BindReminder(SqliteCommand cmd, Reminder reminder)
    {
        cmd.Parameters.AddWithValue("$id", reminder.Id);
        cmd.Parameters.AddWithValue("$task_id", reminder.TaskId);
        cmd.Parameters.AddWithValue("$occurrence_id", (object?)reminder.OccurrenceId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$trigger_at", TimeUtil.ToDbRequired(reminder.TriggerAt));
        cmd.Parameters.AddWithValue("$status", (int)reminder.Status);
        cmd.Parameters.AddWithValue("$notification_id", (object?)reminder.NotificationId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$created_at", TimeUtil.ToDbRequired(reminder.CreatedAt));
        cmd.Parameters.AddWithValue("$updated_at", TimeUtil.ToDbRequired(reminder.UpdatedAt));
        cmd.Parameters.AddWithValue("$version", reminder.Version);
    }
}
