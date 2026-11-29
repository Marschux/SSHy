using SSHy;

namespace SSHy.Tests;

public class SshConfigTests
{
    [Fact]
    public void RemoveBlock_removes_only_the_block_and_its_gap()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            File.WriteAllText(config, "Host a\r\n  IdentityFile ~/.ssh/k\r\n\r\nHost b\r\n  HostName 1.2.3.4\r\n  IdentityFile ~/.ssh/k\r\n\r\n# keep me\r\nHost c\r\n  IdentityFile ~/.ssh/k\r\n");

            var b = SshConfig.HostBlocks(config, "k").Single(x => x.Hosts[0] == "b");
            SshConfig.RemoveBlock(config, b);
            Assert.Equal("Host a\r\n  IdentityFile ~/.ssh/k\r\n\r\n# keep me\r\nHost c\r\n  IdentityFile ~/.ssh/k\r\n", File.ReadAllText(config));
            Assert.Throws<InvalidOperationException>(() => SshConfig.RemoveBlock(config, b)); // stale: config changed

            SshConfig.RemoveBlock(config, SshConfig.HostBlocks(config, "k").Single(x => x.Hosts[0] == "c"));
            Assert.Equal("Host a\r\n  IdentityFile ~/.ssh/k\r\n\r\n# keep me\r\n", File.ReadAllText(config));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void UpdateBlock_sets_adds_and_removes_values_in_place()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            File.WriteAllText(config, "Host a\r\n  HostName 1.2.3.4\r\n  Port 2222\r\n  IdentityFile ~/.ssh/k\r\n  ProxyJump j\r\n\r\nHost b\r\n  IdentityFile ~/.ssh/k\r\n");

            var a = SshConfig.HostBlocks(config, "k").Single(x => x.Hosts[0] == "a");
            SshConfig.UpdateBlock(config, a, new HostEntry("a2", "5.6.7.8", "agent", null));
            Assert.Equal("Host a2\r\n  User agent\r\n  HostName 5.6.7.8\r\n  IdentityFile ~/.ssh/k\r\n  ProxyJump j\r\n\r\nHost b\r\n  IdentityFile ~/.ssh/k\r\n", File.ReadAllText(config));
            Assert.Throws<InvalidOperationException>(() => SshConfig.UpdateBlock(config, a, new HostEntry("a", "", "", null))); // stale

            var b = SshConfig.HostBlocks(config, "k").Single(x => x.Hosts[0] == "b");
            Assert.Throws<ArgumentException>(() => SshConfig.UpdateBlock(config, b, new HostEntry("a2", "", "", null))); // alias taken
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void HostsByKey_maps_aliases_to_keys()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllLines(Path.Combine(dir, "config"),
            [
                "# comment",
                "Host gitlab.com",
                "  HostName gitlab.com",
                "  IdentityFile ~/.ssh/id_gitlab",
                "Host tb1 tb1-alt",
                "  IdentityFile=\"~/.ssh/id_tb.pub\"",
                "Host tb2",
                $"  IdentityFile {Path.Combine(dir, "id_tb")}",
                "  HostName 10.0.0.2",
                "  User root",
                "  Port 2222",
                "Host *",
                "  IdentityFile ~/.ssh/id_default",
                "Match host x",
                "  IdentityFile ~/.ssh/id_gitlab",
                "Host other",
                "  IdentityFile ~/elsewhere/id_gitlab",
            ]);

            var map = SshConfig.HostsByKey(Path.Combine(dir, "config"));

            Assert.Equal(["gitlab.com"], map["id_gitlab"]);
            Assert.Equal(["tb1", "tb1-alt", "tb2"], map["id_tb"]);
            Assert.Empty(map["id_default"]);
            Assert.Empty(SshConfig.HostsByKey(Path.Combine(dir, "missing")));
            Assert.Equal(["gitlab.com → gitlab.com"], SshConfig.HostBlocks(Path.Combine(dir, "config"), "id_gitlab").Select(b => b.Summary));
            Assert.Equal(["tb1, tb1-alt", "tb2 → root@10.0.0.2:2222"], SshConfig.HostBlocks(Path.Combine(dir, "config"), "id_tb").Select(b => b.Summary));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AddHost_appends_block_keeping_line_endings()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            File.WriteAllText(config, "Host a\r\n  HostName 1.2.3.4\r\n");

