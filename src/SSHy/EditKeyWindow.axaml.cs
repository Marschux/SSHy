using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class EditKeyWindow : Window
{
    readonly SshKey _key;

    public int ConfigUpdates { get; private set; }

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
        GroupBox.ItemsSource = GroupStore.Default.AllGroups();
        GroupBox.Text = GroupStore.Default.Get(key.Name);
        CurrentPassPanel.IsVisible = encrypted;
        ChangePassPanel.IsVisible = key.HasPrivate;
    }

    void ChangePassToggled(object? sender, RoutedEventArgs e) =>
        NewPassPanel.IsVisible = ChangePassCheck.IsChecked == true;

    void NewPassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(NewPassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    async void Save(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        var group = GroupBox.Text ?? "";
        var comment = CommentBox.Text ?? "";
        var current = CurrentPassBox.Text ?? "";
        var changePass = ChangePassCheck.IsChecked == true;
        var newPass = NewPassBox.Text ?? "";
        if (changePass && newPass != (NewPass2Box.Text ?? ""))
        {
            ShowError("New passphrases do not match.");
            return;
        }

        IsEnabled = false;
        try
        {
            await Task.Run(() =>
            {
                // Order: content first, rename last, so a failed step leaves the key under its old name.
                if (comment != _key.Comment)
                    KeyService.SetComment(_key, comment, current);
                if (changePass)
                    KeyService.ChangePassphrase(_key, current, newPass);
                GroupStore.Default.Set(_key.Name, group);
                if (name != _key.Name)
                {
                    ConfigUpdates = KeyService.Rename(_key, name);
                    GroupStore.Default.Rename(_key.Name, name);
                }
            });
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
