using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Avalonia.Media;

namespace SSHy;

public record Group(string Name, string Color)
{
    public IBrush Brush => Avalonia.Media.Brush.Parse(Color);
}

public record GroupHeader(string Name, string Color, int Count)
{
    public IBrush Brush => Avalonia.Media.Brush.Parse(Color);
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

    // Also reads the first format, a flat { "key": "group" } map, giving its groups palette colours.
    public static GroupData Parse(string json)
    {
        var node = JsonNode.Parse(json) as JsonObject;
        if (node is null)
            return new();
        if (node.ContainsKey("groups") || node.ContainsKey("keys"))
            return JsonSerializer.Deserialize(json, GroupJson.Default.GroupData) ?? new();

        var data = new GroupData();
        foreach (var (key, value) in node)
            if (value?.GetValue<string>() is { Length: > 0 } group)
                data.Keys[key] = group;
        foreach (var name in data.Keys.Values.Distinct())
            data.Groups.Add(new(name, Palette[data.Groups.Count % Palette.Length]));
        return data;
    }

    public static string Serialize(GroupData data) => JsonSerializer.Serialize(data, GroupJson.Default.GroupData);

    public List<Group> Groups() => Load().Groups.OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase).ToList();

    public string Get(string keyName) => Load().Keys.GetValueOrDefault(keyName, "");

    public string NextColor()
    {
        var used = Load().Groups.Select(g => g.Color).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Palette.FirstOrDefault(c => !used.Contains(c)) ?? Palette[used.Count % Palette.Length];
    }

    public void AddGroup(string name, string color) => Update(d =>
    {
        name = name.Trim();
        if (name.Length == 0)
            throw new ArgumentException("Enter a group name.");
        if (name.Equals(Ungrouped, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"\"{Ungrouped}\" is reserved.");
        if (d.Groups.Any(g => g.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException($"A group named \"{name}\" already exists.");
        d.Groups.Add(new(name, color));
    });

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
    // Without any groups in use the headers are left out.
    public List<object> Arrange(List<SshKey> keys) => Arrange(keys, Load());

    public static List<object> Arrange(List<SshKey> keys, GroupData data)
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
            items.Add(g.Key.Length == 0
                ? new GroupHeader(Ungrouped, "Transparent", g.Count())
                : new GroupHeader(g.Key, colors[g.Key], g.Count()));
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
