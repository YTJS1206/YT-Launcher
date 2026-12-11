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

        // 页面切换统一由 ViewModel 驱动（导航栏、命令、其他页面里的跳转都走这里）
        _vm.PageChanged += index => Dispatcher.Invoke(() => ShowPage(index));

        Loaded += async (_, _) =>
        {
            Animations.FadeSlideIn(RootGrid, 6, 200);
            ShowPage(0, animate: false);
            await _vm.InitializeAsync();
        };

        Closing += (_, _) => _vm.Shutdown();
    }

    // 每次打开都用固定尺寸，不记住上次手动调整的大小
    private const double DefaultWidth = 1140;
    private const double DefaultHeight = 720;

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
        7 => new ToolsView(),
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

    private void OnNavHome(object sender, RoutedEventArgs e) => _vm.ShowHomePage();

    private void OnNavVersions(object sender, RoutedEventArgs e) => _vm.ShowVersionsPage();

    private void OnNavInstances(object sender, RoutedEventArgs e) => _vm.ShowInstancesPage();



    private void OnNavDownload(object sender, RoutedEventArgs e) => _vm.ShowDownloadPage();

    private void OnNavServers(object sender, RoutedEventArgs e) => _vm.ShowServersPage();

    private void OnNavTools(object sender, RoutedEventArgs e) => _vm.ShowToolsPage();

    /// <summary>侧栏/菜单里的「许可与版权声明」。</summary>
    private void OnLicenseClick(object sender, RoutedEventArgs e)
    {
        var dialog = new LicenseDialog { Owner = this };
        dialog.ShowDialog();
    }

    private void OnOpenHomepageClick(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "https://github.com/YTJS1206/YT-Launcher",
                UseShellExecute = true
            });
        }
        catch (Exception)
        {
            // 打不开浏览器时忽略
        }
    }

    /// <summary>标题栏账号头像：点一下弹登录/切换菜单。</summary>
    private void OnTitleAccountClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element) return;

        var menu = new ContextMenu();

        if (!_vm.IsLoggedIn)
        {
            var login = new MenuItem { Header = "登录账号…" };
            login.Click += (_, _) => _vm.LoginCommand.Execute(null);
            menu.Items.Add(login);
        }
        else
        {
            var title = new MenuItem { Header = _vm.AccountName + "（" + _vm.AccountTypeText + "）", IsEnabled = false };
            menu.Items.Add(title);
            menu.Items.Add(new Separator());

            foreach (var account in _vm.Accounts)
            {
                var captured = account;
                var item = new MenuItem { Header = captured.PlayerName, IsChecked = captured.PlayerName == _vm.AccountName };
                item.Click += (_, _) => _vm.SwitchAccount(captured);
                menu.Items.Add(item);
            }

            var login = new MenuItem { Header = "登录新账号…" };
            login.Click += (_, _) => _vm.LoginCommand.Execute(null);
            menu.Items.Add(new Separator());
            menu.Items.Add(login);
        }

        menu.Items.Add(new Separator());
        var license = new MenuItem { Header = "许可与版权声明…" };
        license.Click += (_, _) => OnLicenseClick(this, new RoutedEventArgs());
        menu.Items.Add(license);

        if (false) {
        }

        menu.PlacementTarget = element;
        menu.IsOpen = true;
    }

    private void OnNavSettings(object sender, RoutedEventArgs e) => _vm.ShowSettingsPage();

    private void OnQuickVersion(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VersionItem item }) return;

        _vm.SelectedVersion = item;
        _vm.ShowVersionsPage();
    }

    // ---------- 窗口操作 ----------

    /// <summary>无边框窗口：侧栏/顶栏拖动窗口，双击最大化。</summary>
    private void OnWindowDrag(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (e.ChangedButton != System.Windows.Input.MouseButton.Left) return;

        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 拖拽期间鼠标状态异常时忽略
        }
    }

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
