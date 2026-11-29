using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class ConfirmWindow : Window
{
    public ConfirmWindow() : this("") { } // designer only

    public ConfirmWindow(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
    }

    void Yes(object? sender, RoutedEventArgs e) => Close(true);
    void No(object? sender, RoutedEventArgs e) => Close(false);
}
