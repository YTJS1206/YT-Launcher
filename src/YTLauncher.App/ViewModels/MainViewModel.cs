using System.Net.Http;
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

public sealed partial class MainViewModel : INotifyPropertyChanged
{
    private readonly LauncherSettings _settings;
    private readonly ManifestClient _manifest;
    private readonly FileDownloader _downloader;
    private VersionInstaller _installer;
    private MinecraftLauncher _launcher;
    private JavaInstaller _javaInstaller;

    private readonly List<string> _logLines = new();
    private const int LogLineLimit = 2000;

    // 日志每行都刷 TextBox 会拖垮 UI，合并成定时刷新
    private readonly DispatcherTimer _logTimer;
    private bool _logDirty;

    private CancellationTokenSource? _cts;
    private AuthResult? _auth;
    private GameSession? _session;

    public MainViewModel()
    {
        _settings = LauncherSettings.Load();

        _manifest = new ManifestClient { UseMirror = _settings.UseMirror };
        _downloader = new FileDownloader();
        _installer = new VersionInstaller(_settings.GameRoot, _downloader, _manifest);
        _launcher = new MinecraftLauncher(_installer);
        _javaInstaller = new JavaInstaller(Path.Combine(_installer.Root, "runtime"));
        _instances = new InstanceService(_installer.Root);
        _serverStore = new ServerStore(_installer.Root);

        InstalledVersionsView = new ListCollectionView(Versions)
        {
            Filter = o => o is VersionItem { Installed: true }
        };

        // 设置改动后自动保存（防抖 500ms），不再需要「保存」按钮
        _autoSaveTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(500)
        };
        _autoSaveTimer.Tick += (_, _) =>
        {
            _autoSaveTimer.Stop();
            SaveSettingsQuietly();
        };
        PropertyChanged += OnSettingsPropertyChanged;

        _logTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _logTimer.Tick += (_, _) =>
        {
            if (!_logDirty) return;
            _logDirty = false;
            LogText = BuildLogText();
        };
        _logTimer.Start();

        LoadBackground();

        VersionsView = CollectionViewSource.GetDefaultView(Versions);
        VersionsView.Filter = VersionFilter;

