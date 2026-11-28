using System.Windows;

namespace YTLauncher.App.Views;

public partial class NbtWindow : Window
{
    public NbtWindow(string title, string content)
    {
        InitializeComponent();
        Title = title;
        Output.Text = content;
    }
}
