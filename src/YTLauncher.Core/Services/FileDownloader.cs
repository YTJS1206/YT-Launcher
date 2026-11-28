using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace YTLauncher.Core.Services;

/// <summary>带 SHA1 校验、断点续传、并发限制和重试的文件下载器。</summary>
public sealed class FileDownloader : IDisposable
{
    private readonly HttpClient _http;
    private readonly SemaphoreSlim _gate;

    // 同一路径的下载串行化，防止两个任务同时写一个 .part
    private readonly ConcurrentDictionary<string, SemaphoreSlim> _pathLocks = new(StringComparer.OrdinalIgnoreCase);

    public int MaxParallel { get; }

    /// <summary>最近一次下载从多少字节处续传（0 表示整包下载）。</summary>
    public long LastResumeOffset { get; private set; }
    public int Retries { get; set; } = 3;

    public FileDownloader(HttpClient? http = null, int maxParallel = 8)
    {
        // 默认复用全局下载连接池（不做自动解压，Range 续传需要原始字节）
        _http = http ?? HttpClientProvider.Download;
        MaxParallel = Math.Max(1, maxParallel);
        _gate = new SemaphoreSlim(MaxParallel);
    }

    /// <summary>
    /// 下载到 destPath。已存在且 SHA1 正确时跳过；
    /// 有 .part 残留时用 Range 从断点继续。
    /// </summary>
    public async Task DownloadAsync(string url, string destPath, string? sha1,
        IProgress<long>? bytesProgress = null, CancellationToken ct = default)
    {
        if (IsUpToDate(destPath, sha1)) return;

        Directory.CreateDirectory(Path.GetDirectoryName(destPath)!);

        var temp = destPath + ".part";

        var pathLock = _pathLocks.GetOrAdd(destPath, _ => new SemaphoreSlim(1, 1));
        await pathLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // 拿到锁再查一次，避免并发重复下载同一个文件
            if (IsUpToDate(destPath, sha1)) return;

            Exception? last = null;
            for (var attempt = 1; attempt <= Retries; attempt++)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    await DownloadCoreAsync(url, temp, bytesProgress, ct).ConfigureAwait(false);

                    if (sha1 is not null && !FileMatches(temp, sha1))
                    {
                        // 内容不对，说明续传的旧片段或远端文件有问题，整包重来
                        File.Delete(temp);
                        throw new InvalidDataException($"SHA1 校验失败：{Path.GetFileName(destPath)}");
                    }

                    File.Move(temp, destPath, overwrite: true);
                    return;
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    last = new TimeoutException("下载超时");
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // 用户取消：直接抛，不要被下面的 catch 包装成“下载失败”
                    throw;
                }
                catch (Exception ex)
                {
                    // .part 保留，下一轮从这里续传
                    last = ex;
                }

                if (attempt < Retries)
                    await Task.Delay(300 * attempt, ct).ConfigureAwait(false);
            }

            throw new IOException($"下载失败（{Retries} 次重试后）：{url}", last);
        }
        finally
        {
            _gate.Release();
        }
        }
        finally
        {
            pathLock.Release();
        }
    }

    private async Task DownloadCoreAsync(string url, string tempPath, IProgress<long>? progress,
        CancellationToken ct)
    {
        var offset = File.Exists(tempPath) ? new FileInfo(tempPath).Length : 0;

        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (offset > 0)
                request.Headers.Range = new RangeHeaderValue(offset, null);

            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                // 本地残片比远端还大（或远端文件变了），丢掉重来
                File.Delete(tempPath);
                offset = 0;
                continue;
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
                throw new HttpRequestException("文件不存在", null, HttpStatusCode.NotFound);

            response.EnsureSuccessStatusCode();

            var resumed = response.StatusCode == HttpStatusCode.PartialContent && offset > 0;
            if (!resumed) offset = 0;
            LastResumeOffset = resumed ? offset : 0;

            // 服务器不一定回 Content-Length（分块传输），拿不到就按未知处理
            var total = response.Content.Headers.ContentLength is { } length ? length + offset : -1;

            await using (var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
            await using (var target = new FileStream(tempPath,
                             resumed ? FileMode.Append : FileMode.Create,
                             FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                var buffer = new byte[81920];
                long written = offset;
                long lastReported = -1;

                int read;
                while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    written += read;

                    if (written - lastReported >= 256 * 1024)
                    {
                        progress?.Report(total > 0 ? written * 100 / total : written);
                        lastReported = written;
                    }
                }

                progress?.Report(total > 0 ? 100 : written);
            }

            return;
        }

        throw new IOException("断点续传失败：服务器拒绝了 Range 请求");
    }

    public static bool IsUpToDate(string path, string? sha1)
    {
        if (!File.Exists(path)) return false;
        if (string.IsNullOrEmpty(sha1)) return true;
        return FileMatches(path, sha1);
    }

    public static bool FileMatches(string path, string sha1)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var hash = SHA1.HashData(stream);
            return string.Equals(Convert.ToHexString(hash), sha1, StringComparison.OrdinalIgnoreCase);
        }
        catch (IOException)
        {
            return false;
        }
    }

    public static string Sha1OfFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA1.HashData(stream)).ToLowerInvariant();
    }

    public void Dispose() => _gate.Dispose();
}
