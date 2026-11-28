using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using YTLauncher.App.UI;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow()
    {
        InitializeComponent();
        _vm = new MainViewModel();
        DataContext = _vm;
        ApplyWindowSize();

        Loaded += async (_, _) =>
        {
            Animations.FadeSlideIn(RootGrid, 8, 320);
            Animations.PageIn(HomePage);
            await _vm.InitializeAsync();
        };

        Closing += (_, _) => _vm.Shutdown();
    }

    // 每次打开都用固定尺寸，不记住上次手动调整的大小
    private const double DefaultWidth = 1000;
    private const double DefaultHeight = 640;

    /// <summary>默认按 PCL 那种紧凑尺寸打开，并限制在屏幕可用区域内。</summary>
    private void ApplyWindowSize()
    {
        var work = SystemParameters.WorkArea;
        Width = Math.Max(MinWidth, Math.Min(DefaultWidth, work.Width - 40));
        Height = Math.Max(MinHeight, Math.Min(DefaultHeight, work.Height - 40));
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;
    }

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

    private void OnMinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnQuickVersion(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: VersionItem item }) return;

        _vm.SelectedVersion = item;
        _vm.ShowVersionsPage();
    }

    private void OnSwitchAccountClick(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.Button button) return;

        var menu = new System.Windows.Controls.ContextMenu();

        if (_vm.Accounts.Count == 0)
        {
            menu.Items.Add(new System.Windows.Controls.MenuItem
            {
                Header = "还没有登录过账号",
                IsEnabled = false
            });
        }
        else
        {
            foreach (var account in _vm.Accounts)
            {
                var item = new System.Windows.Controls.MenuItem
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

    private void OnNavHome(object sender, RoutedEventArgs e)
    {
        if (_vm.IsHomePage) return;
        _vm.ShowHomePage();
        Animations.PageIn(HomePage);
    }

    private void OnNavVersions(object sender, RoutedEventArgs e)
    {
        if (_vm.IsVersionsPage) return;
        _vm.ShowVersionsPage();
        Animations.PageIn(VersionsPage);
    }

    private void OnNavServers(object sender, RoutedEventArgs e)
    {
        if (_vm.IsServersPage) return;
        _vm.ShowServersPage();
        Animations.PageIn(ServersPage);
    }

    private void OnNavInstances(object sender, RoutedEventArgs e)
    {
        if (_vm.IsInstancesPage) return;
        _vm.ShowInstancesPage();
        Animations.PageIn(InstancesPage);
    }

    private void OnNavMods(object sender, RoutedEventArgs e)
    {
        if (_vm.IsModsPage) return;
        _vm.ShowModsPage();
        Animations.PageIn(ModsPage);
    }

    private void OnNavDownload(object sender, RoutedEventArgs e)
    {
        if (_vm.IsDownloadPage) return;
        _vm.ShowDownloadPage();
        Animations.PageIn(DownloadPage);
    }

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

    private void OnNavSettings(object sender, RoutedEventArgs e)
    {
        if (_vm.IsSettingsPage) return;
        _vm.ShowSettingsPage();
        Animations.PageIn(SettingsPage);
    }

}
