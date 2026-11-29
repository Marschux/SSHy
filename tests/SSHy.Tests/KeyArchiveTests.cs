using System.IO.Compression;
using SSHy;

namespace SSHy.Tests;

public class KeyArchiveTests
{
    const string Private = "-----BEGIN OPENSSH PRIVATE KEY-----\nAAAA\n-----END OPENSSH PRIVATE KEY-----\n";
    const string Pub = "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIE2yoZeEQ7V8TLqVqgKHSfMF3y2KiKtSt3Iu+D1p43X7 test@sshy\n";

    [Fact]
    public void Export_then_import_restores_keys_and_groups_without_overwriting()
    {
        var src = Directory.CreateTempSubdirectory().FullName;
        var dst = Directory.CreateTempSubdirectory().FullName;
        try
        {
            File.WriteAllText(Path.Combine(src, "a"), Private);
            File.WriteAllText(Path.Combine(src, "a.pub"), Pub);
            File.WriteAllText(Path.Combine(src, "b.pub"), Pub);
            var srcStore = new GroupStore(Path.Combine(src, "g", "groups.json"));
            srcStore.AddGroup("Work", "#EC4899");
            srcStore.Set("a", "Work");
            srcStore.Set("gone", "Old"); // not exported: key does not exist

            var zip = new MemoryStream();
            Assert.Equal(2, KeyArchive.Export(src, srcStore, zip));

            var dstStore = new GroupStore(Path.Combine(dst, "g", "groups.json"));
            zip.Position = 0;
            var result = KeyArchive.Import(zip, dst, dstStore);

            Assert.Equal(["a", "a.pub", "b.pub"], result.Imported.Order());
            Assert.Empty(result.Skipped);
            Assert.Equal(Private, File.ReadAllText(Path.Combine(dst, "a")));
            Assert.Equal("Work", dstStore.Get("a"));
            Assert.Equal(srcStore.Groups().Single(g => g.Name == "Work"), Assert.Single(dstStore.Groups()));
            Assert.Equal("", dstStore.Get("gone"));

            File.WriteAllText(Path.Combine(dst, "a"), "changed");
            zip.Position = 0;
            result = KeyArchive.Import(zip, dst, dstStore);
            Assert.Empty(result.Imported);
            Assert.Equal(3, result.Skipped.Count);
            Assert.Equal("changed", File.ReadAllText(Path.Combine(dst, "a")));
        }
        finally
        {
            Directory.Delete(src, true);
            Directory.Delete(dst, true);
        }
    }

    [Fact]
    public void Import_rejects_paths_and_oversized_entries()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var dst = Path.Combine(root, "ssh");
        try
        {
            var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var name in new[] { "../evil", "sub/x", "ok.pub" })
                    using (var w = new StreamWriter(archive.CreateEntry(name).Open()))
                        w.Write(Pub);
                using (var big = archive.CreateEntry("big").Open())
                    big.Write(new byte[2 * 1024 * 1024]);
            }

            zip.Position = 0;
            var result = KeyArchive.Import(zip, dst, new GroupStore(Path.Combine(root, "groups.json")));

            Assert.Equal(["ok.pub"], result.Imported);
            Assert.Equal(3, result.Skipped.Count);
            Assert.False(File.Exists(Path.Combine(root, "evil")));
            Assert.Equal(["ok.pub"], Directory.GetFiles(dst).Select(Path.GetFileName));
        }
        finally { Directory.Delete(root, true); }
    }

    // A shared archive must not plant files ssh or sshd act on, nor smuggle them in as a "key".
    [Fact]
    public void Import_only_takes_key_files()
    {
        var root = Directory.CreateTempSubdirectory().FullName;
        var dst = Path.Combine(root, "ssh");
        try
        {
            var zip = new MemoryStream();
            using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
            {
                void Add(string name, string text)
                {
                    using var w = new StreamWriter(archive.CreateEntry(name).Open());
                    w.Write(text);
                }
                Add("config", "Host *\n  ProxyCommand evil\n");
                Add("Config.pub", Pub);
                Add("authorized_keys", Private + Pub);
                Add("authorized_keys.pub", Pub);
                Add("notes", "hello");
                Add("notes.pub", Pub);
                Add("nopub", Private);
                Add("junk.pub", "not a key");
                Add("k", Private);
                Add("k.pub", Pub);
                Add("groups.json", """{"groups":[{"name":"G","color":"bad"}],"keys":{"k":"G"}}""");
            }

            zip.Position = 0;
            var store = new GroupStore(Path.Combine(root, "groups.json"));
            var result = KeyArchive.Import(zip, dst, store);

            Assert.Equal(["k", "k.pub", "notes.pub"], result.Imported.Order());
            Assert.Equal("G", store.Get("k"));
            Assert.Equal(GroupStore.Palette[0], store.Groups().Single().Color); // invalid colour replaced
            Assert.DoesNotContain("brush", File.ReadAllText(Path.Combine(root, "groups.json")));
        }
        finally { Directory.Delete(root, true); }
    }
}
