using System.Net;
using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;
using DnsGuardian.ElevatedHelper;
using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// SECURITY: a provider the user added reaches the elevated helper as untrusted details.
/// The rule these tests protect: its servers are written only when an administrator
/// confirmed exactly those servers, now in the helper's own window or earlier on this PC.
/// A name, an identifier, or a list of confirmations that cannot be trusted is never enough.
/// </summary>
public sealed class PrivilegedDnsChangerUserProfileTests
{
    private readonly FakePrivilegedDnsEnvironment environment = new();
    private readonly PrivilegedDnsChanger dnsChanger;
    private readonly Guid wifiAdapterId;

    public PrivilegedDnsChangerUserProfileTests()
    {
        dnsChanger = new PrivilegedDnsChanger(environment);
        wifiAdapterId = environment.AddActiveHardwareWifiAdapter("Wi-Fi", DnsChangeTestData.ManualRouterSettings);
    }

    private static DnsProfile CreateUserProfile(
        string profileId = "user-home-provider",
        string displayName = "Home provider",
        string ipv4Server = "203.0.113.53",
        string dnsOverHttpsTemplate = "https://dns.home-provider.example/dns-query")
    {
        DnsProfile? profile = DnsProfileValidator.Validate(profileId, displayName, [ipv4Server], [], dnsOverHttpsTemplate, DnsProfile.BuiltIn).Profile;
        Assert.NotNull(profile);
        return profile;
    }

    private void AssertNothingWasWritten()
    {
        Assert.Empty(environment.AdapterIdsOfWriteAttempts);
        DnsChangeTestData.AssertSameSettings(DnsChangeTestData.ManualRouterSettings, environment.GetCurrentSettings(wifiAdapterId));
    }

