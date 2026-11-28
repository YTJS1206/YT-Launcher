using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed class ServerItem : INotifyPropertyChanged
{
    public ServerItem(SavedServer server, Func<ServerItem, Task> ping, Func<ServerItem, Task> remove,
        Func<ServerItem, Task> join)
    {
        Server = server;
        PingCommand = new RelayCommand(() => ping(this), onError: _ => { });
        RemoveCommand = new RelayCommand(() => remove(this), onError: _ => { });
        JoinCommand = new RelayCommand(() => join(this), onError: _ => { });
    }

    public SavedServer Server { get; }

    public string Address => Server.Address;

    private string _motd = "未检测";
    public string Motd
    {
        get => _motd;
        set => Set(ref _motd, value);
    }

    private string _players = "";
    public string Players
    {
        get => _players;
        set => Set(ref _players, value);
    }

    private string _latency = "";
    public string Latency
    {
        get => _latency;
        set => Set(ref _latency, value);
    }

    private string _portText = "";
    public string PortText
    {
        get => _portText;
        set => Set(ref _portText, value);
    }

    private bool _online;
    public bool Online
    {
        get => _online;
        set => Set(ref _online, value);
    }

    public ICommand PingCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand JoinCommand { get; }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
