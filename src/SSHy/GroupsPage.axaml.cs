using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace SSHy;

public record GroupRow(string Name, IBrush Brush, int Keys)
{
    public string KeyCount => Keys == 1 ? "1 key" : $"{Keys} keys";
}

public partial class GroupsPage : Page
{
    readonly GroupStore _store = GroupStore.Default;
    string _newColor;

    public GroupsPage()
    {
        InitializeComponent();
        _newColor = _store.NextColor();
        Refresh();
    }

    void Refresh()
    {
        var data = _store.Load();
        var rows = _store.Groups()
            .Select(g => new GroupRow(g.Name, g.Brush, data.Keys.Values.Count(v => v == g.Name)))
            .ToList();
        GroupList.ItemsSource = rows;
        NoGroups.IsVisible = rows.Count == 0;
        NewPalette.Children.Clear();
        NewPalette.Children.AddRange(Swatches(_newColor, color =>
        {
            _newColor = color;
            Refresh();
        }));
    }

    // Round colour buttons, the selected one with a ring, plus a field for any other colour.
    Control[] Swatches(string selected, Action<string> pick)
    {
        var colors = GroupStore.Palette.Contains(selected, StringComparer.OrdinalIgnoreCase)
            ? GroupStore.Palette
            : [.. GroupStore.Palette, selected];
        var hex = new TextBox { Text = selected, Width = 90, VerticalAlignment = VerticalAlignment.Center };
        ToolTip.SetTip(hex, "Own colour, e.g. #FF8800; Enter to apply");
        void Apply()
        {
            if (GroupStore.NormalizeColor(hex.Text ?? "") is { } color)
            {
                if (!color.Equals(selected, StringComparison.OrdinalIgnoreCase))
                    pick(color);
            }
            else
                hex.Text = selected;
        }
        hex.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Apply();
            }
        };
        hex.LostFocus += (_, _) => Apply();
        return [.. SwatchButtons(colors, selected, pick), hex];
    }

    Control[] SwatchButtons(string[] colors, string selected, Action<string> pick) =>
        colors.Select(color =>
        {
            var isSelected = color.Equals(selected, StringComparison.OrdinalIgnoreCase);
            var button = new Button
            {
                Classes = { "subtle", "swatch" },
                Content = new Ellipse
                {
                    Width = 18,
                    Height = 18,
                    Fill = Brush.Parse(color),
                    Stroke = isSelected ? Ring() : null,
                    StrokeThickness = 2,
                },
                Margin = new Thickness(0, 0, 4, 0),
            };
            button.Click += (_, _) => pick(color);
            return (Control)button;
        }).ToArray();

    IBrush? Ring() =>
        this.TryFindResource("TextFillColorPrimaryBrush", ActualThemeVariant, out var b) ? b as IBrush : Brushes.Gray;

    void PickColor(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: GroupRow row } button)
            return;
        var current = _store.Groups().First(g => g.Name == row.Name).Color;
        var panel = new WrapPanel { MaxWidth = 240 };
        var flyout = new Flyout { Content = panel };
        panel.Children.AddRange(Swatches(current, color =>
        {
            _store.SetColor(row.Name, color);
            flyout.Hide();
            Refresh();
        }));
        flyout.ShowAt(button);
    }

    void NameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true; // Enter would otherwise press a default button
            RenameFrom(sender);
        }
    }

    void NameLostFocus(object? sender, RoutedEventArgs e) => RenameFrom(sender);

    void RenameFrom(object? sender)
    {
        if (sender is not TextBox { DataContext: GroupRow row } box || (box.Text ?? "").Trim() == row.Name)
            return;
        try
        {
            _store.RenameGroup(row.Name, box.Text ?? "");
            ErrorText.IsVisible = false;
            Refresh();
        }
        catch (ArgumentException ex)
        {
            box.Text = row.Name;
            ErrorText.Text = ex.Message;
            ErrorText.IsVisible = true;
        }
    }

    void AddGroup(object? sender, RoutedEventArgs e)
    {
        try
        {
            _store.AddGroup(NewName.Text ?? "", _newColor);
            NewName.Text = "";
            _newColor = _store.NextColor();
            ErrorText.IsVisible = false;
            Refresh();
        }
        catch (ArgumentException ex)
        {
            ErrorText.Text = ex.Message;
            ErrorText.IsVisible = true;
        }
    }

    void DeleteGroup(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: GroupRow row })
        {
            _store.DeleteGroup(row.Name);
            Refresh();
        }
    }

    void Done(object? sender, RoutedEventArgs e) => Close(true);
}
