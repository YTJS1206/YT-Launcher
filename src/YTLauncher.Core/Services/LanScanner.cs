using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace YTLauncher.Core.Services;

public sealed record LanWorld(string Motd, string Host, int Port)
{
    public string Address => $"{Host}:{Port}";
}

/// <summary>
/// 扫描局域网里"对局域网开放"的世界。
/// Minecraft 会往组播地址 224.0.2.60:4445 发：
/// [MOTD]标题[/MOTD][AD]端口[/AD]
/// </summary>
public static class LanScanner
{
    private static readonly IPAddress Group = IPAddress.Parse("224.0.2.60");
    private const int Port = 4445;

    public static async Task<List<LanWorld>> ScanAsync(TimeSpan duration, CancellationToken ct = default)
    {
        var found = new List<LanWorld>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using var udp = new UdpClient();
        udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        udp.Client.Bind(new IPEndPoint(IPAddress.Any, Port));
        udp.JoinMulticastGroup(Group);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(duration);

        try
        {
            while (!timeout.IsCancellationRequested)
            {
                UdpReceiveResult packet;

                try
                {
                    packet = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                var text = Encoding.UTF8.GetString(packet.Buffer);
                var world = Parse(text, packet.RemoteEndPoint.Address.ToString());
                if (world is null) continue;

                if (seen.Add(world.Address)) found.Add(world);
            }
        }
        finally
        {
            try { udp.DropMulticastGroup(Group); } catch (Exception) { }
        }

        return found;
    }

    internal static LanWorld? Parse(string packet, string host)
    {
        var motd = Regex.Match(packet, @"\[MOTD\](.*?)\[/MOTD\]", RegexOptions.Singleline);
        var ad = Regex.Match(packet, @"\[AD\](.*?)\[/AD\]", RegexOptions.Singleline);

        if (!ad.Success || !int.TryParse(ad.Groups[1].Value.Trim(), out var port) || port <= 0) return null;

        var title = motd.Success ? motd.Groups[1].Value.Trim() : "局域网世界";
        return new LanWorld(title, host, port);
    }
}
