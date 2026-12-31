using Microsoft.Data.Sqlite;
using ProjectLadder.Core;
using TaskStatus = ProjectLadder.Core.TaskStatus;
using ProjectLadder.Data;
using Xunit;

namespace ProjectLadder.Data.Tests;

public class InboxPersistenceTests
{
    [Fact]
    public void NewDatabase_IsSchemaVersion2_AndPersistsInboxFields()
    {
        using var tmp = new TempDb();
        using (var conn = tmp.App.Database.Open())
        {
            Assert.Equal(3, LadderDatabase.CurrentSchemaVersion(conn));
        }

        var item = tmp.App.Inbox.CaptureNote("旧点子想法", "Asia/Shanghai");
        tmp.Reopen();
        var loaded = tmp.App.Inbox.ListInbox();
        Assert.Single(loaded);
        Assert.Equal(item.Id, loaded[0].Id);
        Assert.Equal(InboxState.Inbox, loaded[0].InboxState);
        Assert.Empty(tmp.App.Tasks.List(new TaskQuery { Status = TaskStatus.Open }));
    }

    [Fact]
    public void Migration_FromV1Database_UpgradesWithoutLosingData()
    {
        using var tmp = new TempDb();
        var existing = tmp.App.Tasks.Add(new TaskItem { Title = "已有任务", TimeZoneId = "UTC" });

        // 手动把库降回 v1（删除 inbox_state 列模拟旧库）
        using (var conn = tmp.App.Database.Open())
        {
            using var tx = conn.BeginTransaction();
            void Exec(string sql)
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                cmd.ExecuteNonQuery();
            }

            Exec("PRAGMA foreign_keys=OFF;");
            Exec("DROP INDEX IF EXISTS ix_tasks_inbox;");
            Exec("ALTER TABLE tasks DROP COLUMN inbox_state;");
            Exec("ALTER TABLE groups DROP COLUMN icon;");
            Exec("PRAGMA user_version = 1;");
            tx.Commit();
        }

        // 重开触发 v1 -> v2 迁移
        tmp.Reopen();
        var kept = tmp.App.Tasks.Get(existing.Id)!;
        Assert.Equal("已有任务", kept.Title);
        Assert.Equal(InboxState.Normal, kept.InboxState);

        var inboxItem = tmp.App.Inbox.CaptureNote("迁移后收集", "UTC");
        Assert.Equal(inboxItem.Id, Assert.Single(tmp.App.Inbox.ListInbox()).Id);
    }

    [Fact]
    public void ExportImport_PreservesInboxState()
    {
        using var tmp = new TempDb();
        var item = tmp.App.Inbox.CaptureNote("导出的点子", "Asia/Shanghai");
        var exported = tmp.App.Backups.Export();
        Assert.Single(exported.Tasks);

        tmp.App.Backups.Import(exported, ImportMode.Replace, null);
        tmp.Reopen();
        var restored = tmp.App.Tasks.Get(item.Id)!;
        Assert.Equal(InboxState.Inbox, restored.InboxState);
        Assert.Single(tmp.App.Inbox.ListInbox());
    }
}
