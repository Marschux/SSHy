using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Avalonia.Media;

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

    // Files ssh and sshd act on. An archive must never create them, not even disguised as a key.
    static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
        { "config", "authorized_keys", "authorized_keys2", "known_hosts", "known_hosts.old", "rc", "environment" };

    static string KeyName(string file) => file.EndsWith(".pub") ? file[..^4] : file;

    static string Read(ZipArchiveEntry entry)
    {
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    // Only key pairs and lone public keys: a .pub must parse as a public key, a private key needs
    // its .pub in the archive and must look like a private key. Everything else is skipped.
    static bool IsKeyFile(ZipArchiveEntry entry, IReadOnlyDictionary<string, ZipArchiveEntry> byName)
    {
        var name = entry.FullName;
        // Flat, plain file names only: blocks "../x", "sub/x" and absolute paths.
        if (!KeyService.IsValidName(name) || entry.Length > MaxEntryBytes)
            return false;
        var keyName = KeyName(name);
        if (Reserved.Contains(keyName) || !byName.TryGetValue(keyName + ".pub", out var pub)
            || KeyService.Parse(pub.FullName, Read(pub)) is null)
            return false;
        if (name.EndsWith(".pub"))
            return true;
        var text = Read(entry).TrimStart();
        return text.StartsWith("-----BEGIN ") && text.Contains("PRIVATE KEY-----");
    }

    // Never overwrites: files that already exist are skipped and reported.
    public static ImportResult Import(Stream input, string dir, GroupStore store)
    {
        using var zip = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: true);
        Directory.CreateDirectory(dir);
        var imported = new List<string>();
        var skipped = new List<string>();
        var groups = new GroupData();
        var byName = zip.Entries.GroupBy(e => e.FullName).ToDictionary(g => g.Key, g => g.First());

        foreach (var entry in zip.Entries)
        {
            if (entry.FullName == GroupsEntry)
            {
                groups = GroupStore.Parse(Read(entry));
                continue;
            }
            if (!IsKeyFile(entry, byName))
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

        var importedKeys = imported.Select(KeyName).ToHashSet();
        foreach (var (key, group) in groups.Keys)
        {
            if (!importedKeys.Contains(key) || store.Get(key).Length > 0)
                continue;
            if (groups.Groups.FirstOrDefault(g => g.Name == group) is { } withColor)
                store.EnsureGroup(Color.TryParse(withColor.Color, out _) ? withColor : withColor with { Color = store.NextColor() });
            store.Set(key, group);
        }

        return new ImportResult(imported, skipped);
    }
}
