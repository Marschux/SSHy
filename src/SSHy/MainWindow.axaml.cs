using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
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
        StatusList.ItemsSource = _status;
        FooterText.Text = $"SSHy v{typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}  ·  by Marschux  ·";
        Reload();
    }

    async void OpenGitHub(object? sender, RoutedEventArgs e) =>
        await Launcher.LaunchUriAsync(new Uri("https://github.com/Marschux/SSHy"));

    static string ConfigPath => SshConfig.DefaultPath;

    readonly Stack<Page> _pages = new();

    // Shows a page over the list, only the top one is in the tree, so Escape/Enter reach only it.
    // A confirm dialog is an overlay: the page below stays visible but disabled.
    public async Task<bool> Open(Page page)
    {
        if (_pages.TryPeek(out var below))
        {
            if (page is ConfirmPage)
                below.IsEnabled = false;
            else
                PageHost.Children.Remove(below);
        }
        _pages.Push(page);
        PageHost.Children.Add(page);
        ShowPages(true);
        try
        {
            return await page.Result;
        }
        finally
        {
            _pages.Pop();
            PageHost.Children.Remove(page);
            if (_pages.TryPeek(out var top))
            {
                top.IsEnabled = true;
                if (!PageHost.Children.Contains(top))
                    PageHost.Children.Add(top);
            }
            else
                ShowPages(false);
        }
    }

    int _logoClicks;
    DateTime _lastLogoClick;

    // Five quick clicks on the logo open the hidden memory game.
    async void LogoPressed(object? sender, PointerPressedEventArgs e)
    {
        var now = DateTime.Now;
        _logoClicks = now - _lastLogoClick < TimeSpan.FromSeconds(1) ? _logoClicks + 1 : 1;
        _lastLogoClick = now;
        if (_logoClicks < 5 || _pages.Count > 0)
            return;
        _logoClicks = 0;
        await Open(new MemoryPage());
    }

    void ShowPages(bool open)
    {
        MainContent.IsEnabled = Actions.IsVisible = !open;
        BackButton.IsVisible = open;
    }

    // Back = Cancel of the top page: button, Esc, or the mouse back button.
    void Back(object? sender, RoutedEventArgs e) => GoBack();

    void GoBack()
    {
        if (_pages.TryPeek(out var top))
            top.Back();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && !e.Handled)
            GoBack();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed)
            GoBack();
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
            .Select(k => (Key: k, Group: data.Keys.GetValueOrDefault(k.Name, "")))
            .Where(x => x.Key.Matches(query, x.Group))
            .Select(x => x.Key with { GroupBrush = brushes.GetValueOrDefault(x.Group), TestFailed = EditKeyPage.FailedTests.Contains(x.Key.Name) })
            .ToList();
        // Groups start collapsed and remember their state; a search shows every match.
        KeyList.ItemsSource = GroupStore.Arrange(shown, data, query.Length > 0 ? null : data.Open);

        SubTitle.Text = $"{KeyService.SshDir}  ·  {_keys.Count} {(_keys.Count == 1 ? "key" : "keys")}";
        EmptyHint.IsVisible = _keys.Count == 0;
        SearchBox.IsVisible = _keys.Count > 0;
        NoMatch.IsVisible = _keys.Count > 0 && shown.Count == 0;
        KeyScroll.IsVisible = shown.Count > 0;
    }

    void HeaderTapped(object? sender, TappedEventArgs e)
    {
        if (sender is not Control { DataContext: GroupHeader header } || SearchBox.Text?.Trim().Length > 0)
            return;
        GroupStore.Default.ToggleOpen(header.Name);
        Render();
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

    static readonly FilePickerFileType[] ZipType = [new("ZIP archive") { Patterns = ["*.zip"] }];

    readonly ObservableCollection<StatusMessage> _status = [];

    // Errors stay longer, they usually need reading.
    async void ShowStatus(string text, bool error = false)
    {
        var key = error ? "SystemFillColorCriticalBackgroundBrush" : "SystemFillColorSuccessBackgroundBrush";
        this.TryFindResource(key, ActualThemeVariant, out var brush);
        var message = new StatusMessage(text, brush as IBrush);
        _status.Add(message);
        await Task.Delay(TimeSpan.FromSeconds(error ? 12 : 6));
        _status.Remove(message);
    }

    void DismissStatus(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: StatusMessage message })
            _status.Remove(message);
    }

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

    // Clicking a row opens Edit (with Test and Delete); the Copy button keeps its own click.
    void RowTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: SshKey key } && e.Source is Visual v && v.FindAncestorOfType<Button>(includeSelf: true) is null)
            Edit(key);
    }

    bool _openingEdit;

    async void Edit(SshKey key)
    {
        // The passphrase check takes a moment; a second click on the row meanwhile would open a second page.
        if (_openingEdit)
            return;
        _openingEdit = true;
        bool encrypted;
        try
        {
            encrypted = await Task.Run(() => KeyService.IsEncrypted(key));
        }
        finally
        {
            _openingEdit = false;
        }
        // Saving stays on the page, so the list is reloaded whenever it closes.
        var dialog = new EditKeyPage(key, encrypted);
        await Open(dialog);
        Reload();
        if (dialog.Deleted)
            ShowStatus($"Deleted {key.Name}.");
    }

    async void TestKey(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: SshKey key } button)
            return;
        button.IsEnabled = false;
        button.Content = "Testing…";
        var (ok, text) = await EditKeyPage.RunTest(key);
        ShowStatus($"Test of {key.Name}:\n{text}", error: !ok);
        button.Content = "Test";
        button.IsEnabled = true;
        Render(); // red mark on the tile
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

// A class, not a record: two equal messages are still two entries to remove one by one.
public class StatusMessage(string text, IBrush? background)
{
    public string Text => text;
    public IBrush? Background => background;
}
