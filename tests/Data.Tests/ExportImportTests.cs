using ProjectLadder.Core;
using TaskStatus = ProjectLadder.Core.TaskStatus;
using ProjectLadder.Data;
using Xunit;

namespace ProjectLadder.Data.Tests;

public class ExportImportTests
{
    private const string Shanghai = "Asia/Shanghai";

    private static TaskItem Make(string title, Importance importance = Importance.II)
        => new()
        {
            Title = title,
            Importance = importance,
            TimeZoneId = Shanghai,
            DueAt = TimeUtil.FromLocalDate(new DateOnly(2026, 12, 20), TimeSpan.FromHours(18), Shanghai),
        };

    [Fact]
    public void Export_Clear_Import_RestoresEverything()
    {
        using var tmp = new TempDb();
        var group = tmp.App.AddGroup("工作");
        var t1 = tmp.App.Tasks.Add(Make("写周报", Importance.I));
        tmp.App.Tasks.MoveToGroup(t1.Id, group.Id);
        var t2 = tmp.App.Tasks.Add(Make("买牛奶"));
        t2.Notes = "两盒";
        tmp.App.Tasks.Update(t2);
        var t3 = tmp.App.Tasks.Add(Make("已删除的"));
        tmp.App.Tasks.MoveToTrash(t3.Id);
        var path = Path.Combine(tmp.Directory, "export.json");
        tmp.App.Backups.ExportJson(path);

        // 清空（replace 导入会先备份）
        var data = JsonTransfer.Parse(File.ReadAllText(path));
        var result = tmp.App.Backups.Import(data, ImportMode.Replace, Path.Combine(tmp.Directory, "backups"));
        Assert.NotNull(result.BackupPath);
        Assert.True(File.Exists(result.BackupPath));
        Assert.Equal(3, result.TasksImported);
        Assert.Equal(1, result.GroupsImported);

        tmp.Reopen();
        Assert.Equal(3, tmp.App.Tasks.List(new TaskQuery { Status = null, IncludeInbox = true }).Count);
        var restored = tmp.App.Tasks.Get(t1.Id)!;
        Assert.Equal("写周报", restored.Title);
        Assert.Equal(group.Id, restored.GroupId);
        Assert.Equal(Importance.I, restored.Importance);
        Assert.Equal("两盒", tmp.App.Tasks.Get(t2.Id)!.Notes);
        Assert.Equal(TaskStatus.Trashed, tmp.App.Tasks.Get(t3.Id)!.Status);
    }

    [Fact]
    public void ExportJson_IsReadableHumanJson()
    {
        using var tmp = new TempDb();
        tmp.App.Tasks.Add(Make("可读性"));
        var path = Path.Combine(tmp.Directory, "export.json");
        tmp.App.Backups.ExportJson(path);
        var text = File.ReadAllText(path);
        Assert.Contains("\"Title\"", text);
        Assert.Contains("可读性", text);
        Assert.Contains("\"FormatVersion\": 1", text);
    }

    [Fact]
    public void MergeImport_NewerTimestampWins()
    {
        using var tmp = new TempDb();
        var local = tmp.App.Tasks.Add(Make("本地标题"));
        var exported = tmp.App.Backups.Export();
        // 导出文件中的同 ID 任务更新时间更晚，应覆盖本地。
        exported.Tasks.Single().Title = "导出的新标题";
        exported.Tasks.Single().UpdatedAt = local.UpdatedAt.AddMinutes(1);
        var result = tmp.App.Backups.Import(exported, ImportMode.Merge);
        Assert.Equal(1, result.TasksImported);
        Assert.Equal("导出的新标题", tmp.App.Tasks.Get(local.Id)!.Title);

        // 反过来：本地更新时，较旧的导入被跳过。
        var stale = tmp.App.Backups.Export();
        stale.Tasks.Single().Title = "旧标题";
        stale.Tasks.Single().UpdatedAt = local.UpdatedAt.AddMinutes(-10);
        var skipped = tmp.App.Backups.Import(stale, ImportMode.Merge);
        Assert.Equal(1, skipped.TasksSkipped);
        Assert.Equal("导出的新标题", tmp.App.Tasks.Get(local.Id)!.Title);
    }

