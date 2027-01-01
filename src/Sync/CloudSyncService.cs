using ProjectLadder.Data;

namespace ProjectLadder.Sync;

/// <summary>
/// 云同步服务：把本地 JSON 导出上传到云端（WebDAV/GitHub），下载远端并在本地较新时合并。
/// 冲突策略：导出文件内每条记录带 UpdatedAt 与 Version；合并走 ImportExportService.Preflight + Import(Merge)，
/// 本地 UpdatedAt 较新的记录自动保留，两侧同版本跳过 —— 与导入 UI 同一套规则。
/// </summary>
public sealed class CloudSyncService
{
    private readonly LadderApp _app;
    private readonly SyncConfig _config;

    public CloudSyncService(LadderApp app, SyncConfig config)
    {
        _app = app;
        _config = config;
    }

    private WebDavClient? NewDav() => _config.IsConfigured
        ? new WebDavClient(_config.ServerUrl, _config.UserName, _config.Password)
        : null;

    private string RemoteDir => "/" + _config.RemoteFolder.Trim('/');
    private string RemoteJsonPath => RemoteDir + "/ladder-export.json";
    private string RemoteMetaPath => RemoteDir + "/sync-meta.json";

    /// <summary>测试连接（WebDAV 探测目录；GitHub 拉取 gist 或用户信息）。</summary>
    public async Task<string> TestConnectionAsync()
    {
        if (!_config.IsConfigured) return "未配置完整：需要服务器地址、用户名和应用密码。";
        if (_config.Provider == "github")
        {
            try
            {
                using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("Project-Ladder/0.1");
                http.DefaultRequestHeaders.Authorization =
                    new System.Net.Http.Headers.AuthenticationHeaderValue("token", _config.Password);
                var resp = await http.GetAsync("https://api.github.com/gists?per_page=1");
                return resp.IsSuccessStatusCode
                    ? $"GitHub 连接成功：{(await resp.Content.ReadAsStringAsync())[..60]}…"
                    : $"GitHub 认证失败：{(int)resp.StatusCode}（检查 PAT 是否有效、是否勾选对应权限）";
            }
            catch (Exception ex) { return $"GitHub 连接失败：{ex.Message}"; }
        }
        var dav = NewDav()!;
        return await dav.ProbeAsync(RemoteDir)
            ? "WebDAV 连接成功。"
            : "WebDAV 目录暂不可访问（首次使用属正常，上传时会自动创建）。";
    }

    /// <summary>导出本地数据并上传云端。</summary>
    public async Task<string> PushAsync()
    {
        var stamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        int g = 0, t = 0;
        string json;
        var tmp = Path.Combine(Path.GetTempPath(), $"ladder-sync-{Guid.NewGuid():N}.json");
        try
        {
            // 导出用临时文件（复用 JSON v1 导出），再读回字符串上传
            _app.Backups.ExportJson(tmp);
            json = await File.ReadAllTextAsync(tmp);
            var pre = _app.Backups.Preflight(ProjectLadder.Data.JsonTransfer.Parse(json), ImportMode.Merge);
            g = pre.GroupCount; t = pre.TaskCount;
        }
        finally
        {
            try { File.Delete(tmp); } catch { }
        }

        if (_config.Provider == "github")
        {
            return await PushGistAsync(json, stamp, g, t);
        }

        var dav = NewDav()!;
        await dav.EnsureDirectoryAsync(RemoteDir);
        await dav.PutTextAsync(RemoteJsonPath, json);
        await dav.PutTextAsync(RemoteMetaPath,
            System.Text.Json.JsonSerializer.Serialize(new { pushedAt = stamp, groups = g, tasks = t, device = Environment.MachineName }));

        return $"已上传：{g} 个分组、{t} 条任务（{stamp}）。";
    }