            SshConfig.AddHost(config, new HostEntry("tb5", "192.168.2.60", "agent", 2222), "id_tb5");

            Assert.Equal(
                "Host a\r\n  HostName 1.2.3.4\r\n\r\n" +
                "Host tb5\r\n  HostName 192.168.2.60\r\n  User agent\r\n  Port 2222\r\n" +
                "  IdentityFile ~/.ssh/id_tb5\r\n  IdentitiesOnly yes\r\n",
                File.ReadAllText(config));
            Assert.Equal(["tb5"], SshConfig.HostsByKey(config)["id_tb5"]);
            Assert.False(File.Exists(config + ".sshy-tmp"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void AddHost_creates_missing_config_and_skips_empty_fields()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            SshConfig.AddHost(config, new HostEntry("box", "", "", null), "k");
            Assert.Contains("Host box", File.ReadAllText(config));
            Assert.DoesNotContain("HostName", File.ReadAllText(config));
            Assert.Equal(["box"], SshConfig.HostsByKey(config)["k"]);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("", "h", "u", null, "Enter a host alias.")]
    [InlineData("a", "h\n  ProxyCommand evil", "u", null, "HostName must not contain spaces, quotes or #.")]
    [InlineData("a b", "h", "u", null, "Alias must not contain spaces, quotes or #.")]
    [InlineData("a", "h", "u#x", null, "User must not contain spaces, quotes or #.")]
    [InlineData("a*", "h", "u", null, "Alias must not contain *, ? or !.")]
    [InlineData("a", "h", "u", 70000, "Port must be between 1 and 65535.")]
    [InlineData("Existing", "h", "u", null, "Host \"Existing\" already exists in the ssh config.")]
    public void Validate_rejects_bad_input(string alias, string hostName, string user, int? port, string expected)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            File.WriteAllText(config, "Host other existing\n");
            Assert.Equal(expected, SshConfig.Validate(new HostEntry(alias, hostName, user, port), config));
            Assert.Throws<ArgumentException>(() => SshConfig.AddHost(config, new HostEntry(alias, hostName, user, port), "k"));
            Assert.Equal("Host other existing\n", File.ReadAllText(config));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("tb-01\nSSHY_SUDO_OK\n", "ok (tb-01, sudo ok)")]
    [InlineData("runner\r\nSSHY_SUDO_NO\r\n", "ok (runner, sudo needs a password)")]
    [InlineData("SSHY_SUDO_NO\n", "ok (sudo needs a password)")]
    [InlineData("box\n", "ok (box)")]
    [InlineData("", "ok")]
    public void Describe_reads_probe_output(string stdout, string expected) =>
        Assert.Equal(expected, SshConfig.Describe(stdout));

    [Fact]
    public async Task Test_reports_failure_for_unreachable_host()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var key = KeyService.Create(dir, "k", "ed25519", "", "");
            var result = await SshConfig.Test("sshy-test.invalid", key);
            Assert.False(result.Ok);
            Assert.NotEmpty(result.Message);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Matches_searches_name_comment_group_and_hosts()
    {
        var key = new SshKey("id_work", "id_work.pub", true, "ED25519", "SHA256:x", "me@laptop") { Hosts = ["lxc-web"] };
        Assert.True(key.Matches("", ""));
        Assert.True(key.Matches("WORK", ""));
        Assert.True(key.Matches("laptop", ""));
        Assert.True(key.Matches("prod", "Production"));
        Assert.True(key.Matches("lxc", ""));
        Assert.False(key.Matches("gitlab", "Home"));
    }
}
