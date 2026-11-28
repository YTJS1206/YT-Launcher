using System.Security.Cryptography;
using System.Text;

namespace YTLauncher.Core.Services;

/// <summary>
/// 离线登录：不联网，只用玩家名生成离线 UUID（标准 OfflinePlayer: 方式，与各启动器一致）。
/// 生成的 UUID 是 v3 格式（MD5 派生），服务端用 offline-mode 时一致。
/// </summary>
public static class OfflineAuth
{
    /// <summary>用玩家名创建离线账号。名称为空时抛异常。</summary>
    public static AuthResult Create(string playerName)
    {
        var name = (playerName ?? "").Trim();
        if (name.Length == 0) throw new ArgumentException("玩家名不能为空", nameof(playerName));
        if (name.Length > 16) throw new ArgumentException("玩家名最长 16 个字符", nameof(playerName));

        return new AuthResult(name, ComputeOfflineUuid(name), "0", null, "legacy");
    }

    /// <summary>离线 UUID：md5("OfflinePlayer:" + name)，并置为 v3 版本位。</summary>
    public static string ComputeOfflineUuid(string playerName)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("OfflinePlayer:" + playerName));
        hash[6] = (byte)((hash[6] & 0x0F) | 0x30); // version 3
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80); // variant

        var hex = Convert.ToHexString(hash).ToLowerInvariant();
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }
}
