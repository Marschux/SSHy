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
}
