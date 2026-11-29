using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Media;

namespace SSHy;

public record Group(string Name, string Color)
{
    [JsonIgnore]
    public IBrush Brush => Avalonia.Media.Brush.Parse(Color);
}

public record GroupHeader(string Name, string Color, int Count, bool Open)
{
    public IBrush Brush => Avalonia.Media.Brush.Parse(Color);
    public string Chevron => Open ? "▾" : "▸";
}

// An entry of the group dropdown; Name "" means no group.
public record GroupOption(string Name, string Label, IBrush Brush)
{
    public static List<GroupOption> List(GroupStore store) =>
        [new("", "No group", Brushes.Transparent), .. store.Groups().Select(g => new GroupOption(g.Name, g.Name, g.Brush))];
}

public class GroupData
{
    public List<Group> Groups { get; set; } = [];
    public Dictionary<string, string> Keys { get; set; } = []; // key name -> group name
    public HashSet<string> Open { get; set; } = []; // expanded groups in the list, incl. "Ungrouped"
}

// Groups (name + colour) and which key belongs to which, stored as JSON.
public class GroupStore(string path)
{
    public const string Ungrouped = "Ungrouped";

    // Readable in light and dark themes.
    public static readonly string[] Palette =
        ["#3B82F6", "#10B981", "#F59E0B", "#EF4444", "#8B5CF6", "#EC4899", "#14B8A6", "#64748B"];

    public static GroupStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SSHy", "groups.json"));

    public GroupData Load() => File.Exists(path) ? Parse(File.ReadAllText(path)) : new();

    public static GroupData Parse(string json) => JsonSerializer.Deserialize(json, GroupJson.Default.GroupData) ?? new();

    public static string Serialize(GroupData data) => JsonSerializer.Serialize(data, GroupJson.Default.GroupData);

    public List<Group> Groups() => Load().Groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public string Get(string keyName) => Load().Keys.GetValueOrDefault(keyName, "");

    public string NextColor()
    {
        var used = Load().Groups.Select(g => g.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Palette.FirstOrDefault(c => !used.Contains(c)) ?? Palette[used.Count % Palette.Length];
    }

    public void AddGroup(string name, string color) => Update(d => d.Groups.Add(new(CheckName(d, name), color)));

    // Renames a group and moves its keys along.
    public void RenameGroup(string oldName, string newName) => Update(d =>
    {
        var i = d.Groups.FindIndex(g => g.Name == oldName);
        if (i < 0 || newName.Trim() == oldName)
            return;
        newName = CheckName(d, newName, except: oldName);
        d.Groups[i] = d.Groups[i] with { Name = newName };
        foreach (var key in d.Keys.Where(k => k.Value == oldName).Select(k => k.Key).ToList())
            d.Keys[key] = newName;
        if (d.Open.Remove(oldName))
            d.Open.Add(newName);
    });

    public void ToggleOpen(string name) => Update(d =>
    {
        if (!d.Open.Remove(name))
            d.Open.Add(name);
    });

    static string CheckName(GroupData d, string name, string? except = null)
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("Enter a group name.");
        if (name.Equals(Ungrouped, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"\"{Ungrouped}\" is reserved.");
        if (d.Groups.Any(g => g.Name != except && g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"A group named \"{name}\" already exists.");
        return name;
    }

    // "#rgb", "#rrggbb" or a colour name -> "#RRGGBB"; null if it is no colour.
    public static string? NormalizeColor(string text) =>
        Color.TryParse(text.Trim(), out var c) && c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : null;

    public void EnsureGroup(Group group) => Update(d =>
    {
        if (!d.Groups.Any(g => g.Name == group.Name))
            d.Groups.Add(group);
    });

    public void SetColor(string name, string color) => Update(d =>
    {
        var i = d.Groups.FindIndex(g => g.Name == name);
        if (i >= 0)
            d.Groups[i] = d.Groups[i] with { Color = color };
    });

    // Keys of a deleted group stay; they become ungrouped.
    public void DeleteGroup(string name) => Update(d =>
    {
        d.Groups.RemoveAll(g => g.Name == name);
        d.Open.Remove(name);
        foreach (var key in d.Keys.Where(k => k.Value == name).Select(k => k.Key).ToList())
            d.Keys.Remove(key);
    });

    // An unknown group is created with the next free colour (imports, old data).
    public void Set(string keyName, string group) => Update(d =>
    {
        group = group.Trim();
        if (group.Length == 0)
        {
            d.Keys.Remove(keyName);
            return;
        }
        if (!d.Groups.Any(g => g.Name == group))
            d.Groups.Add(new(group, Palette[d.Groups.Count % Palette.Length]));
        d.Keys[keyName] = group;
    });

    public void Rename(string oldName, string newName) => Update(d =>
    {
        if (d.Keys.Remove(oldName, out var group))
            d.Keys[newName] = group;
    });

    public void Remove(string keyName) => Update(d => d.Keys.Remove(keyName));

    // Flat list for the UI: header, its keys, next header ... Ungrouped last.
    // Without any groups in use the headers are left out. With open given, only those groups show their keys.
    public static List<object> Arrange(List<SshKey> keys, GroupData data, ISet<string>? open = null)
    {
        var colors = data.Groups.ToDictionary(g => g.Name, g => g.Color);
        var groups = keys
            .GroupBy(k => data.Keys.TryGetValue(k.Name, out var g) && colors.ContainsKey(g) ? g : "")
            .OrderBy(g => g.Key.Length == 0)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (groups is [{ Key: "" }])
            return [.. keys];

        var items = new List<object>();
        foreach (var g in groups)
        {
            var name = g.Key.Length == 0 ? Ungrouped : g.Key;
            var isOpen = open?.Contains(name) ?? true;
            items.Add(new GroupHeader(name, g.Key.Length == 0 ? "Transparent" : colors[g.Key], g.Count(), isOpen));
            if (isOpen)
                items.AddRange(g);
        }
        return items;
    }

    void Update(Action<GroupData> change)
    {
        var data = Load();
        change(data);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, Serialize(data));
    }
}

// Source-generated serializer: reflection-based JSON is off in trimmed builds.
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(GroupData))]
partial class GroupJson : JsonSerializerContext;
