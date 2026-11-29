using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SSHy;

// What SSHy changed, one line per action: "yyyy-MM-dd HH:mm<TAB>text". Never holds key material.
public class History(string path)
{
    public static History Default { get; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SSHy", "history.log"));

    // A failed write must not fail the action it records.
    public void Add(string text)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm}\t{text.ReplaceLineEndings(" ")}\n");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    // Newest first. ponytail: reads the whole file, cap or rotate it if it ever gets large.
    public List<string> Entries() => File.Exists(path)
        ? File.ReadAllLines(path).Where(l => l.Length > 0).Reverse().Select(l => l.Replace("\t", "   ")).ToList()
        : [];
}
