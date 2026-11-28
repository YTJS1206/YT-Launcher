using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace YTLauncher.Core.Services;

public sealed record ServerStatus(
    string Address, bool Online, int LatencyMs, string Motd,
    int OnlinePlayers, int MaxPlayers, string Version, string? Error);

/// <summary>
/// Minecraft 服务器列表 ping（1.7+ 的 Server List Ping 协议）：
/// Handshake → Status Request → 读 JSON。
/// </summary>
public static class ServerPinger
{
    private const int ProtocolVersion = 767; // 1.21，握手阶段服务器一般不校验

    public static async Task<ServerStatus> PingAsync(string address, int timeoutMs = 6000,
        CancellationToken ct = default)
    {
        var (host, port) = await ResolveEndpointAsync(address, ct).ConfigureAwait(false);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);

        var watch = Stopwatch.StartNew();

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);

            await using var stream = client.GetStream();

            await SendHandshakeAsync(stream, host, port, timeout.Token).ConfigureAwait(false);
            await stream.WriteAsync(new byte[] { 0x01, 0x00 }, timeout.Token).ConfigureAwait(false);

            var json = await ReadStatusJsonAsync(stream, timeout.Token).ConfigureAwait(false);
            watch.Stop();

            return ParseStatus(address, json, (int)watch.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            // 现代协议失败时试一下 1.6 及更早的 legacy ping
            try
            {
                var legacy = await LegacyPingAsync(host, port, timeoutMs, ct).ConfigureAwait(false);
                if (legacy is not null) return legacy;
            }
            catch (Exception)
            {
                // 两种都不行，按离线处理
            }

            return new ServerStatus(address, false, 0, "", 0, 0, "", ex.Message);
        }
    }

    /// <summary>1.6 及更早的 legacy ping：发 FE 01，读 FF + UTF-16BE 字符串。</summary>
    private static async Task<ServerStatus?> LegacyPingAsync(string host, int port, int timeoutMs,
        CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);

        var watch = Stopwatch.StartNew();

        using var client = new TcpClient();
        await client.ConnectAsync(host, port, timeout.Token).ConfigureAwait(false);
        await using var stream = client.GetStream();

        await stream.WriteAsync(new byte[] { 0xFE, 0x01 }, timeout.Token).ConfigureAwait(false);

        var header = new byte[3];
        await ReadExactAsync(stream, header, timeout.Token).ConfigureAwait(false);
        if (header[0] != 0xFF) return null;

        var length = (header[1] << 8) | header[2];
        if (length <= 0 || length > 512) return null;

        var payload = new byte[length * 2];
        await ReadExactAsync(stream, payload, timeout.Token).ConfigureAwait(false);
        watch.Stop();

        var text = Encoding.BigEndianUnicode.GetString(payload);
        var parts = text.Split('\0');

        string motd;
        string onlineText;
        string maxText;
        string version;

        if (parts.Length >= 6 && parts[0] == "§1")
        {
            version = parts[2];
            motd = parts[3];
            onlineText = parts[4];
            maxText = parts[5];
        }
        else
        {
            var legacy = text.Split('§');
            motd = legacy.ElementAtOrDefault(0) ?? "";
            onlineText = legacy.ElementAtOrDefault(1) ?? "0";
            maxText = legacy.ElementAtOrDefault(2) ?? "0";
            version = "≤1.6";
        }

        int.TryParse(onlineText, out var online);
        int.TryParse(maxText, out var max);

        return new ServerStatus(host + ":" + port, true, (int)watch.ElapsedMilliseconds,
            Regex.Replace(motd, "§.", "").Trim(), online, max, version, null);
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, buffer.Length - read), ct).ConfigureAwait(false);
            if (n <= 0) throw new IOException("连接被关闭");
            read += n;
        }
    }

    /// <summary>地址能不带端口；没有端口时先查 _minecraft._tcp 的 SRV 记录。</summary>
    public static async Task<(string Host, int Port)> ResolveEndpointAsync(string address,
        CancellationToken ct = default)
    {
        var (host, port) = ParseAddress(address);
        if (HasExplicitPort(address)) return (host, port);

        try
        {
            var srv = await DnsSrvResolver.ResolveAsync(host, ct).ConfigureAwait(false);
            if (srv is not null) return (srv.Target, srv.Port);
        }
        catch (Exception)
        {
            // SRV 查不到就用默认端口
        }

        return (host, port);
    }

    public static bool HasExplicitPort(string address)
    {
        var text = address.Trim();
        var colon = text.LastIndexOf(':');
        return colon > 0 && int.TryParse(text[(colon + 1)..], out _);
    }

    public static (string Host, int Port) ParseAddress(string address)
    {
        var text = address.Trim();
        var colon = text.LastIndexOf(':');

        if (colon > 0 && int.TryParse(text[(colon + 1)..], out var port))
            return (text[..colon], port);

        return (text, 25565);
    }

    private static ServerStatus ParseStatus(string address, string json, int latency)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var version = root.TryGetProperty("version", out var v) && v.TryGetProperty("name", out var name)
            ? name.GetString() ?? ""
            : "";

        var online = 0;
        var max = 0;
        if (root.TryGetProperty("players", out var players))
        {
            if (players.TryGetProperty("online", out var o)) online = o.GetInt32();
            if (players.TryGetProperty("max", out var m)) max = m.GetInt32();
        }

        var motd = root.TryGetProperty("description", out var desc) ? Flatten(desc) : "";

        // 去掉 §a 这类颜色代码，界面里直接显示干净文本
        var cleanMotd = Regex.Replace(motd, "§.", "").Replace("\n", " ").Trim();

        return new ServerStatus(address, true, latency, cleanMotd, online, max, version, null);
    }

    private static string Flatten(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.String) return element.GetString() ?? "";
        if (element.ValueKind != JsonValueKind.Object) return "";

        var builder = new StringBuilder();
        if (element.TryGetProperty("text", out var text)) builder.Append(text.GetString());

        if (element.TryGetProperty("extra", out var extra) && extra.ValueKind == JsonValueKind.Array)
        {
            foreach (var part in extra.EnumerateArray())
                builder.Append(Flatten(part));
        }

        return builder.ToString();
    }

    private static async Task SendHandshakeAsync(Stream stream, string host, int port,
        CancellationToken ct)
    {
        using var payload = new MemoryStream();
        WriteVarInt(payload, 0x00);              // packet id: handshake
        WriteVarInt(payload, ProtocolVersion);   // protocol version
        WriteString(payload, host);              // server address
        payload.WriteByte((byte)(port >> 8));    // port, big endian
        payload.WriteByte((byte)(port & 0xFF));
        WriteVarInt(payload, 1);                 // next state: status

        await WriteFrameAsync(stream, payload.ToArray(), ct).ConfigureAwait(false);
    }

    private static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken ct)
    {
        using var frame = new MemoryStream();
        WriteVarInt(frame, payload.Length);
        frame.Write(payload);

        await stream.WriteAsync(frame.ToArray(), ct).ConfigureAwait(false);
    }

    private static async Task<string> ReadStatusJsonAsync(Stream stream, CancellationToken ct)
    {
        var length = await ReadVarIntAsync(stream, ct).ConfigureAwait(false);
        if (length <= 0 || length > 1024 * 1024)
            throw new InvalidDataException("服务器返回的包长度异常");

        var payload = new byte[length];
        var read = 0;
        while (read < length)
        {
            var n = await stream.ReadAsync(payload.AsMemory(read, length - read), ct).ConfigureAwait(false);
            if (n <= 0) throw new IOException("连接被关闭");
            read += n;
        }

        using var packet = new MemoryStream(payload);
        var packetId = await ReadVarIntAsync(packet, ct).ConfigureAwait(false);
        if (packetId != 0x00) throw new InvalidDataException($"意外的包 id：{packetId}");

        return await ReadStringAsync(packet, ct).ConfigureAwait(false);
    }

    private static void WriteVarInt(Stream stream, int value)
    {
        var v = (uint)value;
        while (v >= 0x80)
        {
            stream.WriteByte((byte)(v | 0x80));
            v >>= 7;
        }

        stream.WriteByte((byte)v);
    }

    private static async Task<int> ReadVarIntAsync(Stream stream, CancellationToken ct)
    {
        var result = 0;
        var shift = 0;

        for (var i = 0; i < 5; i++)
        {
            var buffer = new byte[1];
            var read = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (read <= 0) throw new IOException("连接被关闭");

            var b = buffer[0];
            result |= (b & 0x7F) << shift;
            if ((b & 0x80) == 0) return result;

            shift += 7;
        }

        throw new InvalidDataException("VarInt 过长");
    }

    private static void WriteString(Stream stream, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        WriteVarInt(stream, bytes.Length);
        stream.Write(bytes);
    }

    private static async Task<string> ReadStringAsync(Stream stream, CancellationToken ct)
    {
        var length = await ReadVarIntAsync(stream, ct).ConfigureAwait(false);
        if (length <= 0) return "";

        var buffer = new byte[length];
        var read = 0;
        while (read < length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(read, length - read), ct).ConfigureAwait(false);
            if (n <= 0) throw new IOException("连接被关闭");
            read += n;
        }

        return Encoding.UTF8.GetString(buffer);
    }
}