        RefreshCommand = new RelayCommand(ForceRefreshVersionsAsync, onError: HandleCommandError);
        LaunchCommand = new RelayCommand(LaunchAsync, onError: HandleCommandError);
        LoginCommand = new RelayCommand(LoginAsync, onError: HandleCommandError);
        SaveSettingsCommand = new RelayCommand(SaveSettingsAsync, onError: HandleCommandError);
        CancelCommand = new RelayCommand(CancelAsync, onError: HandleCommandError);
        OpenGameFolderCommand = new RelayCommand(OpenGameFolderAsync, onError: HandleCommandError);
        OpenInstanceFolderCommand = new RelayCommand(OpenInstanceFolderAsync, onError: HandleCommandError);
        DownloadJavaCommand = new RelayCommand(DownloadJavaAsync, onError: HandleCommandError);
        InstallFabricCommand = new RelayCommand(InstallFabricAsync, onError: HandleCommandError);
        InstallQuiltCommand = new RelayCommand(InstallQuiltAsync, onError: HandleCommandError);
        InstallForgeCommand = new RelayCommand(InstallForgeAsync, onError: HandleCommandError);
        InstallNeoForgeCommand = new RelayCommand(InstallNeoForgeAsync, onError: HandleCommandError);
        RefreshModsCommand = new RelayCommand(LoadModsAsync, onError: HandleCommandError);
        SearchModsCommand = new RelayCommand(SearchModsAsync, onError: HandleCommandError);
        LoadMoreCommand = new RelayCommand(LoadMoreAsync, onError: HandleCommandError);
        OpenLogsFolderCommand = new RelayCommand(OpenLogsFolderAsync, onError: HandleCommandError);
        OpenScreenshotsCommand = new RelayCommand(OpenScreenshotsAsync, onError: HandleCommandError);
        BackupSavesCommand = new RelayCommand(BackupSavesAsync, onError: HandleCommandError);
        CleanCacheCommand = new RelayCommand(CleanCacheAsync, onError: HandleCommandError);
        AnalyzeLogsCommand = new RelayCommand(AnalyzeLogsAsync, onError: HandleCommandError);
        ShowServersCommand = new RelayCommand(() => { ShowServersPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        ShowDownloadVersionsCommand = new RelayCommand(() => { SetDownloadCategory("game"); ShowDownloadPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        ResetFiltersCommand = new RelayCommand(() => { ResetDownloadFilters(); return Task.CompletedTask; }, onError: HandleCommandError);
        RefreshInstancesCommand = new RelayCommand(LoadInstancesAsync, onError: HandleCommandError);
        SaveInstanceSettingsCommand = new RelayCommand(SaveInstanceSettingsAsync, onError: HandleCommandError);
        OpenInstanceDirCommand = new RelayCommand(OpenInstanceDirAsync, onError: HandleCommandError);
        OpenInstancePacksCommand = new RelayCommand(() => OpenSubDirAsync("resourcepacks"), onError: HandleCommandError);
        OpenInstanceShadersCommand = new RelayCommand(() => OpenSubDirAsync("shaderpacks"), onError: HandleCommandError);
        OpenInstanceSavesCommand = new RelayCommand(() => OpenSubDirAsync("saves"), onError: HandleCommandError);
        ExportInstanceCommand = new RelayCommand(ExportInstanceAsync, onError: HandleCommandError);
        CheckFilesCommand = new RelayCommand(CheckFilesAsync, onError: HandleCommandError);
        DeleteVersionCommand = new RelayCommand(DeleteSelectedVersionAsync, onError: HandleCommandError);
        RefreshInstanceContentCommand = new RelayCommand(RefreshInstanceContentAsync, onError: HandleCommandError);
        AddServerCommand = new RelayCommand(AddServerAsync, onError: HandleCommandError);
        RetryVersionsCommand = new RelayCommand(ForceRefreshVersionsAsync, onError: HandleCommandError);
        ExportLogCommand = new RelayCommand(ExportLogAsync, onError: HandleCommandError);
        ClearLogCommand = new RelayCommand(ClearLogAsync, onError: HandleCommandError);
        RefreshServersCommand = new RelayCommand(RefreshServersAsync, onError: HandleCommandError);
        ClearSearchCommand = new RelayCommand(() => { ClearSearch(); return Task.CompletedTask; }, onError: HandleCommandError);
        OpenModsFolderCommand = new RelayCommand(OpenModsFolderAsync, onError: HandleCommandError);
        GoVersionsCommand = new RelayCommand(() => { ShowVersionsPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        GoDownloadCommand = new RelayCommand(() => { ShowDownloadPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        GoModsCommand = new RelayCommand(() => { ShowModsPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        GoInstancesCommand = new RelayCommand(() => { ShowInstancesPage(); return Task.CompletedTask; }, onError: HandleCommandError);
        GoServersCommand = new RelayCommand(() => { ShowServersPage(); return Task.CompletedTask; }, onError: HandleCommandError);
    }

    // ---------- 数据 ----------

    public ObservableCollection<VersionItem> Versions { get; } = new();
    /// <summary>「版本」页只显示已安装的版本，在线下载统一放到下载页。</summary>
    public ListCollectionView InstalledVersionsView { get; }

    public string InstalledCountText => InstalledVersionsView.Count == 0
        ? "还没有安装任何版本"
        : $"已安装 {InstalledVersionsView.Count} 个版本";

    public bool HasInstalledVersions => InstalledVersionsView.Count > 0;
    public ObservableCollection<ModItem> Mods { get; } = new();
    public ObservableCollection<InstanceItem> Instances { get; } = new();
    public ObservableCollection<PackEntryItem> ResourcePacks { get; } = new();
    public ObservableCollection<PackEntryItem> ShaderPacks { get; } = new();
    public ObservableCollection<SaveEntryItem> Saves { get; } = new();
    public ObservableCollection<BackupEntryItem> Backups { get; } = new();
    public ObservableCollection<ServerItem> Servers { get; } = new();
    public ObservableCollection<AuthResult> Accounts { get; } = new();
    public ObservableCollection<VersionItem> RecentVersions { get; } = new();

    /// <summary>侧栏用：最近装过的几个版本。</summary>
    public void RefreshRecentVersions()
    {
        RecentVersions.Clear();

        foreach (var item in Versions.Where(v => v.Installed)
                     .OrderByDescending(v => v.ReleaseTime).Take(5))
            RecentVersions.Add(item);

        OnPropertyChanged(nameof(HasRecentVersions));
    }

    public bool HasRecentVersions => RecentVersions.Count > 0;
    public ObservableCollection<DownloadItem> SearchResults { get; } = new();
    public ICollectionView VersionsView { get; }

    public ICommand RefreshCommand { get; }
    public ICommand LaunchCommand { get; }
    public ICommand LoginCommand { get; }
    public ICommand SaveSettingsCommand { get; }
    public ICommand CancelCommand { get; }
    public ICommand OpenGameFolderCommand { get; }
    public ICommand OpenInstanceFolderCommand { get; }
    public ICommand DownloadJavaCommand { get; }
    public ICommand GoVersionsCommand { get; }
    public ICommand GoDownloadCommand { get; }
    public ICommand GoModsCommand { get; }
    public ICommand GoInstancesCommand { get; }
    public ICommand GoServersCommand { get; }
    public ICommand InstallFabricCommand { get; }
    public ICommand InstallQuiltCommand { get; }
    public ICommand InstallForgeCommand { get; }
    public ICommand InstallNeoForgeCommand { get; }
    public ICommand RefreshModsCommand { get; }
    public ICommand SearchModsCommand { get; }
    public ICommand RefreshInstancesCommand { get; }
    public ICommand SaveInstanceSettingsCommand { get; }
    public ICommand OpenInstanceDirCommand { get; }
    public ICommand OpenInstancePacksCommand { get; }
    public ICommand OpenInstanceShadersCommand { get; }
    public ICommand OpenInstanceSavesCommand { get; }
    public ICommand ExportInstanceCommand { get; }
    public ICommand CheckFilesCommand { get; }
    public ICommand RefreshInstanceContentCommand { get; }
    public ICommand AddServerCommand { get; }
    public ICommand ExportLogCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand RefreshServersCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand LoadMoreCommand { get; }
    public ICommand ResetFiltersCommand { get; }
    public ICommand OpenLogsFolderCommand { get; }
    public ICommand OpenScreenshotsCommand { get; }
    public ICommand BackupSavesCommand { get; }
    public ICommand CleanCacheCommand { get; }
    public ICommand AnalyzeLogsCommand { get; }
    public ICommand ShowDownloadVersionsCommand { get; }
    public ICommand ShowServersCommand { get; }
    public ICommand OpenModsFolderCommand { get; }

    // ---------- 状态 ----------

    private string _status = "准备就绪";
    public string Status
    {
        get => _status;
        set => Set(ref _status, value);
    }

    private double _progress;
    public double Progress
    {
        get => _progress;
        set => Set(ref _progress, value);
    }

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (!Set(ref _isBusy, value)) return;
            (CancelCommand as RelayCommand)?.RaiseCanExecuteChanged();

            // 下载/启动期间改的设置先记着，任务结束后统一落盘并重建服务
            if (!value && _settingsDirty) SaveSettingsQuietly();
        }
    }

    private string _accountName = "未登录";
    public string AccountName
    {
        get => _accountName;
        set
        {
            if (!Set(ref _accountName, value)) return;
            OnPropertyChanged(nameof(AccountInitial));
            OnPropertyChanged(nameof(IsLoggedIn));
        }
    }

    public bool IsLoggedIn => _accountName != "未登录";

    private string _accountTypeText = "";
    /// <summary>当前账号类型：正版 / 第三方验证 / 离线。</summary>
    public string AccountTypeText
    {
        get => _accountTypeText;
        private set => Set(ref _accountTypeText, value);
    }

    private static string AccountTypeLabel(AuthResult auth) => auth.UserType switch
    {
        "msa" => "正版",
        "mojang" => "第三方验证",
        _ => "离线"
    };

    /// <summary>切换已登录的账号（令牌只在内存里，重启要重新登录）。</summary>
    public void SwitchAccount(AuthResult account)
    {
        _auth = account;
        AccountName = account.PlayerName;
        AccountTypeText = AccountTypeLabel(account);
        Status = $"已切换到 {account.PlayerName}";
        AppendLog($"切换账号：{account.PlayerName}");
    }
    public string AccountInitial => IsLoggedIn ? _accountName[..1].ToUpperInvariant() : "?";

    public string AppVersion => "v" + VersionInfo.Version;

    private ImageSource? _skinHead;
    public ImageSource? SkinHead
    {
        get => _skinHead;
        private set => Set(ref _skinHead, value);
    }

    private string _skinStatus = "未登录";
    public string SkinStatus
    {
        get => _skinStatus;
        set => Set(ref _skinStatus, value);
    }

    public async Task RefreshSkinAsync()
    {
        if (_auth is null)
        {
            SkinHead = null;
            SkinStatus = "先登录才能看皮肤";
            return;
        }

        try
        {
            var service = new SkinService();
            var url = await service.GetSkinUrlAsync(_auth.Uuid);
            if (string.IsNullOrEmpty(url))
            {
                SkinHead = null;
                SkinStatus = "这个账号没有自定义皮肤";
                return;
            }

            var bytes = await HttpClientProvider.Shared.GetByteArrayAsync(url);

            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = new MemoryStream(bytes);
            bitmap.EndInit();
            bitmap.Freeze();

            // 皮肤图是 64x64，头在 (8,8) 的 8x8 区域
            SkinHead = new CroppedBitmap(bitmap, new Int32Rect(8, 8, 8, 8));
            SkinStatus = "已加载当前皮肤";
        }
        catch (Exception ex)
        {
            SkinHead = null;
            SkinStatus = "读取皮肤失败：" + ex.Message;
        }
    }

    public async Task UploadSkinAsync(string pngPath, bool slim)
    {
        if (_auth is null)
        {
            Status = "先登录才能上传皮肤";
            return;
        }

        try
        {
            Status = "正在上传皮肤…";
            await new SkinService().UploadAsync(_auth.AccessToken, pngPath, slim);
            await RefreshSkinAsync();
            Status = "皮肤已上传（游戏内可能要重启才生效）";
        }
        catch (Exception ex)
        {
            Status = "上传皮肤失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    public async Task ResetSkinAsync()
    {
        if (_auth is null)
        {
            Status = "先登录才能恢复默认皮肤";
            return;
        }

        try
        {
            await new SkinService().ResetAsync(_auth.AccessToken);
            await RefreshSkinAsync();
            Status = "已恢复默认皮肤";
        }
        catch (Exception ex)
        {
            Status = "恢复默认失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
    }

    private string _logFilter = "";
    public string LogFilter
    {
        get => _logFilter;
        set
        {
            if (!Set(ref _logFilter, value)) return;
            LogText = BuildLogText();
        }
    }

    private string BuildLogText()
    {
        if (string.IsNullOrWhiteSpace(_logFilter))
            return string.Join(Environment.NewLine, _logLines);

        return string.Join(Environment.NewLine,
            _logLines.Where(l => l.Contains(_logFilter, StringComparison.OrdinalIgnoreCase)));
    }

    private string _logText = "";
    public string LogText
    {
        get => _logText;
        private set => Set(ref _logText, value);
    }

    private string _searchText = "";
    public string SearchText
    {
        get => _searchText;
        set
        {
            if (!Set(ref _searchText, value)) return;
            OnPropertyChanged(nameof(IsSearchEmpty));
            VersionsView.Refresh();
        }
    }

    /// <summary>搜索框为空时显示占位提示。</summary>
    public bool IsSearchEmpty => string.IsNullOrWhiteSpace(_searchText);

    private bool _showSnapshots;
    public bool ShowSnapshots
    {
        get => _showSnapshots;
        set
        {
            if (!Set(ref _showSnapshots, value)) return;
            VersionsView.Refresh();
        }
    }

    private string _versionCountText = "";
    public string VersionCountText
    {
        get => _versionCountText;
        set => Set(ref _versionCountText, value);
    }

    private VersionItem? _selectedVersion;
    public VersionItem? SelectedVersion
    {
        get => _selectedVersion;
        set
        {
            if (!Set(ref _selectedVersion, value)) return;

            OnPropertyChanged(nameof(HasSelectedVersion));
            OnPropertyChanged(nameof(VersionDetailType));
            OnPropertyChanged(nameof(VersionDetailPath));
            OnPropertyChanged(nameof(VersionDetailInstalledText));
        }
    }

    public bool HasSelectedVersion => _selectedVersion is not null;

    public string VersionDetailType => _selectedVersion?.TypeLabel ?? "";

    public string VersionDetailPath => _selectedVersion is null
        ? ""
        : _installer.VersionDir(_selectedVersion.Id);

    public string VersionDetailInstalledText =>
        _selectedVersion is null ? "" : (_selectedVersion.Installed ? "已安装" : "未安装");

    public ICommand DeleteVersionCommand { get; private set; } = null!;

    private async Task DeleteSelectedVersionAsync()
    {
        if (_selectedVersion is null) return;

        var answer = MessageBox.Show(
            $"删除版本 {_selectedVersion.Id}？\n存档和实例目录不会被删。",
            "删除版本", MessageBoxButton.YesNo, MessageBoxImage.Warning);

        if (answer != MessageBoxResult.Yes) return;

        try
        {
            var dir = _installer.VersionDir(_selectedVersion.Id);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);

            Versions.Remove(_selectedVersion);
            _selectedVersion = null;
            OnPropertyChanged(nameof(SelectedVersion));
            OnPropertyChanged(nameof(HasSelectedVersion));

            UpdateCounts();
            Status = "版本已删除";
        }
        catch (Exception ex)
        {
            Status = "删除失败：" + ex.Message;
            AppendLog(ex.ToString());
        }

        await Task.CompletedTask;
    }

    private int _page;

    public bool IsHomePage => _page == 0;
    public bool IsVersionsPage => _page == 1;
    public bool IsInstancesPage => _page == 2;
    public bool IsModsPage => _page == 3;
    public bool IsDownloadPage => _page == 4;
    public bool IsServersPage => _page == 5;
    public bool IsSettingsPage => _page == 6;
    public bool IsToolsPage => _page == 7;

    private string _modrinthQuery = "";
    public string ModrinthQuery
    {
        get => _modrinthQuery;
        set => Set(ref _modrinthQuery, value);
    }

    private string _downloadSource = "modrinth";
    public string DownloadSource
    {
        get => _downloadSource;
        set
        {
            if (!Set(ref _downloadSource, value)) return;
            OnPropertyChanged(nameof(IsModrinthSource));
            OnPropertyChanged(nameof(IsCurseForgeSource));
        }
    }

    public bool IsModrinthSource => _downloadSource == "modrinth";
    public bool IsCurseForgeSource => _downloadSource == "curseforge";

    public void SetDownloadSource(string source)
    {
        DownloadSource = source;
        ClearSearch();
        RefreshContent();
    }

    public string CurseForgeApiKey
    {
        get => _settings.CurseForgeApiKey ?? "";
        set
        {
            _settings.CurseForgeApiKey = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
            OnPropertyChanged();
        }
    }

    private string _downloadCategory = "mod";
    public string DownloadCategory
    {
        get => _downloadCategory;
        private set
        {
            if (!Set(ref _downloadCategory, value)) return;
            OnPropertyChanged(nameof(IsGameCategory));
            OnPropertyChanged(nameof(IsContentCategory));
        }
    }

    public bool IsGameCategory => _downloadCategory == "game";
    public bool IsContentCategory => !IsGameCategory;

    public void SetDownloadCategory(string category)
    {
        DownloadCategory = category;

        if (category == "game")
        {
            ClearSearch();
            return;
        }

        _downloadType = category;
        OnPropertyChanged(nameof(IsDownloadMods));
        OnPropertyChanged(nameof(IsDownloadModpacks));
        OnPropertyChanged(nameof(IsDownloadPacks));
        OnPropertyChanged(nameof(IsDownloadShaders));
        OnPropertyChanged(nameof(IsDownloadWorlds));
        ClearSearch();
        RefreshContent();
    }

    private VersionItem? _latestRelease;
    public VersionItem? LatestRelease
    {
        get => _latestRelease;
        private set => Set(ref _latestRelease, value);
    }

    private VersionItem? _latestSnapshot;
    public VersionItem? LatestSnapshot
    {
        get => _latestSnapshot;
        private set => Set(ref _latestSnapshot, value);
    }

    private string _downloadType = "mod";
    public string DownloadType
    {
        get => _downloadType;
        set
        {
            if (!Set(ref _downloadType, value)) return;
            OnPropertyChanged(nameof(IsDownloadMods));
            OnPropertyChanged(nameof(IsDownloadModpacks));
            OnPropertyChanged(nameof(IsDownloadDatapacks));
            OnPropertyChanged(nameof(IsDownloadPacks));
            OnPropertyChanged(nameof(IsDownloadShaders));
            OnPropertyChanged(nameof(IsDownloadWorlds));
        }
    }

    public bool IsDownloadMods => _downloadType == "mod";
    public bool IsDownloadModpacks => _downloadType == "modpack";
    public bool IsDownloadDatapacks => _downloadType == "datapack";
    public bool IsDownloadPacks => _downloadType == "resourcepack";
    public bool IsDownloadShaders => _downloadType == "shader";
    public bool IsDownloadWorlds => _downloadType == "world";

    public void SetDownloadType(string type)
    {
        DownloadType = type;
        ClearSearch();
        RefreshContent();
    }

    private string _contentHint = "";
    /// <summary>内容区顶部的提示（热门/结果数/未选版本等）。</summary>
    public string ContentHint
    {
        get => _contentHint;
        set => Set(ref _contentHint, value);
    }

    // ---------- 下载页筛选条件（仿 PCL：名称 / 版本 / 类型 / 来源 / 排序）----------

    public ObservableCollection<string> GameVersionOptions { get; } = new();
    public ObservableCollection<string> LoaderOptions { get; } = new() { "全部", "Fabric", "Forge", "NeoForge", "Quilt" };
    public ObservableCollection<string> SourceOptions { get; } = new() { "全部", "Modrinth", "CurseForge" };
    public ObservableCollection<string> SortOptions { get; } = new() { "下载量", "更新时间", "相关度" };

    private string _selectedGameVersion = "全部";
    public string SelectedGameVersion
    {
        get => _selectedGameVersion;
        set => Set(ref _selectedGameVersion, value);
    }

    private string _selectedLoader = "全部";
    public string SelectedLoader
    {
        get => _selectedLoader;
        set => Set(ref _selectedLoader, value);
    }

    private string _selectedSource = "全部";
    public string SelectedSourceOption
    {
        get => _selectedSource;
        set
        {
            if (!Set(ref _selectedSource, value)) return;

            // “全部”= Modrinth + CurseForge 一起搜（没有 CF Key 时只出 Modrinth）
            if (value != "全部") SetDownloadSource(value == "CurseForge" ? "curseforge" : "modrinth");
            ClearSearch();
            RefreshContent();
        }
    }

    /// <summary>当前来源是否为“全部”。</summary>
    internal bool SearchBothSources => _selectedSource == "全部";

    private string _selectedSort = "下载量";
    public string SelectedSort
    {
        get => _selectedSort;
        set => Set(ref _selectedSort, value);
    }

    /// <summary>把界面筛选条件换成 API 参数。</summary>
    internal (string? Game, string? Loader, string Index) DownloadFilters()
    {
        var (game, loader) = InstanceTarget();

        if (SelectedGameVersion is { Length: > 0 } v && v != "全部") game = v;
        if (SelectedLoader != "全部") loader = SelectedLoader.ToLowerInvariant();
        if (_downloadType != "mod") loader = null;

        var index = SelectedSort switch
        {
            "更新时间" => "updated",
            "相关度" => "relevance",
            _ => "downloads"
        };

        return (game, loader, index);
    }

    /// <summary>重置筛选条件并重新加载。</summary>
    public void ResetDownloadFilters()
    {
        ModrinthQuery = "";
        SelectedGameVersion = "全部";
        SelectedLoader = "全部";
        SelectedSort = "下载量";
        SelectedSourceOption = "全部";
        ClearSearch();
        RefreshContent();
    }

    private int _searchOffset;
    private int _searchTotal;

    private bool _hasSearchResults;
    public bool HasSearchResults
    {
        get => _hasSearchResults;
        set
        {
            if (!Set(ref _hasSearchResults, value)) return;
            OnPropertyChanged(nameof(ShowInstalledMods));
        }
    }

    public bool ShowInstalledMods => !_hasSearchResults;

    private string _modsHeader = "先选一个版本";
    public string ModsHeader
    {
        get => _modsHeader;
        set => Set(ref _modsHeader, value);
    }

    private string _crashHint = "";
    public string CrashHint
    {
        get => _crashHint;
        set => Set(ref _crashHint, value);
    }

    // ---------- 设置项 ----------

    public string GameRoot
    {
        get => _settings.GameRoot;
        set { _settings.GameRoot = value; OnPropertyChanged(); }
    }

    // 内存用滑块：Slider 给的是 double，单独做个代理
    public double MaxMemorySlider
    {
        get => _settings.MaxMemoryMb;
        set
        {
            var rounded = (int)Math.Round(value);
            if (_settings.MaxMemoryMb == rounded) return;

            _settings.MaxMemoryMb = rounded;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MaxMemoryText));
        }
    }

    public string MaxMemoryText => $"{_settings.MaxMemoryMb} MB";

    public ObservableCollection<string> JavaOptions { get; } = new();

    private string _selectedJavaOption = "自动选择";
    public string SelectedJavaOption
    {
        get => _selectedJavaOption;
        set
        {
            if (!Set(ref _selectedJavaOption, value)) return;

            _settings.JavaPath = value == "自动选择" ? null : value;
            JavaPath = value == "自动选择" ? "" : value;
            DetectJava();
        RefreshJavaOptions();
        }
    }

    public void RefreshJavaOptions()
    {
        JavaOptions.Clear();
        JavaOptions.Add("自动选择");

        try
        {
            var paths = JavaLocator.Scan().Concat(_javaInstaller.Installed())
                .Select(j => j.Path)
                .Distinct(StringComparer.OrdinalIgnoreCase);

            foreach (var path in paths) JavaOptions.Add(path);
        }
        catch (Exception)
        {
            // 扫描失败只保留自动
        }

        var current = _settings.JavaPath;
        _selectedJavaOption = string.IsNullOrEmpty(current) ? "自动选择" : current;
        OnPropertyChanged(nameof(SelectedJavaOption));
    }

    public string JavaPath
    {
        get => _settings.JavaPath ?? "";
        set { _settings.JavaPath = string.IsNullOrWhiteSpace(value) ? null : value; OnPropertyChanged(); }
    }

    public int MaxMemoryMb
    {
        get => _settings.MaxMemoryMb;
        set
        {
            _settings.MaxMemoryMb = Math.Clamp(value, 512, 32768);
            OnPropertyChanged();
            OnPropertyChanged(nameof(MemoryText));
        }
    }

    public int WindowWidth
    {
        get => _settings.WindowWidth;
        set { _settings.WindowWidth = Math.Clamp(value, 320, 7680); OnPropertyChanged(); }
    }

    public int WindowHeight
    {
        get => _settings.WindowHeight;
        set { _settings.WindowHeight = Math.Clamp(value, 240, 4320); OnPropertyChanged(); }
    }

    public bool Fullscreen
    {
        get => _settings.Fullscreen;
        set { _settings.Fullscreen = value; OnPropertyChanged(); }
    }

    public string JvmArgs
    {
        get => _settings.JvmArgs;
        set { _settings.JvmArgs = value; OnPropertyChanged(); }
    }

    public string GameArgs
    {
        get => _settings.GameArgs;
        set { _settings.GameArgs = value; OnPropertyChanged(); }
    }

    public string AccentColor => _settings.AccentColor;

    private ImageSource? _backgroundSource;

    public ImageSource? BackgroundImageSource
    {
        get => _backgroundSource;
        private set
        {
            if (!Set(ref _backgroundSource, value)) return;
            OnPropertyChanged(nameof(HasBackground));
            try
            {
                UI.ThemeManager.SetBackgroundVisible(value is not null);
            }
            catch (Exception)
            {
                // 主题未初始化时忽略
            }
        }
    }

    public bool HasBackground => _backgroundSource is not null;

    public string BackgroundFileName =>
        string.IsNullOrEmpty(_settings.BackgroundImagePath)
            ? "未设置"
            : _settings.BackgroundImagePath.StartsWith("builtin:", StringComparison.Ordinal)
                ? "内置：" + _settings.BackgroundImagePath["builtin:".Length..]
                : Path.GetFileName(_settings.BackgroundImagePath);

    /// <summary>用内置背景（打包在 exe 里的图片）。</summary>
    public void SetBuiltinBackground(string fileName)
    {
        _settings.BackgroundImagePath = "builtin:" + fileName;
        _settings.Save();
        LoadBackground();
        OnPropertyChanged(nameof(BackgroundFileName));
    }

    public void SetBackgroundImage(string? path)
    {
        _settings.BackgroundImagePath = string.IsNullOrWhiteSpace(path) ? null : path;
        _settings.Save();
        LoadBackground();
        OnPropertyChanged(nameof(BackgroundFileName));
    }

    /// <summary>背景图解码宽度上限：窗口默认 1000 宽，放大到 1920 足够且不会白占内存。</summary>
    private const int MaxBackgroundDecodeWidth = 1920;

    private void LoadBackground()
    {
        var path = _settings.BackgroundImagePath;

        if (string.IsNullOrWhiteSpace(path))
        {
            BackgroundImageSource = null;
            UI.ThemeManager.SetBackgroundVisible(false);
            return;
        }

        if (path.StartsWith("builtin:", StringComparison.Ordinal))
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(
                    $"pack://application:,,,/Assets/{path["builtin:".Length..]}", UriKind.Absolute);
                // 背景只在 1000 宽左右的窗口里显示，按原分辨率常驻会白占内存
                bitmap.DecodePixelWidth = MaxBackgroundDecodeWidth;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
                BackgroundImageSource = bitmap;
            }
            catch (Exception)
            {
                BackgroundImageSource = null;
            }

            return;
        }

        if (!File.Exists(path))
        {
            BackgroundImageSource = null;
            return;
        }

        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(path);
            // 4K/8K 自选图按原分辨率解码会常驻几十上百 MB，限制到窗口级别就够
            bitmap.DecodePixelWidth = MaxBackgroundDecodeWidth;
            bitmap.EndInit();
            bitmap.Freeze();

            BackgroundImageSource = bitmap;
        }
        catch (Exception)
        {
            BackgroundImageSource = null;
        }
    }

    public bool IsLightTheme => string.Equals(_settings.ThemeMode, "light", StringComparison.OrdinalIgnoreCase);

    public void SetAccent(string hex)
    {
        _settings.AccentColor = hex;
        ThemeManager.Apply(_settings.AccentColor, _settings.ThemeMode);
        _settings.Save();
        OnPropertyChanged(nameof(AccentColor));
    }

    public void SetThemeMode(string mode)
    {
        _settings.ThemeMode = mode;
        ThemeManager.Apply(_settings.AccentColor, _settings.ThemeMode);
        _settings.Save();
        OnPropertyChanged(nameof(IsLightTheme));
    }

    public bool VerifyBeforeLaunch
    {
        get => _settings.VerifyBeforeLaunch;
        set { _settings.VerifyBeforeLaunch = value; OnPropertyChanged(); }
    }

    public bool AutoDownloadJava
    {
        get => _settings.AutoDownloadJava;
        set { _settings.AutoDownloadJava = value; OnPropertyChanged(); }
    }

    public bool UseMirror
    {
        get => _settings.UseMirror;
        set
        {
            _settings.UseMirror = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DownloadSourceText));
        }
    }

    public string MicrosoftClientId
    {
        get => _settings.MicrosoftClientId ?? "";
        set { _settings.MicrosoftClientId = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); OnPropertyChanged(); }
    }

    private string _javaStatus = "正在检测 Java…";
    public string JavaStatus
    {
        get => _javaStatus;
        set => Set(ref _javaStatus, value);
    }

    // ---------- 生命周期 ----------

    public async Task InitializeAsync()
    {
        AppendLog($"YT Launcher 启动，游戏目录：{_installer.Root}");
        DetectJava();
        await LoadVersionsAsync();
    }

    public void Shutdown()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception)
        {
            // 退出时保存失败不影响关闭
        }

