using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Input;
using YTLauncher.App.UI;
using YTLauncher.Core;
using YTLauncher.Core.Models;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed partial class MainViewModel
{
    // Servers 相关（partial：字段和属性仍在 MainViewModel.cs）
    private async Task LoadServersAsync()
    {
        List<SavedServer> saved;
        try
        {
            saved = _serverStore.Load();
        }
        catch (Exception ex)
        {
            Status = "读取服务器列表失败：" + ex.Message;
            return;
        }

        Servers.Clear();
        foreach (var server in saved)
            Servers.Add(new ServerItem(server, PingServerAsync, RemoveServerAsync, JoinServerAsync));

        ServersHeader = Servers.Count == 0 ? "还没有添加服务器" : $"{Servers.Count} 个服务器";
        await Task.WhenAll(Servers.Select(PingServerAsync));
    }

    private async Task PingServerAsync(ServerItem item)
    {
        item.Motd = "检测中…";
        item.PortText = "";

        var status = await ServerPinger.PingAsync(item.Address);

        // 端口连通性和 ping 是两回事：ping 失败也可能只是协议不对
        try
        {
            var (host, port) = await ServerPinger.ResolveEndpointAsync(item.Address);
            using var client = new System.Net.Sockets.TcpClient();
            var connect = client.ConnectAsync(host, port);
            var done = await Task.WhenAny(connect, Task.Delay(2000));
            item.PortText = done == connect && client.Connected ? "端口通" : "端口不通";
        }
        catch (Exception)
        {
            item.PortText = "端口不通";
        }
        item.Online = status.Online;

        if (status.Online)
        {
            item.Motd = string.IsNullOrWhiteSpace(status.Motd) ? "(无 MOTD)" : status.Motd;
            item.Players = $"{status.OnlinePlayers}/{status.MaxPlayers}";
            item.Latency = $"{status.LatencyMs} ms";
        }
        else
        {
            item.Motd = "离线：" + status.Error;
            item.Players = "";
            item.Latency = "";
        }
    }

    private async Task AddServerAsync()
    {
        var address = NewServerAddress.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            Status = "输入服务器地址，比如 play.example.com:25565";
            return;
        }

        if (Servers.Any(s => string.Equals(s.Address, address, StringComparison.OrdinalIgnoreCase)))
        {
            Status = "这个服务器已经在列表里了";
            return;
        }

        var (host, _) = ServerPinger.ParseAddress(address);
        var item = new ServerItem(new SavedServer { Name = host, Address = address },
            PingServerAsync, RemoveServerAsync, JoinServerAsync);

        Servers.Add(item);
        SaveServers();
        NewServerAddress = "";
        ServersHeader = $"{Servers.Count} 个服务器";

        await PingServerAsync(item);
    }

    /// <summary>扫描局域网里开放的世界，找到的加进服务器列表。</summary>
    public async Task ScanLanAsync()
    {
        Status = "正在扫描局域网（约 5 秒）…";

        try
        {
            var worlds = await LanScanner.ScanAsync(TimeSpan.FromSeconds(5));
            var added = 0;

            foreach (var world in worlds)
            {
                if (Servers.Any(s => string.Equals(s.Address, world.Address, StringComparison.OrdinalIgnoreCase)))
                    continue;

                var item = new ServerItem(
                    new SavedServer { Name = world.Motd, Address = world.Address },
                    PingServerAsync, RemoveServerAsync, JoinServerAsync);

                Servers.Add(item);
                added++;
                await PingServerAsync(item);
            }

            if (added > 0) SaveServers();

            ServersHeader = Servers.Count == 0 ? "还没有添加服务器" : $"{Servers.Count} 个服务器";
            Status = added == 0
                ? "没发现局域网世界（确认对方已「对局域网开放」且在同一网络）"
                : $"发现 {added} 个局域网世界，已加入列表";
        }
        catch (Exception ex)
        {
            Status = "扫描局域网失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    private async Task RemoveServerAsync(ServerItem item)
    {
        Servers.Remove(item);
        SaveServers();
        ServersHeader = Servers.Count == 0 ? "还没有添加服务器" : $"{Servers.Count} 个服务器";
        await Task.CompletedTask;
    }

    private async Task JoinServerAsync(ServerItem item)
    {
        if (SelectedVersion is null)
        {
            Status = "先在「版本」或「实例」页选一个版本";
            return;
        }

        var (host, port) = await ServerPinger.ResolveEndpointAsync(item.Address);
        _pendingServerArgs = new List<string> { "--server", host, "--port", port.ToString() };

        try
        {
            Status = $"准备连接 {item.Address}…";
            await LaunchAsync();
        }
        finally
        {
            _pendingServerArgs = new List<string>();
        }
    }
}
