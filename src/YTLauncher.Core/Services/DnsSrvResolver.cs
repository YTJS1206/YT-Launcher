using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace YTLauncher.Core.Services;

public sealed record SrvRecord(string Target, int Port, int Priority, int Weight);

/// <summary>
/// 最小 DNS SRV 查询实现（.NET 没有内置 SRV）。
/// Minecraft 服务器的地址常写成域名，真正端口在 _minecraft._tcp.&lt;域名&gt; 里。
/// </summary>
public static class DnsSrvResolver
{
    private static readonly string[] Resolvers = { "223.5.5.5", "119.29.29.29", "8.8.8.8" };

    // 每次 ping 都查 DNS 太慢，结果缓存一会儿（没有记录也缓存）
    private static readonly ConcurrentDictionary<string, (SrvRecord? Record, DateTime Expire)> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    public static async Task<SrvRecord?> ResolveAsync(string host, CancellationToken ct = default)
    {
        if (Cache.TryGetValue(host, out var cached) && cached.Expire > DateTime.UtcNow)
            return cached.Record;

        var name = "_minecraft._tcp." + host;

        foreach (var server in Resolvers)
        {
            try
            {
                var record = await QueryAsync(name, server, ct).ConfigureAwait(false);

                if (record is not null)
                {
                    Cache[host] = (record, DateTime.UtcNow.AddMinutes(10));
                    return record;
                }

                // 明确的「没有这条记录」也缓存，避免每次重查
                Cache[host] = (null, DateTime.UtcNow.AddMinutes(5));
                return null;
            }
            catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
            {
                // 换下一个解析器
            }
        }

        return null;
    }

    private static async Task<SrvRecord?> QueryAsync(string name, string server, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromMilliseconds(1200));

        var query = BuildQuery(name, out var id);

        using var udp = new UdpClient();
        var endpoint = new IPEndPoint(IPAddress.Parse(server), 53);

        await udp.SendAsync(query, endpoint, timeout.Token).ConfigureAwait(false);
        var receive = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
        return ParseResponse(receive.Buffer, id);
    }

    private static byte[] BuildQuery(string name, out ushort id)
    {
        var random = new Random();
        id = (ushort)random.Next(0, 65535);

        using var ms = new MemoryStream();
        WriteUInt16(ms, id);
        WriteUInt16(ms, 0x0100); // 标准查询，递归期望
        WriteUInt16(ms, 1);      // QDCOUNT
        WriteUInt16(ms, 0);
        WriteUInt16(ms, 0);
        WriteUInt16(ms, 0);

        foreach (var part in name.Split('.'))
        {
            var bytes = Encoding.ASCII.GetBytes(part);
            ms.WriteByte((byte)bytes.Length);
            ms.Write(bytes);
        }

        ms.WriteByte(0);
        WriteUInt16(ms, 33); // SRV
        WriteUInt16(ms, 1);  // IN

        return ms.ToArray();
    }

    private static void WriteUInt16(Stream stream, int value)
    {
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)(value & 0xFF));
    }

    private static SrvRecord? ParseResponse(byte[] data, ushort expectedId)
    {
        if (data.Length < 12) return null;

        var id = ReadUInt16(data, 0);
        if (id != expectedId) return null;

        var flags = ReadUInt16(data, 2);
        if ((flags & 0x000F) != 0) return null; // 非 NOERROR

        int qdCount = ReadUInt16(data, 4);
        int anCount = ReadUInt16(data, 6);
        var offset = 12;

        for (var i = 0; i < qdCount; i++)
        {
            offset = SkipName(data, offset);
            offset += 4;
        }

        SrvRecord? best = null;

        for (var i = 0; i < anCount && offset + 10 <= data.Length; i++)
        {
            offset = SkipName(data, offset);

            var type = ReadUInt16(data, offset);
            var rdLength = ReadUInt16(data, offset + 8);
            var rdOffset = offset + 10;

            if (type == 33 && rdLength >= 6)
            {
                var priority = ReadUInt16(data, rdOffset);
                var weight = ReadUInt16(data, rdOffset + 2);
                var port = ReadUInt16(data, rdOffset + 4);
                var target = ReadName(data, rdOffset + 6);

                if (!string.IsNullOrEmpty(target) && port > 0)
                {
                    var record = new SrvRecord(target.TrimEnd('.'), port, priority, weight);
                    if (best is null || record.Priority < best.Priority) best = record;
                }
            }

            offset = rdOffset + rdLength;
        }

        return best;
    }

    private static int SkipName(byte[] data, int offset)
    {
        while (offset < data.Length)
        {
            var len = data[offset];
            if (len == 0) return offset + 1;

            if ((len & 0xC0) == 0xC0) return offset + 2; // 压缩指针

            offset += len + 1;
        }

        return offset;
    }

    private static string ReadName(byte[] data, int offset)
    {
        var parts = new List<string>();
        var guard = 0;

        while (offset < data.Length && guard++ < 32)
        {
            var len = data[offset];

            if (len == 0) break;

            if ((len & 0xC0) == 0xC0)
            {
                if (offset + 1 >= data.Length) break;
                var pointer = ((len & 0x3F) << 8) | data[offset + 1];
                var rest = ReadName(data, pointer);
                if (!string.IsNullOrEmpty(rest)) parts.Add(rest);
                break;
            }

            if (offset + 1 + len > data.Length) break;

            parts.Add(Encoding.ASCII.GetString(data, offset + 1, len));
            offset += len + 1;
        }

        return string.Join(".", parts);
    }

    private static int ReadUInt16(byte[] data, int offset) =>
        offset + 1 < data.Length ? (data[offset] << 8) | data[offset + 1] : 0;
}
