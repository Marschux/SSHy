using SSHy;

namespace SSHy.Tests;

public class GroupStoreTests
{
    static SshKey Key(string name) => new(name, name + ".pub", true, "ED25519", "SHA256:x", "");

    static (GroupStore Store, string Path) NewStore()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "sub", "groups.json");
        return (new GroupStore(path), path);
    }

    [Fact]
    public void Groups_are_created_coloured_assigned_and_deleted()
    {
        var (store, _) = NewStore();
        store.AddGroup(" Work ", "#3B82F6");
        Assert.Throws<ArgumentException>(() => store.AddGroup("work", "#10B981"));
        Assert.Throws<ArgumentException>(() => store.AddGroup("Ungrouped", "#10B981"));
        Assert.Throws<ArgumentException>(() => store.AddGroup("  ", "#10B981"));
        Assert.Equal("#10B981", store.NextColor());

        store.Set("a", "Work");
        store.Rename("a", "a2");
        Assert.Equal("Work", store.Get("a2"));

        store.SetColor("Work", "#EF4444");
        Assert.Equal([new Group("Work", "#EF4444")], store.Groups());

        store.DeleteGroup("Work");
        Assert.Empty(store.Groups());
        Assert.Equal("", store.Get("a2"));
    }

    [Fact]
    public void Arrange_without_groups_has_no_headers()
    {
        var items = GroupStore.Arrange([Key("a"), Key("b")], NewStore().Store.Load());
        Assert.All(items, i => Assert.IsType<SshKey>(i));
    }

    [Fact]
    public void Arrange_sorts_groups_and_puts_ungrouped_last()
    {
        var (store, _) = NewStore();
        store.Set("w1", "Work");
        store.Set("h1", "home");
        store.Set("w2", "Work");

        var items = GroupStore.Arrange([Key("free"), Key("h1"), Key("w1"), Key("w2")], store.Load());

        var labels = items.Select(i => i switch
        {
            GroupHeader h => $"#{h.Name}:{h.Count}",
            SshKey k => k.Name,
            _ => "?",
        });
        Assert.Equal(["#home:1", "h1", "#Work:2", "w1", "w2", "#Ungrouped:1", "free"], labels);
    }
}
