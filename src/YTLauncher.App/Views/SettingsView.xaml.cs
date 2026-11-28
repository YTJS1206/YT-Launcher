using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView() => InitializeComponent();

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void OnAccentClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex }) Vm.SetAccent(hex);
    }

    private void OnThemeDark(object sender, RoutedEventArgs e) => Vm.SetThemeMode("dark");

    private void OnThemeLight(object sender, RoutedEventArgs e) => Vm.SetThemeMode("light");

    private void OnBrowseBackground(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择背景图片",
            Filter = "图片|*.png;*.jpg;*.jpeg;*.bmp;*.webp|所有文件|*.*"
        };

        if (dialog.ShowDialog() == true) Vm.SetBackgroundImage(dialog.FileName);
    }

    private void OnClearBackground(object sender, RoutedEventArgs e) => Vm.SetBackgroundImage(null);

    private void OnBuiltinBackground(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string file }) Vm.SetBuiltinBackground(file);
    }

    private void OnBrowseGameRoot(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFolderDialog { Title = "选择游戏目录" };
        if (dialog.ShowDialog() == true) Vm.GameRoot = dialog.FolderName;
    }

    private async void OnUploadSkin(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "选择皮肤 PNG（64x64 或 64x32）", Filter = "PNG|*.png" };
        if (dialog.ShowDialog() != true) return;

        await Vm.UploadSkinAsync(dialog.FileName, slim: false);
    }

    private async void OnResetSkin(object sender, RoutedEventArgs e) => await Vm.ResetSkinAsync();

    private void OnBrowseJava(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "选择 java.exe",
            Filter = "Java 可执行文件|java.exe|所有文件|*.*"
        };

        if (dialog.ShowDialog() == true) Vm.JavaPath = dialog.FileName;
    }
}
