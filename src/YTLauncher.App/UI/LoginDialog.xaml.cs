using System.Windows;
using System.Windows.Controls;

namespace YTLauncher.App.UI;

public enum LoginKind
{
    Microsoft,
    Authlib,
    Offline
}

public sealed record LoginRequest(
    LoginKind Kind,
    string Name = "",
    string Server = "",
    string User = "",
    string Password = "");

/// <summary>登录方式选择框（PCL 风格：方式卡片 + 内联表单）。</summary>
public partial class LoginDialog : Window
{
    public LoginRequest? Request { get; private set; }

    public LoginDialog(string? defaultPlayerName = null)
    {
        InitializeComponent();

        OptMicrosoft.Checked += (_, _) => UpdatePanels();
        OptAuthlib.Checked += (_, _) => UpdatePanels();
        OptOffline.Checked += (_, _) =>
        {
            UpdatePanels();
            // 切到离线登录时直接定位到角色名，省得再点一次
            Dispatcher.BeginInvoke(() =>
            {
                TxtPlayerName.Focus();
                TxtPlayerName.SelectAll();
            }, System.Windows.Threading.DispatcherPriority.Input);
        };

        if (!string.IsNullOrWhiteSpace(defaultPlayerName))
        {
            TxtPlayerName.Text = defaultPlayerName.Trim();
        }

        UpdatePanels();
    }

    /// <summary>弹出登录框；取消返回 null。</summary>
    public static LoginRequest? Show(Window? owner, string? defaultPlayerName = null)
    {
        var dialog = new LoginDialog(defaultPlayerName);
        if (owner is not null)
        {
            dialog.Owner = owner;
        }
        else
        {
            dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        return dialog.ShowDialog() == true ? dialog.Request : null;
    }

    private void UpdatePanels()
    {
        PanelMicrosoft.Visibility = OptMicrosoft.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelAuthlib.Visibility = OptAuthlib.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PanelOffline.Visibility = OptOffline.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;

        TxtServer.IsEnabled = OptAuthlib.IsChecked == true;
        TxtUser.IsEnabled = OptAuthlib.IsChecked == true;
        TxtPassword.IsEnabled = OptAuthlib.IsChecked == true;
    }

    private void OnOk(object sender, RoutedEventArgs e)
    {
        if (OptAuthlib.IsChecked == true)
        {
            if (string.IsNullOrWhiteSpace(TxtServer.Text) || string.IsNullOrWhiteSpace(TxtUser.Text))
            {
                MessageBox.Show("请填写验证服务器地址和账号。", "登录账号", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            Request = new LoginRequest(LoginKind.Authlib, Server: TxtServer.Text.Trim(),
                User: TxtUser.Text.Trim(), Password: TxtPassword.Password);
        }
        else if (OptOffline.IsChecked == true)
        {
            var name = TxtPlayerName.Text.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show("请填写角色名。", "登录账号", MessageBoxButton.OK, MessageBoxImage.Warning);
                TxtPlayerName.Focus();
                return;
            }

            Request = new LoginRequest(LoginKind.Offline, Name: name);
        }
        else
        {
            Request = new LoginRequest(LoginKind.Microsoft);
        }

        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
