using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class InstancesView : UserControl
{
    public InstancesView() => InitializeComponent();

    private MainViewModel Vm => (MainViewModel)DataContext;

    private async void OnExportMrpack(object sender, RoutedEventArgs e)
    {
        if (Vm.SelectedInstance is null)
        {
            MessageBox.Show("先在左侧选一个实例", "YT Launcher");
            return;
        }

        var dialog = new SaveFileDialog
        {
            Title = "导出 Modrinth 整合包",
            Filter = "Modrinth 整合包|*.mrpack",
            FileName = Vm.SelectedInstance.Title + ".mrpack"
        };

        if (dialog.ShowDialog() != true) return;
        await Vm.ExportMrpackAsync(dialog.FileName);
    }

    private async void OnImportInstance(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "导入实例包", Filter = "实例包|*.zip" };
        if (dialog.ShowDialog() != true) return;

        await Vm.ImportInstanceAsync(dialog.FileName);
    }
}
