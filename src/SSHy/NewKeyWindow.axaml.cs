using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class NewKeyWindow : Window
{
    public NewKeyWindow()
    {
        InitializeComponent();
        CommentBox.Text = $"{Environment.UserName}@{Environment.MachineName}";
        var options = GroupOption.List(GroupStore.Default);
        GroupBox.ItemsSource = options;
        GroupBox.SelectedIndex = 0;
        NoGroupsHint.IsVisible = options.Count == 1;
    }

    void PassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(PassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    public string? AddedHost { get; private set; }

    async void Create(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        var pass = PassBox.Text ?? "";
        if (pass != (Pass2Box.Text ?? ""))
        {
            ShowError("Passphrases do not match.");
            return;
        }

        var type = TypeBox.SelectedIndex == 1 ? "rsa" : "ed25519";
        var comment = CommentBox.Text ?? "";
        var group = (GroupBox.SelectedItem as GroupOption)?.Name ?? "";
        // Checked before the key exists, so a bad host entry never leaves a half-done result.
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
                KeyService.Create(KeyService.SshDir, name, type, comment, pass);
                History.Default.Add($"Created {type.ToUpperInvariant()} key {name}{(pass.Length == 0 ? " without passphrase" : "")}");
                GroupStore.Default.Set(name, group);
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
