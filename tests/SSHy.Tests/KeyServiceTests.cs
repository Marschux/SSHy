using SSHy;

namespace SSHy.Tests;

public class KeyServiceTests
{
    // Generated with ssh-keygen; fingerprint taken from `ssh-keygen -l`.
    const string Ed25519 = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIE2yoZeEQ7V8TLqVqgKHSfMF3y2KiKtSt3Iu+D1p43X7 test@sshy\n";

    [Fact]
    public void Parse_matches_ssh_keygen()
    {
        var key = KeyService.Parse("x/test.pub", Ed25519)!;
        Assert.Equal("test", key.Name);
        Assert.Equal("ED25519", key.Type);
        Assert.Equal("SHA256:ezOrMj0AtORKlvI4RCF80/aKUbsBFk+rWerDlf7wz/U", key.Fingerprint);
        Assert.Equal("test@sshy", key.Comment);
        Assert.False(key.HasPrivate);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("ssh-ed25519 not-base64!!")]
    public void Parse_rejects_non_keys(string content) =>
        Assert.Null(KeyService.Parse("x.pub", content));

    [Fact]
    public void Scan_lists_pub_files_and_detects_private()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "b.pub"), Ed25519);
            File.WriteAllText(Path.Combine(dir, "a.pub"), Ed25519);
            File.WriteAllText(Path.Combine(dir, "a"), "private");
            File.WriteAllText(Path.Combine(dir, "known_hosts"), "x");

            var keys = KeyService.Scan(dir);

            Assert.Equal(["a", "b"], keys.Select(k => k.Name));
            Assert.True(keys[0].HasPrivate);
            Assert.False(keys[1].HasPrivate);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Create_generates_key_that_scan_finds()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            KeyService.Create(dir, "new_key", "ed25519", "me@test", "");

            var key = Assert.Single(KeyService.Scan(dir));
            Assert.Equal("new_key", key.Name);
            Assert.Equal("ED25519", key.Type);
            Assert.Equal("me@test", key.Comment);
            Assert.True(key.HasPrivate);
            Assert.Throws<IOException>(() => KeyService.Create(dir, "new_key", "ed25519", "", ""));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Create_with_passphrase_survives_quoting()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            const string pass = "p@ss word \"quoted\" \\end";
            var path = KeyService.Create(dir, "locked", "ed25519", "", pass);

            Assert.Equal(0, KeyService.TryKeygen("-y", "-P", pass, "-f", path).Exit);
            Assert.NotEqual(0, KeyService.TryKeygen("-y", "-P", "wrong", "-f", path).Exit);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Edit_comment_passphrase_rename_delete()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            KeyService.Create(dir, "k", "ed25519", "old", "");
            var key = KeyService.Scan(dir)[0];
            Assert.False(KeyService.IsEncrypted(key));

            KeyService.SetComment(key, "new comment", "");
            KeyService.ChangePassphrase(key, "", "secret");
            key = KeyService.Scan(dir)[0];
            Assert.Equal("new comment", key.Comment);
            Assert.True(KeyService.IsEncrypted(key));
            Assert.Throws<InvalidOperationException>(() => KeyService.SetComment(key, "x", "wrong"));
            KeyService.SetComment(key, "with pass", "secret");

            KeyService.Rename(key, "k2");
            key = Assert.Single(KeyService.Scan(dir));
            Assert.Equal("k2", key.Name);
            Assert.Equal("with pass", key.Comment);
            Assert.True(key.HasPrivate);

            KeyService.Delete(key);
            Assert.Empty(Directory.GetFiles(dir));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void SetComment_without_private_rewrites_pub()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, "only.pub"), Ed25519);
            KeyService.SetComment(KeyService.Scan(dir)[0], "changed", "");
            var key = KeyService.Scan(dir)[0];
            Assert.Equal("changed", key.Comment);
            Assert.Equal("SHA256:ezOrMj0AtORKlvI4RCF80/aKUbsBFk+rWerDlf7wz/U", key.Fingerprint);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void UpdateConfig_changes_only_exact_identityfile_matches()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            var abs = Path.Combine(dir, "gitlab");
            string[] before =
            [
                "Host a",
                "  IdentityFile ~/.ssh/gitlab",
                "  IdentityFile ~/.ssh/gitlab_runner",
                "  identityfile=\"~/.ssh/gitlab.pub\"",
                $"  IdentityFile {abs}",
                "  IdentityFile ~/other/gitlab",
                "  # IdentityFile ~/.ssh/gitlab",
                "  HostName gitlab",
            ];
            string[] after =
            [
                "Host a",
                "  IdentityFile ~/.ssh/work",
                "  IdentityFile ~/.ssh/gitlab_runner",
                "  identityfile=\"~/.ssh/work.pub\"",
                $"  IdentityFile {Path.Combine(dir, "work")}",
                "  IdentityFile ~/other/gitlab",
                "  # IdentityFile ~/.ssh/gitlab",
                "  HostName gitlab",
            ];
            File.WriteAllText(config, string.Join("\r\n", before) + "\r\n");

            Assert.Equal(3, KeyService.UpdateConfig(config, "gitlab", "work"));
            Assert.Equal(string.Join("\r\n", after) + "\r\n", File.ReadAllText(config));
            Assert.Equal(0, KeyService.UpdateConfig(config, "missing", "x"));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Theory]
    [InlineData("ok_name-1.key", true)]
    [InlineData("../evil", false)]
    [InlineData("a b", false)]
    [InlineData("..", false)]
    [InlineData("", false)]
    public void IsValidName_blocks_paths(string name, bool valid) =>
        Assert.Equal(valid, KeyService.IsValidName(name));
}
