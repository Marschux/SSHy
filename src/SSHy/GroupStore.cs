using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SSHy;

public record GroupHeader(string Name, int Count)
{
    public string Title => $"{Name}  ({Count})";
}

// Maps key name -> group name, stored as JSON. Keys without an entry are ungrouped.
public class GroupStore(string path)
{
    public const string Ungrouped = "Ungrouped";

    public static GroupStore Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SSHy", "groups.json"));

    public string FilePath => path;

    public Dictionary<string, string> Load() =>
        File.Exists(path)
            ? JsonSerializer.Deserialize(File.ReadAllText(path), GroupJson.Default.DictionaryStringString) ?? []
            : [];

    public string Get(string keyName) => Load().GetValueOrDefault(keyName, "");

    public List<string> AllGroups() => Load().Values.Distinct().Order(StringComparer.OrdinalIgnoreCase).ToList();

    public void Set(string keyName, string group) => Update(map =>
    {
        group = group.Trim();
        if (group.Length == 0)
            map.Remove(keyName);
        else
            map[keyName] = group;
    });

    public void Rename(string oldName, string newName) => Update(map =>
    {
        if (map.Remove(oldName, out var group))
            map[newName] = group;
    });

    public void Remove(string keyName) => Update(map => map.Remove(keyName));

    // Flat list for the UI: header, its keys, next header ... Ungrouped last.
    // Without any groups the headers are left out.
    public List<object> Arrange(List<SshKey> keys)
    {
        var map = Load();
        var groups = keys
            .GroupBy(k => map.GetValueOrDefault(k.Name, ""))
            .OrderBy(g => g.Key.Length == 0)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (groups is [{ Key: "" }])
            return [.. keys];

        var items = new List<object>();
        foreach (var g in groups)
        {
            items.Add(new GroupHeader(g.Key.Length == 0 ? Ungrouped : g.Key, g.Count()));
            items.AddRange(g);
        }
        return items;
    }

    void Update(Action<Dictionary<string, string>> change)
    {
        var map = Load();
        change(map);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(map, GroupJson.Default.DictionaryStringString));
    }
}

// Source-generated serializer: reflection-based JSON is off in trimmed builds.
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(Dictionary<string, string>))]
partial class GroupJson : JsonSerializerContext;
