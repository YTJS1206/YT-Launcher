using System.Windows;
using System.Windows.Controls;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class DownloadView : UserControl
{
    public DownloadView() => InitializeComponent();

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void OnCategoryGame(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("game");

    private void OnCategoryMods(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("mod");

    private void OnCategoryModpacks(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("modpack");

    private void OnCategoryDatapacks(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("datapack");

    private void OnCategoryPacks(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("resourcepack");

    private void OnCategoryShaders(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("shader");

    private void OnCategoryWorlds(object sender, RoutedEventArgs e) => Vm.SetDownloadCategory("world");

    private void OnChipMods(object sender, RoutedEventArgs e) => Vm.SetDownloadType("mod");

    private void OnChipPacks(object sender, RoutedEventArgs e) => Vm.SetDownloadType("resourcepack");

    private void OnChipShaders(object sender, RoutedEventArgs e) => Vm.SetDownloadType("shader");

    private void OnChipWorlds(object sender, RoutedEventArgs e) => Vm.SetDownloadType("world");

    private void OnSourceModrinth(object sender, RoutedEventArgs e) => Vm.SetDownloadSource("modrinth");

    private void OnSourceCurseForge(object sender, RoutedEventArgs e) => Vm.SetDownloadSource("curseforge");

    private async void OnInstallVersionRow(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: VersionItem item }) await Vm.InstallVersionAsync(item);
    }

    private async void OnInstallLatestRelease(object sender, RoutedEventArgs e)
    {
        if (Vm.LatestRelease is { } item) await Vm.InstallVersionAsync(item);
    }

    private async void OnInstallLatestSnapshot(object sender, RoutedEventArgs e)
    {
        if (Vm.LatestSnapshot is { } item) await Vm.InstallVersionAsync(item);
    }
}
