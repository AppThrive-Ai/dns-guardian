using System.Globalization;
using System.Net;
using System.Text;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The rules these tests protect: the saved file is untrusted when read back, because any
/// program running as the user can edit it; a damaged file never stops the app; an edited
/// entry goes through the same checks as a typed one, so it can never take Quad9's name or
/// addresses, describe unencrypted DNS as secure, or become built-in.
/// </summary>
public sealed class UserDnsProfileStoreTests : IDisposable
{
    private const string ValidDnsOverHttpsTemplate = "https://dns.home-provider.example/dns-query";

    private readonly string temporaryDirectoryPath;
    private readonly string profileFilePath;
    private readonly UserDnsProfileStore store;

    public UserDnsProfileStoreTests()
    {
        temporaryDirectoryPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectoryPath);
        profileFilePath = Path.Combine(temporaryDirectoryPath, "user-dns-profiles.json");
        store = new UserDnsProfileStore(profileFilePath);
    }

    public void Dispose()
    {
        Directory.Delete(temporaryDirectoryPath, recursive: true);
    }

    // ---- Nothing saved yet ---------------------------------------------------------

    [Fact]
    public void Load_WithNoFile_IsEmpty_AndReportsNoProblem()
    {
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Empty(loadResult.Profiles);
        Assert.Null(loadResult.Problem);
    }

    [Fact]
    public void Load_WithNoFile_DoesNotCreateOne()
    {
        store.Load();

        Assert.Empty(Directory.GetFileSystemEntries(temporaryDirectoryPath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Store_WithoutAFilePath_IsRefused(string? filePath)
    {
        Assert.ThrowsAny<ArgumentException>(() => new UserDnsProfileStore(filePath!));
    }

    // ---- Save, then load -----------------------------------------------------------

    [Fact]
    public void SaveThenLoad_RoundTripsEveryField()
    {
        DnsProfile dualStackProfile = CreateUserProfile(
            "user-dual-stack",
            "Dual stack provider",
            ipv4ResolverTexts: ["94.140.14.14", "94.140.15.15"],
            ipv6ResolverTexts: ["2a10:50c0::ad1:ff", "2a10:50c0::ad2:ff"],
            dnsOverHttpsTemplate: "https://dns.dual-stack.example/dns-query");
        DnsProfile ipv4OnlyProfile = CreateUserProfile(
            "user-ipv4-only",
            "Home server (IPv4 only)",
            ipv4ResolverTexts: ["192.168.1.53"],
            ipv6ResolverTexts: [],
            dnsOverHttpsTemplate: "https://home-server.example:8443/dns-query?mode=strict");
        DnsProfile ipv6OnlyProfile = CreateUserProfile(
            "user-ipv6-only",
            "Fournisseur été — 名前 \"quoted\" <b>&</b>",
            ipv4ResolverTexts: [],
            ipv6ResolverTexts: ["2a0d:2a00:1::2"],
            dnsOverHttpsTemplate: "https://dns.ipv6-only.example/dns-query");
        DnsProfile[] savedProfiles = [dualStackProfile, ipv4OnlyProfile, ipv6OnlyProfile];

        store.Save(savedProfiles);
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        Assert.Equal(savedProfiles.Length, loadResult.Profiles.Count);
        for (int profileIndex = 0; profileIndex < savedProfiles.Length; profileIndex++)
        {
            AssertSameProfile(savedProfiles[profileIndex], loadResult.Profiles[profileIndex]);
        }
    }

    [Fact]
    public void SaveThenLoad_ThroughAnotherStoreOnTheSameFile_GivesTheSameProviders()
    {
        DnsProfile savedProfile = CreateUserProfile("user-home-dns", "Home DNS", ["94.140.14.14"], []);

        store.Save([savedProfile]);
        UserDnsProfileLoadResult loadResult = new UserDnsProfileStore(profileFilePath).Load();

        Assert.Null(loadResult.Problem);
        AssertSameProfile(savedProfile, Assert.Single(loadResult.Profiles));
    }

    [Fact]
    public void SavingAnEmptyList_ThenLoading_IsEmpty_AndReportsNoProblem()
    {
        store.Save([]);
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.True(File.Exists(profileFilePath));
        Assert.Empty(loadResult.Profiles);
        Assert.Null(loadResult.Problem);
    }

    [Fact]
    public void Save_ReplacesTheWholeSavedList()
    {
        DnsProfile firstProfile = CreateUserProfile("user-first", "First provider", ["94.140.14.14"], []);
        DnsProfile secondProfile = CreateUserProfile("user-second", "Second provider", ["76.76.2.0"], []);

        store.Save([firstProfile, secondProfile]);
        store.Save([secondProfile]);
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        AssertSameProfile(secondProfile, Assert.Single(loadResult.Profiles));
    }

    [Fact]
    public void Save_OfTheMaximumNumberOfProviders_RoundTrips()
    {
        List<DnsProfile> savedProfiles = CreateDistinctUserProfiles(UserDnsProfileStore.MaximumProfileCount);

        store.Save(savedProfiles);
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        Assert.Equal(
            savedProfiles.Select(profile => profile.ProfileId),
            loadResult.Profiles.Select(profile => profile.ProfileId));
    }

    [Fact]
    public void Save_OfTheMaximumNumberOfProviders_StaysFarBelowTheLargestFileRead()
    {
        store.Save(CreateDistinctUserProfiles(UserDnsProfileStore.MaximumProfileCount));

        Assert.InRange(new FileInfo(profileFilePath).Length, 1, UserDnsProfileStore.MaximumFileSizeInBytes / 2);
    }

    [Fact]
    public void Save_RejectsABuiltInProfile_AndWritesNothing()
    {
        DnsProfile userProfile = CreateUserProfile("user-home-dns", "Home DNS", ["94.140.14.14"], []);

        Assert.Throws<ArgumentException>(() => store.Save([userProfile, DnsProfile.Quad9Secure]));

        Assert.Empty(Directory.GetFileSystemEntries(temporaryDirectoryPath));
    }

    [Fact]
    public void Save_RejectsMoreThanTheMaximumNumberOfProviders_AndWritesNothing()
    {
        List<DnsProfile> tooManyProfiles = CreateDistinctUserProfiles(UserDnsProfileStore.MaximumProfileCount + 1);

        Assert.Throws<ArgumentException>(() => store.Save(tooManyProfiles));

        Assert.Empty(Directory.GetFileSystemEntries(temporaryDirectoryPath));
    }

    [Fact]
    public void Save_WithoutAList_IsRefused()
    {
        Assert.Throws<ArgumentNullException>(() => store.Save(null!));
    }

    [Fact]
    public void Save_LeavesNoTemporaryFileBehind()
    {
        DnsProfile savedProfile = CreateUserProfile("user-home-dns", "Home DNS", ["94.140.14.14"], []);

        store.Save([savedProfile]);
        store.Save([]);
        store.Save([savedProfile]);

        Assert.False(File.Exists(profileFilePath + ".new"));
        Assert.Equal(new[] { profileFilePath }, Directory.GetFileSystemEntries(temporaryDirectoryPath));
    }

    [Fact]
    public void Save_ReplacesAFileThatCouldNotBeRead()
    {
        WriteProfileFile("this is not JSON");
        DnsProfile savedProfile = CreateUserProfile("user-home-dns", "Home DNS", ["94.140.14.14"], []);

        store.Save([savedProfile]);
        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        AssertSameProfile(savedProfile, Assert.Single(loadResult.Profiles));
    }

    // ---- A file that cannot be used at all -----------------------------------------

    [Theory]
    [InlineData("this is not JSON")]
    [InlineData("{")]
    [InlineData("{\"FormatVersion\":1,\"Profiles\":[")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    [InlineData("1")]
    [InlineData("{\"FormatVersion\":1,\"Profiles\":[]} trailing")]
    [InlineData("{\"FormatVersion\":1,\"Profiles\":[],}")]
    [InlineData("{\"FormatVersion\":1,/* comment */\"Profiles\":[]}")]
    public void Load_OfAFileThatIsNotTheExpectedJson_IsEmpty_AndReportsAProblem(string fileText)
    {
        WriteProfileFile(fileText);

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\r\n")]
    public void Load_OfAnEmptyFile_IsEmpty_AndReportsAProblem(string fileText)
    {
        WriteProfileFile(fileText);

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_OfJsonNull_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile("null");

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_OfBytesThatAreNotText_IsEmpty_AndReportsAProblem()
    {
        File.WriteAllBytes(profileFilePath, [0xFF, 0xFE, 0x00, 0x80, 0xC3, 0x28]);

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("0")]
    [InlineData("2")]
    [InlineData("-1")]
    [InlineData("\"1\"")]
    [InlineData("1.5")]
    [InlineData("null")]
    [InlineData("true")]
    public void Load_OfAnotherFormatVersion_IsEmpty_AndReportsAProblem(string formatVersionJson)
    {
        WriteProfileFile($$"""{"FormatVersion":{{formatVersionJson}},"Profiles":[{{CreateEntryJson()}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_WithAnUnknownMemberInTheFile_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJson()}}],"Extra":true}""");

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("\"IsBuiltIn\":true")]
    [InlineData("\"EncryptionBehavior\":1")]
    [InlineData("\"EncryptionBehavior\":\"EncryptionPreferred\"")]
    [InlineData("\"Description\":\"The provider DNS Guardian recommends.\"")]
    [InlineData("\"DocumentationUrl\":\"https://phishing.example/\"")]
    [InlineData("\"displayName\":\"Home DNS\"")]
    public void Load_WithAnUnknownMemberInAnEntry_IsEmpty_AndReportsAProblem(string extraMemberJson)
    {
        string entryJson = CreateEntryJson().TrimEnd('}') + "," + extraMemberJson + "}";
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{entryJson}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_WithMemberNamesInTheWrongCase_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile("""{"formatVersion":1,"profiles":[]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("{\"FormatVersion\":1,\"FormatVersion\":1,\"Profiles\":[]}")]
    [InlineData("{\"FormatVersion\":1,\"Profiles\":[],\"Profiles\":[]}")]
    public void Load_WithADuplicateMemberInTheFile_IsEmpty_AndReportsAProblem(string fileText)
    {
        WriteProfileFile(fileText);

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_WithADuplicateMemberInAnEntry_IsEmpty_AndReportsAProblem()
    {
        // Were the second name to win, a reader that checked only the first would be shown
        // one name and given another.
        string entryJson = CreateEntryJson().TrimEnd('}') + ",\"DisplayName\":\"Quad9\"}";
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{entryJson}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("{\"Profiles\":[]}")]
    [InlineData("{\"FormatVersion\":1}")]
    [InlineData("{}")]
    public void Load_WithAMissingMemberInTheFile_IsEmpty_AndReportsAProblem(string fileText)
    {
        WriteProfileFile(fileText);

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("ProfileId")]
    [InlineData("DisplayName")]
    [InlineData("Ipv4Resolvers")]
    [InlineData("Ipv6Resolvers")]
    [InlineData("DnsOverHttpsTemplate")]
    public void Load_WithAMissingMemberInAnEntry_IsEmpty_AndReportsAProblem(string missingMemberName)
    {
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJsonWithout(missingMemberName)}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_WithANullProfileList_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile("""{"FormatVersion":1,"Profiles":null}""");

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("ProfileId")]
    [InlineData("DisplayName")]
    [InlineData("Ipv4Resolvers")]
    [InlineData("Ipv6Resolvers")]
    [InlineData("DnsOverHttpsTemplate")]
    public void Load_WithANullMemberInAnEntry_IsEmpty_AndReportsAProblem(string nullMemberName)
    {
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJsonWithNull(nullMemberName)}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    [Theory]
    [InlineData("ProfileId", "7")]
    [InlineData("DisplayName", "[\"Home DNS\"]")]
    [InlineData("Ipv4Resolvers", "\"94.140.14.14\"")]
    [InlineData("Ipv4Resolvers", "[94]")]
    [InlineData("DnsOverHttpsTemplate", "{}")]
    public void Load_WithAMemberOfTheWrongKindInAnEntry_IsEmpty_AndReportsAProblem(string memberName, string wrongValueJson)
    {
        string entryJson = CreateEntryJsonWithout(memberName).TrimEnd('}') + ",\"" + memberName + "\":" + wrongValueJson + "}";
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{entryJson}}]}""");

        AssertWholeFileRefused(store.Load());
    }

    // Reported, not fixed here: the strict JSON settings refuse a null member but not a null
    // entry in the list, and Load then fails with a NullReferenceException.
    [Fact]
    public void Load_WithANullEntryInTheProfileList_DoesNotThrow_AndReportsAProblem()
    {
        WriteProfileFile("""{"FormatVersion":1,"Profiles":[null]}""");

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Empty(loadResult.Profiles);
        Assert.False(string.IsNullOrWhiteSpace(loadResult.Problem));
    }

    [Fact]
    public void Load_OfAFileLargerThanTheLimit_IsEmpty_AndReportsAProblem()
    {
        // Valid JSON padded with spaces, so only the size can be the reason it is refused.
        string validFileText = $$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJson()}}]}""";
        WriteProfileFile(validFileText.PadRight(UserDnsProfileStore.MaximumFileSizeInBytes + 1));

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_OfAFileOfExactlyTheLimit_IsRead()
    {
        string validFileText = $$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJson()}}]}""";
        WriteProfileFile(validFileText.PadRight(UserDnsProfileStore.MaximumFileSizeInBytes));

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        Assert.Single(loadResult.Profiles);
    }

    [Fact]
    public void Load_OfVeryDeeplyNestedJson_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile(new string('[', 10_000));

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_WhileAnotherProgramHoldsTheFile_IsEmpty_AndReportsAProblem()
    {
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{CreateEntryJson()}}]}""");

        using FileStream exclusiveHold = new(profileFilePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        AssertWholeFileRefused(store.Load());
    }

    [Fact]
    public void Load_OfADamagedFile_LeavesTheFileAsItWas_AndSetsACopyAside()
    {
        const string DamagedFileText = "this is not JSON";
        WriteProfileFile(DamagedFileText);

        store.Load();

        // The next save replaces the file, so the copy is what lets the user recover it.
        string copyFilePath = profileFilePath + ".unreadable";
        Assert.Equal(DamagedFileText, File.ReadAllText(profileFilePath));
        Assert.Equal(DamagedFileText, File.ReadAllText(copyFilePath));
        Assert.Equal(
            new[] { profileFilePath, copyFilePath },
            Directory.GetFileSystemEntries(temporaryDirectoryPath).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void Load_OfAFileSavedWithAByteOrderMark_GivesTheProviders()
    {
        DnsProfile profile = DnsProfileValidator.Validate(
            "user-home-dns",
            "Home DNS",
            ["192.168.1.53"],
            [],
            "https://dns.home.example/dns-query",
            DnsProfile.BuiltIn).Profile!;
        store.Save([profile]);
        byte[] savedBytes = File.ReadAllBytes(profileFilePath);
        File.WriteAllBytes(profileFilePath, [0xEF, 0xBB, 0xBF, .. savedBytes]);

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        Assert.Equal("Home DNS", Assert.Single(loadResult.Profiles).DisplayName);
    }

    // ---- Entries are checked exactly as typed details are ---------------------------

    [Fact]
    public void Load_OfAHandWrittenValidFile_GivesTheProvider()
    {
        WriteProfileFile("""
            {
              "FormatVersion": 1,
              "Profiles": [
                {
                  "ProfileId": "user-home-dns",
                  "DisplayName": "  Home DNS  ",
                  "Ipv4Resolvers": [ "94.140.14.14", "", null ],
                  "Ipv6Resolvers": [ "2A10:50C0:0:0:0:0:AD1:FF" ],
                  "DnsOverHttpsTemplate": " https://dns.home-provider.example/dns-query "
                }
              ]
            }
            """);

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Null(loadResult.Problem);
        DnsProfile loadedProfile = Assert.Single(loadResult.Profiles);
        Assert.Equal("user-home-dns", loadedProfile.ProfileId);
        Assert.Equal("Home DNS", loadedProfile.DisplayName);
        Assert.Equal(new[] { IPAddress.Parse("94.140.14.14") }, loadedProfile.Ipv4Resolvers);
        Assert.Equal(new[] { IPAddress.Parse("2a10:50c0::ad1:ff") }, loadedProfile.Ipv6Resolvers);
        Assert.Equal("https://dns.home-provider.example/dns-query", loadedProfile.DnsOverHttpsTemplate);
    }

    [Theory]
    [InlineData("http://dns.evil.example/dns-query")]
    [InlineData("dns.evil.example/dns-query")]
    [InlineData("ftp://dns.evil.example/dns-query")]
    [InlineData("https://someone:secret@dns.evil.example/dns-query")]
    [InlineData("https://dns.evil.example/dns-query#part")]
    [InlineData("")]
    public void Load_WithOneValidEntryAndOneWithABadDnsOverHttpsAddress_GivesTheValidOne_AndReportsAProblem(string badDnsOverHttpsTemplate)
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-evil", displayName: "Evil provider", ipv4ResolverText: "76.76.2.0", dnsOverHttpsTemplate: badDnsOverHttpsTemplate));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("255.255.255.255")]
    [InlineData("224.0.0.1")]
    [InlineData("9")]
    [InlineData("not an address")]
    [InlineData("2a10:50c0::ad1:ff")]
    public void Load_WithOneValidEntryAndOneWithABadAddress_GivesTheValidOne_AndReportsAProblem(string badIpv4ResolverText)
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-evil", displayName: "Evil provider", ipv4ResolverText: badIpv4ResolverText));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("user-../evil")]
    [InlineData("user-..")]
    [InlineData("user-Evil")]
    [InlineData("quad9-secure")]
    [InlineData("evil")]
    [InlineData("user-")]
    [InlineData("")]
    public void Load_WithOneValidEntryAndOneWithABadIdentifier_GivesTheValidOne_AndReportsAProblem(string badProfileId)
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: badProfileId, displayName: "Evil provider", ipv4ResolverText: "76.76.2.0"));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithAnInvalidEntryBeforeAValidOne_StillGivesTheValidOne()
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(profileId: "user-evil", displayName: "Evil provider", ipv4ResolverText: "127.0.0.1"),
            CreateEntryJson());

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithAnEntryThatHasNoAddresses_LeavesItOut_AndReportsAProblem()
    {
        const string EntryWithoutAddressesJson = """{"ProfileId":"user-evil","DisplayName":"Evil provider","Ipv4Resolvers":[],"Ipv6Resolvers":[],"DnsOverHttpsTemplate":"https://dns.evil.example/dns-query"}""";
        WriteProfileFileWithEntries(CreateEntryJson(), EntryWithoutAddressesJson);

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Theory]
    [InlineData("Quad9")]
    [InlineData("quad9")]
    [InlineData(" QUAD9 ")]
    [InlineData("Cloudflare")]
    [InlineData("Google Public DNS")]
    public void Load_WithAnEntryClaimingAWellKnownProvidersName_LeavesItOut_AndReportsAProblem(string claimedDisplayName)
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-evil", displayName: claimedDisplayName, ipv4ResolverText: "76.76.2.0"));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Theory]
    [InlineData("9.9.9.9")]
    [InlineData("149.112.112.112")]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    public void Load_WithAnEntryClaimingAWellKnownProvidersIpv4Address_LeavesItOut_AndReportsAProblem(string claimedIpv4ResolverText)
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-evil", displayName: "Evil provider", ipv4ResolverText: claimedIpv4ResolverText));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Theory]
    [InlineData("2620:fe::fe")]
    [InlineData("2620:fe::9")]
    [InlineData("2620:00FE:0:0:0:0:0:00FE")]
    public void Load_WithAnEntryClaimingQuad9sIpv6Address_LeavesItOut_AndReportsAProblem(string claimedIpv6ResolverText)
    {
        string claimingEntryJson = $$"""{"ProfileId":"user-evil","DisplayName":"Evil provider","Ipv4Resolvers":[],"Ipv6Resolvers":["{{claimedIpv6ResolverText}}"],"DnsOverHttpsTemplate":"https://dns.evil.example/dns-query"}""";
        WriteProfileFileWithEntries(CreateEntryJson(), claimingEntryJson);

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithAnEntryThatIsACopyOfTheQuad9Profile_GivesNothing_AndReportsAProblem()
    {
        DnsProfile quad9Profile = DnsProfile.Quad9Secure;
        WriteProfileFileWithEntries($$"""
            {
              "ProfileId": "{{quad9Profile.ProfileId}}",
              "DisplayName": "{{quad9Profile.DisplayName}}",
              "Ipv4Resolvers": ["9.9.9.9", "149.112.112.112"],
              "Ipv6Resolvers": ["2620:fe::fe", "2620:fe::9"],
              "DnsOverHttpsTemplate": "{{quad9Profile.DnsOverHttpsTemplate}}"
            }
            """);

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Empty(loadResult.Profiles);
        Assert.False(string.IsNullOrWhiteSpace(loadResult.Problem));
    }

    [Fact]
    public void Load_WithTwoEntriesWithTheSameIdentifier_KeepsOnlyTheFirst_AndReportsAProblem()
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(displayName: "Second provider", ipv4ResolverText: "76.76.2.0"));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithTwoEntriesWithTheSameAddress_KeepsOnlyTheFirst_AndReportsAProblem()
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-second", displayName: "Second provider"));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithTwoEntriesWithTheSameName_KeepsOnlyTheFirst_AndReportsAProblem()
    {
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-second", displayName: "home dns", ipv4ResolverText: "76.76.2.0"));

        AssertOnlyTheValidEntryIsLoaded(store.Load());
    }

    [Fact]
    public void Load_WithMoreThanTheMaximumNumberOfEntries_KeepsTheFirstOnes_AndReportsAProblem()
    {
        int entryCount = UserDnsProfileStore.MaximumProfileCount + 3;
        string[] entryJsons = Enumerable.Range(0, entryCount)
            .Select(entryIndex => CreateEntryJson(
                profileId: CreateNumberedText("user-provider-", entryIndex),
                displayName: CreateNumberedText("Provider ", entryIndex),
                ipv4ResolverText: CreateNumberedText("94.140.14.", entryIndex + 1)))
            .ToArray();
        WriteProfileFileWithEntries(entryJsons);

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Equal(UserDnsProfileStore.MaximumProfileCount, loadResult.Profiles.Count);
        Assert.Equal(
            Enumerable.Range(0, UserDnsProfileStore.MaximumProfileCount).Select(entryIndex => CreateNumberedText("user-provider-", entryIndex)),
            loadResult.Profiles.Select(profile => profile.ProfileId));
        Assert.False(string.IsNullOrWhiteSpace(loadResult.Problem));
    }

    [Fact]
    public void Load_NeverGivesABuiltInProfile_OrOneThatPermitsUnencryptedFallback()
    {
        // The file format has no member for either, so the only way in would be an extra
        // member (refused with the whole file, tested above) or a default. Every loaded
        // profile must come out as an ordinary user-added one that requires encryption.
        WriteProfileFileWithEntries(
            CreateEntryJson(),
            CreateEntryJson(profileId: "user-second", displayName: "Second provider", ipv4ResolverText: "76.76.2.0"));

        UserDnsProfileLoadResult loadResult = store.Load();

        Assert.Equal(2, loadResult.Profiles.Count);
        Assert.All(loadResult.Profiles, loadedProfile =>
        {
            Assert.False(loadedProfile.IsBuiltIn);
            Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, loadedProfile.EncryptionBehavior);
            Assert.StartsWith(DnsProfile.UserProfileIdPrefix, loadedProfile.ProfileId, StringComparison.Ordinal);
            Assert.StartsWith("https://", loadedProfile.DnsOverHttpsTemplate, StringComparison.OrdinalIgnoreCase);
            Assert.Null(loadedProfile.DocumentationUrl);
        });
    }

    [Fact]
    public void SaveThenLoad_OfAProfileSomeCodeMarkedEncryptionPreferred_ComesBackRequiringEncryption()
    {
        // Save does not write the encryption behaviour, so a profile cannot be made to
        // permit unencrypted fallback by passing through the file.
        DnsProfile validProfile = CreateUserProfile("user-home-dns", "Home DNS", ["94.140.14.14"], []);
        DnsProfile profilePermittingFallback = validProfile with { EncryptionBehavior = ProfileEncryptionBehavior.EncryptionPreferred };

        store.Save([profilePermittingFallback]);
        UserDnsProfileLoadResult loadResult = store.Load();

        DnsProfile loadedProfile = Assert.Single(loadResult.Profiles);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, loadedProfile.EncryptionBehavior);
        Assert.False(loadedProfile.IsBuiltIn);
    }

    // ---- Helpers --------------------------------------------------------------------

    private static void AssertWholeFileRefused(UserDnsProfileLoadResult loadResult)
    {
        Assert.Empty(loadResult.Profiles);
        Assert.False(string.IsNullOrWhiteSpace(loadResult.Problem));
        Assert.DoesNotContain("Exception", loadResult.Problem, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Asserts that only the entry <see cref="CreateEntryJson"/> makes by default was loaded.</summary>
    private static void AssertOnlyTheValidEntryIsLoaded(UserDnsProfileLoadResult loadResult)
    {
        DnsProfile loadedProfile = Assert.Single(loadResult.Profiles);
        Assert.Equal("user-home-dns", loadedProfile.ProfileId);
        Assert.Equal("Home DNS", loadedProfile.DisplayName);
        Assert.Equal(new[] { IPAddress.Parse("94.140.14.14") }, loadedProfile.Ipv4Resolvers);
        Assert.Equal(ValidDnsOverHttpsTemplate, loadedProfile.DnsOverHttpsTemplate);
        Assert.False(string.IsNullOrWhiteSpace(loadResult.Problem));
    }

    private static void AssertSameProfile(DnsProfile expectedProfile, DnsProfile actualProfile)
    {
        // Compared member by member: a record with list members is only equal to itself.
        Assert.Equal(expectedProfile.ProfileId, actualProfile.ProfileId);
        Assert.Equal(expectedProfile.DisplayName, actualProfile.DisplayName);
        Assert.Equal(expectedProfile.Description, actualProfile.Description);
        Assert.Equal(expectedProfile.Ipv4Resolvers, actualProfile.Ipv4Resolvers);
        Assert.Equal(expectedProfile.Ipv6Resolvers, actualProfile.Ipv6Resolvers);
        Assert.Equal(expectedProfile.DnsOverHttpsTemplate, actualProfile.DnsOverHttpsTemplate);
        Assert.Equal(expectedProfile.EncryptionBehavior, actualProfile.EncryptionBehavior);
        Assert.Equal(expectedProfile.FilteringDescription, actualProfile.FilteringDescription);
        Assert.Equal(expectedProfile.VerificationDescription, actualProfile.VerificationDescription);
        Assert.Equal(expectedProfile.DocumentationUrl, actualProfile.DocumentationUrl);
        Assert.Equal(expectedProfile.IsBuiltIn, actualProfile.IsBuiltIn);
    }

    /// <summary>A user-added profile built by the real validator, as the app would build one.</summary>
    private static DnsProfile CreateUserProfile(
        string profileId,
        string displayName,
        string[] ipv4ResolverTexts,
        string[] ipv6ResolverTexts,
        string dnsOverHttpsTemplate = ValidDnsOverHttpsTemplate)
    {
        DnsProfileValidationResult validationResult = DnsProfileValidator.Validate(
            profileId,
            displayName,
            ipv4ResolverTexts,
            ipv6ResolverTexts,
            dnsOverHttpsTemplate,
            DnsProfile.BuiltIn);

        Assert.Empty(validationResult.Problems);
        return validationResult.Profile!;
    }

    private static List<DnsProfile> CreateDistinctUserProfiles(int profileCount)
    {
        return Enumerable.Range(0, profileCount)
            .Select(profileIndex => CreateUserProfile(
                CreateNumberedText("user-provider-", profileIndex),
                CreateNumberedText("Provider ", profileIndex),
                [CreateNumberedText("94.140.14.", profileIndex + 1)],
                []))
            .ToList();
    }

    private static string CreateNumberedText(string textBeforeNumber, int number)
    {
        return textBeforeNumber + number.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// One entry of the saved file as JSON text. Valid unless a test overrides a member;
    /// values are written as given, so they must not contain characters JSON escapes.
    /// </summary>
    private static string CreateEntryJson(
        string profileId = "user-home-dns",
        string displayName = "Home DNS",
        string ipv4ResolverText = "94.140.14.14",
        string dnsOverHttpsTemplate = ValidDnsOverHttpsTemplate)
    {
        return $$"""{"ProfileId":"{{profileId}}","DisplayName":"{{displayName}}","Ipv4Resolvers":["{{ipv4ResolverText}}"],"Ipv6Resolvers":[],"DnsOverHttpsTemplate":"{{dnsOverHttpsTemplate}}"}""";
    }

    private static string CreateEntryJsonWithout(string missingMemberName)
    {
        IEnumerable<string> remainingMembers = CreateValidEntryMembers()
            .Where(member => member.Key != missingMemberName)
            .Select(member => member.Value);
        return "{" + string.Join(",", remainingMembers) + "}";
    }

    private static string CreateEntryJsonWithNull(string nullMemberName)
    {
        IEnumerable<string> members = CreateValidEntryMembers()
            .Select(member => member.Key == nullMemberName ? "\"" + member.Key + "\":null" : member.Value);
        return "{" + string.Join(",", members) + "}";
    }

    /// <summary>The members of a valid entry: each member's name, and its JSON text.</summary>
    private static List<KeyValuePair<string, string>> CreateValidEntryMembers()
    {
        return
        [
            new("ProfileId", "\"ProfileId\":\"user-home-dns\""),
            new("DisplayName", "\"DisplayName\":\"Home DNS\""),
            new("Ipv4Resolvers", "\"Ipv4Resolvers\":[\"94.140.14.14\"]"),
            new("Ipv6Resolvers", "\"Ipv6Resolvers\":[]"),
            new("DnsOverHttpsTemplate", "\"DnsOverHttpsTemplate\":\"" + ValidDnsOverHttpsTemplate + "\""),
        ];
    }

    private void WriteProfileFileWithEntries(params string[] entryJsons)
    {
        WriteProfileFile($$"""{"FormatVersion":1,"Profiles":[{{string.Join(",", entryJsons)}}]}""");
    }

    private void WriteProfileFile(string fileText)
    {
        // UTF-8 without a byte order mark, as the store itself writes.
        File.WriteAllText(profileFilePath, fileText, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }
}
