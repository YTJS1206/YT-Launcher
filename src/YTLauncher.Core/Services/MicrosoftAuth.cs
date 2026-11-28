using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace YTLauncher.Core.Services;

public sealed record AuthResult(string PlayerName, string Uuid, string AccessToken, string? Xuid = null, string UserType = "msa");

public sealed record DeviceCodeInfo(
    string DeviceCode,
    string UserCode,
    string VerificationUri,
    int Interval,
    int ExpiresIn,
    string Message);

/// <summary>
/// 微软账号登录（设备码流程）：
/// 微软 OAuth -> Xbox Live -> XSTS -> Minecraft Services -> 玩家档案。
/// 全程不接触用户密码，只拿到 token。
/// </summary>
public sealed class MicrosoftAuth : IDisposable
{
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;

    /// <summary>在 Azure 门户注册的客户端 ID（公共客户端，允许设备码流程）。</summary>
    public string ClientId { get; }

    private const string DeviceCodeUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
    private const string TokenUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
    private const string XblUrl = "https://user.auth.xboxlive.com/user/authenticate";
    private const string XstsUrl = "https://xsts.auth.xboxlive.com/xsts/authorize";
    private const string McLoginUrl = "https://api.minecraftservices.com/authentication/login_with_xbox";
    private const string McProfileUrl = "https://api.minecraftservices.com/minecraft/profile";

    public MicrosoftAuth(string clientId, HttpClient? http = null)
    {
        ClientId = clientId;
        _ownsHttp = http is null;
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
    }

    /// <summary>第一步：申请设备码，把 verification_uri 和 user_code 展示给用户。</summary>
    public async Task<DeviceCodeInfo> StartDeviceCodeAsync(CancellationToken ct = default)
    {
        var form = new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["scope"] = "XboxLive.signin offline_access"
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));

        using var response = await _http.PostAsync(DeviceCodeUrl, new FormUrlEncodedContent(form), timeout.Token)
            .ConfigureAwait(false);
        var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"申请设备码失败：{body}");

        var node = JsonNode.Parse(body)!;
        return new DeviceCodeInfo(
            node["device_code"]!.GetValue<string>(),
            node["user_code"]!.GetValue<string>(),
            node["verification_uri"]!.GetValue<string>(),
            node["interval"]?.GetValue<int>() ?? 5,
            node["expires_in"]?.GetValue<int>() ?? 900,
            node["message"]?.GetValue<string>() ?? "");
    }

    /// <summary>第二步：轮询直到用户在浏览器里完成登录。</summary>
    public async Task<AuthResult> WaitForLoginAsync(DeviceCodeInfo info, IProgress<string>? status = null,
        CancellationToken ct = default)
    {
        var msToken = await PollTokenAsync(info, status, ct).ConfigureAwait(false);
        status?.Report("正在登录 Xbox Live…");
        var (xblToken, userHash) = await XboxLiveAsync(msToken, ct).ConfigureAwait(false);

        status?.Report("正在获取 XSTS 授权…");
        var xsts = await XstsAsync(xblToken, ct).ConfigureAwait(false);

        status?.Report("正在登录 Minecraft…");
        var mcToken = await MinecraftLoginAsync(userHash, xsts, ct).ConfigureAwait(false);

        status?.Report("正在读取玩家档案…");
        var profile = await ProfileAsync(mcToken, ct).ConfigureAwait(false);
        return profile with { AccessToken = mcToken };
    }

    private async Task<string> PollTokenAsync(DeviceCodeInfo info, IProgress<string>? status, CancellationToken ct)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(info.ExpiresIn);
        var interval = TimeSpan.FromSeconds(Math.Max(1, info.Interval));

        while (DateTimeOffset.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(interval, ct).ConfigureAwait(false);

            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code",
                ["client_id"] = ClientId,
                ["device_code"] = info.DeviceCode
            };

            using var response = await _http.PostAsync(TokenUrl, new FormUrlEncodedContent(form), ct)
                .ConfigureAwait(false);
            var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

            if (response.IsSuccessStatusCode)
            {
                var node = JsonNode.Parse(json)!;
                return node["access_token"]!.GetValue<string>();
            }

            var error = JsonNode.Parse(json)?["error"]?.GetValue<string>() ?? "";
            switch (error)
            {
                case "authorization_pending":
                    status?.Report("等待浏览器中完成登录…");
                    continue;
                case "slow_down":
                    interval += TimeSpan.FromSeconds(5);
                    continue;
                case "authorization_declined":
                    throw new InvalidOperationException("登录被拒绝");
                case "expired_token":
                    throw new TimeoutException("设备码已过期，请重新登录");
                default:
                    throw new InvalidOperationException($"登录失败：{json}");
            }
        }

        throw new TimeoutException("等待登录超时");
    }

    private async Task<(string Token, string UserHash)> XboxLiveAsync(string accessToken, CancellationToken ct)
    {
        var payload = new
        {
            Properties = new
            {
                AuthMethod = "RPS",
                SiteName = "user.auth.xboxlive.com",
                RpsTicket = "d=" + accessToken
            },
            RelyingParty = "http://auth.xboxlive.com",
            TokenType = "JWT"
        };

        using var response = await _http.PostAsJsonAsync(XblUrl, payload, ct).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Xbox Live 登录失败：{json}");

        var node = JsonNode.Parse(json)!;
        var token = node["Token"]!.GetValue<string>();
        var userHash = node["DisplayClaims"]!["xui"]![0]!["uhs"]!.GetValue<string>();
        return (token, userHash);
    }

    private async Task<string> XstsAsync(string xblToken, CancellationToken ct)
    {
        var payload = new
        {
            Properties = new { SandboxId = "RETAIL", UserTokens = new[] { xblToken } },
            RelyingParty = "rp://api.minecraftservices.com/",
            TokenType = "JWT"
        };

        using var response = await _http.PostAsJsonAsync(XstsUrl, payload, ct).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var xerr = JsonNode.Parse(json)?["XErr"]?.GetValue<long>();
            var hint = xerr switch
            {
                2148916233 => "该微软账号还没有 Xbox 档案，请先登录 xbox.com 创建",
                2148916235 => "该账号所在地区不支持 Xbox Live",
                2148916238 => "未成年账号需要加入家庭组后才能登录",
                _ => null
            };
            throw new InvalidOperationException(hint ?? $"XSTS 授权失败：{json}");
        }

        return JsonNode.Parse(json)!["Token"]!.GetValue<string>();
    }

    private async Task<string> MinecraftLoginAsync(string userHash, string xstsToken, CancellationToken ct)
    {
        var payload = new { identityToken = $"XBL3.0 x={userHash};{xstsToken}" };
        using var response = await _http.PostAsJsonAsync(McLoginUrl, payload, ct).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Minecraft 登录失败：{json}");

        return JsonNode.Parse(json)!["access_token"]!.GetValue<string>();
    }

    private async Task<AuthResult> ProfileAsync(string mcToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, McProfileUrl);
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", mcToken);

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            throw new InvalidOperationException("该账号没有购买 Minecraft Java 版");

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"读取档案失败：{json}");

        var node = JsonNode.Parse(json)!;
        return new AuthResult(
            node["name"]!.GetValue<string>(),
            node["id"]!.GetValue<string>(),
            mcToken);
    }

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
