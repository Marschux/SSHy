using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;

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
        KeyList.ItemsSource = GroupStore.Default.Arrange(keys);
        SubTitle.Text = $"{KeyService.SshDir}  ·  {keys.Count} {(keys.Count == 1 ? "key" : "keys")}";
        EmptyHint.IsVisible = keys.Count == 0;
        KeyScroll.IsVisible = keys.Count > 0;
    }

    static readonly FilePickerFileType[] ZipType = [new("ZIP archive") { Patterns = ["*.zip"] }];

    void ShowStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        var key = error ? "SystemFillColorCriticalBackgroundBrush" : "SystemFillColorSuccessBackgroundBrush";
        if (this.TryFindResource(key, ActualThemeVariant, out var brush))
            StatusBar.Background = brush as IBrush;
        StatusBar.IsVisible = true;
    }

    void DismissStatus(object? sender, RoutedEventArgs e) => StatusBar.IsVisible = false;

    async void Export(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export keys (includes private keys)",
            SuggestedFileName = "sshy-keys.zip",
            FileTypeChoices = ZipType,
        });
        if (file is null)
            return;

        try
        {
            await using var stream = await file.OpenWriteAsync();
            var count = KeyArchive.Export(KeyService.SshDir, GroupStore.Default, stream);
            ShowStatus($"Exported {count} keys to {file.Name}. The archive contains private keys, keep it safe.");
        }
        catch (Exception ex)
        {
            ShowStatus($"Export failed: {ex.Message}", error: true);
        }
    }

    async void Import(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Import keys",
            FileTypeFilter = ZipType,
        });
        if (files is not [var file])
            return;

        try
        {
            await using var stream = await file.OpenReadAsync();
            var result = KeyArchive.Import(stream, KeyService.SshDir, GroupStore.Default);
            Reload();
            var text = $"Imported {result.Imported.Count} files.";
            if (result.Skipped.Count > 0)
                text += $" Skipped: {string.Join(", ", result.Skipped)}";
            ShowStatus(text);
        }
        catch (Exception ex)
        {
            ShowStatus($"Import failed: {ex.Message}", error: true);
        }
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
        var dialog = new EditKeyWindow(key, encrypted);
        if (!await dialog.ShowDialog<bool>(this))
            return;
        Reload();
        if (dialog.ConfigUpdates > 0)
            ShowStatus($"Updated {dialog.ConfigUpdates} IdentityFile entries in {Path.Combine(KeyService.SshDir, "config")}.");
    }

    async void DeleteKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SshKey key })
            return;

        var message = key.HasPrivate
            ? $"{key.Name} and {key.Name}.pub will be removed from your .ssh folder. This cannot be undone."
            : $"{key.Name}.pub will be removed from your .ssh folder. This cannot be undone.";
        if (!await new ConfirmWindow(message).ShowDialog<bool>(this))
            return;

        try
        {
            KeyService.Delete(key);
            GroupStore.Default.Remove(key.Name);
        }
        catch (Exception ex)
        {
            ShowStatus($"Delete failed: {ex.Message}", error: true);
            return;
        }
        Reload();
    }

    async void CopyPublicKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SshKey key } button || Clipboard is null)
            return;

        await Clipboard.SetTextAsync(File.ReadAllText(key.PublicPath).Trim());
        button.Content = "Copied";
        await Task.Delay(1500);
        button.Content = "Copy key";
    }
}
