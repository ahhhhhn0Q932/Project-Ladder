using System.Text.Json.Serialization;
using ProjectLadder.Core;

namespace ProjectLadder.Data;

/// <summary>可读 JSON 导出格式（版本 1）。字段即公开数据契约，开源后外部工具按此读写。</summary>
public sealed class LadderExport
{
    [JsonRequired]
    public int FormatVersion { get; set; } = 1;
    public string AppVersion { get; set; } = "0.1.0";
    public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.UtcNow;
    [JsonRequired]
    public List<Group> Groups { get; set; } = new();
    [JsonRequired]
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
