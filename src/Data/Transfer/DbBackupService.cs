using Microsoft.Data.Sqlite;
using ProjectLadder.Core;

namespace ProjectLadder.Data;

/// <summary>SQLite 数据库文件级备份与恢复（在线备份 API，不直接拷贝正在写入的库文件）。</summary>
public sealed class DbBackupService
{
    private readonly LadderDatabase _db;
    private readonly IClock _clock;

    public DbBackupService(LadderDatabase db, IClock? clock = null)
    {
        _db = db;
        _clock = clock ?? new SystemClock();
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

}
