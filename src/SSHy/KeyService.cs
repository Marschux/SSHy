using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace SSHy;

public record SshKey(string Name, string PublicPath, bool HasPrivate, string Type, string Fingerprint, string Comment)
{
    public string PrivatePath => PublicPath[..^4];
    public string Summary => Comment.Length > 0 ? $"{Type}  ·  {Comment}" : Type;
    public bool MissingPrivate => !HasPrivate;

    // Filled after Scan: host aliases from ~/.ssh/config, and whether the private key has no passphrase.
    public IReadOnlyList<string> Hosts { get; init; } = [];
    public bool Unprotected { get; init; }
    public Avalonia.Media.IBrush? GroupBrush { get; init; }
    public bool TestFailed { get; init; } // the last Test in this session failed
    public bool HasHosts => Hosts.Count > 0;
    public bool CanTest => HasHosts && HasPrivate;
    public string UsedBy => "Used by " + string.Join(", ", Hosts);

    public bool Matches(string query, string group) =>
        query.Length == 0
        || new[] { Name, Comment, group }.Concat(Hosts).Any(s => s.Contains(query, StringComparison.OrdinalIgnoreCase));
}

public static class KeyService
{
    public static string SshDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");

    public static string KeygenPath { get; } = OperatingSystem.IsWindows()
        ? Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe")
        : "ssh-keygen";

