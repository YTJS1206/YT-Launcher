using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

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

/// <summary>登录方式选择框：微软 / 第三方验证（Authlib-Injector）/ 离线登录。</summary>
public static class LoginDialog
{
    public static LoginRequest? Show(Window? owner)
    {
        var window = new LoginWindow();
        if (owner is not null) window.Owner = owner;
        window.WindowStartupLocation = owner is null ? WindowStartupLocation.CenterScreen
            : WindowStartupLocation.CenterOwner;

        return window.ShowDialog() == true ? window.Request : null;
    }

    private sealed class LoginWindow : Window
    {
        private readonly RadioButton _ms = new() { Content = "微软账号（正版）", IsChecked = true, Margin = new Thickness(0, 4, 0, 0) };
        private readonly RadioButton _authlib = new() { Content = "第三方验证（Authlib-Injector）", Margin = new Thickness(0, 6, 0, 0) };
        private readonly RadioButton _offline = new() { Content = "离线登录", Margin = new Thickness(0, 6, 0, 0) };

        private readonly StackPanel _msPanel = new() { Margin = new Thickness(22, 4, 0, 6) };
        private readonly Grid _authlibPanel = new() { Margin = new Thickness(22, 6, 0, 6) };
        private readonly Grid _offlinePanel = new() { Margin = new Thickness(22, 6, 0, 6) };

        private readonly TextBox _server;
        private readonly TextBox _user;
        private readonly PasswordBox _password;
        private readonly TextBox _playerName;

        public LoginRequest? Request { get; private set; }

        public LoginWindow()
        {
            Title = "登录账号";
            Width = 430;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(0xFA, 0xFB, 0xFC));
            FontFamily = new FontFamily("Microsoft YaHei UI");
            FontSize = 13;

            var root = new StackPanel { Margin = new Thickness(22, 18, 22, 16) };

            root.Children.Add(new TextBlock
            {
                Text = "选择登录方式",
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(0x1F, 0x23, 0x29))
            });
            root.Children.Add(_ms);
            root.Children.Add(_authlib);
            root.Children.Add(_offline);
            root.Children.Add(_msPanel);
            root.Children.Add(_authlibPanel);
            root.Children.Add(_offlinePanel);

            // 微软说明
            _msPanel.Children.Add(new TextBlock
            {
                Text = "会打开浏览器走微软设备码登录，不需要输入密码。\n需要先在「设置」里填好 Azure 客户端 ID。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x99))
            });

            // 第三方验证表单
            _authlibPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            _authlibPanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _authlibPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _authlibPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _authlibPanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _server = new TextBox { Text = "https://littleskin.cn/api/yggdrasil", Margin = new Thickness(0, 3, 0, 3) };
            _user = new TextBox { Margin = new Thickness(0, 3, 0, 3) };
            _password = new PasswordBox { Margin = new Thickness(0, 3, 0, 3) };

            AddFormRow(_authlibPanel, 0, "验证服务器", _server);
            AddFormRow(_authlibPanel, 1, "账号", _user);
            AddFormRow(_authlibPanel, 2, "密码", _password);

            // 离线表单
            _offlinePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            _offlinePanel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _offlinePanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _offlinePanel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _playerName = new TextBox { Margin = new Thickness(0, 3, 0, 3), MaxLength = 16, Text = "Player" };
            AddFormRow(_offlinePanel, 0, "玩家名", _playerName);

            var offlineHint = new TextBlock
            {
                Text = "离线登录只用玩家名生成 UUID，不联网、不验证密码，\n只能进离线模式（online-mode=false）的服务器。",
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x99)),
                Margin = new Thickness(0, 4, 0, 0)
            };
            Grid.SetRow(offlineHint, 1);
            Grid.SetColumnSpan(offlineHint, 2);
            _offlinePanel.Children.Add(offlineHint);

            // 底部按钮
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            var cancel = new Button { Content = "取消", Width = 78, Height = 30, Margin = new Thickness(0, 0, 8, 0) };
            var ok = new Button { Content = "登录", Width = 88, Height = 30, IsDefault = true };
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            ok.Click += (_, _) => OnOk();
            buttons.Children.Add(cancel);
            buttons.Children.Add(ok);
            root.Children.Add(buttons);

            Content = root;

            _ms.Click += (_, _) => UpdatePanels();
            _authlib.Click += (_, _) => UpdatePanels();
            _offline.Click += (_, _) => UpdatePanels();

            UpdatePanels();
        }

        private static void AddFormRow(Grid grid, int row, string label, UIElement input)
        {
            var text = new TextBlock
            {
                Text = label,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = new SolidColorBrush(Color.FromRgb(0x5A, 0x62, 0x70)),
                Margin = new Thickness(0, 0, 8, 0)
            };
            Grid.SetRow(text, row);
            Grid.SetColumn(text, 0);
            grid.Children.Add(text);

            Grid.SetRow(input, row);
            Grid.SetColumn(input, 1);
            grid.Children.Add(input);
        }

        private void UpdatePanels()
        {
            _msPanel.Visibility = _ms.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            _authlibPanel.Visibility = _authlib.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            _offlinePanel.Visibility = _offline.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        }

        private void OnOk()
        {
            if (_authlib.IsChecked == true)
            {
                if (string.IsNullOrWhiteSpace(_server.Text) || string.IsNullOrWhiteSpace(_user.Text))
                {
                    MessageBox.Show("请填写验证服务器地址和账号。", "登录账号", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                Request = new LoginRequest(LoginKind.Authlib, Server: _server.Text.Trim(),
                    User: _user.Text.Trim(), Password: _password.Password);
            }
            else if (_offline.IsChecked == true)
            {
                var name = _playerName.Text.Trim();
                if (name.Length == 0)
                {
                    MessageBox.Show("请填写玩家名。", "登录账号", MessageBoxButton.OK, MessageBoxImage.Warning);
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
    }
}
