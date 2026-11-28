using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed class ModItem : INotifyPropertyChanged
{
    public ModItem(ModInfo info, Func<ModItem, Task> toggle, Func<ModItem, Task> remove)
    {
        Info = info;
        ToggleCommand = new RelayCommand(() => toggle(this), onError: _ => { });
        RemoveCommand = new RelayCommand(() => remove(this), onError: _ => { });
    }

    public ModInfo Info { get; }

    public string Title => string.IsNullOrWhiteSpace(Info.Name) ? Info.FileName : Info.Name;

    public string Subtitle
    {
        get
        {
            var version = string.IsNullOrWhiteSpace(Info.Version) ? "未知版本" : Info.Version;
            var size = Info.Size >= 1024 * 1024
                ? $"{Info.Size / 1024d / 1024d:0.0} MB"
                : $"{Math.Max(1, Info.Size / 1024)} KB";

            return $"{Info.Loader} · {version} · {size}";
        }
    }

    public string ToggleText => Info.Enabled ? "禁用" : "启用";

    public bool Enabled => Info.Enabled;

    public ICommand ToggleCommand { get; }
    public ICommand RemoveCommand { get; }

    /// <summary>同一个 modId 出现多个文件时的提示。</summary>
    public bool IsDuplicate { get; set; }
    public string DuplicateText => IsDuplicate ? "重复" : "";

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