    [Fact]
    public void ProviderNeverConfirmed_WhenTheAdministratorSaysNo_IsNotApplied()
    {
        environment.AdministratorConfirms = false;

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(CreateUserProfile());

        Assert.Equal(ElevatedHelperOutcome.NotConfirmedByAdministrator, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Empty(environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ProviderNeverConfirmed_WhenTheAdministratorSaysYes_IsAskedAboutExactlyThatProvider_ThenApplied()
    {
        environment.AdministratorConfirms = true;
        DnsProfile userProfile = CreateUserProfile();

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(userProfile);

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Same(userProfile, Assert.Single(environment.ProfilesAdministratorWasAskedAbout));
        DnsChangeTestData.AssertSameSettings(AdapterDnsSettings.ForProfile(userProfile), environment.GetCurrentSettings(wifiAdapterId));
        Assert.Equal(userProfile.ProfileId, Assert.Single(environment.ConfirmedUserProfiles!).ProfileId);
    }

    [Fact]
    public void ProviderAppliedWithEncryptionRequired_NeverAllowsFallbackToUnencryptedDns()
    {
        environment.AdministratorConfirms = true;

        dnsChanger.ApplyUserAddedProfile(CreateUserProfile());

        AdapterDnsSettings? appliedSettings = environment.GetCurrentSettings(wifiAdapterId);
        Assert.NotNull(appliedSettings);
        Assert.NotEmpty(appliedSettings.DnsOverHttpsServerSettings);
        Assert.All(appliedSettings.DnsOverHttpsServerSettings, setting => Assert.False(setting.AllowsFallbackToPlaintext));
    }

    [Fact]
    public void ProviderConfirmedEarlier_IsAppliedWithoutAskingAgain()
    {
        environment.ConfirmedUserProfiles = [CreateUserProfile()];
        environment.AdministratorConfirms = false;

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(CreateUserProfile());

        Assert.Equal(ElevatedHelperOutcome.ChangeAppliedAwaitingDecision, result.Outcome);
        Assert.Empty(environment.ProfilesAdministratorWasAskedAbout);
    }

    [Theory]
    [InlineData("203.0.113.99", "https://dns.home-provider.example/dns-query")]
    [InlineData("203.0.113.53", "https://dns.other-place.example/dns-query")]
    public void SameNameAndIdentifierAsAConfirmedProviderButOtherServers_IsNotCoveredByTheEarlierConfirmation(string ipv4Server, string dnsOverHttpsTemplate)
    {
        // The attack this stops: wait until the administrator confirmed "Home provider",
        // then ask for "Home provider" again with servers of the attacker's choosing.
        environment.ConfirmedUserProfiles = [CreateUserProfile()];
        environment.AdministratorConfirms = false;

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(CreateUserProfile(ipv4Server: ipv4Server, dnsOverHttpsTemplate: dnsOverHttpsTemplate));

        Assert.Equal(ElevatedHelperOutcome.NotConfirmedByAdministrator, result.Outcome);
        Assert.Single(environment.ProfilesAdministratorWasAskedAbout);
        AssertNothingWasWritten();
    }

    [Fact]
    public void WhenTheListOfConfirmedProvidersCannotBeTrusted_NothingIsAskedOrApplied()
    {
        environment.ConfirmedUserProfiles = null;
        environment.AdministratorConfirms = true;

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(CreateUserProfile());

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Empty(environment.ProfilesAdministratorWasAskedAbout);
        AssertNothingWasWritten();
    }

    [Fact]
    public void WhenTheConfirmationCannotBeSaved_NothingIsApplied()
    {
        environment.AdministratorConfirms = true;
        environment.CanConfirmedUserProfilesBeSaved = false;

        PrivilegedDnsChangeResult result = dnsChanger.ApplyUserAddedProfile(CreateUserProfile());

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ProfileThatClaimsToBeBuiltInOrAllowsUnencryptedFallback_IsRefused()
    {
        environment.AdministratorConfirms = true;

        PrivilegedDnsChangeResult builtInResult = dnsChanger.ApplyUserAddedProfile(CreateUserProfile() with { IsBuiltIn = true });
        PrivilegedDnsChangeResult fallbackResult = dnsChanger.ApplyUserAddedProfile(CreateUserProfile() with { EncryptionBehavior = ProfileEncryptionBehavior.EncryptionPreferred });

        Assert.Equal(ElevatedHelperOutcome.Failed, builtInResult.Outcome);
        Assert.Equal(ElevatedHelperOutcome.Failed, fallbackResult.Outcome);
        Assert.Empty(environment.ProfilesAdministratorWasAskedAbout);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ConfirmingNewServersUnderAnEarlierName_ReplacesTheEarlierConfirmation_AndKeepsUnrelatedOnes()
    {
        DnsProfile unrelatedProfile = CreateUserProfile(profileId: "user-other", displayName: "Other provider", ipv4Server: "198.51.100.7", dnsOverHttpsTemplate: "https://dns.other.example/dns-query");
        environment.ConfirmedUserProfiles = [CreateUserProfile(), unrelatedProfile];
        environment.AdministratorConfirms = true;

        dnsChanger.ApplyUserAddedProfile(CreateUserProfile(ipv4Server: "203.0.113.99"));

        IReadOnlyList<DnsProfile> confirmedProfiles = environment.ConfirmedUserProfiles!;
        Assert.Equal(2, confirmedProfiles.Count);
        Assert.Equal([IPAddress.Parse("203.0.113.99")], confirmedProfiles[0].Ipv4Resolvers);
        Assert.Equal("Other provider", confirmedProfiles[1].DisplayName);
    }

    [Fact]
    public void ConfirmationQuestion_ShowsTheNameEveryServerAndTheDnsOverHttpsAddress()
    {
        DnsProfile? profile = DnsProfileValidator.Validate(
            "user-home-provider",
            "Home provider",
            ["203.0.113.53", "203.0.113.54"],
            ["2001:db8::53"],
            "https://dns.home-provider.example/dns-query",
            DnsProfile.BuiltIn).Profile;
        Assert.NotNull(profile);

        string question = AdministratorConfirmationWindow.ComposeQuestion(profile);

        Assert.Contains("Home provider", question, StringComparison.Ordinal);
        Assert.Contains("203.0.113.53", question, StringComparison.Ordinal);
        Assert.Contains("203.0.113.54", question, StringComparison.Ordinal);
        Assert.Contains("2001:db8::53", question, StringComparison.Ordinal);
        Assert.Contains("https://dns.home-provider.example/dns-query", question, StringComparison.Ordinal);
    }

    // ---- Forgetting confirmations --------------------------------------------------------

    [Fact]
    public void ForgettingConfirmedProviders_EmptiesTheList_ChangesNoDnsSetting_AndTheProviderIsAskedAboutAgain()
    {
        DnsProfile userProfile = CreateUserProfile();
        environment.ConfirmedUserProfiles = [userProfile];

        PrivilegedDnsChangeResult forgetResult = dnsChanger.ForgetConfirmedUserProfiles();

        Assert.Equal(ElevatedHelperOutcome.Succeeded, forgetResult.Outcome);
        Assert.Null(forgetResult.AppliedChange);
        Assert.Empty(environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();

        environment.AdministratorConfirms = false;
        PrivilegedDnsChangeResult applyResult = dnsChanger.ApplyUserAddedProfile(userProfile);

        Assert.Equal(ElevatedHelperOutcome.NotConfirmedByAdministrator, applyResult.Outcome);
        Assert.Single(environment.ProfilesAdministratorWasAskedAbout);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ForgettingConfirmedProviders_WhenTheListCannotBeSavedSafely_Fails_AndKeepsTheList()
    {
        DnsProfile userProfile = CreateUserProfile();
        environment.ConfirmedUserProfiles = [userProfile];
        environment.CanConfirmedUserProfilesBeSaved = false;

        PrivilegedDnsChangeResult result = dnsChanger.ForgetConfirmedUserProfiles();

        Assert.Equal(ElevatedHelperOutcome.Failed, result.Outcome);
        Assert.Single(environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ForgettingOneConfirmedProvider_RemovesOnlyTheEntriesWithItsServers_AndChangesNoDnsSetting()
    {
        DnsProfile removedProfile = CreateUserProfile();
        DnsProfile sameServersUnderAnotherName = CreateUserProfile(profileId: "user-other-name", displayName: "Other name");
        DnsProfile otherProfile = CreateUserProfile(profileId: "user-office-provider", displayName: "Office provider", ipv4Server: "203.0.113.99", dnsOverHttpsTemplate: "https://dns.office-provider.example/dns-query");
        environment.ConfirmedUserProfiles = [removedProfile, otherProfile, sameServersUnderAnotherName];

        PrivilegedDnsChangeResult result = dnsChanger.ForgetConfirmedUserProfile(removedProfile);

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Null(result.AppliedChange);
        Assert.Equal([otherProfile], environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();

        // The removed provider is asked about again; the other one still is not.
        environment.AdministratorConfirms = false;
        Assert.Equal(ElevatedHelperOutcome.NotConfirmedByAdministrator, dnsChanger.ApplyUserAddedProfile(removedProfile).Outcome);
        Assert.Single(environment.ProfilesAdministratorWasAskedAbout);
    }

    [Fact]
    public void ForgettingOneConfirmedProvider_ThatWasNeverConfirmed_Succeeds_AndLeavesTheListAlone()
    {
        DnsProfile otherProfile = CreateUserProfile(profileId: "user-office-provider", displayName: "Office provider", ipv4Server: "203.0.113.99", dnsOverHttpsTemplate: "https://dns.office-provider.example/dns-query");
        environment.ConfirmedUserProfiles = [otherProfile];
        environment.CanConfirmedUserProfilesBeSaved = false;

        PrivilegedDnsChangeResult result = dnsChanger.ForgetConfirmedUserProfile(CreateUserProfile());

        Assert.Equal(ElevatedHelperOutcome.Succeeded, result.Outcome);
        Assert.Equal([otherProfile], environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();
    }

    [Fact]
    public void ForgettingOneConfirmedProvider_WhenTheListCannotBeTrustedOrSaved_Fails_AndKeepsTheList()
    {
        DnsProfile removedProfile = CreateUserProfile();

        environment.ConfirmedUserProfiles = null;
        Assert.Equal(ElevatedHelperOutcome.Failed, dnsChanger.ForgetConfirmedUserProfile(removedProfile).Outcome);

        environment.ConfirmedUserProfiles = [removedProfile];
        environment.CanConfirmedUserProfilesBeSaved = false;
        Assert.Equal(ElevatedHelperOutcome.Failed, dnsChanger.ForgetConfirmedUserProfile(removedProfile).Outcome);
        Assert.Single(environment.ConfirmedUserProfiles!);
        AssertNothingWasWritten();
    }
}
