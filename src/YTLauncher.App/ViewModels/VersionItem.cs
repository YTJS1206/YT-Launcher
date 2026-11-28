using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;
using YTLauncher.App.UI;
using YTLauncher.Core.Models;

namespace YTLauncher.App.ViewModels;

/// <summary>版本列表里的一行。</summary>
public sealed class VersionItem : INotifyPropertyChanged
{
    private bool _installed;

    public VersionItem(VersionEntry entry, bool installed)
    {
        Entry = entry;
        _installed = installed;
    }

    public VersionEntry Entry { get; }
    public string Id => Entry.Id;

    public ImageSource IconSource => IconCatalog.For(Entry.Type, Entry.Id);
    public int GroupOrder => Entry.Type.ToLowerInvariant() switch
    {
        "release" => 0,
        "snapshot" => 1,
        "old_beta" or "old_alpha" => 2,
        "modpack" => 4,
        _ => 3
    };

    public string GroupName => GroupOrder switch
    {
        0 => "正式版",
        1 => "快照",
        2 => "远古版本",
        4 => "整合包",
        _ => "加载器"
    };

    public string TypeLabel => Entry.Type.ToLowerInvariant() switch
    {
        "release" => "正式版",
        "snapshot" => "快照",
        "old_beta" => "Beta",
        "old_alpha" => "Alpha",
        "fabric" or "forge" or "quilt" or "neoforge" or "modded" => "加载器",
        "modpack" => "整合包",
        _ => Entry.Type
    };
    public DateTimeOffset ReleaseTime => Entry.ReleaseTime;

    public string DateText => Entry.ReleaseTime.ToLocalTime().ToString("yyyy-MM-dd");
    public string Subtitle => $"{TypeLabel} · {DateText}";

    public bool Installed
    {
        get => _installed;
        set
        {
            if (_installed == value) return;
            _installed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(InstalledVisibility));
        }
    }

    public Visibility InstalledVisibility => _installed ? Visibility.Visible : Visibility.Collapsed;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
