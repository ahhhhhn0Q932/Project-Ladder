using System.Net.Http.Headers;
using System.Text;

namespace ProjectLadder.Sync;

/// <summary>
/// 极简 WebDAV 客户端（RFC4918 子集：MKCOL/PUT/GET/PROPFIND/DELETE）。
/// 坚果云、Nextcloud、群晖等标准 WebDAV 服务均兼容。不引第三方依赖，MAUI 双端可用。
/// 基础认证：坚果云使用「应用密码」（账户设置 → 安全选项 → 添加应用密码），不是登录密码。
/// </summary>
public sealed class WebDavClient
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public WebDavClient(string baseUrl, string userName, string password)
    {
        if (string.IsNullOrWhiteSpace(baseUrl)) throw new ArgumentException("服务器地址不能为空", nameof(baseUrl));
        _baseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = true })
        {
            Timeout = TimeSpan.FromSeconds(30),
        };
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{userName}:{password}"));
        _http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", token);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Project-Ladder/0.1");
    }

    /// <summary>确保远端目录存在（逐级 MKCOL，已存在视为成功）。</summary>
    public async Task EnsureDirectoryAsync(string dirPath)
    {
        var parts = dirPath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var path = string.Empty;
        foreach (var part in parts)
        {
            path += "/" + part;
            using var resp = await _http.SendAsync(new HttpRequestMessage(
                new HttpMethod("MKCOL"), _baseUrl + path));
            // 201 创建成功；405/301 已存在；其余报错
            if (resp.IsSuccessStatusCode || (int)resp.StatusCode is 405 or 301 or 409) continue;
            var body = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"创建远端目录 {path} 失败：{(int)resp.StatusCode} {Truncate(body)}");
        }
    }

    /// <summary>上传文本内容。</summary>
    public async Task PutTextAsync(string filePath, string content)
    {
        using var resp = await _http.PutAsync(_baseUrl + filePath,
            new StringContent(content, Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"上传 {filePath} 失败：{(int)resp.StatusCode} {Truncate(body)}");
        }
    }

    /// <summary>下载文本内容；远端不存在返回 null。</summary>
    public async Task<string?> GetTextAsync(string filePath)
    {
        using var resp = await _http.GetAsync(_baseUrl + filePath);
        if (resp.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        if (!resp.IsSuccessStatusCode)
        {
            var body = await resp.Content.ReadAsStringAsync();
            throw new InvalidOperationException($"下载 {filePath} 失败：{(int)resp.StatusCode} {Truncate(body)}");
        }
        return await resp.Content.ReadAsStringAsync();
    }

    /// <summary>探测目录是否可访问（用于测试连接）。</summary>
    public async Task<bool> ProbeAsync(string dirPath)
    {
        try
        {
            using var req = new HttpRequestMessage(new HttpMethod("PROPFIND"), _baseUrl + dirPath);
            req.Headers.Add("Depth", "0");
            using var resp = await _http.SendAsync(req);
            return resp.IsSuccessStatusCode || (int)resp.StatusCode is 207 or 405;
        }
        catch
        {
            return false;
        }
    }

    private static string Truncate(string s) => s.Length <= 160 ? s : s[..160] + "…";
}