    // Only keys with a .pub file are listed; the audit finds private keys without one.
    public static List<SshKey> Scan(string dir)
    {
        if (!Directory.Exists(dir))
            return [];

        return Directory.EnumerateFiles(dir, "*.pub")
            .Select(path => Parse(path, File.ReadAllText(path)))
            .OfType<SshKey>()
            .OrderBy(k => k.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    // Public key line: "<type> <base64 blob> [comment]". Returns null if the file is not a public key.
    public static SshKey? Parse(string publicPath, string content)
    {
        var parts = content.Trim().Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return null;

        byte[] blob;
        try { blob = Convert.FromBase64String(parts[1]); }
        catch (FormatException) { return null; }

        var fingerprint = "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');
        var privatePath = publicPath[..^4];
        return new SshKey(
            Path.GetFileName(privatePath),
            publicPath,
            File.Exists(privatePath),
            ShortType(parts[0]),
            fingerprint,
            parts.Length > 2 ? parts[2] : "");
    }

    public static bool IsValidName(string name) =>
        Regex.IsMatch(name, @"^[A-Za-z0-9._-]+$") && name != "." && name != "..";

    static void CheckName(string name)
    {
        if (!IsValidName(name))
            throw new ArgumentException("Name may only contain letters, digits, dot, underscore and dash.");
    }

    // type: "ed25519" or "rsa". Throws with ssh-keygen's message on failure.
    // The passphrase goes to ssh-keygen via -N, so it is briefly visible in the local process list.
    // Upgrade path if that matters: generate unencrypted into a private temp dir, then encrypt via a pty.
    public static string Create(string dir, string name, string type, string comment, string passphrase)
    {
        CheckName(name);
        var path = Path.Combine(dir, name);
        if (File.Exists(path) || File.Exists(path + ".pub"))
            throw new IOException($"A key named \"{name}\" already exists.");

        Directory.CreateDirectory(dir);
        string[] args = ["-q", "-t", type, "-f", path, "-C", comment, "-N", passphrase];
        Keygen(type == "rsa" ? [.. args, "-b", "4096"] : args);
        return path;
    }

    // First line of a PEM or OpenSSH private key file, e.g. "-----BEGIN OPENSSH PRIVATE KEY-----".
    public static bool LooksPrivate(string text)
    {
        var first = text.TrimStart().Split('\n')[0].TrimEnd();
        return first.StartsWith("-----BEGIN ") && first.EndsWith("PRIVATE KEY-----");
    }

    // Private keys without their .pub; Scan does not list them.
    public static List<string> OrphanPrivateKeys(string dir) =>
        !Directory.Exists(dir) ? [] : Directory.EnumerateFiles(dir)
            .Where(p => !p.EndsWith(".pub") && !File.Exists(p + ".pub") && new FileInfo(p).Length < 64 * 1024
                && LooksPrivate(TryRead(p)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();

    // A locked or unreadable file in ~/.ssh must not break the audit.
    static string TryRead(string path)
    {
        try { return File.ReadAllText(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    // Writes <key>.pub derived from the private key. Works without passphrase only.
    public static void CreatePublic(string privatePath)
    {
        var (exit, error, output) = TryKeygen("-y", "-P", "", "-f", privatePath);
        if (exit != 0)
            throw new InvalidOperationException(
                $"The key has a passphrase (or is unreadable): {error} Create it in a terminal: ssh-keygen -y -f \"{privatePath}\" > \"{privatePath}.pub\"");
        // CreateNew: a .pub that appeared since the audit ran is never overwritten.
        using var file = new FileStream(privatePath + ".pub", FileMode.CreateNew);
        using var writer = new StreamWriter(file);
        writer.Write(output.Trim() + "\n");
    }

    public static bool IsEncrypted(SshKey key) =>
        key.HasPrivate && TryKeygen("-y", "-P", "", "-f", key.PrivatePath).Exit != 0;

    public static void SetComment(SshKey key, string comment, string passphrase)
    {
        if (key.HasPrivate)
        {
            Keygen("-c", "-C", comment, "-P", passphrase, "-f", key.PrivatePath);
            return;
        }
        // No private key: only the .pub line can change.
        var parts = File.ReadAllText(key.PublicPath).Trim().Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        File.WriteAllText(key.PublicPath, $"{parts[0]} {parts[1]} {comment}".TrimEnd() + "\n");
    }

    public static void ChangePassphrase(SshKey key, string oldPassphrase, string newPassphrase) =>
        Keygen("-p", "-P", oldPassphrase, "-N", newPassphrase, "-f", key.PrivatePath);

    // Also updates IdentityFile lines in <dir>/config. Returns how many config lines changed.
    public static int Rename(SshKey key, string newName)
    {
        CheckName(newName);
        var dir = Path.GetDirectoryName(key.PublicPath)!;
        var newPrivate = Path.Combine(dir, newName);
        if (File.Exists(newPrivate) || File.Exists(newPrivate + ".pub"))
            throw new IOException($"A key named \"{newName}\" already exists.");

        if (key.HasPrivate)
            File.Move(key.PrivatePath, newPrivate);
        File.Move(key.PublicPath, newPrivate + ".pub");
        return UpdateConfig(Path.Combine(dir, "config"), key.Name, newName);
    }

    // Rewrites "IdentityFile <ssh dir>/<oldName>[.pub]" to newName, keeping everything else byte for byte.
    // The config lives in the ssh dir, so "~/.ssh", "%d/.ssh" and the absolute dir all point there.
    public static int UpdateConfig(string configPath, string oldName, string newName)
    {
        if (!File.Exists(configPath))
            return 0;

        var dir = Path.GetDirectoryName(Path.GetFullPath(configPath))!;
        var pattern = $@"^(\s*IdentityFile(?:\s*=\s*|\s+)""?)(.+?)([\\/]){Regex.Escape(oldName)}(\.pub)?(""?[ \t]*\r?)$";
        var changed = 0;
        var text = File.ReadAllText(configPath);
        var updated = Regex.Replace(text, pattern, m =>
        {
            if (!SshConfig.IsSshDir(m.Groups[2].Value, dir))
                return m.Value;
            changed++;
            return m.Groups[1].Value + m.Groups[2].Value + m.Groups[3].Value + newName + m.Groups[4].Value + m.Groups[5].Value;
        }, RegexOptions.Multiline | RegexOptions.IgnoreCase);

        if (changed > 0)
            SshConfig.WriteAtomic(configPath, updated);
        return changed;
    }

    public static void Delete(SshKey key)
    {
        File.Delete(key.PrivatePath);
        File.Delete(key.PublicPath);
    }

    static void Keygen(params string[] args)
    {
        var (exit, error, _) = TryKeygen(args);
        if (exit != 0)
            throw new InvalidOperationException(error.Length > 0 ? error : $"ssh-keygen failed ({exit}).");
    }

    public static (int Exit, string Error, string Output) TryKeygen(params string[] args)
    {
        var psi = new ProcessStartInfo(KeygenPath, args)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEnd();
        stdout.Wait();
        p.WaitForExit();
        return (p.ExitCode, error.Trim(), stdout.Result);
    }

    static string ShortType(string type) => type switch
    {
        "ssh-ed25519" => "ED25519",
        "ssh-rsa" => "RSA",
        "ssh-dss" => "DSA",
        _ when type.StartsWith("ecdsa-sha2-") => "ECDSA",
        _ when type.StartsWith("sk-") => "FIDO",
        _ => type,
    };
}
