using System.Text.Json;
using System.Text.Json.Nodes;

namespace YTLauncher.Core.Services;

/// <summary>
/// 第三方验证（Authlib-Injector / Yggdrasil 协议）登录。
/// 只做标准 Yggdrasil 的 authenticate 请求：服务器 + 账号 + 密码 → accessToken / uuid / name。
/// 启动游戏时 user_type 用 mojang，配合 authlib-injector 的 javaagent 使用。
/// </summary>
public sealed class AuthlibAuth : IDisposable
{
    private readonly HttpClient _http;

    public AuthlibAuth(HttpClient? http = null) => _http = http ?? HttpClientProvider.Shared;

    /// <summary>默认第三方验证服务器（LittleSkin）。</summary>
    public const string DefaultServer = "https://littleskin.cn/api/yggdrasil";

    /// <summary>用账号密码登录第三方验证服务器。</summary>
    public async Task<AuthResult> AuthenticateAsync(string server, string username, string password,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(server))
            throw new ArgumentException("验证服务器地址不能为空", nameof(server));
        if (string.IsNullOrWhiteSpace(username))
            throw new ArgumentException("账号不能为空", nameof(username));

        var baseUrl = server.Trim().TrimEnd('/');

        var body = new JsonObject
        {
            ["agent"] = new JsonObject
            {
                ["name"] = "Minecraft",
                ["version"] = 1
            },
            ["username"] = username.Trim(),
            ["password"] = password,
            ["requestUser"] = false
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/authserver/authenticate")
        {
            Content = new StringContent(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException(ParseError(json) ?? $"验证失败（HTTP {(int)response.StatusCode}）");

        var node = JsonNode.Parse(json) ?? throw new InvalidDataException("服务器返回了无法解析的内容");
        var accessToken = node["accessToken"]?.GetValue<string>();
        var profile = node["selectedProfile"];
        var id = profile?["id"]?.GetValue<string>();
        var name = profile?["name"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            throw new InvalidDataException("服务器没有返回 accessToken 或角色信息");

        return new AuthResult(name, FormatUuid(id) ?? id, accessToken, null, "mojang");
    }

    private static string? ParseError(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            var message = node?["errorMessage"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(message) ? null : "服务器拒绝：" + message;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string? FormatUuid(string raw)
    {
        var hex = raw.Replace("-", "").ToLowerInvariant();
        if (hex.Length != 32) return hex;
        return $"{hex[..8]}-{hex[8..12]}-{hex[12..16]}-{hex[16..20]}-{hex[20..32]}";
    }

    public void Dispose()
    {
        // 使用共享 HttpClient，不在这里释放
    }
}