    /// <summary>下载云端导出并合并到本地（本地较新的记录自动保留）。</summary>
    public async Task<string> PullAsync()
    {
        if (_config.Provider == "github")
            return await PullGistAsync();

        var dav = NewDav()!;
        var json = await dav.GetTextAsync(RemoteJsonPath);
        if (string.IsNullOrWhiteSpace(json)) return "云端还没有备份数据。请先在其他设备上传。";

        var data = ProjectLadder.Data.JsonTransfer.Parse(json);
        var pre = _app.Backups.Preflight(data, ImportMode.Merge);
        if (!pre.IsValid)
            throw new InvalidOperationException("云端文件预检未通过：" + string.Join("；", pre.Errors.Take(3)));

        var r = _app.Backups.Import(data, ImportMode.Merge);
        return $"已合并：写入 {r.TasksImported} 条，本地较新保留 {r.TasksSkipped} 条。";
    }

    private const string GistFileName = "project-ladder-sync.json";

    private HttpClient CreateGitHubHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Project-Ladder/0.1");
        http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        http.DefaultRequestHeaders.Authorization =
            new System.Net.Http.Headers.AuthenticationHeaderValue("token", _config.Password);
        return http;
    }

    private async Task<string> FindMyGistIdAsync(HttpClient http)
    {
        using var resp = await http.GetAsync("https://api.github.com/gists?per_page=100");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub 连接失败：{(int)resp.StatusCode}（检查 Token 是否有效、是否有 gist 权限）");
        var body = await resp.Content.ReadAsStringAsync();
        using var doc = System.Text.Json.JsonDocument.Parse(body);
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("files", out var files)
                && files.TryGetProperty(GistFileName, out _))
            {
                return item.GetProperty("id").GetString() ?? string.Empty;
            }
        }
        return string.Empty;
    }

    private async Task<string> PushGistAsync(string json, string stamp, int groupCount, int taskCount)
    {
        using var http = CreateGitHubHttp();
        var gistId = await FindMyGistIdAsync(http);
        var contentObj = new
        {
            description = $"Project-Ladder backup ({stamp}, {taskCount} tasks)",
            @public = false,
            files = new Dictionary<string, object> { [GistFileName] = new { content = json } },
        };
        using var req = string.IsNullOrEmpty(gistId)
            ? new HttpRequestMessage(HttpMethod.Post, "https://api.github.com/gists")
            : new HttpRequestMessage(HttpMethod.Patch, $"https://api.github.com/gists/{gistId}");
        req.Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(contentObj),
            System.Text.Encoding.UTF8, "application/json");
        using var resp = await http.SendAsync(req);
        if (!resp.IsSuccessStatusCode)
        {
            var b = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"GitHub Gist 上传失败：{(int)resp.StatusCode} {b[..Math.Min(160, b.Length)]}");
        }
        return $"已上传到 GitHub Gist：{groupCount} 个分组、{taskCount} 条任务（{stamp}）。";
    }

    private async Task<string> PullGistAsync()
    {
        using var http = CreateGitHubHttp();
        var gistId = await FindMyGistIdAsync(http);
        if (string.IsNullOrEmpty(gistId))
            return "云端还没有 Gist 备份数据。请先在其他设备上传。";

        using var resp = await http.GetAsync($"https://api.github.com/gists/{gistId}");
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"GitHub Gist 下载失败：{(int)resp.StatusCode}");
        var body = await resp.Content.ReadAsStringAsync();
        using var doc = System.Text.Json.JsonDocument.Parse(body);
        if (!doc.RootElement.TryGetProperty("files", out var files)
            || !files.TryGetProperty(GistFileName, out var f)
            || !f.TryGetProperty("content", out var c))
            return "Gist 中没有找到同步文件。";

        var json = c.GetString() ?? string.Empty;
        var data = JsonTransfer.Parse(json);
        var pre = _app.Backups.Preflight(data, ImportMode.Merge);
        if (!pre.IsValid)
            throw new InvalidOperationException("云端文件预检未通过：" + string.Join("；", pre.Errors.Take(3)));
        var r = _app.Backups.Import(data, ImportMode.Merge);
        return $"已从 GitHub Gist 合并：写入 {r.TasksImported} 条，本地较新保留 {r.TasksSkipped} 条。";
    }

}
