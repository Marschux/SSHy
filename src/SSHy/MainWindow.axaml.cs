using Avalonia.Controls;

namespace SSHy;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        var keys = KeyService.Scan(KeyService.SshDir);
        KeyList.ItemsSource = keys;
        SubTitle.Text = $"{keys.Count} keys in {KeyService.SshDir}";
        EmptyHint.IsVisible = keys.Count == 0;
        KeyList.IsVisible = keys.Count > 0;
    }
}
