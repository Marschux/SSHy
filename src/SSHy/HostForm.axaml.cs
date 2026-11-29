using Avalonia.Controls;
using Avalonia.Interactivity;

namespace SSHy;

public partial class HostForm : UserControl
{
    public HostForm() => InitializeComponent();

    bool IsEmpty => string.IsNullOrWhiteSpace(AliasBox.Text) && string.IsNullOrWhiteSpace(HostNameBox.Text)
        && string.IsNullOrWhiteSpace(UserBox.Text) && string.IsNullOrWhiteSpace(PortBox.Text);

    void ShowForm(object? sender, RoutedEventArgs e)
    {
        Form.IsVisible = true;
        AddButton.IsVisible = false;
        AliasBox.Focus();
    }

    public void Clear()
    {
        AliasBox.Text = HostNameBox.Text = UserBox.Text = PortBox.Text = "";
        Form.IsVisible = false;
        AddButton.IsVisible = true;
    }

    // Null when nothing was entered. Error is set when the input cannot become a Host block.
    public HostEntry? Read(string configPath, out string? error)
    {
        error = null;
        if (IsEmpty)
            return null;

        int? port = null;
        var portText = PortBox.Text?.Trim() ?? "";
        if (portText.Length > 0)
        {
            if (!int.TryParse(portText, out var p))
            {
                error = "Port must be a number.";
                return null;
            }
            port = p;
        }

        var host = new HostEntry(AliasBox.Text?.Trim() ?? "", HostNameBox.Text?.Trim() ?? "", UserBox.Text?.Trim() ?? "", port);
        error = SshConfig.Validate(host, configPath);
        return error is null ? host : null;
    }
}
