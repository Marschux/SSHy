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

            Assert.Equal(0, Keygen("-y", "-P", pass, "-f", path));
            Assert.NotEqual(0, Keygen("-y", "-P", "wrong", "-f", path));
        }
        finally { Directory.Delete(dir, true); }
    }

    static int Keygen(params string[] args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(KeyService.KeygenPath, args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardInput.Close();
        p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return p.ExitCode;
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
