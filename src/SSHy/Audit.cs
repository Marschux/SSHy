using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SSHy;

public enum Severity { High, Medium, Low }

public enum FixKind { None, Permissions, Passphrase, RemoveReference, AddIdentitiesOnly, CreatePublic }

// One audit result. Subject is what it is about (a key or host); Fix says which button to offer.
public record Finding(Severity Severity, string Title, string Subject, string Detail, FixKind Fix = FixKind.None)
{
    public SshKey? Key { get; init; }
    public ConfigRef? Ref { get; init; }
    public bool CanFix => Fix != FixKind.None;
    public string FixLabel => Fix switch
    {
        FixKind.Permissions => "Fix permissions",
        FixKind.Passphrase => "Set passphrase",
        FixKind.RemoveReference => "Remove line",
        FixKind.AddIdentitiesOnly => "Add IdentitiesOnly",
        FixKind.CreatePublic => "Create .pub",
        _ => "",
    };
    public string SeverityLabel => Severity.ToString();
}

public static class Audit
{
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(2 * 365);

    public static List<Finding> Run(string sshDir, string configPath, DateTime now)
    {
        var keys = KeyService.Scan(sshDir);
        var blocks = SshConfig.Blocks(configPath);
        var refs = blocks.SelectMany(b => b.Identities).ToList();
        var used = refs.Select(r => r.KeyName).ToHashSet();
        var findings = new List<Finding>();
        // One ssh-keygen process per key; in parallel the audit takes about as long as one call.
        var encrypted = keys.AsParallel().Where(KeyService.IsEncrypted).Select(k => k.Name).ToHashSet();

        foreach (var key in keys)
        {
            if (key.HasPrivate && IsTooOpen(key.PrivatePath))
                findings.Add(new(Severity.High, "Private key readable by others", key.Name,
                    "Other users or groups on this computer may read the file. ssh may refuse to use it.",
                    FixKind.Permissions)
                { Key = key });

            if (Weakness(key) is { } weak)
                findings.Add(new(weak.Severity, "Weak key type", key.Name,
                    $"{weak.Reason} Create a new ED25519 key and replace this one on your servers.")
                { Key = key });

            if (key.HasPrivate && !encrypted.Contains(key.Name))
                findings.Add(new(Severity.Medium, "No passphrase", key.Name,
                    "Anyone who gets a copy of the file can use the key. Fine for automation, risky for personal keys.",
                    FixKind.Passphrase)
                { Key = key });

            if (key.HasPrivate && !used.Contains(key.Name))
                findings.Add(new(Severity.Low, "Not used by any host", key.Name,
                    "No Host in your ssh config points to this key. If you no longer need it, delete it.")
                { Key = key });

            var age = now - FileAge(key.HasPrivate ? key.PrivatePath : key.PublicPath);
            if (age > MaxAge)
                findings.Add(new(Severity.Low, "Old key", key.Name,
                    $"Created about {(int)(age.TotalDays / 365)} years ago. Consider replacing it with a fresh key.")
                { Key = key });
        }

        foreach (var path in KeyService.OrphanPrivateKeys(sshDir))
            findings.Add(new(Severity.Low, "Public key missing", Path.GetFileName(path),
                "SSHy lists keys by their .pub file, so this key is hidden. Create the .pub from the private key.",
                FixKind.CreatePublic)
            { Key = new SshKey(Path.GetFileName(path), path + ".pub", true, "", "", "") });

        foreach (var dup in keys.GroupBy(k => k.Fingerprint).Where(g => g.Count() > 1))
            findings.Add(new(Severity.Low, "Same key stored twice", string.Join(", ", dup.Select(k => k.Name)),
                "These files hold the same key. Keep one and update the config to use it."));

        var existing = keys.Where(k => k.HasPrivate).Select(k => k.Name).ToHashSet();
        foreach (var r in refs.Where(r => !existing.Contains(r.KeyName)))
            findings.Add(new(Severity.Medium, "Config points to a missing key", r.KeyName,
                $"Line {r.Line + 1}: \"{r.Text.Trim()}\" names a key that does not exist. ssh skips it.",
                FixKind.RemoveReference)
            { Ref = r });

        if (!blocks.Any(b => b.AppliesToAll && b.IdentitiesOnly))
            foreach (var b in blocks.Where(b => b.Hosts.Length > 0 && b.Identities.Count > 0 && !b.IdentitiesOnly))
                findings.Add(new(Severity.Low, "Host tries all keys", string.Join(" ", b.Hosts),
                    "Without \"IdentitiesOnly yes\" ssh offers every key it has before this one. With many keys, servers reject the login (too many authentication failures).",
                    FixKind.AddIdentitiesOnly)
                { Ref = b.Identities[^1] });

        return findings.OrderBy(f => f.Severity).ThenBy(f => f.Subject, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void Fix(Finding finding, string configPath)
    {
        switch (finding.Fix)
        {
            case FixKind.Permissions:
                RestrictToOwner(finding.Key!.PrivatePath);
                break;
            case FixKind.RemoveReference:
                SshConfig.RemoveLine(configPath, finding.Ref!.Line, finding.Ref.Text);
                break;
            case FixKind.CreatePublic:
                KeyService.CreatePublic(finding.Key!.PrivatePath);
                break;
            case FixKind.AddIdentitiesOnly:
                var text = finding.Ref!.Text;
                var indent = text[..(text.Length - text.TrimStart().Length)];
                SshConfig.InsertAfter(configPath, finding.Ref.Line, text, indent + "IdentitiesOnly yes");
                break;
            default:
                throw new InvalidOperationException("This finding has no automatic fix.");
        }
    }

    // DSA is broken; RSA below 2048 bits is breakable, below 3072 below today's recommendation.
    public static (Severity Severity, string Reason)? Weakness(SshKey key)
    {
        if (key.Type == "DSA")
            return (Severity.High, "DSA keys are considered broken and newer ssh versions reject them.");
        if (key.Type != "RSA" || RsaBits(key.PublicPath) is not { } bits)
            return null;
        return bits switch
        {
            < 2048 => (Severity.High, $"RSA with {bits} bits can be broken."),
            < 3072 => (Severity.Low, $"RSA with {bits} bits is below the recommended 3072."),
            _ => null,
        };
    }

    // Public key blob: string "ssh-rsa", mpint e, mpint n. The modulus length is the key size.
    public static int? RsaBits(string publicPath)
    {
        try
        {
            var blob = Convert.FromBase64String(File.ReadAllText(publicPath).Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]);
            var offset = 0;
            byte[] Next()
            {
                var len = blob[offset] << 24 | blob[offset + 1] << 16 | blob[offset + 2] << 8 | blob[offset + 3];
                var part = blob[(offset + 4)..(offset + 4 + len)];
                offset += 4 + len;
                return part;
            }
            Next(); // type
            Next(); // e
            var n = Next().SkipWhile(b => b == 0).ToArray();
            return n.Length == 0 ? 0 : (n.Length - 1) * 8 + (32 - System.Numerics.BitOperations.LeadingZeroCount((uint)n[0]));
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    // The older of creation and last write: editing a comment rewrites the file but not the key.
    static DateTime FileAge(string path)
    {
        var info = new FileInfo(path);
        return info.CreationTime < info.LastWriteTime ? info.CreationTime : info.LastWriteTime;
    }

    public static bool IsTooOpen(string path) =>
        OperatingSystem.IsWindows()
            ? WindowsTooOpen(path)
            : (File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
                | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0;

    public static void RestrictToOwner(string path)
    {
        if (OperatingSystem.IsWindows())
            WindowsRestrict(path);
        else
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    // Same rule as Windows OpenSSH: only the user, SYSTEM and Administrators may have access.
    [SupportedOSPlatform("windows")]
    static SecurityIdentifier[] Trusted() =>
    [
        WindowsIdentity.GetCurrent().User!,
        new(WellKnownSidType.LocalSystemSid, null),
        new(WellKnownSidType.BuiltinAdministratorsSid, null),
    ];

    [SupportedOSPlatform("windows")]
    static bool WindowsTooOpen(string path)
    {
        var trusted = Trusted();
        return new FileInfo(path).GetAccessControl()
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Any(r => r.AccessControlType == AccessControlType.Allow
                && !trusted.Contains(r.IdentityReference)
                && (r.FileSystemRights & (FileSystemRights.ReadData | FileSystemRights.WriteData)) != 0);
    }

    [SupportedOSPlatform("windows")]
    static void WindowsRestrict(string path)
    {
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var sid in Trusted())
            security.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl, AccessControlType.Allow));
        new FileInfo(path).SetAccessControl(security);
    }
}
