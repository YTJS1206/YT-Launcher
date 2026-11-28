using System.Windows.Input;

namespace YTLauncher.App.ViewModels;

/// <summary>下载页的统一条目：Modrinth 和 CurseForge 共用一套模板。</summary>
public sealed class DownloadItem
{
    public DownloadItem(string source, string projectId, string title, string stats,
        string description, Func<DownloadItem, Task> install,
        string? iconUrl = null, string? tag = null)
    {
        Source = source;
        ProjectId = projectId;
        Title = title;
        Stats = stats;
        Description = description;
        IconUrl = iconUrl;
        Tag = string.IsNullOrWhiteSpace(tag)
            ? (source == "modrinth" ? "Modrinth" : "CurseForge")
            : tag;
        InstallCommand = new RelayCommand(() => install(this), onError: _ => { });
    }

    /// <summary>项目图标（可能为空）。</summary>
    public string? IconUrl { get; }

    /// <summary>来源/类型标签，例如 Modrinth、CurseForge。</summary>
    public string Tag { get; }

    public bool HasIcon => !string.IsNullOrWhiteSpace(IconUrl);
    public bool HasNoIcon => !HasIcon;
    public string Initial => string.IsNullOrWhiteSpace(Title) ? "?" : Title[..1].ToUpperInvariant();

    /// <summary>modrinth / curseforge</summary>
    public string Source { get; }
    public string ProjectId { get; }
    public string Title { get; }
    public string Stats { get; }
    public string Description { get; }
    public ICommand InstallCommand { get; }
}
