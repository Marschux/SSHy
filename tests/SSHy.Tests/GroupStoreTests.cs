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
    public void Rename_group_moves_its_keys()
    {
        var (store, _) = NewStore();
        store.AddGroup("Work", "#3B82F6");
        store.AddGroup("Home", "#10B981");
        store.Set("a", "Work");
        store.ToggleOpen("Work");
        Assert.Throws<ArgumentException>(() => store.RenameGroup("Work", "home"));
        Assert.Throws<ArgumentException>(() => store.RenameGroup("Work", " "));

        store.RenameGroup("Work", " Job ");
        Assert.Equal("Job", store.Get("a"));
        Assert.Equal(["Home", "Job"], store.Groups().Select(g => g.Name));
        store.RenameGroup("Job", "JOB"); // case change of its own name is allowed
        Assert.Equal("JOB", store.Get("a"));
        Assert.Equal(["JOB"], store.Load().Open); // open state is saved and follows the rename
        store.ToggleOpen("JOB");
        Assert.Empty(store.Load().Open);
    }

    [Theory]
    [InlineData("#f80", "#FF8800")]
    [InlineData(" #12ab34 ", "#12AB34")]
    [InlineData("red", "#FF0000")]
    [InlineData("#8012ab34", null)] // transparent colours are not allowed
    [InlineData("nope", null)]
    public void NormalizeColor_accepts_only_opaque_colours(string text, string? expected) =>
        Assert.Equal(expected, GroupStore.NormalizeColor(text));

    [Fact]
    public void Arrange_hides_keys_of_closed_groups()
    {
        var (store, _) = NewStore();
        store.Set("w1", "Work");
        var items = GroupStore.Arrange([Key("free"), Key("w1")], store.Load(), new HashSet<string> { "Ungrouped" });
        Assert.Equal(["#Work:1:False", "#Ungrouped:1:True", "free"],
            items.Select(i => i is GroupHeader h ? $"#{h.Name}:{h.Count}:{h.Open}" : ((SshKey)i).Name));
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
