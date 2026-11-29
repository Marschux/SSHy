using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

namespace SSHy;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Reload();
    }

    void Reload()
    {
        var keys = KeyService.Scan(KeyService.SshDir);
        KeyList.ItemsSource = keys;
        SubTitle.Text = $"{keys.Count} keys in {KeyService.SshDir}";
        EmptyHint.IsVisible = keys.Count == 0;
        KeyList.IsVisible = keys.Count > 0;
    }

    async void NewKey(object? sender, RoutedEventArgs e)
    {
        if (await new NewKeyWindow().ShowDialog<bool>(this))
            Reload();
    }

    async void EditKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SshKey key })
            return;

        var encrypted = await Task.Run(() => KeyService.IsEncrypted(key));
        if (await new EditKeyWindow(key, encrypted).ShowDialog<bool>(this))
            Reload();
    }

    async void CopyPublicKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SshKey key } button || Clipboard is null)
            return;

        await Clipboard.SetTextAsync(File.ReadAllText(key.PublicPath).Trim());
        button.Content = "Copied";
        await Task.Delay(1500);
        button.Content = "Copy public key";
    }
}
