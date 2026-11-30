using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class EditKeyPage : Page
{
    SshKey _key;
    bool _encrypted;

    public bool Deleted { get; private set; }

    public EditKeyPage() : this(null!, false) { } // designer only

    public EditKeyPage(SshKey key, bool encrypted)
    {
        InitializeComponent();
        _key = key;
        _encrypted = encrypted;
        if (key is null)
            return;

        TestButton.IsVisible = key.CanTest;

        Glyph.Fingerprint = key.Fingerprint;
        FingerprintText.Text = key.Fingerprint;
        NameBox.Text = key.Name;
        CommentBox.Text = key.Comment;
        Group.Selected = GroupStore.Default.Get(key.Name);
        CurrentPassPanel.IsVisible = encrypted;
        ChangePassPanel.IsVisible = key.HasPrivate;
        HostPanel.IsVisible = key.HasPrivate;
        ShowHosts();
    }

    void ShowHosts()
    {
        var hosts = SshConfig.HostBlocks(SshConfig.DefaultPath, _key.Name);
        HostList.ItemsSource = hosts;
        NoHosts.IsVisible = hosts.Count == 0;
    }

    void EditHost(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: ConfigBlock block })
            Host.Edit(block);
    }

    async void RemoveHost(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: ConfigBlock block })
            return;
        var message = $"The Host block {string.Join(", ", block.Hosts)} will be removed from {SshConfig.DefaultPath}.";
        if (block.Identities.Select(id => id.KeyName).Distinct().Count() > 1)
            message += "\n\nThe block also uses other keys; they lose this host as well.";
        if (!await Open(new ConfirmPage(message, "Remove host?", "Remove")))
            return;
        try
        {
            SshConfig.RemoveBlock(SshConfig.DefaultPath, block);
            History.Default.Add($"Removed host {string.Join(", ", block.Hosts)} from ssh config");
            var hosts = SshConfig.HostsByKey(SshConfig.DefaultPath);
            _key = _key with { Hosts = hosts.GetValueOrDefault(_key.Name) ?? [] };
            TestButton.IsVisible = _key.CanTest;
            Host.Clear(); // an edit in progress points at lines that just moved
            ShowHosts();
            ErrorText.IsVisible = false;
            InfoText.Text = $"Removed host {string.Join(", ", block.Hosts)}.";
            InfoText.IsVisible = true;
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            ShowError(ex.Message);
        }
    }

    void ChangePassToggled(object? sender, RoutedEventArgs e) =>
        NewPassPanel.IsVisible = ChangePassCheck.IsChecked == true;

    void NewPassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(NewPassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    async void Test(object? sender, RoutedEventArgs e)
    {
        TestButton.IsEnabled = false;
        ErrorText.IsVisible = false;
        InfoText.Text = $"Testing on {string.Join(", ", _key.Hosts)}…";
        InfoText.IsVisible = true;
        InfoText.Text = (await RunTest(_key, _encrypted)).Text;
        TestButton.IsEnabled = true;
    }

    // Key names whose last test failed, for the red mark on the tile. Kept for the session only.
    public static readonly HashSet<string> FailedTests = [];

    // Logs in with only this key on every host that uses it; also used by the Test button on the tile.
    public static async Task<(bool Ok, string Text)> RunTest(SshKey key, bool? encrypted = null)
    {
        var results = await Task.WhenAll(key.Hosts.Select(h => SshConfig.Test(h, key.PrivatePath)));
        var text = string.Join("\n", results.Select(r => r.Ok ? $"{r.Host}: {r.Message}" : $"{r.Host}: failed ({r.Message})"));
        var ok = results.All(r => r.Ok);
        if (ok)
            FailedTests.Remove(key.Name);
        else
            FailedTests.Add(key.Name);
        if (!ok && (encrypted ?? await Task.Run(() => KeyService.IsEncrypted(key))))
            text += "\nThe key has a passphrase: load it into ssh-agent (ssh-add) so the test can use it.";
        return (ok, text);
    }

    async void Delete(object? sender, RoutedEventArgs e)
    {
        var message = _key.HasPrivate
            ? $"{_key.Name} and {_key.Name}.pub will be removed from your .ssh folder. This cannot be undone."
            : $"{_key.Name}.pub will be removed from your .ssh folder. This cannot be undone.";
        if (_key.HasHosts)
            message += $"\n\nStill used by {string.Join(", ", _key.Hosts)} in your ssh config. Those logins will stop working.";
        if (!await Open(new ConfirmPage(message)))
            return;

        try
        {
            KeyService.Delete(_key);
            GroupStore.Default.Remove(_key.Name);
            History.Default.Add($"Deleted key {_key.Name}");
            Deleted = true;
            Close(true);
        }
        catch (Exception ex)
        {
            ShowError($"Delete failed: {ex.Message}");
        }
    }

    async void Save(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        var group = Group.Selected;
        var comment = CommentBox.Text ?? "";
        var current = CurrentPassBox.Text ?? "";
        var changePass = ChangePassCheck.IsChecked == true;
        var newPass = NewPassBox.Text ?? "";
        if (changePass && newPass != (NewPass2Box.Text ?? ""))
        {
            ShowError("New passphrases do not match.");
            return;
        }
        var host = Host.Read(SshConfig.DefaultPath, out var hostError);
        var editing = Host.Editing;
        if (hostError is not null)
        {
            ShowError(hostError);
            return;
        }

        IsEnabled = false;
        ErrorText.IsVisible = false;
        var configUpdates = 0;
        try
        {
            await Task.Run(() =>
            {
                // Order: content first, rename last, so a failed step leaves the key under its old name.
                if (comment != _key.Comment)
                {
                    KeyService.SetComment(_key, comment, current);
                    History.Default.Add($"Changed comment of {_key.Name}");
                }
                if (changePass)
                {
                    KeyService.ChangePassphrase(_key, current, newPass);
                    History.Default.Add(newPass.Length == 0 ? $"Removed passphrase of {_key.Name}" : $"Set passphrase of {_key.Name}");
                }
                if (group != GroupStore.Default.Get(_key.Name))
                {
                    GroupStore.Default.Set(_key.Name, group);
                    History.Default.Add(group.Length == 0 ? $"Removed {_key.Name} from its group" : $"Moved {_key.Name} to group {group}");
                }
                if (name != _key.Name)
                {
                    configUpdates = KeyService.Rename(_key, name);
                    GroupStore.Default.Rename(_key.Name, name);
                    History.Default.Add($"Renamed {_key.Name} to {name}" + (configUpdates > 0 ? $", updated {configUpdates} config entries" : ""));
                }
                if (host is not null && editing is not null)
                {
                    SshConfig.UpdateBlock(SshConfig.DefaultPath, editing, host);
                    History.Default.Add($"Edited host {host.Alias} in ssh config");
                }
                else if (host is not null)
                {
                    SshConfig.AddHost(SshConfig.DefaultPath, host, name);
                    History.Default.Add($"Added host {host.Alias} for {name} to ssh config");
                }
                // Re-read, so further saves compare against what is on disk now.
                var hosts = SshConfig.HostsByKey(SshConfig.DefaultPath);
                _key = KeyService.Scan(KeyService.SshDir).First(k => k.Name == name) with { Hosts = hosts.GetValueOrDefault(name) ?? [] };
            });

            if (changePass)
                _encrypted = newPass.Length > 0;
            CurrentPassBox.Text = NewPassBox.Text = NewPass2Box.Text = "";
            ChangePassCheck.IsChecked = false;
            CurrentPassPanel.IsVisible = _encrypted;
            Host.Clear();
            ShowHosts();
            TestButton.IsVisible = _key.CanTest;

            var info = "Saved.";
            if (configUpdates > 0)
                info += $" Updated {configUpdates} IdentityFile entries in {SshConfig.DefaultPath}.";
            if (host is not null)
                info += $" {(editing is null ? "Added" : "Updated")} host {host.Alias}. Connect with: ssh {host.Alias}";
            InfoText.Text = info;
            InfoText.IsVisible = true;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        IsEnabled = true;
    }

    void ShowError(string message)
    {
        InfoText.IsVisible = false;
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
