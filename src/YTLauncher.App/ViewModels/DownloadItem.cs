using System.Windows.Input;

namespace YTLauncher.App.ViewModels;

/// <summary>下载页的统一条目：Modrinth 和 CurseForge 共用一套模板。</summary>
public sealed class DownloadItem
{
    public DownloadItem(string source, string projectId, string title, string stats,
        string description, Func<DownloadItem, Task> install)
    {
        Source = source;
        ProjectId = projectId;
        Title = title;
        Stats = stats;
        Description = description;
        InstallCommand = new RelayCommand(() => install(this), onError: _ => { });
    }

    /// <summary>modrinth / curseforge</summary>
    public string Source { get; }
    public string ProjectId { get; }
    public string Title { get; }
    public string Stats { get; }
    public string Description { get; }
    public ICommand InstallCommand { get; }
}
