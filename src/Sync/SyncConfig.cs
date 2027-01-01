using System.Text.Json;

namespace ProjectLadder.Sync;

/// <summary>云同步配置（服务器地址/凭据/开关），持久化为 JSON 到应用数据目录。</summary>
public sealed class SyncConfig
{
    public string Provider { get; set; } = "webdav";   // webdav（坚果云等）/ github
    public string ServerUrl { get; set; } = string.Empty; // WebDAV 根目录，如 https://dav.jianguoyun.com/dav/
    public string UserName { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;  // 坚果云为「应用密码」；GitHub 为 PAT（fine-grained，仅 gist 或 repo 内容读写）
    public string RemoteFolder { get; set; } = "Project-Ladder";
    public bool AutoSync { get; set; } = false;

    public bool IsConfigured =>
        Provider switch
        {
            "github" => !string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password),
            _ => !string.IsNullOrWhiteSpace(ServerUrl) && !string.IsNullOrWhiteSpace(UserName) && !string.IsNullOrWhiteSpace(Password),
        };

    private static string? _cachedPath;

    public static SyncConfig Load(string path)
    {
        _cachedPath = path;
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<SyncConfig>(File.ReadAllText(path)) ?? new SyncConfig();
        }
        catch { }
        return new SyncConfig();
    }

    public void Save(string? path = null)
    {
        path ??= _cachedPath ?? throw new InvalidOperationException("未指定配置路径");
        File.WriteAllText(path, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}
