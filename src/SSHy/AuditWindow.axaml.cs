using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;

namespace SSHy;

public partial class AuditWindow : Window
{
    public static readonly IValueConverter IsHigh = new FuncValueConverter<Severity, bool>(s => s == Severity.High);
    public static readonly IValueConverter IsMedium = new FuncValueConverter<Severity, bool>(s => s == Severity.Medium);

    public AuditWindow()
    {
        InitializeComponent();
        Opened += (_, _) => Run();
    }

    // Runs ssh-keygen per key, so it stays off the UI thread.
    async void Run()
    {
        IsEnabled = false;
        try
        {
            var findings = await Task.Run(() => Audit.Run(KeyService.SshDir, SshConfig.DefaultPath, DateTime.Now));
            FindingList.ItemsSource = findings;
            HistoryList.ItemsSource = History.Default.Entries();
            NoHistory.IsVisible = HistoryList.ItemsSource is List<string> { Count: 0 };
            Summary.Text = findings.Count == 0
                ? "No issues found in your keys and ssh config."
                : $"{findings.Count} {(findings.Count == 1 ? "issue" : "issues")}: "
                  + string.Join(", ", findings.GroupBy(f => f.Severity).Select(g => $"{g.Count()} {g.Key.ToString().ToLowerInvariant()}"));
        }
        catch (Exception ex)
        {
            ShowError($"Audit failed: {ex.Message}");
        }
        IsEnabled = true;
    }

    void RunAgain(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        Run();
    }

    async void FixFinding(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: Finding finding })
            return;
        ErrorText.IsVisible = false;
        try
        {
            if (finding.Fix == FixKind.Passphrase)
            {
                var dialog = new EditKeyWindow(finding.Key!, encrypted: false);
                dialog.ChangePassCheck.IsChecked = true;
                await dialog.ShowDialog<bool>(this);
            }
            else
            {
                Audit.Fix(finding, SshConfig.DefaultPath);
                History.Default.Add($"Audit: {finding.FixLabel} ({finding.Title}, {finding.Subject})");
            }
            Run();
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
    }

    void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }

    void Done(object? sender, RoutedEventArgs e) => Close(true);
}
