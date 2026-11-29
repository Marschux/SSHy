using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace SSHy;

public record ConnectionResult(string Host, bool Ok, string Message);

public record HostEntry(string Alias, string HostName, string User, int? Port);

// An IdentityFile line: where it is, which key it names, and its exact text.
public record ConfigRef(int Line, string KeyName, string Text);

public class ConfigBlock(string[] hosts, bool appliesToAll)
{
    public string[] Hosts => hosts;
    public bool AppliesToAll => appliesToAll; // "Host *" or "Match all"
    public bool IdentitiesOnly { get; set; }
    public string HostName { get; set; } = "";
    public string User { get; set; } = "";
    public string Port { get; set; } = "";
    public int StartLine { get; init; } = -1; // the Host/Match line, 0-based
    public int EndLine { get; set; } = -1; // last setting of the block; comments and blank lines after it are not part of it
    public List<ConfigRef> Identities { get; } = [];

    // "tb5 → root@192.168.2.60:2222"; parts not set in the block are left out.
    public string Summary
    {
        get
        {
            var target = (User.Length > 0 ? User + "@" : "") + HostName + (Port.Length > 0 ? ":" + Port : "");
            return string.Join(", ", Hosts) + (HostName.Length > 0 ? " → " + target : "");
        }
    }
}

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
    public static Dictionary<string, List<string>> HostsByKey(string configPath)
    {
        var result = new Dictionary<string, List<string>>();
        foreach (var block in Blocks(configPath))
            foreach (var id in block.Identities)
            {
                if (!result.TryGetValue(id.KeyName, out var list))
                    result[id.KeyName] = list = [];
                list.AddRange(block.Hosts.Except(list));
            }
        return result;
    }

    // Host blocks that use the key.
    public static List<ConfigBlock> HostBlocks(string configPath, string keyName) =>
        Blocks(configPath)
            .Where(b => b.Hosts.Length > 0 && b.Identities.Any(id => id.KeyName == keyName))
            .ToList();

    // Removes a Host block as it was read. Fails if the config changed so that the block no longer
    // starts at the same line with the same content.
    public static void RemoveBlock(string configPath, ConfigBlock block)
    {
        EnsureUnchanged(configPath, block);
        var segments = File.ReadAllText(configPath).Split('\n').ToList();
        var start = block.StartLine;
        segments.RemoveRange(start, block.EndLine - start + 1);
        // Drop the blank line that separated the block, so no double gap is left.
        if (start > 0 && IsBlank(segments[start - 1]) && (start == segments.Count || IsBlank(segments[start])))
            segments.RemoveAt(start - 1);
        WriteAtomic(configPath, string.Join('\n', segments));
    }

    static void EnsureUnchanged(string configPath, ConfigBlock block)
    {
        var current = Blocks(configPath).FirstOrDefault(b => b.StartLine == block.StartLine);
        if (current is null || current.EndLine != block.EndLine || current.Summary != block.Summary)
            throw new InvalidOperationException("The ssh config changed in the meantime. Open the key again.");
    }

    // Edits a Host block in place: alias, HostName, User and Port are set, added or removed (when empty).
    // Every other line of the block (IdentityFile, ProxyJump, comments ...) is kept as it is.
    public static void UpdateBlock(string configPath, ConfigBlock block, HostEntry host)
    {
        if (Validate(host, configPath, block.Hosts) is { } error)
            throw new ArgumentException(error);
        EnsureUnchanged(configPath, block);
        var renamed = !block.Hosts.Contains(host.Alias, StringComparer.OrdinalIgnoreCase);
        if (renamed && block.Hosts.Length > 1)
            throw new ArgumentException($"The block has several aliases ({string.Join(", ", block.Hosts)}); edit it in the config file.");

        var segments = File.ReadAllText(configPath).Split('\n').ToList();
        string Cr(int i) => segments[i].EndsWith('\r') ? "\r" : "";
        if (renamed)
            segments[block.StartLine] = $"Host {host.Alias}" + Cr(block.StartLine);

        var values = new (string Keyword, string Value)[]
        {
            ("HostName", host.HostName), ("User", host.User), ("Port", host.Port?.ToString() ?? ""),
        };
        var missing = new List<string>();
        var end = block.EndLine;
        foreach (var (keyword, value) in values)
        {
            var line = -1;
            for (var i = block.StartLine + 1; i <= end && line < 0; i++)
            {
                var t = segments[i].Trim();
                var split = t.IndexOfAny([' ', '\t', '=']);
                if (split > 0 && t[..split].Equals(keyword, StringComparison.OrdinalIgnoreCase))
                    line = i;
            }
            if (line < 0)
            {
                if (value.Length > 0)
                    missing.Add($"  {keyword} {value}");
            }
            else if (value.Length > 0)
            {
                var indent = segments[line][..(segments[line].Length - segments[line].TrimStart().Length)];
                segments[line] = $"{indent}{keyword} {value}" + Cr(line);
            }
            else
            {
                segments.RemoveAt(line);
                end--;
            }
        }
        var cr = Cr(block.StartLine);
        segments.InsertRange(block.StartLine + 1, missing.Select(l => l + cr));
        WriteAtomic(configPath, string.Join('\n', segments));
    }

    static bool IsBlank(string segment) => segment.Trim().Length == 0;

    // The config split into sections: the part before the first Host, then one per Host/Match line.
    // Only IdentityFiles inside the ssh dir are listed. Line numbers are 0-based.
    // Include directives are not followed.
    public static List<ConfigBlock> Blocks(string configPath)
    {
        var current = new ConfigBlock([], false);
        var blocks = new List<ConfigBlock> { current };
        if (!File.Exists(configPath))
            return blocks;

        var dir = Path.GetDirectoryName(Path.GetFullPath(configPath))!;
        var lines = File.ReadAllLines(configPath);
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            if (line.Length == 0 || line.StartsWith('#'))
                continue;
            var split = line.IndexOfAny([' ', '\t', '=']);
            var keyword = split < 0 ? line : line[..split];
            if (!keyword.Equals("Host", StringComparison.OrdinalIgnoreCase) && !keyword.Equals("Match", StringComparison.OrdinalIgnoreCase))
                current.EndLine = i;
            if (split < 0)
                continue;
            var value = line[(split + 1)..].Trim().TrimStart('=').Trim();

            if (keyword.Equals("Host", StringComparison.OrdinalIgnoreCase))
            {
                var patterns = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
                current = new ConfigBlock(patterns.Where(h => h.IndexOfAny(['*', '?', '!']) < 0).ToArray(), patterns.Contains("*"))
                { StartLine = i, EndLine = i };
                blocks.Add(current);
            }
            else if (keyword.Equals("Match", StringComparison.OrdinalIgnoreCase))
            {
                current = new ConfigBlock([], value.Equals("all", StringComparison.OrdinalIgnoreCase)) { StartLine = i, EndLine = i };
                blocks.Add(current);
            }
            else if (keyword.Equals("IdentitiesOnly", StringComparison.OrdinalIgnoreCase))
                current.IdentitiesOnly = value.Equals("yes", StringComparison.OrdinalIgnoreCase);
            else if (keyword.Equals("HostName", StringComparison.OrdinalIgnoreCase))
                current.HostName = value;
            else if (keyword.Equals("User", StringComparison.OrdinalIgnoreCase))
                current.User = value;
            else if (keyword.Equals("Port", StringComparison.OrdinalIgnoreCase))
                current.Port = value;
            else if (keyword.Equals("IdentityFile", StringComparison.OrdinalIgnoreCase))
            {
                var path = value.Trim('"');
                var cut = path.LastIndexOfAny(['/', '\\']);
                if (cut < 0 || !IsSshDir(path[..cut], dir))
                    continue;
                var name = path[(cut + 1)..];
                current.Identities.Add(new ConfigRef(i, name.EndsWith(".pub") ? name[..^4] : name, lines[i]));
            }
        }
        return blocks;
    }

    // Line edits for audit fixes. Each checks that the line still reads as it did when the audit ran,
    // so a config changed in the meantime is never edited blindly. Line endings are kept.
    public static void RemoveLine(string configPath, int line, string expected) =>
        EditLines(configPath, line, expected, segments => segments.RemoveAt(line));

    public static void InsertAfter(string configPath, int line, string expected, string newLine) =>
        EditLines(configPath, line, expected, segments =>
        {
            var cr = segments[line].EndsWith('\r') ? "\r" : "";
            segments.Insert(line + 1, newLine + cr);
        });

    static void EditLines(string configPath, int line, string expected, Action<List<string>> edit)
    {
        var segments = File.ReadAllText(configPath).Split('\n').ToList();
        if (line < 0 || line >= segments.Count || segments[line].TrimEnd('\r') != expected)
            throw new InvalidOperationException("The ssh config changed since the audit ran. Run it again.");
        edit(segments);
        WriteAtomic(configPath, string.Join('\n', segments));
    }

    public static bool HostExists(string configPath, string alias) =>
        File.Exists(configPath) && File.ReadLines(configPath)
            .Select(l => l.Trim())
            .Where(l => l.StartsWith("Host ", StringComparison.OrdinalIgnoreCase) || l.StartsWith("Host\t", StringComparison.OrdinalIgnoreCase))
            .Any(l => l[5..].Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries)
                .Contains(alias, StringComparer.OrdinalIgnoreCase));

    // Each value lands on its own config line, so whitespace or line breaks would inject directives.
    // ownAliases: the aliases of the block being edited, which may be kept.
    public static string? Validate(HostEntry host, string configPath, string[]? ownAliases = null)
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
        if (ownAliases?.Contains(host.Alias, StringComparer.OrdinalIgnoreCase) != true && HostExists(configPath, host.Alias))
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
        // "--": an alias starting with "-" stays a host name, never an ssh option.
        foreach (var arg in new[]
        {
            "-o", "BatchMode=yes", "-o", "ConnectTimeout=8", "-o", "IdentitiesOnly=yes",
            "-o", "StrictHostKeyChecking=accept-new", "-i", keyPath, "--", host, Probe,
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
