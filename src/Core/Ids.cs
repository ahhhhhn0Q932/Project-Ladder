using System.Security.Cryptography;

namespace ProjectLadder.Core;

/// <summary>全局唯一 ID（UUIDv7 格式的字符串，时间有序，多端生成不冲突）。</summary>
public static class Ids
{
    public static string NewId()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);

        // 48 位毫秒时间戳（大端），保证按时间大致有序。
        var ms = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        bytes[0] = (byte)(ms >> 40);
        bytes[1] = (byte)(ms >> 32);
        bytes[2] = (byte)(ms >> 24);
        bytes[3] = (byte)(ms >> 16);
        bytes[4] = (byte)(ms >> 8);
        bytes[5] = (byte)ms;
        // 版本 7 与 RFC 4122 变体。
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x70);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);

        var hex = Convert.ToHexString(bytes).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }

    /// <summary>校验字符串是否为格式正确的 UUID（任意版本）。</summary>
    public static bool IsUuid(string? value) => Guid.TryParse(value, out _);
}
