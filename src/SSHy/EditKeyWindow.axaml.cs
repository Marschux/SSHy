using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class EditKeyWindow : Window
{
    readonly SshKey _key;

    public EditKeyWindow() : this(null!, false) { } // designer only

    public EditKeyWindow(SshKey key, bool encrypted)
    {
        InitializeComponent();
        _key = key;
        if (key is null)
            return;

        NameBox.Text = key.Name;
        CommentBox.Text = key.Comment;
        CurrentPassPanel.IsVisible = encrypted;
        ChangePassPanel.IsVisible = key.HasPrivate;
        DeleteText.Text = key.HasPrivate
            ? $"Delete {key.Name} and {key.Name}.pub? This cannot be undone."
            : $"Delete {key.Name}.pub? This cannot be undone.";
    }

    void ChangePassToggled(object? sender, RoutedEventArgs e) =>
        NewPassPanel.IsVisible = ChangePassCheck.IsChecked == true;

    void NewPassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(NewPassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

    async void Save(object? sender, RoutedEventArgs e)
    {
        var name = NameBox.Text?.Trim() ?? "";
        var comment = CommentBox.Text ?? "";
        var current = CurrentPassBox.Text ?? "";
        var changePass = ChangePassCheck.IsChecked == true;
        var newPass = NewPassBox.Text ?? "";
        if (changePass && newPass != (NewPass2Box.Text ?? ""))
        {
            ShowError("New passphrases do not match.");
            return;
        }

        await Run(() =>
        {
            // Order: content first, rename last, so a failed step leaves the key under its old name.
            if (comment != _key.Comment)
                KeyService.SetComment(_key, comment, current);
            if (changePass)
                KeyService.ChangePassphrase(_key, current, newPass);
            if (name != _key.Name)
                KeyService.Rename(_key, name);
        });
    }

    void AskDelete(object? sender, RoutedEventArgs e)
    {
        Buttons.IsVisible = false;
        DeleteConfirm.IsVisible = true;
    }

    void CancelDelete(object? sender, RoutedEventArgs e)
    {
        DeleteConfirm.IsVisible = false;
        Buttons.IsVisible = true;
    }

    async void ConfirmDelete(object? sender, RoutedEventArgs e) => await Run(() => KeyService.Delete(_key));

    async Task Run(Action action)
    {
        IsEnabled = false;
        try
        {
            await Task.Run(action);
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
