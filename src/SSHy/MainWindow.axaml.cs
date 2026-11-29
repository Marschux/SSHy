using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace SSHy;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Reload();
    }

    static string ConfigPath => SshConfig.DefaultPath;

    readonly Stack<Page> _pages = new();

    // Shows a page over the list, only the top one is in the tree, so Escape/Enter reach only it.
    public async Task<bool> Open(Page page)
    {
        if (_pages.TryPeek(out var below))
            PageHost.Children.Remove(below);
        _pages.Push(page);
        PageHost.Children.Add(page);
        TopBar.IsEnabled = MainContent.IsEnabled = false;
        try
        {
            return await page.Result;
        }
        finally
        {
            _pages.Pop();
            PageHost.Children.Remove(page);
            if (_pages.TryPeek(out var top))
                PageHost.Children.Add(top);
            else
                TopBar.IsEnabled = MainContent.IsEnabled = true;
        }
    }

    List<SshKey> _keys = [];

    void Reload()
    {
        var hosts = SshConfig.HostsByKey(ConfigPath);
        _keys = KeyService.Scan(KeyService.SshDir)
            .Select(k => k with { Hosts = hosts.GetValueOrDefault(k.Name) ?? [] })
            .ToList();
        Render();
        CheckPassphrases(_keys);
    }

    // One ssh-keygen call per key, so this runs after the list is already on screen.
    async void CheckPassphrases(List<SshKey> keys)
    {
        var checkedKeys = await Task.Run(() => keys.AsParallel().AsOrdered()
            .Select(k => k with { Unprotected = k.HasPrivate && !KeyService.IsEncrypted(k) })
            .ToList());
        if (keys != _keys)
            return; // reloaded in the meantime
        _keys = checkedKeys;
        Render();
    }

    void Render()
    {
        var query = SearchBox.Text?.Trim() ?? "";
        var data = GroupStore.Default.Load();
        var brushes = data.Groups.ToDictionary(g => g.Name, g => g.Brush);
        var shown = _keys
            .Select(k => k with { GroupBrush = brushes.GetValueOrDefault(data.Keys.GetValueOrDefault(k.Name, "")) })
            .Where(k => k.Matches(query, data.Keys.GetValueOrDefault(k.Name, "")))
            .ToList();
        KeyList.ItemsSource = GroupStore.Default.Arrange(shown);

        SubTitle.Text = $"{KeyService.SshDir}  ·  {_keys.Count} {(_keys.Count == 1 ? "key" : "keys")}";
        EmptyHint.IsVisible = _keys.Count == 0;
        SearchBox.IsVisible = _keys.Count > 0;
        NoMatch.IsVisible = _keys.Count > 0 && shown.Count == 0;
        KeyScroll.IsVisible = shown.Count > 0;
    }

    async void OpenAudit(object? sender, RoutedEventArgs e)
    {
        await Open(new AuditPage());
        Reload(); // fixes may have changed keys or the config
    }

    async void ManageGroups(object? sender, RoutedEventArgs e)
    {
        await Open(new GroupsPage());
        Render();
    }

    void SearchChanged(object? sender, TextChangedEventArgs e) => Render();

    async void TestKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: SshKey key })
            return;

        ShowStatus($"Testing {key.Name} on {string.Join(", ", key.Hosts)}…");
        var results = await Task.WhenAll(key.Hosts.Select(h => SshConfig.Test(h, key.PrivatePath)));

        var failed = results.Any(r => !r.Ok);
        var text = $"{key.Name}: " + string.Join("  ·  ", results.Select(r => r.Ok ? $"{r.Host} {r.Message}" : $"{r.Host} failed ({r.Message})"));
        if (failed && !key.Unprotected)
            text += "  The key has a passphrase: load it into ssh-agent (ssh-add) so the test can use it.";
        ShowStatus(text, error: failed);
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
            History.Default.Add($"Exported {count} keys to {file.Name}");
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
            History.Default.Add($"Imported {result.Imported.Count} files from {file.Name}");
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
        var dialog = new NewKeyPage();
        if (!await Open(dialog))
            return;
        Reload();
        if (dialog.AddedHost is { } alias)
            ShowStatus($"Added host {alias} to {ConfigPath}. Connect with: ssh {alias}");
    }

    // Clicking a row edits the key; clicks on its buttons stay with the buttons.
    void RowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: SshKey key } && e.Source is Visual v && v.FindAncestorOfType<Button>(includeSelf: true) is null)
            Edit(key);
    }

    void EditKey(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: SshKey key })
            Edit(key);
    }

    async void Edit(SshKey key)
    {
        var encrypted = await Task.Run(() => KeyService.IsEncrypted(key));
        var dialog = new EditKeyPage(key, encrypted);
        if (!await Open(dialog))
            return;
        Reload();
        if (dialog.ConfigUpdates > 0)
            ShowStatus($"Updated {dialog.ConfigUpdates} IdentityFile entries in {ConfigPath}.");
        if (dialog.AddedHost is { } alias)
            ShowStatus($"Added host {alias} to {ConfigPath}. Connect with: ssh {alias}");
    }

    async void DeleteKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: SshKey key })
            return;

        var message = key.HasPrivate
            ? $"{key.Name} and {key.Name}.pub will be removed from your .ssh folder. This cannot be undone."
            : $"{key.Name}.pub will be removed from your .ssh folder. This cannot be undone.";
        if (key.HasHosts)
            message += $"\n\nStill used by {string.Join(", ", key.Hosts)} in your ssh config. Those logins will stop working.";
        if (!await Open(new ConfirmPage(message)))
            return;

        try
        {
            KeyService.Delete(key);
            GroupStore.Default.Remove(key.Name);
            History.Default.Add($"Deleted key {key.Name}");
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
