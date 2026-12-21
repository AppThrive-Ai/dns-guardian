using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.DnsConfiguration;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: the elevated helper restores DNS settings from the saved
/// snapshot, so what is read back must be exactly what was captured, and a file that was
/// edited, damaged, or is in any way unexpected must not be used at all.
/// </summary>
public sealed class DnsSettingsSnapshotTests
{
    private const string Quad9Template = "https://dns.quad9.net/dns-query";

    private static readonly DateTimeOffset CaptureTime = new(2026, 12, 6, 10, 30, 15, TimeSpan.Zero);

    private static AdapterDnsSnapshot CreateEntry(
        Guid? adapterId = null,
        string adapterDisplayName = "Wi-Fi",
        AdapterDnsSettings? settingsBeforeChange = null,
        DateTimeOffset? capturedAtUtc = null)
    {
        return new AdapterDnsSnapshot(
            adapterId ?? Guid.NewGuid(),
            adapterDisplayName,
            "Test Wi-Fi adapter",
            settingsBeforeChange ?? AdapterDnsSettings.Automatic,
            capturedAtUtc ?? CaptureTime,
            "0.1.0");
    }

    /// <summary>
    /// A valid snapshot as compact JSON text, for tests that then damage one thing in it.
    /// Every address and name in it appears exactly once, so an edit is unambiguous.
    /// </summary>
    private static string CreateValidSnapshotText()
    {
        AdapterDnsSettings settings = new(
            [IPAddress.Parse("9.9.9.9"), IPAddress.Parse("192.0.2.53")],
            [IPAddress.Parse("2620:fe::fe")],
            [new DnsOverHttpsServerSetting(IPAddress.Parse("192.0.2.53"), Quad9Template, UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false)]);
        DnsSettingsSnapshot snapshot = new([CreateEntry(settingsBeforeChange: settings)]);

        // Re-written without whitespace so the edits below do not depend on how the
        // serializer indents.
        string serializedText = Encoding.UTF8.GetString(DnsSettingsSnapshotSerializer.Serialize(snapshot));
        return JsonNode.Parse(serializedText)!.ToJsonString();
    }

    /// <summary>Replaces a fragment that must occur exactly once, so an edit can never silently do nothing.</summary>
    private static string ReplaceTheOnlyOccurrence(string text, string fragmentToReplace, string replacement)
    {
        int firstIndex = text.IndexOf(fragmentToReplace, StringComparison.Ordinal);
        Assert.True(firstIndex >= 0, $"The snapshot text does not contain {fragmentToReplace}. Text: {text}");
        Assert.True(
            text.IndexOf(fragmentToReplace, firstIndex + 1, StringComparison.Ordinal) < 0,
            $"The snapshot text contains {fragmentToReplace} more than once. Text: {text}");

        return text.Replace(fragmentToReplace, replacement, StringComparison.Ordinal);
    }

    private static DnsSettingsSnapshot? TryDeserializeText(string snapshotText)
    {
        return DnsSettingsSnapshotSerializer.TryDeserialize(Encoding.UTF8.GetBytes(snapshotText));
    }

