using System.Security.AccessControl;
using System.Security.Principal;
using SSHy;

namespace SSHy.Tests;

public class AuditTests
{
    [Fact]
    public void Run_finds_each_problem_and_fixes_the_fixable_ones()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            var good = KeyService.Create(dir, "good", "ed25519", "", "secret");
            KeyService.Create(dir, "plain", "ed25519", "", "");
            KeyService.TryKeygen("-q", "-t", "rsa", "-b", "2048", "-N", "", "-C", "", "-f", Path.Combine(dir, "rsa2048"));
            KeyService.Create(dir, "nopub", "ed25519", "", "");
            File.Delete(Path.Combine(dir, "nopub.pub"));
            File.Copy(Path.Combine(dir, "good"), Path.Combine(dir, "copy"));
            File.Copy(Path.Combine(dir, "good.pub"), Path.Combine(dir, "copy.pub"));
            var threeYearsAgo = DateTime.Now.AddYears(-3);
            File.SetCreationTime(good, threeYearsAgo);
            File.SetLastWriteTime(good, threeYearsAgo);
            File.WriteAllText(config,
                "Host srv\r\n  IdentityFile ~/.ssh/good\r\n  IdentitiesOnly yes\r\n" +
                "Host web\r\n  IdentityFile ~/.ssh/plain\r\n" +
                "Host gone\r\n  IdentityFile ~/.ssh/missing\r\n  IdentitiesOnly yes\r\n");

            var findings = Audit.Run(dir, config, DateTime.Now);
            string[] Titles(string subject) => findings.Where(f => f.Subject == subject).Select(f => f.Title).Order().ToArray();

            Assert.Equal(["Old key"], Titles("good"));
            Assert.Equal(["No passphrase"], Titles("plain"));
            Assert.Equal(["No passphrase", "Not used by any host", "Weak key type"], Titles("rsa2048"));
            Assert.Contains(findings, f => f.Title == "Same key stored twice" && f.Subject == "copy, good");
            Assert.Equal(["Config points to a missing key"], Titles("missing"));
            Assert.Equal(["Host tries all keys"], Titles("web"));
            Assert.DoesNotContain(findings, f => f.Title == "Private key readable by others");
            Assert.Equal(Severity.Medium, findings.First().Severity); // sorted, nothing High here

            Assert.Equal(["Public key missing"], Titles("nopub"));
            Audit.Fix(findings.Single(f => f.Fix == FixKind.CreatePublic), config);
            Assert.NotNull(KeyService.Parse(Path.Combine(dir, "nopub.pub"), File.ReadAllText(Path.Combine(dir, "nopub.pub"))));
            Audit.Fix(findings.Single(f => f.Fix == FixKind.RemoveReference), config);
            Audit.Fix(findings.Single(f => f.Fix == FixKind.AddIdentitiesOnly), config);
            Assert.Equal(
                "Host srv\r\n  IdentityFile ~/.ssh/good\r\n  IdentitiesOnly yes\r\n" +
                "Host web\r\n  IdentityFile ~/.ssh/plain\r\n  IdentitiesOnly yes\r\n" +
                "Host gone\r\n  IdentitiesOnly yes\r\n",
                File.ReadAllText(config));

            var after = Audit.Run(dir, config, DateTime.Now);
            Assert.DoesNotContain(after, f => f.Fix is FixKind.RemoveReference or FixKind.AddIdentitiesOnly or FixKind.CreatePublic);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Fix_refuses_a_config_changed_since_the_audit()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var config = Path.Combine(dir, "config");
            File.WriteAllText(config, "Host gone\n  IdentityFile ~/.ssh/missing\n");
            var finding = Audit.Run(dir, config, DateTime.Now).Single(f => f.Fix == FixKind.RemoveReference);

            File.WriteAllText(config, "Host other\n  IdentityFile ~/.ssh/kept\n");
            Assert.Throws<InvalidOperationException>(() => Audit.Fix(finding, config));
            Assert.Equal("Host other\n  IdentityFile ~/.ssh/kept\n", File.ReadAllText(config));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Open_permissions_are_found_and_fixed()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var key = KeyService.Create(dir, "k", "ed25519", "", "");
            Assert.False(Audit.IsTooOpen(key));

            if (OperatingSystem.IsWindows())
            {
                var info = new FileInfo(key);
                var acl = info.GetAccessControl();
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                    FileSystemRights.Read, AccessControlType.Allow));
                info.SetAccessControl(acl);
            }
            else
                File.SetUnixFileMode(key, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);

            Assert.True(Audit.IsTooOpen(key));
            Audit.RestrictToOwner(key);
            Assert.False(Audit.IsTooOpen(key));
            Assert.Equal(0, KeyService.TryKeygen("-y", "-P", "", "-f", key).Exit); // still usable by ssh
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void RsaBits_reads_the_modulus_size()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            KeyService.Create(dir, "r", "rsa", "", "");
            Assert.Equal(4096, Audit.RsaBits(Path.Combine(dir, "r.pub")));
            File.WriteAllText(Path.Combine(dir, "bad.pub"), "ssh-rsa AAAA\n");
            Assert.Null(Audit.RsaBits(Path.Combine(dir, "bad.pub")));
        }
        finally { Directory.Delete(dir, true); }
    }
}
