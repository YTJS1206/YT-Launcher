using System.Net;

namespace YTLauncher.Core.Services;

/// <summary>
/// 全局共享的 HttpClient：连接池复用、并发上限、长连接保活。
/// 启动器里所有网络请求都走这一个实例，避免每个模块各建一个连接池。
/// </summary>
public static class HttpClientProvider
{
    private static readonly Lazy<HttpClient> LazyClient = new(Create, LazyThreadSafetyMode.ExecutionAndPublication);

    public static HttpClient Shared => LazyClient.Value;

    private static HttpClient Create()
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

            // 关掉自动解压：二进制文件做 Range 续传时，解压会让 Content-Range 对不上
            AutomaticDecompression = DecompressionMethods.None
        };

        var client = new HttpClient(handler)
        {
            // 大文件（客户端 jar、JRE）可能下很久，超时给足；真正的取消靠 CancellationToken
            Timeout = TimeSpan.FromMinutes(60)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("YTLauncher/0.2");
        return client;
    }
}