    [Fact]
    public void ImportPreflight_RejectsBrokenReferences_AndDuplicateIds()
    {
        using var tmp = new TempDb();
        var data = new LadderExport
        {
            Tasks = new List<TaskItem>
            {
                new() { Id = Ids.NewId(), Title = "引用不存在分组", GroupId = Ids.NewId(), TimeZoneId = Shanghai },
                new() { Id = Ids.NewId(), Title = " ", TimeZoneId = Shanghai },
            },
        };
        var preflight = tmp.App.Backups.Preflight(data, ImportMode.Replace);
        Assert.False(preflight.IsValid);
        Assert.True(preflight.Errors.Count >= 2);

        var dup = Make("重复");
        var dupData = new LadderExport { Tasks = new List<TaskItem> { dup, dup } };
        var preflightDup = tmp.App.Backups.Preflight(dupData, ImportMode.Replace);
        Assert.Contains(preflightDup.Errors, e => e.Contains("重复"));

        var withCycle = new LadderExport();
        var a = Make("A");
        var b = Make("B");
        a.Id = Ids.NewId();
        b.Id = Ids.NewId();
        a.PredecessorId = b.Id;
        b.PredecessorId = a.Id;
        withCycle.Tasks.Add(a);
        withCycle.Tasks.Add(b);
        Assert.Contains(tmp.App.Backups.Preflight(withCycle, ImportMode.Merge).Errors, e => e.Contains("循环"));
    }

    [Fact]
    public void Import_Invalid_Throws_AndDoesNotModifyLocalData()
    {
        using var tmp = new TempDb();
        var local = tmp.App.Tasks.Add(Make("本地的"));
        var bad = new LadderExport { Tasks = new List<TaskItem> { new() { Id = Ids.NewId(), Title = "", TimeZoneId = Shanghai } } };
        Assert.Throws<ValidationException>(() => tmp.App.Backups.Import(bad, ImportMode.Replace, Path.Combine(tmp.Directory, "b")));
        Assert.Equal("本地的", tmp.App.Tasks.Get(local.Id)!.Title);
    }

    [Fact]
    public void ImportMerge_KeepsLocalOtherTasks_AndAddsNewOnes()
    {
        using var tmp = new TempDb();
        var local = tmp.App.Tasks.Add(Make("本地任务"));
        var data = new LadderExport { Tasks = new List<TaskItem> { Make("导入任务") } };
        var result = tmp.App.Backups.Import(data, ImportMode.Merge);
        Assert.Equal(1, result.TasksImported);
        Assert.Equal(2, tmp.App.Tasks.List().Count);
        Assert.NotNull(tmp.App.Tasks.Get(local.Id));
    }

    [Fact]
    public void Backup_AndRestoreDatabase_Roundtrip()
    {
        using var tmp = new TempDb();
        tmp.App.Tasks.Add(Make("备份前"));
        var backup = Path.Combine(tmp.Directory, "backup.sqlite");
        tmp.App.DbBackup.BackupDatabase(backup);
        tmp.App.Tasks.Add(Make("备份后新增"));
        Assert.Equal(2, tmp.App.Tasks.List().Count);

        DbBackupService.ValidateSqliteBackup(backup);
        var safety = Path.Combine(tmp.Directory, "safety.sqlite");
        tmp.App.DbBackup.RestoreDatabase(backup, safety);
        Assert.True(File.Exists(safety));

        tmp.Reopen();
        var titles = tmp.App.Tasks.List().Select(t => t.Title).ToArray();
        Assert.Equal(new[] { "备份前" }, titles);
    }

    [Fact]
    public void RestoreDatabase_RejectsCorruptBackup_AndKeepsCurrentData()
    {
        using var tmp = new TempDb();
        tmp.App.Tasks.Add(Make("不能丢"));
        var corrupt = Path.Combine(tmp.Directory, "corrupt.sqlite");
        File.WriteAllText(corrupt, "not a sqlite database");
        Assert.ThrowsAny<Exception>(() => tmp.App.DbBackup.RestoreDatabase(corrupt));
        Assert.Single(tmp.App.Tasks.List());
    }

