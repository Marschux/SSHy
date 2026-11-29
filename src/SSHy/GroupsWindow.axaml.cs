using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace SSHy;

public record GroupRow(string Name, IBrush Brush, int Keys)
{
    public string KeyCount => Keys == 1 ? "1 key" : $"{Keys} keys";
}

public partial class GroupsWindow : Window
{
    readonly GroupStore _store = GroupStore.Default;
    string _newColor;

    public GroupsWindow()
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

    // Round colour buttons; the selected one gets a ring.
    Control[] Swatches(string selected, Action<string> pick) =>
        GroupStore.Palette.Select(color =>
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
