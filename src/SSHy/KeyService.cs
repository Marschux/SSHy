using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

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
