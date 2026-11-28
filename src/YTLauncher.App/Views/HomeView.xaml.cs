using System.Windows;
using System.Windows.Controls;
using YTLauncher.App.ViewModels;

namespace YTLauncher.App.Views;

public partial class HomeView : UserControl
{
    public HomeView() => InitializeComponent();

    /// <summary>切换账号：弹出已有账号列表。</summary>
    private void OnSwitchAccountClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || DataContext is not MainViewModel vm) return;

        var menu = new ContextMenu();

        if (vm.Accounts.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "还没有登录过账号", IsEnabled = false });
        }
        else
        {
            foreach (var account in vm.Accounts)
            {
                var item = new MenuItem
                {
                    Header = account.PlayerName,
                    IsChecked = account.PlayerName == vm.AccountName
                };

                var captured = account;
                item.Click += (_, _) => vm.SwitchAccount(captured);
                menu.Items.Add(item);
            }
        }

        menu.PlacementTarget = button;
        menu.IsOpen = true;
    }

    /// <summary>点最近版本：选中它并跳到版本页查看详情。</summary>
    private void OnRecentVersionClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: VersionItem item } || DataContext is not MainViewModel vm) return;
        vm.SelectedVersion = item;
        vm.ShowVersionsPage();
    }
}
