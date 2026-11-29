using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;

namespace SSHy;

// Group dropdown of the new and edit pages; "" means no group.
public partial class GroupPicker : UserControl
{
    readonly List<GroupOption> _options;

    public GroupPicker()
    {
        InitializeComponent();
        _options = GroupOption.List(GroupStore.Default);
        Box.ItemsSource = _options;
        Box.SelectedIndex = 0;
        NoGroupsHint.IsVisible = _options.Count == 1;
    }

    public string Selected
    {
        get => (Box.SelectedItem as GroupOption)?.Name ?? "";
        set => Box.SelectedItem = _options.FirstOrDefault(o => o.Name == value) ?? _options[0];
    }
}
