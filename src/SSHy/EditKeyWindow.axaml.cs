using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class EditKeyWindow : Window
{
    readonly SshKey _key;

    public int ConfigUpdates { get; private set; }
    public string? AddedHost { get; private set; }

    public EditKeyWindow() : this(null!, false) { } // designer only

    public EditKeyWindow(SshKey key, bool encrypted)
    {
        InitializeComponent();
        _key = key;
        if (key is null)
            return;

        Glyph.Fingerprint = key.Fingerprint;
        FingerprintText.Text = key.Fingerprint;
        NameBox.Text = key.Name;
        CommentBox.Text = key.Comment;
        var options = GroupOption.List(GroupStore.Default);
        var current = GroupStore.Default.Get(key.Name);
        GroupBox.ItemsSource = options;
        GroupBox.SelectedItem = options.FirstOrDefault(o => o.Name == current) ?? options[0];
        NoGroupsHint.IsVisible = options.Count == 1;
        CurrentPassPanel.IsVisible = encrypted;
        ChangePassPanel.IsVisible = key.HasPrivate;
        HostExpander.IsVisible = key.HasPrivate;
    }

    void ChangePassToggled(object? sender, RoutedEventArgs e) =>
        NewPassPanel.IsVisible = ChangePassCheck.IsChecked == true;

    void NewPassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(NewPassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    async void Save(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        var group = (GroupBox.SelectedItem as GroupOption)?.Name ?? "";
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
        if (hostError is not null)
        {
            ShowError(hostError);
            return;
        }

        IsEnabled = false;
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
                    ConfigUpdates = KeyService.Rename(_key, name);
                    GroupStore.Default.Rename(_key.Name, name);
                    History.Default.Add($"Renamed {_key.Name} to {name}" + (ConfigUpdates > 0 ? $", updated {ConfigUpdates} config entries" : ""));
                }
                if (host is not null)
                {
                    SshConfig.AddHost(SshConfig.DefaultPath, host, name);
                    History.Default.Add($"Added host {host.Alias} for {name} to ssh config");
                }
            });
            AddedHost = host?.Alias;
            Close(true);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
            IsEnabled = true;
        }
    }

    void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }
}
