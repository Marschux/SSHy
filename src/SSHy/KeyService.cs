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
    public string Details => $"{Type}  ·  {Fingerprint}";
    public bool MissingPrivate => !HasPrivate;
}

public static class KeyService
{
    public static string SshDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh");

    public static string KeygenPath { get; } = OperatingSystem.IsWindows()
        ? Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe")
        : "ssh-keygen";

    // ponytail: only keys with a .pub file are listed; private keys without .pub are skipped.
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

    // type: "ed25519" or "rsa". Throws with ssh-keygen's message on failure.
    // ponytail: passphrase goes to ssh-keygen via -N, so it is briefly visible in the local process list.
    // Upgrade path if that matters: generate unencrypted into a private temp dir, then encrypt via a pty.
    public static string Create(string dir, string name, string type, string comment, string passphrase)
    {
        if (!IsValidName(name))
            throw new ArgumentException("Name may only contain letters, digits, dot, underscore and dash.");
        var path = Path.Combine(dir, name);
        if (File.Exists(path) || File.Exists(path + ".pub"))
            throw new IOException($"A key named \"{name}\" already exists.");

        Directory.CreateDirectory(dir);
        var psi = new ProcessStartInfo(KeygenPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        foreach (var arg in new[] { "-q", "-t", type, "-f", path, "-C", comment, "-N", passphrase })
            psi.ArgumentList.Add(arg);
        if (type == "rsa")
        {
            psi.ArgumentList.Add("-b");
            psi.ArgumentList.Add("4096");
        }

        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var error = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0)
            throw new InvalidOperationException(error.Trim());
        return path;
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
