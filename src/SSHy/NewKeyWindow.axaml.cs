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
        GroupBox.ItemsSource = GroupStore.Default.AllGroups();
    }

    void PassChanged(object? sender, TextChangedEventArgs e) =>
        NoPassHint.IsVisible = string.IsNullOrEmpty(PassBox.Text);

    void Cancel(object? sender, RoutedEventArgs e) => Close(false);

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
        var group = GroupBox.Text ?? "";
        IsEnabled = false;
        try
        {
            await Task.Run(() =>
            {
                KeyService.Create(KeyService.SshDir, name, type, comment, pass);
                GroupStore.Default.Set(name, group);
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
