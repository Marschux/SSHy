using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace SSHy;

public record ImportResult(List<string> Imported, List<string> Skipped);

// ZIP layout: key files flat at the root, plus groups.json. Private keys are stored as they are on disk.
public static class KeyArchive
{
    const string GroupsEntry = "groups.json";
    const long MaxEntryBytes = 1024 * 1024; // keys are a few KB; anything bigger is not a key

    public static int Export(string dir, GroupStore store, Stream output)
    {
        var keys = KeyService.Scan(dir);
        var groups = store.Load();
        using var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true);
        foreach (var key in keys)
        {
            if (key.HasPrivate)
                zip.CreateEntryFromFile(key.PrivatePath, key.Name);
            zip.CreateEntryFromFile(key.PublicPath, key.Name + ".pub");
        }

        var exported = keys.Select(k => k.Name).ToHashSet();
        var subset = new GroupData { Keys = groups.Keys.Where(k => exported.Contains(k.Key)).ToDictionary() };
        subset.Groups = groups.Groups.Where(g => subset.Keys.ContainsValue(g.Name)).ToList();
        using (var writer = new StreamWriter(zip.CreateEntry(GroupsEntry).Open()))
            writer.Write(GroupStore.Serialize(subset));
        return keys.Count;
    }

    // Never overwrites: files that already exist are skipped and reported.
    public static ImportResult Import(Stream input, string dir, GroupStore store)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        Directory.CreateDirectory(dir);
        var imported = new List<string>();
        var skipped = new List<string>();
        var groups = new GroupData();

        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == GroupsEntry)
            {
                using var reader = new StreamReader(entry.Open());
                groups = GroupStore.Parse(reader.ReadToEnd());
                continue;
            }
            // Flat, plain file names only: blocks "../x", "sub/x" and absolute paths.
            if (!KeyService.IsValidName(entry.FullName) || entry.Length > MaxEntryBytes)
            {
                skipped.Add($"{entry.FullName} (not a key file)");
                continue;
            }

            var target = Path.Combine(dir, entry.FullName);
            if (File.Exists(target))
            {
                skipped.Add($"{entry.FullName} (already exists)");
                continue;
            }
            entry.ExtractToFile(target);
            if (!OperatingSystem.IsWindows())
                File.SetUnixFileMode(target, entry.FullName.EndsWith(".pub")
                    ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead
                    : UnixFileMode.UserRead | UnixFileMode.UserWrite);
            imported.Add(entry.FullName);
        }

        var importedKeys = imported.Select(f => f.EndsWith(".pub") ? f[..^4] : f).ToHashSet();
        foreach (var (key, group) in groups.Keys)
        {
            if (!importedKeys.Contains(key) || store.Get(key).Length > 0)
                continue;
            if (groups.Groups.FirstOrDefault(g => g.Name == group) is { } withColor)
                store.EnsureGroup(withColor);
            store.Set(key, group);
        }

        return new ImportResult(imported, skipped);
    }
}