    private static DnsSettingsSnapshot SerializeAndReadBack(DnsSettingsSnapshot snapshot)
    {
        DnsSettingsSnapshot? readSnapshot = DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(snapshot));
        Assert.NotNull(readSnapshot);
        return readSnapshot;
    }

    // ---- Round trip ------------------------------------------------------------------

    [Fact]
    public void WrittenSnapshot_IsReadBackWithEveryFieldUnchanged()
    {
        AdapterDnsSettings settingsUsingWindowsKnownServerList = new(
            [IPAddress.Parse("1.1.1.1")],
            [IPAddress.Parse("2606:4700:4700::1111"), IPAddress.Parse("2606:4700:4700::1001")],
            [
                new DnsOverHttpsServerSetting(IPAddress.Parse("1.1.1.1"), null, UsesWindowsKnownServerTemplate: true, AllowsFallbackToPlaintext: true),
                new DnsOverHttpsServerSetting(
                    IPAddress.Parse("2606:4700:4700::1111"),
                    "https://cloudflare-dns.com/dns-query",
                    UsesWindowsKnownServerTemplate: false,
                    AllowsFallbackToPlaintext: false),
            ]);
        AdapterDnsSnapshot wifiEntry = new(
            Guid.Parse("6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11"),
            "Wi-Fi",
            "Intel(R) Wi-Fi 6E AX211 160MHz",
            AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure),
            // Not a whole second, so that a loss of precision would be seen.
            CaptureTime.AddTicks(1234567),
            "0.1.42");
        AdapterDnsSnapshot ethernetEntry = new(
            Guid.Parse("0b0f8a53-7f0e-4d7b-8d0c-1a2b3c4d5e6f"),
            "Ethernet – désk \"dock\"",
            "Realtek USB GbE Family Controller",
            settingsUsingWindowsKnownServerList,
            CaptureTime.AddDays(-3),
            "0.1.7-beta");

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([wifiEntry, ethernetEntry]));

        Assert.Equal(2, readSnapshot.Adapters.Count);
        AssertSameEntry(wifiEntry, readSnapshot.Adapters[0]);
        AssertSameEntry(ethernetEntry, readSnapshot.Adapters[1]);
    }

    // ---- The connected network's own setting ----------------------------------------

    private static AdapterDnsSettings CreateSettingsWithQuad9ForTheConnectedNetworkOnly()
    {
        return AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure).ForConnectedNetworkOnly();
    }

    [Fact]
    public void NetworkPartOfAnEntry_IsReadBackWithEveryFieldUnchanged()
    {
        AdapterDnsSnapshot wifiEntry = CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly());
        AdapterDnsSnapshot ethernetEntry = CreateEntry(
            adapterDisplayName: "Ethernet",
            settingsBeforeChange: AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure));

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([wifiEntry, ethernetEntry]));

        AssertSameEntry(wifiEntry, readSnapshot.Adapters[0]);
        Assert.NotNull(readSnapshot.Adapters[0].SettingsBeforeChange.NetworkProfile);
        Assert.Empty(readSnapshot.Adapters[0].SettingsBeforeChange.Ipv4Servers);
        Assert.Equal(2, readSnapshot.Adapters[0].SettingsBeforeChange.NetworkProfile!.Ipv4Servers.Count);
        Assert.Null(readSnapshot.Adapters[1].SettingsBeforeChange.NetworkProfile);
    }

    [Fact]
    public void EmptyNetworkPart_IsReadBackAsAnEmptyNetworkPartNotAsNone()
    {
        AdapterDnsSettings automaticForBoth = AdapterDnsSettings.Automatic.ForConnectedNetworkOnly();

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([CreateEntry(settingsBeforeChange: automaticForBoth)]));

        AdapterDnsSettings readSettings = Assert.Single(readSnapshot.Adapters).SettingsBeforeChange;
        Assert.NotNull(readSettings.NetworkProfile);
        Assert.True(automaticForBoth.HasSameSettingsAs(readSettings));
    }

    // An earlier build reads only format 1, so a PC with no per-network change keeps a file it can read.
    [Fact]
    public void SnapshotWithoutAnyNetworkPart_IsWrittenAsFormat1()
    {
        DnsSettingsSnapshot snapshot = new([CreateEntry(settingsBeforeChange: AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure))]);

        JsonNode? written = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(snapshot));

        Assert.Equal(1, written!["FormatVersion"]!.GetValue<int>());
        Assert.Null(written["Adapters"]![0]!["NetworkProfile"]);
    }

    [Fact]
    public void SnapshotWithANetworkPart_IsWrittenAsFormat2()
    {
        DnsSettingsSnapshot snapshot = new([CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly())]);

        JsonNode? written = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(snapshot));

        Assert.Equal(2, written!["FormatVersion"]!.GetValue<int>());
    }

    [Fact]
    public void NetworkPartInAFormat1File_IsNotRead()
    {
        string format2Text = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(
            new DnsSettingsSnapshot([CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly())])))!.ToJsonString();

        string editedText = ReplaceTheOnlyOccurrence(format2Text, "\"FormatVersion\":2", "\"FormatVersion\":1");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void NetworkPartWithAnIpv6AddressInItsIpv4List_IsNotRead()
    {
        string format2Text = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(
            new DnsSettingsSnapshot([CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly())])))!.ToJsonString();

        string editedText = ReplaceTheOnlyOccurrence(format2Text, "\"Ipv4Servers\":[\"9.9.9.9\",\"149.112.112.112\"]", "\"Ipv4Servers\":[\"2620:fe::fe\"]");

        Assert.Null(TryDeserializeText(editedText));
    }

    private const string SavedOnHomeNetwork = "AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000AAAA0000";

    [Fact]
    public void DigestOfTheNetworkAPartWasSavedOn_IsReadBack()
    {
        AdapterDnsSnapshot entry = CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly()) with { NetworkNameDigest = SavedOnHomeNetwork };

        DnsSettingsSnapshot? readSnapshot = DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot([entry])));

        Assert.Equal(SavedOnHomeNetwork, Assert.Single(readSnapshot!.Adapters).NetworkNameDigest);
    }

    [Fact]
    public void ADigestThatIsNotOne_IsNotRead()
    {
        string text = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot(
            [CreateEntry(settingsBeforeChange: CreateSettingsWithQuad9ForTheConnectedNetworkOnly()) with { NetworkNameDigest = SavedOnHomeNetwork }])))!.ToJsonString();

        Assert.Null(TryDeserializeText(ReplaceTheOnlyOccurrence(text, SavedOnHomeNetwork, "Corner Cafe Guest")));
    }

    [Fact]
    public void ADigestWithoutANetworkPart_IsNotWrittenAndNotRead()
    {
        AdapterDnsSnapshot wiredEntry = CreateEntry() with { NetworkNameDigest = SavedOnHomeNetwork };

        string text = JsonNode.Parse(DnsSettingsSnapshotSerializer.Serialize(new DnsSettingsSnapshot([wiredEntry])))!.ToJsonString();

        Assert.DoesNotContain("NetworkNameDigest", text, StringComparison.Ordinal);
        string withDigestAdded = ReplaceTheOnlyOccurrence(text, "\"AdapterId\"", "\"NetworkNameDigest\":\"" + SavedOnHomeNetwork + "\",\"AdapterId\"");
        Assert.Null(TryDeserializeText(withDigestAdded));
    }

    [Fact]
    public void WrittenAutomaticSettings_AreReadBackAsAutomatic()
    {
        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([CreateEntry(settingsBeforeChange: AdapterDnsSettings.Automatic)]));

        Assert.True(AdapterDnsSettings.Automatic.HasSameSettingsAs(Assert.Single(readSnapshot.Adapters).SettingsBeforeChange));
    }

    [Fact]
    public void WrittenEmptySnapshot_IsReadBackEmpty()
    {
        Assert.Empty(SerializeAndReadBack(DnsSettingsSnapshot.Empty).Adapters);
    }

    [Fact]
    public void CaptureTimeGivenWithALocalOffset_IsReadBackAsTheSameMomentInUtc()
    {
        DateTimeOffset captureTimeWithLocalOffset = new(2026, 12, 6, 12, 30, 15, TimeSpan.FromHours(2));

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([CreateEntry(capturedAtUtc: captureTimeWithLocalOffset)]));

        DateTimeOffset readCaptureTime = Assert.Single(readSnapshot.Adapters).CapturedAtUtc;
        Assert.Equal(captureTimeWithLocalOffset.UtcTicks, readCaptureTime.UtcTicks);
        Assert.Equal(TimeSpan.Zero, readCaptureTime.Offset);
    }

    [Fact]
    public void WrittenSnapshot_IsUtf8JsonText()
    {
        string snapshotText = CreateValidSnapshotText();

        Assert.NotNull(JsonNode.Parse(snapshotText));
        Assert.Contains("\"9.9.9.9\"", snapshotText, StringComparison.Ordinal);
    }

    [Fact]
    public void AdapterNameLongerThanTheLimit_IsShortenedWhenWritten_SoTheSnapshotStaysReadable()
    {
        // A snapshot that could be written but not read back would leave nothing to restore.
        string veryLongName = new('n', 1000);

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(new DnsSettingsSnapshot([CreateEntry(adapterDisplayName: veryLongName)]));

        string readName = Assert.Single(readSnapshot.Adapters).AdapterDisplayName;
        Assert.Equal(256, readName.Length);
        Assert.StartsWith(readName, veryLongName, StringComparison.Ordinal);
    }

    [Fact]
    public void Serialize_WithoutASnapshot_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => DnsSettingsSnapshotSerializer.Serialize(null!));
    }

    // ---- Reading input that is not a snapshot ----------------------------------------

    [Fact]
    public void ValidSnapshotText_IsRead()
    {
        // The control for the tests below: the text they damage is accepted as it is.
        DnsSettingsSnapshot? readSnapshot = TryDeserializeText(CreateValidSnapshotText());

        Assert.NotNull(readSnapshot);
        AdapterDnsSettings readSettings = Assert.Single(readSnapshot.Adapters).SettingsBeforeChange;
        Assert.Equal([IPAddress.Parse("9.9.9.9"), IPAddress.Parse("192.0.2.53")], readSettings.Ipv4Servers);
    }

    [Fact]
    public void EmptyInput_IsNotRead()
    {
        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize([]));
    }

    [Fact]
    public void InputOfExactlyTheSizeLimit_IsRead()
    {
        // Spaces after the closing brace are valid JSON, so size is the only thing tested.
        string paddedText = CreateValidSnapshotText().PadRight(DnsSettingsSnapshotSerializer.MaximumSizeInBytes, ' ');

        Assert.NotNull(TryDeserializeText(paddedText));
    }

    [Fact]
    public void InputOneByteOverTheSizeLimit_IsNotRead()
    {
        string paddedText = CreateValidSnapshotText().PadRight(DnsSettingsSnapshotSerializer.MaximumSizeInBytes + 1, ' ');

        Assert.Null(TryDeserializeText(paddedText));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("1")]
    public void InputThatIsNotASnapshotObject_IsNotRead(string inputText)
    {
        Assert.Null(TryDeserializeText(inputText));
    }

    [Fact]
    public void SnapshotCutOffBeforeItsEnd_IsNotRead()
    {
        string validText = CreateValidSnapshotText();

        Assert.Null(TryDeserializeText(validText[..^1]));
        Assert.Null(TryDeserializeText(validText[..(validText.Length / 2)]));
    }

    [Fact]
    public void SnapshotFollowedByMoreText_IsNotRead()
    {
        Assert.Null(TryDeserializeText(CreateValidSnapshotText() + "{}"));
    }

    [Theory]
    [InlineData("\"FormatVersion\":0")]
    [InlineData("\"FormatVersion\":3")]
    [InlineData("\"FormatVersion\":-1")]
    [InlineData("\"FormatVersion\":\"1\"")]
    [InlineData("\"FormatVersion\":null")]
    public void WrongFormatVersion_IsNotRead(string formatVersionMember)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"FormatVersion\":1", formatVersionMember);

        Assert.Null(TryDeserializeText(editedText));
    }

    // SECURITY: a member DNS Guardian did not write means the file was edited or comes
    // from a different version. Either way it cannot be trusted completely.
    [Theory]
    // At the top level.
    [InlineData("\"FormatVersion\":1", "\"FormatVersion\":1,\"Comment\":\"edited\"")]
    // In an adapter entry.
    [InlineData("\"AdapterDisplayName\":", "\"InterfaceIndex\":7,\"AdapterDisplayName\":")]
    // In a DNS-over-HTTPS setting.
    [InlineData("\"AllowsFallbackToPlaintext\":false", "\"AllowsFallbackToPlaintext\":false,\"AutoUpgrade\":true")]
    public void UnknownExtraMemberAtAnyLevel_IsNotRead(string existingFragment, string fragmentWithExtraMember)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), existingFragment, fragmentWithExtraMember);

        Assert.Null(TryDeserializeText(editedText));
    }

    [Theory]
    [InlineData("\"FormatVersion\":1", "\"FormatVersion\":1,\"FormatVersion\":1")]
    [InlineData("\"Ipv6Servers\":[\"2620:fe::fe\"]", "\"Ipv6Servers\":[\"2620:fe::fe\"],\"Ipv6Servers\":[\"2620:fe::fe\"]")]
    [InlineData("\"AllowsFallbackToPlaintext\":false", "\"AllowsFallbackToPlaintext\":false,\"AllowsFallbackToPlaintext\":false")]
    public void MemberWrittenTwice_IsNotRead(string existingFragment, string fragmentWrittenTwice)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), existingFragment, fragmentWrittenTwice);

        Assert.Null(TryDeserializeText(editedText));
    }

    [Theory]
    // At the top level.
    [InlineData("\"FormatVersion\":1,")]
    // In an adapter entry.
    [InlineData("\"AdapterDisplayName\":\"Wi-Fi\",")]
    [InlineData("\"AdapterDescription\":\"Test Wi-Fi adapter\",")]
    [InlineData("\"Ipv6Servers\":[\"2620:fe::fe\"],")]
    [InlineData("\"CapturedAtUtc\":\"2026-12-06T10:30:15.0000000Z\",")]
    [InlineData(",\"CapturedByAppVersion\":\"0.1.0\"")]
    // In a DNS-over-HTTPS setting.
    [InlineData("\"ServerAddress\":\"192.0.2.53\",")]
    [InlineData("\"DnsOverHttpsTemplate\":\"https://dns.quad9.net/dns-query\",")]
    [InlineData("\"UsesWindowsKnownServerTemplate\":false,")]
    [InlineData(",\"AllowsFallbackToPlaintext\":false")]
    public void MissingMember_IsNotRead(string memberToRemove)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), memberToRemove, string.Empty);

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void MissingAdapterIdentifierOrAdapterList_IsNotRead()
    {
        string validText = CreateValidSnapshotText();
        JsonNode textWithoutAdapterId = JsonNode.Parse(validText)!;
        Assert.True(textWithoutAdapterId["Adapters"]![0]!.AsObject().Remove("AdapterId"));
        JsonNode textWithoutAdapters = JsonNode.Parse(validText)!;
        Assert.True(textWithoutAdapters.AsObject().Remove("Adapters"));

        Assert.Null(TryDeserializeText(textWithoutAdapterId.ToJsonString()));
        Assert.Null(TryDeserializeText(textWithoutAdapters.ToJsonString()));
    }

    [Theory]
    [InlineData("\"AdapterDisplayName\":\"Wi-Fi\"", "\"AdapterDisplayName\":null")]
    [InlineData("\"Ipv6Servers\":[\"2620:fe::fe\"]", "\"Ipv6Servers\":null")]
    [InlineData("\"Ipv6Servers\":[\"2620:fe::fe\"]", "\"Ipv6Servers\":[null]")]
    [InlineData("\"ServerAddress\":\"192.0.2.53\"", "\"ServerAddress\":null")]
    [InlineData("\"CapturedAtUtc\":\"2026-12-06T10:30:15.0000000Z\"", "\"CapturedAtUtc\":null")]
    public void NullWhereAValueIsNeeded_IsNotRead(string existingFragment, string fragmentWithNull)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), existingFragment, fragmentWithNull);

        Assert.Null(TryDeserializeText(editedText));
    }

    [Theory]
    [InlineData("2026-12-06")]
    [InlineData("06/12/2026 10:30:15")]
    [InlineData("yesterday")]
    [InlineData("")]
    public void CaptureTimeInAnyOtherForm_IsNotRead(string captureTimeText)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"2026-12-06T10:30:15.0000000Z\"", $"\"{captureTimeText}\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void TwoEntriesForTheSameAdapter_AreNotRead()
    {
        // Which of the two would be restored must never be a question.
        Guid adapterId = Guid.NewGuid();
        DnsSettingsSnapshot snapshotWithDuplicate = new(
        [
            CreateEntry(adapterId, settingsBeforeChange: AdapterDnsSettings.Automatic),
            CreateEntry(adapterId, settingsBeforeChange: AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure)),
        ]);

        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(snapshotWithDuplicate)));
    }

    [Fact]
    public void EntryWithAnEmptyAdapterIdentifier_IsNotRead()
    {
        DnsSettingsSnapshot snapshotWithEmptyId = new([CreateEntry(Guid.NewGuid()), CreateEntry(Guid.Empty)]);

        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(snapshotWithEmptyId)));
    }

    [Fact]
    public void TheMostAdaptersAllowed_AreRead()
    {
        DnsSettingsSnapshot fullSnapshot = new(
            Enumerable.Range(0, DnsSettingsSnapshot.MaximumAdapterCount).Select(_ => CreateEntry()).ToList());

        Assert.Equal(DnsSettingsSnapshot.MaximumAdapterCount, SerializeAndReadBack(fullSnapshot).Adapters.Count);
    }

    [Fact]
    public void OneAdapterMoreThanAllowed_IsNotRead()
    {
        DnsSettingsSnapshot oversizedSnapshot = new(
            Enumerable.Range(0, DnsSettingsSnapshot.MaximumAdapterCount + 1).Select(_ => CreateEntry()).ToList());

        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(oversizedSnapshot)));
    }

    [Fact]
    public void AnotherAddressInTheExactWrittenForm_IsRead()
    {
        // The control for the next test: replacing the address is fine in itself.
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"9.9.9.9\"", "\"149.112.112.112\"");

        DnsSettingsSnapshot? readSnapshot = TryDeserializeText(editedText);

        Assert.NotNull(readSnapshot);
        Assert.Equal(IPAddress.Parse("149.112.112.112"), readSnapshot.Adapters[0].SettingsBeforeChange.Ipv4Servers[0]);
    }

    // SECURITY: only an address in the exact form DNS Guardian writes becomes a server
    // address. Text that merely parses as one, or starts with one, does not.
    [Theory]
    [InlineData("9.9.9.9 ")]
    [InlineData(" 9.9.9.9")]
    [InlineData("9.9.9.9 extra")]
    [InlineData("9.9.9.9\\n")]
    [InlineData("9.9")]
    [InlineData("9.9.9")]
    [InlineData("009.009.009.009")]
    [InlineData("09.9.9.9")]
    [InlineData("0x9.9.9.9")]
    [InlineData("151587081")]
    [InlineData("9.9.9.9:53")]
    [InlineData("9.9.9.9/32")]
    [InlineData("dns.quad9.net")]
    [InlineData("")]
    public void Ipv4AddressNotInTheExactWrittenForm_IsNotRead(string addressTextAsWrittenInJson)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"9.9.9.9\"", $"\"{addressTextAsWrittenInJson}\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Theory]
    [InlineData("2620:00fe::fe")]
    [InlineData("2620:fe:0:0:0:0:0:fe")]
    [InlineData("[2620:fe::fe]")]
    [InlineData("2620:fe::fe ")]
    public void Ipv6AddressNotInTheExactWrittenForm_IsNotRead(string addressTextAsWrittenInJson)
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"2620:fe::fe\"", $"\"{addressTextAsWrittenInJson}\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void LinkLocalIpv6AddressWithItsInterfaceNumber_IsReadBackWithTheInterfaceNumber()
    {
        // A link-local server (for example a router at fe80::1) is only reachable through
        // one interface, which the number after "%" names. Without it the address could
        // not be put back. The number is part of the form DNS Guardian writes.
        IPAddress linkLocalServer = IPAddress.Parse("fe80::1%4");
        DnsSettingsSnapshot snapshot = new([CreateEntry(settingsBeforeChange: new AdapterDnsSettings([], [linkLocalServer], []))]);

        DnsSettingsSnapshot readSnapshot = SerializeAndReadBack(snapshot);

        IPAddress readServer = Assert.Single(Assert.Single(readSnapshot.Adapters).SettingsBeforeChange.Ipv6Servers);
        Assert.Equal(linkLocalServer, readServer);
        Assert.Equal(4, readServer.ScopeId);
    }

    [Fact]
    public void ServerAddressOfADnsOverHttpsSettingNotInTheExactWrittenForm_IsNotRead()
    {
        string validText = CreateValidSnapshotText();
        JsonNode editedSnapshot = JsonNode.Parse(validText)!;
        editedSnapshot["Adapters"]![0]!["DnsOverHttpsServerSettings"]![0]!["ServerAddress"] = "192.0.2.053";

        Assert.Null(TryDeserializeText(editedSnapshot.ToJsonString()));
    }

    [Fact]
    public void AnIpv6AddressInTheIpv4List_IsNotRead()
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"9.9.9.9\"", "\"2620:fe::9\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void AnIpv4AddressInTheIpv6List_IsNotRead()
    {
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), "\"2620:fe::fe\"", "\"149.112.112.112\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Theory]
    [InlineData("http://dns.quad9.net/dns-query")]
    [InlineData("https://dns.quad9.net/dns query")]
    [InlineData("dns.quad9.net")]
    [InlineData("")]
    public void SettingWhoseTemplateIsNotAnHttpsAddress_IsNotRead(string template)
    {
        // SECURITY: restoring an http address would make the helper write settings that
        // send every lookup unencrypted.
        string editedText = ReplaceTheOnlyOccurrence(CreateValidSnapshotText(), $"\"{Quad9Template}\"", $"\"{template}\"");

        Assert.Null(TryDeserializeText(editedText));
    }

    [Fact]
    public void SettingForAServerThatIsNotListed_IsNotRead()
    {
        string validText = CreateValidSnapshotText();
        JsonNode editedSnapshot = JsonNode.Parse(validText)!;
        editedSnapshot["Adapters"]![0]!["DnsOverHttpsServerSettings"]![0]!["ServerAddress"] = "203.0.113.53";

        Assert.Null(TryDeserializeText(editedSnapshot.ToJsonString()));
    }

    [Fact]
    public void OneUnusableEntry_MakesTheWholeSnapshotUnusable()
    {
        // A file that cannot be trusted completely is not used at all, not even its good entries.
        AdapterDnsSettings settingsWithHttpTemplate = new(
            [IPAddress.Parse("9.9.9.9")],
            [],
            [new DnsOverHttpsServerSetting(IPAddress.Parse("9.9.9.9"), "http://dns.quad9.net/dns-query", UsesWindowsKnownServerTemplate: false, AllowsFallbackToPlaintext: false)]);
        DnsSettingsSnapshot snapshot = new(
        [
            CreateEntry(settingsBeforeChange: AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure)),
            CreateEntry(settingsBeforeChange: settingsWithHttpTemplate),
        ]);

        Assert.Null(DnsSettingsSnapshotSerializer.TryDeserialize(DnsSettingsSnapshotSerializer.Serialize(snapshot)));
    }

    // ---- WithReplaced ----------------------------------------------------------------

    [Fact]
    public void WithReplaced_ReplacesTheEntryOfTheSameAdapter_AndKeepsTheOthers()
    {
        Guid wifiAdapterId = Guid.NewGuid();
        Guid ethernetAdapterId = Guid.NewGuid();
        AdapterDnsSnapshot olderWifiEntry = CreateEntry(wifiAdapterId, "Wi-Fi", AdapterDnsSettings.Automatic, CaptureTime);
        AdapterDnsSnapshot ethernetEntry = CreateEntry(ethernetAdapterId, "Ethernet", AdapterDnsSettings.Automatic, CaptureTime.AddMinutes(1));
        AdapterDnsSnapshot newerWifiEntry = CreateEntry(
            wifiAdapterId,
            "Wi-Fi",
            AdapterDnsSettings.ForProfile(DnsProfile.Quad9Secure),
            CaptureTime.AddMinutes(2));
        DnsSettingsSnapshot snapshot = new([olderWifiEntry, ethernetEntry]);

        DnsSettingsSnapshot updatedSnapshot = snapshot.WithReplaced([newerWifiEntry]);

        Assert.Equal(2, updatedSnapshot.Adapters.Count);
        Assert.Contains(newerWifiEntry, updatedSnapshot.Adapters);
        Assert.Contains(ethernetEntry, updatedSnapshot.Adapters);
        Assert.DoesNotContain(olderWifiEntry, updatedSnapshot.Adapters);
    }

    [Fact]
    public void WithReplaced_AtTheLimit_KeepsTheGivenEntryEvenWhenItsTimestampIsTheOldest()
    {
        // The given entry is the rollback state of the change about to be made. A clock that
        // was set back must not make it the one that is dropped.
        List<AdapterDnsSnapshot> existingEntries = Enumerable.Range(0, DnsSettingsSnapshot.MaximumAdapterCount)
            .Select(entryNumber => CreateEntry(Guid.NewGuid(), capturedAtUtc: CaptureTime.AddMinutes(entryNumber)))
            .ToList();
        AdapterDnsSnapshot entryWithOldestTimestamp = CreateEntry(Guid.NewGuid(), capturedAtUtc: CaptureTime.AddDays(-1));

        DnsSettingsSnapshot updatedSnapshot = new DnsSettingsSnapshot(existingEntries).WithReplaced([entryWithOldestTimestamp]);

        Assert.Equal(DnsSettingsSnapshot.MaximumAdapterCount, updatedSnapshot.Adapters.Count);
        Assert.Contains(updatedSnapshot.Adapters, entry => entry.AdapterId == entryWithOldestTimestamp.AdapterId);
        Assert.DoesNotContain(updatedSnapshot.Adapters, entry => entry.AdapterId == existingEntries[0].AdapterId);
    }

    [Fact]
    public void WithReplaced_LeavesTheOriginalSnapshotUnchanged()
    {
        AdapterDnsSnapshot existingEntry = CreateEntry();
        DnsSettingsSnapshot snapshot = new([existingEntry]);

        snapshot.WithReplaced([CreateEntry(existingEntry.AdapterId, capturedAtUtc: CaptureTime.AddMinutes(1))]);

        Assert.Same(existingEntry, Assert.Single(snapshot.Adapters));
    }

    [Fact]
    public void WithReplaced_AddsAnEntryForAnAdapterNotYetPresent()
    {
        AdapterDnsSnapshot newEntry = CreateEntry();

        DnsSettingsSnapshot updatedSnapshot = DnsSettingsSnapshot.Empty.WithReplaced([newEntry]);

        Assert.Same(newEntry, Assert.Single(updatedSnapshot.Adapters));
    }

    [Fact]
    public void WithReplaced_BeyondTheLimit_DropsTheOldestEntries()
    {
        List<AdapterDnsSnapshot> existingEntries = Enumerable.Range(0, DnsSettingsSnapshot.MaximumAdapterCount)
            .Select(minutesAfterFirstCapture => CreateEntry(capturedAtUtc: CaptureTime.AddMinutes(minutesAfterFirstCapture)))
            .ToList();
        AdapterDnsSnapshot oldestEntry = existingEntries[0];
        AdapterDnsSnapshot secondOldestEntry = existingEntries[1];
        List<AdapterDnsSnapshot> newerEntries =
        [
            CreateEntry(capturedAtUtc: CaptureTime.AddHours(1)),
            CreateEntry(capturedAtUtc: CaptureTime.AddHours(1)),
        ];

        DnsSettingsSnapshot updatedSnapshot = new DnsSettingsSnapshot(existingEntries).WithReplaced(newerEntries);

        Assert.Equal(DnsSettingsSnapshot.MaximumAdapterCount, updatedSnapshot.Adapters.Count);
        Assert.DoesNotContain(oldestEntry, updatedSnapshot.Adapters);
        Assert.DoesNotContain(secondOldestEntry, updatedSnapshot.Adapters);
        Assert.All(newerEntries, newerEntry => Assert.Contains(newerEntry, updatedSnapshot.Adapters));
        Assert.All(existingEntries.Skip(2), keptEntry => Assert.Contains(keptEntry, updatedSnapshot.Adapters));
    }

    [Fact]
    public void WithReplaced_ResultCanBeWrittenAndReadBack()
    {
        List<AdapterDnsSnapshot> existingEntries = Enumerable.Range(0, DnsSettingsSnapshot.MaximumAdapterCount)
            .Select(minutesAfterFirstCapture => CreateEntry(capturedAtUtc: CaptureTime.AddMinutes(minutesAfterFirstCapture)))
            .ToList();

        DnsSettingsSnapshot updatedSnapshot = new DnsSettingsSnapshot(existingEntries).WithReplaced([CreateEntry(capturedAtUtc: CaptureTime.AddHours(1))]);

        Assert.Equal(DnsSettingsSnapshot.MaximumAdapterCount, SerializeAndReadBack(updatedSnapshot).Adapters.Count);
    }

    [Fact]
    public void WithReplaced_WithoutEntries_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => DnsSettingsSnapshot.Empty.WithReplaced(null!));
    }

    // ---- Without ---------------------------------------------------------------------

    [Fact]
    public void Without_RemovesTheEntriesOfTheGivenAdapters_AndKeepsTheOthers()
    {
        AdapterDnsSnapshot wifiEntry = CreateEntry(adapterDisplayName: "Wi-Fi");
        AdapterDnsSnapshot ethernetEntry = CreateEntry(adapterDisplayName: "Ethernet");
        AdapterDnsSnapshot dockEntry = CreateEntry(adapterDisplayName: "Dock");
        DnsSettingsSnapshot snapshot = new([wifiEntry, ethernetEntry, dockEntry]);

        DnsSettingsSnapshot updatedSnapshot = snapshot.Without([wifiEntry.AdapterId, dockEntry.AdapterId]);

        Assert.Same(ethernetEntry, Assert.Single(updatedSnapshot.Adapters));
        Assert.Equal(3, snapshot.Adapters.Count);
    }

    [Fact]
    public void Without_AnAdapterThatHasNoEntry_ChangesNothing()
    {
        AdapterDnsSnapshot wifiEntry = CreateEntry();
        DnsSettingsSnapshot snapshot = new([wifiEntry]);

        DnsSettingsSnapshot updatedSnapshot = snapshot.Without([Guid.NewGuid()]);

        Assert.Same(wifiEntry, Assert.Single(updatedSnapshot.Adapters));
    }

    [Fact]
    public void Without_NoAdapters_ChangesNothing()
    {
        AdapterDnsSnapshot wifiEntry = CreateEntry();

        DnsSettingsSnapshot updatedSnapshot = new DnsSettingsSnapshot([wifiEntry]).Without([]);

        Assert.Same(wifiEntry, Assert.Single(updatedSnapshot.Adapters));
    }

    [Fact]
    public void Without_WithoutAdapterIdentifiers_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => DnsSettingsSnapshot.Empty.Without(null!));
    }

    private static void AssertSameEntry(AdapterDnsSnapshot expectedEntry, AdapterDnsSnapshot actualEntry)
    {
        Assert.Equal(expectedEntry.AdapterId, actualEntry.AdapterId);
        Assert.Equal(expectedEntry.AdapterDisplayName, actualEntry.AdapterDisplayName);
        Assert.Equal(expectedEntry.AdapterDescription, actualEntry.AdapterDescription);
        Assert.Equal(expectedEntry.CapturedByAppVersion, actualEntry.CapturedByAppVersion);

        // Compared to the tick, and as a UTC value.
        Assert.Equal(expectedEntry.CapturedAtUtc.UtcTicks, actualEntry.CapturedAtUtc.UtcTicks);
        Assert.Equal(TimeSpan.Zero, actualEntry.CapturedAtUtc.Offset);

        // Each list is compared member by member, in order, so nothing is hidden by a
        // comparison that is more forgiving than exact equality.
        Assert.Equal(expectedEntry.SettingsBeforeChange.Ipv4Servers, actualEntry.SettingsBeforeChange.Ipv4Servers);
        Assert.Equal(expectedEntry.SettingsBeforeChange.Ipv6Servers, actualEntry.SettingsBeforeChange.Ipv6Servers);
        Assert.Equal(expectedEntry.SettingsBeforeChange.DnsOverHttpsServerSettings, actualEntry.SettingsBeforeChange.DnsOverHttpsServerSettings);
    }
}
