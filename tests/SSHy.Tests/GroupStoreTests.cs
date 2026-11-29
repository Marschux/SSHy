using SSHy;

namespace SSHy.Tests;

public class GroupStoreTests
{
    static SshKey Key(string name) => new(name, name + ".pub", true, "ED25519", "SHA256:x", "");

    static GroupStore NewStore() =>
        new(Path.Combine(Directory.CreateTempSubdirectory().FullName, "sub", "groups.json"));

    [Fact]
    public void Set_rename_remove_roundtrip()
    {
        var store = NewStore();
        Assert.Equal("", store.Get("a"));

        store.Set("a", " Work ");
        store.Set("b", "Home");
        Assert.Equal("Work", store.Get("a"));
        Assert.Equal(["Home", "Work"], store.AllGroups());

        store.Rename("a", "a2");
        Assert.Equal("", store.Get("a"));
        Assert.Equal("Work", store.Get("a2"));

        store.Set("b", "");
        store.Remove("a2");
        Assert.Empty(store.Load());
    }

    [Fact]
    public void Arrange_without_groups_has_no_headers()
    {
        var items = NewStore().Arrange([Key("a"), Key("b")]);
        Assert.All(items, i => Assert.IsType<SshKey>(i));
    }

    [Fact]
    public void Arrange_sorts_groups_and_puts_ungrouped_last()
    {
        var store = NewStore();
        store.Set("w1", "Work");
        store.Set("h1", "home");
        store.Set("w2", "Work");

        var items = store.Arrange([Key("free"), Key("h1"), Key("w1"), Key("w2")]);

        var labels = items.Select(i => i switch
        {
            GroupHeader h => $"#{h.Name}:{h.Count}",
            SshKey k => k.Name,
            _ => "?",
        });
        Assert.Equal(["#home:1", "h1", "#Work:2", "w1", "w2", "#Ungrouped:1", "free"], labels);
    }
}
