using System.Globalization;
using DnsGuardian.Core.BlockedLookups;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The names Quad9 blocked, as History keeps them, and the words of the notification.
/// The rules these tests protect: only confirmed blocks are kept; the list is bounded in
/// number and in age; a file somebody edited is not believed; and the name is shown as
/// plain text.
/// </summary>
public sealed class BlockedLookupHistoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 21, 14, 0, TimeSpan.FromHours(-6));
    private static readonly CultureInfo UnitedStates = CultureInfo.GetCultureInfo("en-US");

    private readonly string folderPath = Path.Combine(Path.GetTempPath(), "DnsGuardianTests", Guid.NewGuid().ToString("N"));

    public BlockedLookupHistoryTests()
    {
        Directory.CreateDirectory(folderPath);
    }

    public void Dispose()
    {
        Directory.Delete(folderPath, recursive: true);
    }

    private string FilePath => Path.Combine(folderPath, "blocked-lookups.json");

    private static ConfirmedBlock Block(string name, DateTimeOffset at, int timesBlocked = 1, DateTimeOffset? firstBlockedAt = null, string quad9Text = "")
    {
        return new ConfirmedBlock(name, quad9Text, new BlockNotificationDecision(BlockAnnouncement.ShowNew, timesBlocked, firstBlockedAt ?? at), at);
    }

    [Fact]
    public void ABlock_IsANewEntryAtTheTop_AndARepeatRaisesItsCount()
    {
        BlockedLookupHistory history = BlockedLookupHistory.Empty
            .With(Block("first.example", Now))
            .With(Block("bad.example", Now.AddMinutes(1)))
            .With(Block("bad.example", Now.AddMinutes(2), timesBlocked: 2, firstBlockedAt: Now.AddMinutes(1)));

        Assert.Equal(
            [
                new BlockedLookupEntry("bad.example", Now.AddMinutes(1), Now.AddMinutes(2), 2, string.Empty),
                new BlockedLookupEntry("first.example", Now, Now, 1, string.Empty),
            ],
            history.Entries);

        // The same name in a later run is an entry of its own.
        Assert.Equal(3, history.With(Block("bad.example", Now.AddHours(1))).Entries.Count);
    }

    [Fact]
    public void TheList_IsBoundedInNumberAndInAge()
    {
        BlockedLookupHistory history = BlockedLookupHistory.Empty;
        for (int index = 0; index < 130; index++)
        {
            history = history.With(Block($"n{index}.example", Now.AddSeconds(index)));
        }

        Assert.Equal(BlockedLookupHistory.MaximumEntryCount, history.Entries.Count);
        Assert.Equal("n129.example", history.Entries[0].Name);

        Assert.Empty(history.WithoutOldEntries(Now.AddDays(30).AddMinutes(5)).Entries);
        Assert.Same(history, history.WithoutOldEntries(Now.AddDays(1)));
    }

    [Fact]
    public void TheNotification_NamesTheNameAsPlainText_HowOften_AndQuad9sWords()
    {
        Assert.Equal("Quad9 blocked a name", BlockedLookupDescriber.NotificationTitle);
        Assert.Equal(
            "isitblocked.org was looked up on this PC. Quad9 blocked it as harmful.",
            BlockedLookupDescriber.DescribeNotification(Block("isitblocked.org", Now), Now, UnitedStates));
        Assert.Equal(
            $"isitblocked.org was looked up on this PC 3 times since {Now.AddMinutes(-4).ToString("t", UnitedStates)}. Quad9 blocked it as harmful.",
            BlockedLookupDescriber.DescribeNotification(Block("isitblocked.org", Now, timesBlocked: 3, firstBlockedAt: Now.AddMinutes(-4)), Now, UnitedStates));
        Assert.Equal(
            "isitblocked.org was looked up on this PC. Quad9 blocked it as harmful. Quad9 says: Malware",
            BlockedLookupDescriber.DescribeNotification(Block("isitblocked.org", Now, quad9Text: "Malware"), Now, UnitedStates));
    }

    [Fact]
    public void HistorysRow_SaysWhen_TheName_AndHowOften()
    {
        string time = Now.ToString("t", UnitedStates);

        Assert.Equal(
            $"Today at {time} · bad.example",
            BlockedLookupDescriber.DescribeHistoryRow(new BlockedLookupEntry("bad.example", Now, Now, 1, string.Empty), Now, UnitedStates));
        Assert.Equal(
            $"Today at {time} · bad.example · blocked 4 times · Quad9 says: Malware",
            BlockedLookupDescriber.DescribeHistoryRow(new BlockedLookupEntry("bad.example", Now.AddMinutes(-9), Now, 4, "Malware"), Now, UnitedStates));
    }

    [Fact]
    public void ASavedHistory_IsLoadedBack_WithoutItsOldEntries_AndAnEmptyOneLeavesNoFile()
    {
        BlockedLookupHistoryStore store = new(FilePath);
        BlockedLookupHistory history = BlockedLookupHistory.Empty
            .With(Block("old.example", Now.AddDays(-29)))
            .With(Block("bad.example", Now, timesBlocked: 2, firstBlockedAt: Now.AddMinutes(-1), quad9Text: "Malware"));

        Assert.True(store.TrySave(history));
        Assert.Equal(history.Entries, store.Load(Now).Entries);
        Assert.Equal(["bad.example"], store.Load(Now.AddDays(2)).Entries.Select(entry => entry.Name));

        Assert.True(store.TrySave(BlockedLookupHistory.Empty));
        Assert.False(File.Exists(FilePath));
        Assert.Empty(store.Load(Now).Entries);
    }

    [Theory]
    [InlineData("\"Name\": \"bad.example\"", "\"Name\": \"Bad.Example\"")]                  // not in its one form
    [InlineData("\"Name\": \"bad.example\"", "\"Name\": \"not a name\"")]
    [InlineData("\"Name\": \"bad.example\"", "\"Name\": \"printer\"")]
    [InlineData("\"TimesBlocked\": 2", "\"TimesBlocked\": 0")]
    [InlineData("\"Quad9Text\": \"Malware\"", "\"Quad9Text\": \"two\\nlines\"")]              // text that was never cleaned
    [InlineData("\"Quad9Text\": \"Malware\"", "\"Quad9Text\": null")]
    [InlineData("\"TimesBlocked\": 2", "\"TimesBlocked\": 2, \"Process\": \"browser.exe\"")]  // a member the file never has
    public void AFileSomebodyEdited_IsNotBelieved(string original, string edited)
    {
        BlockedLookupHistoryStore store = new(FilePath);
        store.TrySave(BlockedLookupHistory.Empty.With(Block("bad.example", Now, timesBlocked: 2, firstBlockedAt: Now.AddMinutes(-1), quad9Text: "Malware")));
        string content = File.ReadAllText(FilePath);
        Assert.Contains(original, content, StringComparison.Ordinal);

        File.WriteAllText(FilePath, content.Replace(original, edited, StringComparison.Ordinal));

        Assert.Empty(store.Load(Now).Entries);
    }

    [Fact]
    public void AFileThatIsTooLarge_OrNotJson_IsAnEmptyHistory()
    {
        BlockedLookupHistoryStore store = new(FilePath);

        File.WriteAllText(FilePath, "not json");
        Assert.Empty(store.Load(Now).Entries);

        File.WriteAllText(FilePath, new string(' ', 300 * 1024));
        Assert.Empty(store.Load(Now).Entries);
    }

    [Fact]
    public void TheChoice_IsOffInANewInstallation()
    {
        Assert.False(DnsGuardian.Core.Preferences.AppPreferences.Default.NotifyWhenQuad9Blocks);
    }
}
