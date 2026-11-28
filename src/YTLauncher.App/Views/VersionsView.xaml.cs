using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using YTLauncher.App.UI;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class VersionsView : UserControl
{
    private MainViewModel? _vm;

    public VersionsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
    }

    private void Attach()
    {
        if (_vm is not null) _vm.PropertyChanged -= OnViewModelChanged;

        _vm = DataContext as MainViewModel;
        if (_vm is not null) _vm.PropertyChanged += OnViewModelChanged;
    }

    private void OnOpenVersionFolder(object sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || string.IsNullOrEmpty(vm.VersionDetailPath)) return;

        try
        {
            var dir = vm.VersionDetailPath;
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

    private void OnToolsClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainViewModel vm) return;

        var menu = new ContextMenu();

        void Add(string header, System.Windows.Input.ICommand command) =>
            menu.Items.Add(new MenuItem { Header = header, Command = command });

        Add("安装 Fabric（最新稳定）", vm.InstallFabricCommand);
        Add("安装 Quilt（最新稳定）", vm.InstallQuiltCommand);
        Add("安装 Forge（推荐版）", vm.InstallForgeCommand);
        Add("安装 NeoForge", vm.InstallNeoForgeCommand);
        menu.Items.Add(new Separator());
        Add("检查游戏文件", vm.CheckFilesCommand);

        menu.Items.Add(new MenuItem
        {
            Header = "安装 OptiFine（基于当前原版）",
            Command = new RelayCommand(async () => await vm.InstallOptiFineAsync())
        });

        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        // 进度条平滑过渡
        if (e.PropertyName == nameof(MainViewModel.Progress) && _vm is not null)
            Animations.AnimateValue(LaunchProgress, RangeBase.ValueProperty, _vm.Progress, 200);
    }
}