        _cts?.Cancel();
        // 只释放句柄，不杀进程：关掉启动器时游戏应该继续跑
        _session?.Dispose();
    }

    public void ShowHomePage() => SetPage(0);
        public void ShowVersionsPage()
    {
        InstalledVersionsView.Refresh();
        OnPropertyChanged(nameof(InstalledCountText));
        OnPropertyChanged(nameof(HasInstalledVersions));
        SetPage(1);
    }
        public void ShowDownloadPage()
    {
        SetPage(4);
        if (IsContentCategory) RefreshContent();
    }
    public void ShowSettingsPage() => SetPage(6);
        public void ShowToolsPage()
    {
        OnPropertyChanged(nameof(ToolsGameRoot));
        SetPage(7);
    }

    public void ShowServersPage()
    {
        SetPage(5);
        _ = LoadServersAsync();
    }

    public void ShowModsPage()
    {
        SetPage(3);
        _ = LoadModsAsync();
    }

    public void ShowInstancesPage()
    {
        SetPage(2);
        _ = LoadInstancesAsync();
    }

    /// <summary>当前页面索引（0 启动、1 版本、2 实例、3 模组、4 下载、5 服务器、6 设置）。</summary>
    public int CurrentPage => _page;

    /// <summary>页面切换事件：窗口按它在懒加载的页面之间切换。</summary>
    public event Action<int>? PageChanged;

    private void SetPage(int page)
    {
        if (_page == page) return;
        _page = page;
        OnPropertyChanged(nameof(CurrentPage));
        PageChanged?.Invoke(page);
        OnPropertyChanged(nameof(IsHomePage));
        OnPropertyChanged(nameof(IsVersionsPage));
        OnPropertyChanged(nameof(IsInstancesPage));
        OnPropertyChanged(nameof(IsModsPage));
        OnPropertyChanged(nameof(IsDownloadPage));
        OnPropertyChanged(nameof(IsServersPage));
        OnPropertyChanged(nameof(IsSettingsPage));
        OnPropertyChanged(nameof(IsToolsPage));
    }

    // ---------- 首页 ----------

    public bool HasLastVersion => !string.IsNullOrEmpty(_settings.LastVersionId);
    public string HeroVersionId => _settings.LastVersionId ?? "未选择版本";

    public bool HasNoSelectedVersion => string.IsNullOrEmpty(_settings.LastVersionId);

    public System.Windows.Media.ImageSource? HeroIconSource
    {
        get
        {
            var id = _settings.LastVersionId;
            if (string.IsNullOrEmpty(id)) return null;
            return Versions.FirstOrDefault(v => v.Id == id)?.IconSource;
        }
    }
    public string MemoryText => $"{_settings.MaxMemoryMb} MB";
    public string DownloadSourceText => _settings.UseMirror ? "BMCLAPI" : "官方源";

    /// <summary>上次启动的版本装没装。</summary>
    public string LastVersionStatus
    {
        get
        {
            if (!HasLastVersion) return "去「版本」页挑一个装上";
            return _installer.IsInstalled(_settings.LastVersionId!) ? "已安装" : "未安装";
        }
    }

    public void NotifyHomeChanged()
    {
        OnPropertyChanged(nameof(HasLastVersion));
        OnPropertyChanged(nameof(HeroVersionId));
        OnPropertyChanged(nameof(HeroIconSource));
        OnPropertyChanged(nameof(HasNoSelectedVersion));
        OnPropertyChanged(nameof(LastVersionStatus));
        OnPropertyChanged(nameof(MemoryText));
        OnPropertyChanged(nameof(DownloadSourceText));
    }

    // ---------- 版本列表 ----------



    /// <summary>把本地已有的版本（Fabric 等）补进列表，清单里查不到它们。</summary>



    /// <summary>跑官方 installer（--installClient）装加载器，再把生成的 json 与原版合并。</summary>

    private Task InstallFabricAsync() => InstallLoaderAsync(LoaderMetaService.Fabric);

    private Task InstallQuiltAsync() => InstallLoaderAsync(LoaderMetaService.Quilt);


    private readonly ModrinthService _modrinth = new();
    private ServerStore _serverStore;
    private List<string> _pendingServerArgs = new();

    private string _newServerAddress = "";
    public string NewServerAddress
    {
        get => _newServerAddress;
        set => Set(ref _newServerAddress, value);
    }

    private string _serversHeader = "";
    public string ServersHeader
    {
        get => _serversHeader;
        set => Set(ref _serversHeader, value);
    }
    private InstanceService _instances;

    private InstanceItem? _selectedInstance;
    public InstanceItem? SelectedInstance
    {
        get => _selectedInstance;
        set
        {
            if (!Set(ref _selectedInstance, value)) return;

            if (value is not null)
            {
                var match = Versions.FirstOrDefault(v => v.Id == value.Info.Id);
                if (match is not null) SelectedVersion = match;
            }

            LoadInstanceSettings(value);
            _ = LoadInstanceContentAsync(value);
        }
    }

    private int _instanceMemory;
    public int InstanceMemory
    {
        get => _instanceMemory;
        set => Set(ref _instanceMemory, Math.Clamp(value, 512, 32768));
    }

    private int _instanceWidth;
    public int InstanceWidth
    {
        get => _instanceWidth;
        set => Set(ref _instanceWidth, Math.Clamp(value, 320, 7680));
    }

    private int _instanceHeight;
    public int InstanceHeight
    {
        get => _instanceHeight;
        set => Set(ref _instanceHeight, Math.Clamp(value, 240, 4320));
    }

    private bool _instanceFullscreen;
    public bool InstanceFullscreen
    {
        get => _instanceFullscreen;
        set => Set(ref _instanceFullscreen, value);
    }

    private string _instanceJvmArgs = "";
    public string InstanceJvmArgs
    {
        get => _instanceJvmArgs;
        set => Set(ref _instanceJvmArgs, value);
    }

    private string _instanceGameArgs = "";
    public string InstanceGameArgs
    {
        get => _instanceGameArgs;
        set => Set(ref _instanceGameArgs, value);
    }

    private string _instancesHeader = "";
    public string InstancesHeader
    {
        get => _instancesHeader;
        set => Set(ref _instancesHeader, value);
    }





    private async Task InstallCurseForgeAsync(DownloadItem item, string? game, string? loader)
    {
        var key = _settings.CurseForgeApiKey;
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("没有配置 CurseForge API Key");

        var cf = new CurseForgeService(key);
        var files = await cf.GetFilesAsync(long.Parse(item.ProjectId), game, loader);

        var file = files.FirstOrDefault(f => !string.IsNullOrEmpty(f.DownloadUrl));
        var downloadUrl = file?.DownloadUrl;

        if (file is null || string.IsNullOrEmpty(downloadUrl))
        {
            // 作者禁止直链，换签名地址
            var fallback = files.FirstOrDefault()
                ?? throw new InvalidOperationException("没有找到可下载的文件");

            downloadUrl = await cf.GetDownloadUrlAsync(long.Parse(item.ProjectId), fallback.Id);
            if (string.IsNullOrEmpty(downloadUrl))
                throw new InvalidOperationException("作者不允许第三方下载，请到 CurseForge 网页手动下载");

            file = fallback;
        }

        using var downloader = new FileDownloader();

        if (_downloadType == "world")
        {
            var saves = Path.Combine(_installer.Root, "instances", SelectedVersion!.Id, "saves");
            var temp = Path.Combine(Path.GetTempPath(), Path.GetFileName(file.FileName));

            await downloader.DownloadAsync(downloadUrl!, temp, null);
            var folder = WorldInstaller.Install(temp, saves);

            try { File.Delete(temp); } catch (Exception) { }

            Status = $"世界已安装：{folder}";
            AppendLog($"CurseForge 世界：{folder}");
            return;
        }

        var dest = Path.Combine(ContentDir(_downloadType), Path.GetFileName(file.FileName));
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

        await downloader.DownloadAsync(downloadUrl!, dest, null);

        if (_downloadType == "mod")
        {
            new ModIndex(ModsDir).Record(Path.GetFileName(file.FileName),
                new ModRef("curseforge", item.ProjectId, file.Id.ToString()));
            await LoadModsAsync();
        }

        Status = $"已下载 {file.FileName}";
        AppendLog($"CurseForge 下载：{dest}");
    }

    /// <summary>下载一个版本的文件，并按需带上必需的前置（最多递归两层）。</summary>

    private string ContentDir(string type) => type switch
    {
        "resourcepack" => Path.Combine(_installer.Root, "instances", SelectedVersion!.Id, "resourcepacks"),
        "shader" => Path.Combine(_installer.Root, "instances", SelectedVersion!.Id, "shaderpacks"),
        "datapack" => Path.Combine(_installer.Root, "instances", SelectedVersion!.Id, "datapacks"),
        _ => ModsDir
    };

    /// <summary>拖进来的整合包：解析 .mrpack，装好加载器和里面所有文件。</summary>


    /// <summary>整合包里的路径可能带 ../，必须限制在实例目录内。</summary>




    /// <summary>带着 --server/--port 启动，进游戏直接连服务器。</summary>

    private Task ClearLogAsync()
    {
        _logLines.Clear();
        LogText = "";
        return Task.CompletedTask;
    }

    private async Task ExportLogAsync()
    {
        try
        {
            var dir = Path.Combine(_installer.Root, "logs");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, $"launcher-{DateTime.Now:yyyyMMdd-HHmmss}.log");
            await File.WriteAllTextAsync(file, string.Join(Environment.NewLine, _logLines));

            Status = $"日志已导出：{file}";
            AppendLog($"日志导出：{file}");
        }
        catch (Exception ex)
        {
            Status = "导出日志失败：" + ex.Message;
        }
    }





    private Task RefreshServersAsync() => Task.WhenAll(Servers.Select(PingServerAsync));

    private void SaveServers() =>
        _serverStore.Save(Servers.Select(s => s.Server));





    private Task ToggleShaderPackAsync(PackEntryItem item) => ToggleResourcePackAsync(item);









    private string ModsDir =>
        SelectedVersion is null
            ? Path.Combine(_installer.Root, "instances", "_none", "mods")
            : Path.Combine(_installer.Root, "instances", SelectedVersion.Id, "mods");





    // ---------- 启动 ----------




    // ---------- 登录 ----------

    private bool _loggingIn;

    private async Task LoginAsync()
    {
        // 登录不受 IsBusy（下载/启动任务）影响，否则启动器刚打开时点登录会毫无反应
        if (_loggingIn) return;
        _loggingIn = true;
        try
        {
            await LoginFlowAsync();
        }
        finally
        {
            _loggingIn = false;
        }
    }

    /// <summary>弹登录方式选择框，按选择走微软 / 第三方验证 / 离线。</summary>
    private async Task<bool> LoginFlowAsync()
    {
        var request = LoginDialog.Show(Application.Current?.MainWindow,
            IsLoggedIn ? AccountName : Accounts.LastOrDefault()?.PlayerName);
        if (request is null) return false;

        try
        {
            switch (request.Kind)
            {
                case LoginKind.Microsoft:
                    return await LoginInternalAsync();

                case LoginKind.Offline:
                {
                    var auth = OfflineAuth.Create(request.Name);
                    ApplyAccount(auth, "离线");
                    return true;
                }

                case LoginKind.Authlib:
                {
                    Status = "正在登录第三方验证服务器…";
                    using var authlib = new AuthlibAuth();
                    var auth = await authlib.AuthenticateAsync(request.Server, request.User, request.Password);
                    ApplyAccount(auth, "第三方验证");
                    return true;
                }

                default:
                    return false;
            }
        }
        catch (Exception ex)
        {
            Status = "登录失败：" + ex.Message;
            AppendLog(ex.ToString());
            return false;
        }
    }

    /// <summary>登录成功后统一收尾：设置当前账号、加入账号列表、刷新 UI。</summary>
    private void ApplyAccount(AuthResult auth, string methodLabel)
    {
        _auth = auth;
        AccountName = auth.PlayerName;
        AccountTypeText = AccountTypeLabel(auth);
        Status = $"已登录：{auth.PlayerName}（{methodLabel}）";

        // 只有微软正版账号才去拉皮肤，离线和第三方验证没有 Mojang 接口权限
        if (auth.UserType == "msa") _ = RefreshSkinAsync();

        var existing = Accounts.FirstOrDefault(a => a.Uuid == auth.Uuid);
        if (existing is null) Accounts.Add(auth);
        NotifyHomeChanged();
        AppendLog($"登录成功：{auth.PlayerName} ({auth.Uuid}) · {methodLabel}");
    }

    private async Task<bool> LoginInternalAsync()
    {
        var clientId = _settings.MicrosoftClientId;
        if (string.IsNullOrWhiteSpace(clientId))
        {
            Status = "请先在「设置」里填写 Azure 客户端 ID（见 README）";
            ShowSettingsPage();
            return false;
        }

        try
        {
            using var auth = new MicrosoftAuth(clientId);
            Status = "正在申请设备码…";
            var info = await auth.StartDeviceCodeAsync();

            try
            {
                Clipboard.SetText(info.UserCode);
            }
            catch (Exception)
            {
                // 剪贴板被占用时忽略
            }

            try
            {
                Process.Start(new ProcessStartInfo(info.VerificationUri) { UseShellExecute = true });
            }
            catch (Exception)
            {
                // 打不开浏览器就让用户自己打开
            }

            Status = $"在浏览器打开 {info.VerificationUri}，输入代码 {info.UserCode}（已复制）";
            AppendLog($"登录代码：{info.UserCode} → {info.VerificationUri}");

            var progress = new Progress<string>(s => Status = s);
            var result = await auth.WaitForLoginAsync(info, progress);
            ApplyAccount(result, "微软正版");
            return true;
        }
        catch (Exception ex)
        {
            Status = "登录失败：" + ex.Message;
            AppendLog(ex.ToString());
            return false;
        }
    }

    // ---------- 设置与目录 ----------

    private readonly DispatcherTimer _autoSaveTimer;
    private bool _settingsDirty;

    /// <summary>这些属性一变就触发自动保存（后台防抖，不打断操作）。</summary>
    private static readonly HashSet<string> AutoSaveProperties = new(StringComparer.Ordinal)
    {
        "GameRoot", "MaxMemorySlider", "MaxMemoryMb", "Fullscreen",
        "WindowWidth", "WindowHeight", "VerifyBeforeLaunch", "SelectedJavaOption",
        "AutoDownloadJava", "UseMirror", "CurseForgeApiKey", "MicrosoftClientId",
        "JvmArgs", "GameArgs", "AccentColor", "ThemeMode"
    };

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is null || !AutoSaveProperties.Contains(e.PropertyName)) return;
        _settingsDirty = true;
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    /// <summary>把设置写盘；不忙的时候顺便重建依赖设置的服务。</summary>
    private void SaveSettingsQuietly()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            AppendLog("设置保存失败：" + ex.Message);
            return;
        }

        if (IsBusy) return; // 服务重建放到任务结束后做

        RebuildServicesFromSettings();
        _settingsDirty = false;
    }

    /// <summary>设置里的游戏目录、镜像、Java 变了之后，重建相关服务实例。</summary>
    private void RebuildServicesFromSettings()
    {
        _manifest.UseMirror = _settings.UseMirror;
        _installer = new VersionInstaller(_settings.GameRoot, _downloader, _manifest);
        _launcher = new MinecraftLauncher(_installer);
        _javaInstaller = new JavaInstaller(Path.Combine(_installer.Root, "runtime"));
        _instances = new InstanceService(_installer.Root);
        _serverStore = new ServerStore(_installer.Root);
    }
    private Task SaveSettingsAsync()
    {
        if (IsBusy)
        {
            Status = "正在下载或启动，稍后再保存";
            return Task.CompletedTask;
        }

        _settings.Save();
        _manifest.UseMirror = _settings.UseMirror;
        _installer = new VersionInstaller(_settings.GameRoot, _downloader, _manifest);
        _launcher = new MinecraftLauncher(_installer);
        _javaInstaller = new JavaInstaller(Path.Combine(_installer.Root, "runtime"));
        _instances = new InstanceService(_installer.Root);
        _serverStore = new ServerStore(_installer.Root);

        Status = "设置已保存";
        AppendLog($"设置已保存，游戏目录：{_installer.Root}");
        DetectJava();
        return Task.CompletedTask;
    }

    private Task OpenGameFolderAsync()
    {
        try
        {
            Directory.CreateDirectory(_installer.Root);
            Process.Start(new ProcessStartInfo("explorer.exe", _installer.Root) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Status = "打开目录失败：" + ex.Message;
        }
        return Task.CompletedTask;
    }


    private async Task DownloadJavaAsync()
    {
        if (IsBusy) return;

        IsBusy = true;
        Progress = 0;
        _cts = new CancellationTokenSource();

        try
        {
            var major = 21;
            if (SelectedVersion is not null && _installer.IsInstalled(SelectedVersion.Id))
            {
                var detail = ManifestClient.ReadLocal(_installer.VersionJsonPath(SelectedVersion.Id));
                major = JavaLocator.RequiredMajor(detail);
            }

            Status = $"正在下载 Java {major}…";
            _javaInstaller = new JavaInstaller(Path.Combine(_installer.Root, "runtime"));

            var progress = new Progress<JavaDownloadProgress>(p =>
            {
                Progress = p.Percent;
                Status = $"下载 Java {major}：{p.Percent:0}%（{p.Bytes / 1024 / 1024} MB）";
            });

            var java = await _javaInstaller.EnsureAsync(major, progress, _cts.Token);
            Status = $"Java {java.MajorVersion} 已就绪";
            AppendLog($"Java {java.MajorVersion}：{java.Path}");
            DetectJava();
        }
        catch (OperationCanceledException)
        {
            Status = "已取消";
        }
        catch (Exception ex)
        {
            Status = "下载 Java 失败：" + ex.Message;
            AppendLog(ex.ToString());
        }
        finally
        {
            IsBusy = false;
            _cts?.Dispose();
            _cts = null;
        }
    }

    /// <summary>命令里任何没被内部 catch 的异常都落到这里，界面保持存活。</summary>
    private void HandleCommandError(Exception ex)
    {
        Status = "操作失败：" + ex.Message;
        AppendLog(ex.ToString());
    }

    private void DetectJava()
    {
        _ = Task.Run(() =>
        {
            var list = JavaLocator.Scan().Concat(_javaInstaller.Installed())
                .GroupBy(j => j.Path, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(j => j.MajorVersion)
                .ToList();

            var text = list.Count == 0
                ? "未找到，可在设置里下载"
                : string.Join(" / ", list.Select(j => "Java " + j.MajorVersion));

            Application.Current?.Dispatcher.Invoke(() => JavaStatus = text);
        });
    }

    // ---------- 工具 ----------

    /// <summary>简单拆分命令行参数，支持双引号包裹。</summary>
    private static List<string> SplitArgs(string text)
    {
        var result = new List<string>();
        if (string.IsNullOrWhiteSpace(text)) return result;

        var current = new StringBuilder();
        var inQuotes = false;

        foreach (var c in text)
        {
            if (c == '"')
            {
                inQuotes = !inQuotes;
                continue;
            }

            if (char.IsWhiteSpace(c) && !inQuotes)
            {
                if (current.Length > 0)
                {
                    result.Add(current.ToString());
                    current.Clear();
                }
                continue;
            }

            current.Append(c);
        }

        if (current.Length > 0) result.Add(current.ToString());
        return result;
    }

    private void AppendLog(string line)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
        {
            try
            {
                dispatcher.Invoke(() => AppendLog(line));
            }
            catch (TaskCanceledException)
            {
                // 窗口已经关了，丢弃即可
            }
            catch (InvalidOperationException)
            {
                // Dispatcher 已停止
            }

            return;
        }

        _logLines.Add($"[{DateTime.Now:HH:mm:ss}] {line}");
        if (_logLines.Count > LogLineLimit) _logLines.RemoveRange(0, 1000);
        _logDirty = true;
    }

    // ---------- INotifyPropertyChanged ----------

    public event PropertyChangedEventHandler? PropertyChanged;

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
