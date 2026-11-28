using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using YTLauncher.App.UI;
using YTLauncher.App.ViewModels;
using YTLauncher.App.Views;

namespace YTLauncher.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    /// <summary>已创建的页面（按需创建，切换时只改可见性，不重建控件树）。</summary>
    private readonly Dictionary<int, FrameworkElement> _pages = new();

    private int _currentPage = -1;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        ApplyWindowSize();

        Loaded += async (_, _) =>
        {
            Animations.FadeSlideIn(RootGrid, 6, 200);
            ShowPage(0, animate: false);
            await _vm.InitializeAsync();
        };

        Closing += (_, _) => _vm.Shutdown();
    }

    // 每次打开都用固定尺寸，不记住上次手动调整的大小
    private const double DefaultWidth = 1000;
    private const double DefaultHeight = 640;

    /// <summary>默认紧凑尺寸，并限制在屏幕可用区域内。</summary>
    private void ApplyWindowSize()
    {
        var work = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(DefaultWidth, work.Width - 40));
        Height = Math.Max(MinHeight, Math.Min(DefaultHeight, work.Height - 40));
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;
    }

    // ---------- 页面管理 ----------

    private FrameworkElement CreatePage(int index) => index switch
    {
        0 => new HomeView(),
        1 => new VersionsView(),
        2 => new InstancesView(),
        3 => new ModsView(),
        4 => new DownloadView(),
        5 => new ServersView(),
        6 => new SettingsView(),
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    /// <summary>切到指定页面；页面第一次访问时才创建，之后只切可见性。</summary>
    private void ShowPage(int index, bool animate = true)
    {
        if (_currentPage == index) return;

        if (!_pages.TryGetValue(index, out var page))
        {
            page = CreatePage(index);
            page.Visibility = Visibility.Collapsed;
            PageHost.Children.Add(page);
            _pages[index] = page;
        }

        foreach (var pair in _pages)
            pair.Value.Visibility = pair.Key == index ? Visibility.Visible : Visibility.Collapsed;

        _currentPage = index;

        // 首帧动画只做合成层属性（透明度 + 位移），不触发布局
        if (animate) Animations.PageIn(page);
    }

    private void OnNavHome(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 0) return;
        _vm.ShowHomePage();
        ShowPage(0);
    }

    private void OnNavVersions(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 1) return;
        _vm.ShowVersionsPage();
        ShowPage(1);
    }

    private void OnNavInstances(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 2) return;
        _vm.ShowInstancesPage();
        ShowPage(2);
    }

    private void OnNavMods(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 3) return;
        _vm.ShowModsPage();
        ShowPage(3);
    }

    private void OnNavDownload(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 4) return;
        _vm.ShowDownloadPage();
        ShowPage(4);
    }

    private void OnNavServers(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 5) return;
        _vm.ShowServersPage();
        ShowPage(5);
    }

    private void OnNavSettings(object sender, RoutedEventArgs e)
    {
        if (_currentPage == 6) return;
        _vm.ShowSettingsPage();
        ShowPage(6);
    }

    private void OnQuickVersion(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VersionItem item }) return;

        _vm.SelectedVersion = item;
        _vm.ShowVersionsPage();
        ShowPage(1);
    }

    // ---------- 窗口操作 ----------

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnOpenGameFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            var dir = _vm.GameRoot;
            if (!System.IO.Directory.Exists(dir)) System.IO.Directory.CreateDirectory(dir);

            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{dir}\"")
            {
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show("打开目录失败：" + ex.Message, "YT Launcher",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnSwitchAccountClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button) return;

        var menu = new ContextMenu();

        if (_vm.Accounts.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "还没有登录过账号", IsEnabled = false });
        }
        else
        {
            foreach (var account in _vm.Accounts)
            {
                var item = new MenuItem
                {
                    Header = account.PlayerName,
                    IsChecked = account.PlayerName == _vm.AccountName
                };

                var captured = account;
                item.Click += (_, _) => _vm.SwitchAccount(captured);
                menu.Items.Add(item);
            }
        }

        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    // ---------- 拖放导入 ----------

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;

        var path = files[0];
        try
        {
            if (path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                await _vm.ImportInstanceAsync(path);
            else
                await _vm.ImportModpackFromFileAsync(path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "导入失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
