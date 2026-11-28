using System.Windows.Input;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed class PackEntryItem
{
    public PackEntryItem(PackEntry entry, Func<PackEntryItem, Task> toggle)
    {
        Entry = entry;
        ToggleCommand = new RelayCommand(() => toggle(this), onError: _ => { });
    }

    public PackEntry Entry { get; }

    public string FileName => Entry.FileName;
    public bool Enabled => Entry.Enabled;
    public string ToggleText => Entry.Enabled ? "禁用" : "启用";

    public string SizeText => Entry.Size >= 1024 * 1024
        ? $"{Entry.Size / 1024d / 1024d:0.0} MB"
        : $"{Math.Max(1, Entry.Size / 1024)} KB";

    public ICommand ToggleCommand { get; }
}

public sealed class BackupEntryItem
{
    public BackupEntryItem(BackupEntry entry, Func<BackupEntryItem, Task> restore)
    {
        Entry = entry;
        RestoreCommand = new RelayCommand(() => restore(this), onError: _ => { });
    }

    public BackupEntry Entry { get; }

    public string FileName => Entry.FileName;

    public string Info =>
        $"{Entry.Time:yyyy-MM-dd HH:mm} · " +
        (Entry.Size >= 1024 * 1024
            ? $"{Entry.Size / 1024d / 1024d:0.0} MB"
            : $"{Math.Max(1, Entry.Size / 1024)} KB");

    public ICommand RestoreCommand { get; }
}

public sealed class SaveEntryItem
{
    public SaveEntryItem(SaveEntry entry, Func<SaveEntryItem, Task> backup,
        Func<SaveEntryItem, Task> remove, Func<SaveEntryItem, Task> openNbt)
    {
        Entry = entry;
        BackupCommand = new RelayCommand(() => backup(this), onError: _ => { });
        RemoveCommand = new RelayCommand(() => remove(this), onError: _ => { });
        NbtCommand = new RelayCommand(() => openNbt(this), onError: _ => { });
    }

    public SaveEntry Entry { get; }

    public string Name => Entry.Name;

    public string Info
    {
        get
        {
            var size = Entry.SizeBytes >= 1024 * 1024
                ? $"{Entry.SizeBytes / 1024d / 1024d:0.0} MB"
                : $"{Math.Max(1, Entry.SizeBytes / 1024)} KB";

            var version = string.IsNullOrEmpty(Entry.GameVersion) ? "" : $" · {Entry.GameVersion}";
            var hardcore = Entry.Hardcore ? " · 极限" : "";

            return $"{Entry.LastWrite:yyyy-MM-dd HH:mm}{version}{hardcore} · {size}";
        }
    }

    public ICommand BackupCommand { get; }
    public ICommand RemoveCommand { get; }
    public ICommand NbtCommand { get; }
}
