using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class ConfirmPage : Page
{
    public ConfirmPage() : this("") { } // designer only

    public ConfirmPage(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
    }

    void Yes(object? sender, RoutedEventArgs e) => Close(true);
    void No(object? sender, RoutedEventArgs e) => Close(false);
}