    [Fact]
    public void RestoreDatabase_RejectsNonLadderSqlite_WithValidationError()
    {
        using var tmp = new TempDb();
        var foreign = Path.Combine(tmp.Directory, "foreign.sqlite");
        using (var conn = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={foreign}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "CREATE TABLE x(a INTEGER);";
            cmd.ExecuteNonQuery();
        }

        var ex = Assert.Throws<ValidationException>(() => tmp.App.DbBackup.RestoreDatabase(foreign));
        Assert.Contains("版本", ex.Message);
    }

    [Fact]
    public void ParseJson_Invalid_ThrowsValidation()
    {
        Assert.Throws<ValidationException>(() => JsonTransfer.Parse("{not json"));
        Assert.Throws<ValidationException>(() => JsonTransfer.Parse("null"));
    }

    [Fact]
    public void Import_withPredecessorChain_WorksRegardlessOfOrder()
    {
        using var tmp = new TempDb();
        var pred = Make("前置");
        pred.Id = Ids.NewId();
        var succ = Make("后继");
        succ.Id = Ids.NewId();
        succ.PredecessorId = pred.Id;
        var data = new LadderExport { Tasks = new List<TaskItem> { succ, pred } };
        var result = tmp.App.Backups.Import(data, ImportMode.Merge);
        Assert.Equal(2, result.TasksImported);
        var loaded = tmp.App.Tasks.Get(succ.Id)!;
        Assert.Equal(pred.Id, loaded.PredecessorId);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"FormatVersion":1,"Tasks":[]}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[],"Tasks":null}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[null],"Tasks":[]}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[],"Tasks":[null]}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[],"Tasks":[{"Id":null,"Title":"a"}]}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[],"Tasks":[{"Title":"遗漏 ID"}]}""")]
    [InlineData("""{"FormatVersion":1,"Groups":[{"Name":"遗漏 ID"}],"Tasks":[]}""")]
    public void Replace_MalformedExportIsRejectedBeforeAnyWrite(string json)
    {
        using var tmp = new TempDb();
        var local = tmp.App.Tasks.Add(Make("保留"));
        Assert.Throws<ValidationException>(() =>
            tmp.App.Backups.Import(JsonTransfer.Parse(json), ImportMode.Replace, tmp.Directory));
        Assert.Equal("保留", tmp.App.Tasks.Get(local.Id)!.Title);
    }

    [Fact]
    public void Replace_ReverseThreeLevelChainAndGroupOnlyBackup()
    {
        using var tmp = new TempDb();
        tmp.App.AddGroup("尚未添加任务");
        var first = Make("第一步");
        var second = Make("第二步");
        var last = Make("第三步");
        last.PredecessorId = second.Id;
        second.PredecessorId = first.Id;
        var data = new LadderExport { Tasks = new() { last, second, first } };
        var result = tmp.App.Backups.Import(data, ImportMode.Replace, tmp.Directory);
        Assert.Equal(3, result.TasksImported);
        Assert.Equal(second.Id, tmp.App.Tasks.Get(last.Id)!.PredecessorId);
        Assert.Equal(first.Id, tmp.App.Tasks.Get(second.Id)!.PredecessorId);
        Assert.True(File.Exists(result.BackupPath));
        using var backup = new LadderApp(result.BackupPath!);
        Assert.Equal("尚未添加任务", Assert.Single(backup.Tasks.ListGroups()).Name);
    }

    [Fact]
    public void Merge_RejectsCycleThroughLocalTask_ButIgnoresStaleUpdate()
    {
        using var tmp = new TempDb();
        var a = tmp.App.Tasks.Add(Make("A"));
        var b = Make("B");
        b.PredecessorId = a.Id;
        tmp.App.Tasks.Add(b);
        var edit = tmp.App.Tasks.Get(a.Id)!;
        edit.PredecessorId = b.Id;
        var data = new LadderExport { Tasks = new() { edit } };
        // 时间相同时保留本地 A，仍然无环。
        Assert.True(tmp.App.Backups.Preflight(data, ImportMode.Merge).IsValid);
        edit.UpdatedAt = a.UpdatedAt.AddMinutes(1);
        var ex = Assert.Throws<ValidationException>(() => tmp.App.Backups.Import(data, ImportMode.Merge));
        Assert.Contains("循环", ex.Message);
        Assert.Null(tmp.App.Tasks.Get(a.Id)!.PredecessorId);
    }
}
