using SSHy;

namespace SSHy.Tests;

public class HistoryTests
{
    [Fact]
    public void Entries_are_newest_first_and_single_line()
    {
        var history = new History(Path.Combine(Directory.CreateTempSubdirectory().FullName, "sub", "history.log"));
        Assert.Empty(history.Entries());

        history.Add("Created key a");
        history.Add("Deleted\nkey b");

        var entries = history.Entries();
        Assert.Equal(2, entries.Count);
        Assert.EndsWith("Deleted key b", entries[0]);
        Assert.EndsWith("Created key a", entries[1]);
    }
}
