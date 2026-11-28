using System.Net;

namespace YTLauncher.Core.Services;

/// <summary>
/// 全局共享的 HttpClient：连接池复用、并发上限、长连接保活。
/// 两个实例分工：
///   Shared   —— 元数据接口（版本清单、Modrinth、CurseForge 等），开启 gzip/brotli 压缩，超时短；
///   Download —— 文件下载（客户端 jar、库、JRE），关闭自动解压以免破坏 Range 续传，超时长。
/// </summary>
public static class HttpClientProvider
{
    private static readonly Lazy<HttpClient> LazyShared =
        new(() => Create(DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            TimeSpan.FromSeconds(100)), LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly Lazy<HttpClient> LazyDownload =
        new(() => Create(DecompressionMethods.None, TimeSpan.FromMinutes(60)), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>给 JSON / 文本接口用：带压缩，100 秒总超时。</summary>
    public static HttpClient Shared => LazyShared.Value;

    /// <summary>给文件下载用：不解压（Range 续传需要原始字节），60 分钟总超时，真正的取消靠 CancellationToken。</summary>
    public static HttpClient Download => LazyDownload.Value;

    private static HttpClient Create(DecompressionMethods decompression, TimeSpan timeout)
    {
        var handler = new SocketsHttpHandler
        {
            // 单服务器最多 16 条连接，配合下载器的 8 并发，够用且不会把对面打挂
            MaxConnectionsPerServer = 16,

            // 连接保活：频繁请求小文件（资源对象）时省掉重复握手
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            EnableMultipleHttp2Connections = true,

            ConnectTimeout = TimeSpan.FromSeconds(20),
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 10,

            AutomaticDecompression = decompression
        };

        var client = new HttpClient(handler) { Timeout = timeout };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("YTLauncher/0.5");
        return client;
    }
}
