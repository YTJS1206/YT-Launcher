using System.Windows.Input;
using YTLauncher.Core.Services;

namespace YTLauncher.App.ViewModels;

public sealed class ModrinthItem
{
    private readonly ModrinthProject _project;

    public ModrinthItem(ModrinthProject project, Func<ModrinthItem, Task> install)
    {
        _project = project;
        InstallCommand = new RelayCommand(() => install(this), onError: _ => { });
    }

    public string ProjectId => _project.Id;
    public string Title => _project.Title;
    public string Author => _project.Author;

    public string Stats =>
        _project.Downloads >= 1_000_000
            ? $"{_project.Author} · {_project.Downloads / 1_000_000d:0.0}M 下载"
            : $"{_project.Author} · {_project.Downloads / 1000d:0}k 下载";

    public string Description =>
        _project.Description.Length > 110
            ? _project.Description[..110] + "…"
            : _project.Description;

    public ICommand InstallCommand { get; }
}
