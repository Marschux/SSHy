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

    // The block being edited; null while adding a new host.
    public ConfigBlock? Editing { get; private set; }

    public void Edit(ConfigBlock block)
    {
        Editing = block;
        AliasBox.Text = block.Hosts[0];
        AliasBox.IsEnabled = block.Hosts.Length == 1; // several aliases on one line: edit them in the file
        HostNameBox.Text = block.HostName;
        UserBox.Text = block.User;
        PortBox.Text = block.Port;
        Form.IsVisible = true;
        AddButton.IsVisible = false;
        HostNameBox.Focus();
    }

    public void Clear()
    {
        Editing = null;
        AliasBox.IsEnabled = true;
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
        error = SshConfig.Validate(host, configPath, Editing?.Hosts);
        return error is null ? host : null;
    }
}
