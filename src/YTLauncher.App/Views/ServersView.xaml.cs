using System.Windows;
using System.Windows.Controls;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class ServersView : UserControl
{
    public ServersView() => InitializeComponent();

    private async void OnScanLan(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm) await vm.ScanLanAsync();
    }
}
