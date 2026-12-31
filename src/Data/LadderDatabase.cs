using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ProjectLadder.Data;

/// <summary>SQLite 数据库封装：打开连接时启用外键与 WAL，并按 PRAGMA user_version 做顺序迁移。</summary>
public sealed class LadderDatabase : IDisposable
{
    private readonly string _connectionString;

    public LadderDatabase(string databasePath)
    {
        DatabasePath = Path.GetFullPath(databasePath);
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        SQLitePCL.Batteries_V2.Init();
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            ForeignKeys = true,
            Pooling = false,
        }.ToString();

        using var connection = Open();
        Migrate(connection);
    }

    public string DatabasePath { get; }

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL; PRAGMA busy_timeout = 5000;";
        cmd.ExecuteNonQuery();
        return connection;
    }

    public static IReadOnlyList<string> MigrationScripts { get; } = new[]
    {
        // v1：阶段 1 本地 MVP 的全部表。
        """
        CREATE TABLE IF NOT EXISTS groups (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            sort_order INTEGER NOT NULL DEFAULT 0,
            color TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            version INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS tasks (
            id TEXT PRIMARY KEY,
            type INTEGER NOT NULL,
            title TEXT NOT NULL,
            group_id TEXT NULL REFERENCES groups(id) ON DELETE SET NULL,
            importance INTEGER NOT NULL,
            status INTEGER NOT NULL,
            start_at TEXT NULL,
            due_at TEXT NULL,
            is_all_day INTEGER NOT NULL DEFAULT 0,
            remind_at TEXT NULL,
            duration_minutes INTEGER NULL,
            time_zone_id TEXT NOT NULL DEFAULT 'UTC',
            repeat_rule TEXT NULL,
            repeat_series_id TEXT NULL,
            predecessor_id TEXT NULL REFERENCES tasks(id) ON DELETE SET NULL,
            notes TEXT NOT NULL DEFAULT '',
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            completed_at TEXT NULL,
            deleted_at TEXT NULL,
            version INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_tasks_status_due ON tasks(status, due_at);
        CREATE INDEX IF NOT EXISTS ix_tasks_group ON tasks(group_id);
        CREATE INDEX IF NOT EXISTS ix_tasks_series ON tasks(repeat_series_id);

        CREATE TABLE IF NOT EXISTS task_occurrences (
            id TEXT PRIMARY KEY,
            task_id TEXT NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
            occurrence_at TEXT NOT NULL,
            status INTEGER NOT NULL DEFAULT 0,
            overrides TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            version INTEGER NOT NULL,
            UNIQUE(task_id, occurrence_at)
        );

        CREATE TABLE IF NOT EXISTS reminders (
            id TEXT PRIMARY KEY,
            task_id TEXT NOT NULL REFERENCES tasks(id) ON DELETE CASCADE,
            occurrence_id TEXT NULL REFERENCES task_occurrences(id) ON DELETE CASCADE,
            trigger_at TEXT NOT NULL,
            status INTEGER NOT NULL DEFAULT 0,
            notification_id TEXT NULL,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            version INTEGER NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_reminders_trigger ON reminders(status, trigger_at);

        CREATE TABLE IF NOT EXISTS sync_meta (
            key TEXT PRIMARY KEY,
            value TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS change_log (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            entity_type TEXT NOT NULL,
            entity_id TEXT NOT NULL,
            operation TEXT NOT NULL,
            field_changes TEXT NULL,
            version INTEGER NOT NULL,
            created_at TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS ix_change_log_version ON change_log(version);

        CREATE TABLE IF NOT EXISTS ai_audit (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            called_at TEXT NOT NULL,
            token_id TEXT NULL,
            operation TEXT NOT NULL,
            target_entity TEXT NULL,
            result TEXT NULL
        );
        """,

        // v2：收集箱字段（inbox_state：0=普通 1=收集中 2=已整理）。老库原地升级，不丢数据。
        """
        ALTER TABLE tasks ADD COLUMN inbox_state INTEGER NOT NULL DEFAULT 0;
        CREATE INDEX IF NOT EXISTS ix_tasks_inbox ON tasks(inbox_state, status, created_at);
        """,

        // v3：分组图标（emoji 或字符，可空；颜色复用已有 color 列）。老库原地升级。
        """
        ALTER TABLE groups ADD COLUMN icon TEXT NULL;
        """,
    };

    public static int CurrentSchemaVersion(SqliteConnection connection)
    {
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public static void Migrate(SqliteConnection connection)
    {
        var version = CurrentSchemaVersion(connection);
        if (version > MigrationScripts.Count)
        {
            throw new InvalidOperationException(
                $"数据库版本 {version} 高于当前程序支持的 {MigrationScripts.Count}，请先升级程序，不要用旧版本打开新数据库。");
        }

        for (var i = version; i < MigrationScripts.Count; i++)
        {
            using var tx = connection.BeginTransaction();
            using (var cmd = connection.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = MigrationScripts[i];
                cmd.ExecuteNonQuery();
            }

            using (var setVersion = connection.CreateCommand())
            {
                setVersion.Transaction = tx;
                setVersion.CommandText = $"PRAGMA user_version = {i + 1};";
                setVersion.ExecuteNonQuery();
            }

            tx.Commit();
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
    }
}
