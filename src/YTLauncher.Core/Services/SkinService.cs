using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace YTLauncher.Core.Services;

/// <summary>
/// Mojang 皮肤接口：读取当前皮肤贴图、上传 PNG、恢复默认。
/// 上传/恢复需要正版令牌；读取只需要 UUID。
/// </summary>
public sealed class SkinService
{
    private const string ProfileUrl = "https://sessionserver.mojang.com/session/minecraft/profile/";
    private const string SkinApi = "https://api.minecraftservices.com/minecraft/profile/skins";

    private readonly HttpClient _http;

    public SkinService(HttpClient? http = null) => _http = http ?? HttpClientProvider.Shared;

    public async Task<string?> GetSkinUrlAsync(string uuid, CancellationToken ct = default)
    {
        try
        {
            var json = await _http.GetStringAsync(ProfileUrl + uuid, ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);

            if (!doc.RootElement.TryGetProperty("properties", out var props)) return null;

            foreach (var prop in props.EnumerateArray())
            {
                if (!prop.TryGetProperty("name", out var name) || name.GetString() != "textures") continue;
                if (!prop.TryGetProperty("value", out var value)) continue;

                var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(value.GetString() ?? ""));
                using var textures = JsonDocument.Parse(decoded);

                return textures.RootElement.GetProperty("textures").GetProperty("SKIN")
                    .GetProperty("url").GetString();
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or FormatException
                                       or KeyNotFoundException or InvalidOperationException)
        {
            // 没皮肤、网络失败都按"没有"处理
        }

        return null;
    }

    public async Task UploadAsync(string accessToken, string pngPath, bool slim,
        CancellationToken ct = default)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new StringContent(slim ? "slim" : "classic"), "variant");

        var bytes = await File.ReadAllBytesAsync(pngPath, ct).ConfigureAwait(false);
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        content.Add(file, "file", Path.GetFileName(pngPath));

        using var request = new HttpRequestMessage(HttpMethod.Post, SkinApi) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new InvalidOperationException($"上传皮肤失败：{body}");
        }
    }

    public async Task ResetAsync(string accessToken, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, SkinApi + "/active");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await _http.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
    }
}
