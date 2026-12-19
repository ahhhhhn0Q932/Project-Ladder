using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectLadder.Core;

namespace ProjectLadder.Data;

/// <summary>JSON 导入导出的序列化契约：缩进、枚举转字符串、中文不转义。所有 JSON 读写必须经这里。</summary>
public static class JsonTransfer
{
    public static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(LadderExport data) => JsonSerializer.Serialize(data, Options);

    public static LadderExport Parse(string json)
    {
        LadderExport? data;
        try
        {
            data = JsonSerializer.Deserialize<LadderExport>(json, Options);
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
}
