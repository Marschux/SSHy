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

    // Palette for a new group, plus a button to any other colour.
    Control[] Swatches(string selected, Action<string> pick)
    {
        var custom = new Button { Content = "Custom…", Classes = { "subtle" }, VerticalAlignment = VerticalAlignment.Center };
        custom.Click += (_, _) => ShowColorField(custom, selected, pick, withPalette: false);
        return [.. SwatchButtons(selected, pick), custom];
    }

    // Round colour buttons, the selected one with a ring; a custom colour is shown after the palette.
    Control[] SwatchButtons(string selected, Action<string> pick) =>
        (GroupStore.Palette.Contains(selected, StringComparer.OrdinalIgnoreCase) ? GroupStore.Palette : [.. GroupStore.Palette, selected])
        .Select(color =>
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
        ShowColorField(button, current, color =>
        {
            _store.SetColor(row.Name, color);
            Refresh();
        }, withPalette: true);
    }

    // Colour field (spectrum + hex) in a flyout; Use applies it.
    void ShowColorField(Control anchor, string current, Action<string> pick, bool withPalette)
    {
        var flyout = new Flyout();
        void Pick(string color)
        {
            flyout.Hide();
            pick(color);
        }
        var view = new ColorView
        {
            Color = Color.Parse(current),
            IsAlphaEnabled = false,
            IsAlphaVisible = false,
            IsColorPaletteVisible = false,
        };
        var use = new Button { Content = "Use colour", Classes = { "accent" }, HorizontalAlignment = HorizontalAlignment.Right };
        use.Click += (_, _) => Pick(GroupStore.NormalizeColor(view.Color.ToString()) ?? current);
        var panel = new StackPanel { Spacing = 10 };
        if (withPalette)
        {
            var swatches = new WrapPanel();
            swatches.Children.AddRange(SwatchButtons(current, Pick));
            panel.Children.Add(swatches);
        }
        panel.Children.AddRange([view, use]);
        flyout.Content = panel;
        flyout.ShowAt(anchor);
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
