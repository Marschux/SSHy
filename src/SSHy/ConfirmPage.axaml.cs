using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class ConfirmPage : Page
{
    public ConfirmPage() : this("") { } // designer only

    public ConfirmPage(string message, string title = "Delete key?", string yes = "Delete for good")
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        YesButton.Content = yes;
    }

    // Focus on Keep: Enter then keeps, and never reaches a default button on the page below.
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        KeepButton.Focus();
    }

    void Yes(object? sender, RoutedEventArgs e) => Close(true);
    void No(object? sender, RoutedEventArgs e) => Close(false);
}
