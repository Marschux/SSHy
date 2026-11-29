using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SSHy;

public record ConnectionResult(string Host, bool Ok, string Message);

public record HostEntry(string Alias, string HostName, string User, int? Port);

// Reads ~/.ssh/config to find which Host aliases use which key, and tests logins through them.
public static class SshConfig
{
    public static string DefaultPath => Path.Combine(KeyService.SshDir, "config");

    public static string SshPath { get; } = OperatingSystem.IsWindows()
        ? Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe")
        : "ssh";

    // Spellings of the ssh dir an IdentityFile may use; the config lives in that dir.
    public static bool IsSshDir(string value, string dir) =>
        new[] { "~/.ssh", @"~\.ssh", "%d/.ssh", @"%d\.ssh", dir, dir.Replace('\\', '/') }
            .Contains(value.TrimEnd('/', '\\'), StringComparer.OrdinalIgnoreCase);

    // key name -> host aliases. Wildcard hosts (*, ?, !) and Match blocks are skipped.
    // ponytail: Include directives are not followed.
    public static Dictionary<string, List<string>> HostsByKey(string configPath)
    {
        var result = new Dictionary<string, List<string>>();
        if (!File.Exists(configPath))
            return result;

        var dir = Path.GetDirectoryName(Path.GetFullPath(configPath))!;
        string[] hosts = [];
        foreach (var raw in File.ReadLines(configPath))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var split = line.IndexOfAny([' ', '\t', '=']);
            if (split < 0)
                continue;
            var keyword = line[..split];
            var value = line[(split + 1)..].Trim().TrimStart('=').Trim();

            if (keyword.Equals("Host", StringComparison.OrdinalIgnoreCase))
                hosts = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                    .Where(h => h.IndexOfAny(['*', '?', '!']) < 0).ToArray();
            else if (keyword.Equals("Match", StringComparison.OrdinalIgnoreCase))
                hosts = [];
            else if (keyword.Equals("IdentityFile", StringComparison.OrdinalIgnoreCase))
            {
                var path = value.Trim('"');
                var cut = path.LastIndexOfAny(['/', '\\']);
                if (cut < 0 || !IsSshDir(path[..cut], dir))
                    continue;
                var name = path[(cut + 1)..];
                if (name.EndsWith(".pub"))
                    name = name[..^4];
                if (!result.TryGetValue(name, out var list))
                    result[name] = list = [];
                list.AddRange(hosts.Except(list));
            }
        }
        return result;
    }

    public static bool HostExists(string configPath, string alias) =>
        File.Exists(configPath) && File.ReadLines(configPath)
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("Host ", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Host\t", StringComparison.OrdinalIgnoreCase))
            .Any(l => l[5..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                .Contains(alias, StringComparer.OrdinalIgnoreCase));

    // Each value lands on its own config line, so whitespace or line breaks would inject directives.
    public static string? Validate(HostEntry host, string configPath)
    {
        if (host.Alias.Length == 0)
            return "Enter a host alias.";
        foreach (var (label, value) in new[] { ("Alias", host.Alias), ("HostName", host.HostName), ("User", host.User) })
            if (value.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '"' or '#'))
                return $"{label} must not contain spaces, quotes or #.";
        if (host.Alias.IndexOfAny(['*', '?', '!']) >= 0)
            return "Alias must not contain *, ? or !.";
        if (host.Port is < 1 or > 65535)
            return "Port must be between 1 and 65535.";
        if (HostExists(configPath, host.Alias))
            return $"Host \"{host.Alias}\" already exists in the ssh config.";
        return null;
    }

    // Appends a Host block in the same shape as hand-written ones, keeping the file's line endings.
    public static void AddHost(string configPath, HostEntry host, string keyName)
    {
        if (Validate(host, configPath) is { } error)
            throw new ArgumentException(error);
        if (!KeyService.IsValidName(keyName))
            throw new ArgumentException("Invalid key name.");

        var text = File.Exists(configPath) ? File.ReadAllText(configPath) : "";
        var nl = text.Contains("\r\n") ? "\r\n" : OperatingSystem.IsWindows() && text.Length == 0 ? "\r\n" : "\n";
        var lines = new List<string> { $"Host {host.Alias}" };
        if (host.HostName.Length > 0)
            lines.Add($"  HostName {host.HostName}");
        if (host.User.Length > 0)
            lines.Add($"  User {host.User}");
        if (host.Port is { } port)
            lines.Add($"  Port {port}");
        lines.Add($"  IdentityFile ~/.ssh/{keyName}");
        lines.Add("  IdentitiesOnly yes");

        var separator = text.Length == 0 ? "" : text.EndsWith('\n') ? nl : nl + nl;
        WriteAtomic(configPath, text + separator + string.Join(nl, lines) + nl);
    }

    // Write to a temp file, then replace: a crash never leaves a half-written config.
    public static void WriteAtomic(string configPath, string text)
    {
        var tmp = configPath + ".sshy-tmp";
        File.WriteAllText(tmp, text);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(tmp, File.Exists(configPath)
                ? File.GetUnixFileMode(configPath)
                : UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.Move(tmp, configPath, overwrite: true);
    }

    const string SudoOk = "SSHY_SUDO_OK", SudoNo = "SSHY_SUDO_NO";

    // Prints the machine's name and whether sudo works without a password. Hosts without a shell
    // (gitlab.com) refuse the command; the login itself still counts.
    const string Probe = $"hostname; if sudo -n true 2>/dev/null; then echo {SudoOk}; else echo {SudoNo}; fi";

    // Turns the probe's output into "ok (tb-01, sudo ok)", or plain "ok" when the host ran no command.
    public static string Describe(string stdout)
    {
        var lines = stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var sudo = lines.Contains(SudoOk) ? "sudo ok" : lines.Contains(SudoNo) ? "sudo needs a password" : null;
        var name = lines.FirstOrDefault(l => l is not (SudoOk or SudoNo));
        return (name, sudo) switch
        {
            (null, null) => "ok",
            (_, null) => $"ok ({name})",
            (null, _) => $"ok ({sudo})",
            _ => $"ok ({name}, {sudo})",
        };
    }

    // Logs in through the alias with only this key, no password fallback, and runs the probe.
    // A host seen for the first time is added to known_hosts (accept-new); a changed host key still fails.
    // ssh exits with 255 on its own errors (auth, network, host key); any other code means the login worked.
    public static async Task<ConnectionResult> Test(string host, string keyPath)
    {
        var psi = new ProcessStartInfo(SshPath)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            RedirectStandardInput = true,
            CreateNoWindow = true,
        };
        foreach (var arg in new[]
        {
            "-o", "BatchMode=yes", "-o", "ConnectTimeout=8", "-o", "IdentitiesOnly=yes",
            "-o", "StrictHostKeyChecking=accept-new", "-i", keyPath, host, Probe,
        })
            psi.ArgumentList.Add(arg);

        using var p = Process.Start(psi)!;
        p.StandardInput.Close();
        var stdout = p.StandardOutput.ReadToEndAsync();
        var stderr = p.StandardError.ReadToEndAsync();
        using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(20));
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException)
        {
            p.Kill(true);
            return new(host, false, "timed out");
        }
        var output = await stdout;
        var error = (await stderr).Trim().Split('\n').LastOrDefault()?.Trim() ?? "";
        return p.ExitCode == 255 ? new(host, false, error.Length > 0 ? error : "failed") : new(host, true, Describe(output));
    }
}
