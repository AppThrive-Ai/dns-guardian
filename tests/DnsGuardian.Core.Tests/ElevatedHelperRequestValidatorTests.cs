using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Profiles;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class ElevatedHelperRequestValidatorTests
{
    private static ElevatedHelperRequest CreateValidRequest()
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            ElevatedHelperOperation.ReportHelperStatus);
    }

    [Fact]
    public void KnownOperationWithCurrentProtocolVersion_IsAccepted()
    {
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(CreateValidRequest()));
    }

    [Fact]
    public void MissingRequest_IsRejected()
    {
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(null));
    }

    [Fact]
    public void DifferentProtocolVersion_IsRejected()
    {
        ElevatedHelperRequest request = CreateValidRequest() with { ProtocolVersion = ElevatedHelperProtocolConstants.CurrentProtocolVersion + 1 };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Fact]
    public void MissingRequestIdentifier_IsRejected()
    {
        ElevatedHelperRequest request = CreateValidRequest() with { RequestId = Guid.Empty };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(9999)]
    public void OperationOutsideTheFixedList_IsRejected(int undefinedOperationValue)
    {
        ElevatedHelperRequest request = CreateValidRequest() with { Operation = (ElevatedHelperOperation)undefinedOperationValue };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    // ---- Protocol version 2: the profile identifier ---------------------------------

    private static ElevatedHelperRequest CreateApplyProfileRequest(string? profileId)
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            ElevatedHelperOperation.ApplyApprovedDnsProfile,
            profileId);
    }

    [Fact]
    public void ProtocolVersion_IsThree()
    {
        // A change of message shape must come with a new version number. This test makes
        // changing the number a deliberate act.
        Assert.Equal(3, ElevatedHelperProtocolConstants.CurrentProtocolVersion);
    }

    [Fact]
    public void PreviousProtocolVersion_IsRejected()
    {
        ElevatedHelperRequest request = CreateValidRequest() with { ProtocolVersion = 1 };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Fact]
    public void ApplyProfile_NamingQuad9_IsAccepted()
    {
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(CreateApplyProfileRequest("quad9-secure")));
    }

    // SECURITY: the helper applies only a profile compiled into the product, named exactly.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("QUAD9-SECURE")]
    [InlineData("Quad9-Secure")]
    [InlineData("quad9-secure ")]
    [InlineData(" quad9-secure")]
    [InlineData("quad9")]
    [InlineData("user-something")]
    [InlineData("user-quad9-secure")]
    [InlineData("cloudflare-secure")]
    [InlineData("9.9.9.9")]
    public void ApplyProfile_NotNamingExactlyAnApprovedProfile_IsRejected(string? profileId)
    {
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(CreateApplyProfileRequest(profileId)));
    }

    [Theory]
    [InlineData(ElevatedHelperOperation.ReportHelperStatus)]
    [InlineData(ElevatedHelperOperation.UseAutomaticDns)]
    [InlineData(ElevatedHelperOperation.RestorePreviousDnsSettings)]
    [InlineData(ElevatedHelperOperation.ForgetConfirmedDnsProviders)]
    [InlineData(ElevatedHelperOperation.KeepAppliedChange)]
    [InlineData(ElevatedHelperOperation.RollBackAppliedChange)]
    public void OperationThatTakesNoProfile_IsAcceptedWithoutOne_AndRejectedWithOne(ElevatedHelperOperation operation)
    {
        ElevatedHelperRequest requestWithoutProfile = CreateValidRequest() with { Operation = operation };

        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(requestWithoutProfile));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(requestWithoutProfile with { ProfileId = "quad9-secure" }));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(requestWithoutProfile with { ProfileId = "user-something" }));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(requestWithoutProfile with { ProfileId = string.Empty }));
    }

    [Fact]
    public void EveryNamedOperationExceptNone_IsCoveredByTheRulesAbove()
    {
        // When an operation is added, the tests above must be extended to say whether it
        // takes a profile. Adding one also needs a security review.
        ElevatedHelperOperation[] expectedOperations =
        [
            ElevatedHelperOperation.None,
            ElevatedHelperOperation.ReportHelperStatus,
            ElevatedHelperOperation.ApplyApprovedDnsProfile,
            ElevatedHelperOperation.UseAutomaticDns,
            ElevatedHelperOperation.RestorePreviousDnsSettings,
            ElevatedHelperOperation.KeepAppliedChange,
            ElevatedHelperOperation.RollBackAppliedChange,
            ElevatedHelperOperation.ApplyUserAddedDnsProfile,
            ElevatedHelperOperation.ForgetConfirmedDnsProviders,
            ElevatedHelperOperation.ForgetConfirmedDnsProvider,
        ];

        Assert.Equal(expectedOperations, Enum.GetValues<ElevatedHelperOperation>());
    }

    // ---- ApplyUserAddedDnsProfile ----------------------------------------------------
    // SECURITY: these details are untrusted text from an unelevated process. What passes
    // here is what the helper shows to an administrator, so a request must never be able
    // to dress other servers in a trusted name, or describe unencrypted DNS.

    private static ElevatedHelperRequest CreateUserProfileRequest()
    {
        return new ElevatedHelperRequest(
            ElevatedHelperProtocolConstants.CurrentProtocolVersion,
            Guid.NewGuid(),
            ElevatedHelperOperation.ApplyUserAddedDnsProfile,
            ProfileId: "user-home-provider",
            UserProfile: new ElevatedHelperUserProfile(
                "Home provider",
                ["203.0.113.53", "203.0.113.54"],
                ["2001:db8::53"],
                "https://dns.home-provider.example/dns-query"));
    }

    [Fact]
    public void UserAddedProfileWithValidDetails_IsAccepted_AndReadWithEncryptionRequired()
    {
        ElevatedHelperRequest request = CreateUserProfileRequest();

        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request));

        DnsProfile? profile = ElevatedHelperRequestValidator.TryReadUserProfile(request);
        Assert.NotNull(profile);
        Assert.False(profile.IsBuiltIn);
        Assert.Equal(ProfileEncryptionBehavior.EncryptionRequired, profile.EncryptionBehavior);
        Assert.Equal("Home provider", profile.DisplayName);
        Assert.Equal(["203.0.113.53", "203.0.113.54"], profile.Ipv4Resolvers.Select(address => address.ToString()));
        Assert.Equal(["2001:db8::53"], profile.Ipv6Resolvers.Select(address => address.ToString()));
    }

    [Fact]
    public void ForgettingOneConfirmedProvider_NeedsTheSameValidDetailsAsApplyingIt()
    {
        ElevatedHelperRequest request = CreateUserProfileRequest() with { Operation = ElevatedHelperOperation.ForgetConfirmedDnsProvider };

        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request with { UserProfile = null }));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request with { ProfileId = "quad9-secure" }));
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request with
        {
            UserProfile = new ElevatedHelperUserProfile("Quad9", ["9.9.9.9"], [], "https://dns.quad9.net/dns-query"),
        }));
    }

    [Fact]
    public void UserAddedProfileOperationWithoutDetails_IsRejected()
    {
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(CreateUserProfileRequest() with { UserProfile = null }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("quad9-secure")]
    [InlineData("home-provider")]
    [InlineData("user-")]
    [InlineData("user-Has Capitals")]
    [InlineData("user-..\\path")]
    public void UserAddedProfileWithAnIdentifierThatIsNotAUserIdentifier_IsRejected(string? profileId)
    {
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(CreateUserProfileRequest() with { ProfileId = profileId }));
    }

    [Theory]
    [InlineData("Quad9")]
    [InlineData("quad 9")]
    [InlineData("")]
    [InlineData("Home\u200Bprovider")]
    public void UserAddedProfileWithATakenOrUnshowableName_IsRejected(string displayName)
    {
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { DisplayName = displayName } };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Theory]
    [InlineData("9.9.9.9")]
    [InlineData("127.0.0.1")]
    [InlineData("0.0.0.0")]
    [InlineData("203.0.113.53 ; calc.exe")]
    [InlineData("dns.example")]
    [InlineData("2001:db8::53")]
    public void UserAddedProfileWithAnIpv4ServerThatIsNotAllowed_IsRejected(string serverText)
    {
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { Ipv4Servers = [serverText] } };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Fact]
    public void UserAddedProfileWithMoreServersThanWindowsUses_IsRejected()
    {
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { Ipv4Servers = ["203.0.113.53", "203.0.113.54", "203.0.113.55"] } };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Fact]
    public void UserAddedProfileWithoutAnyServer_IsRejected()
    {
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { Ipv4Servers = [], Ipv6Servers = [] } };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Theory]
    [InlineData("http://dns.home-provider.example/dns-query")]
    [InlineData("")]
    [InlineData("dns.home-provider.example")]
    [InlineData("https://dns.quad9.net/dns-query")]
    [InlineData("https://user:password@dns.home-provider.example/dns-query")]
    [InlineData("https://localhost/dns-query")]
    public void UserAddedProfileWithADnsOverHttpsAddressThatIsNotAllowed_IsRejected(string dnsOverHttpsTemplate)
    {
        // Without an https address the lookups would not be encrypted: a silent downgrade.
        ElevatedHelperRequest request = CreateUserProfileRequest();
        request = request with { UserProfile = request.UserProfile! with { DnsOverHttpsTemplate = dnsOverHttpsTemplate } };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
    }

    [Theory]
    [InlineData(ElevatedHelperOperation.ReportHelperStatus, null)]
    [InlineData(ElevatedHelperOperation.ApplyApprovedDnsProfile, "quad9-secure")]
    [InlineData(ElevatedHelperOperation.UseAutomaticDns, null)]
    [InlineData(ElevatedHelperOperation.RestorePreviousDnsSettings, null)]
    [InlineData(ElevatedHelperOperation.ForgetConfirmedDnsProviders, null)]
    [InlineData(ElevatedHelperOperation.KeepAppliedChange, null)]
    [InlineData(ElevatedHelperOperation.RollBackAppliedChange, null)]
    public void EveryOtherOperation_RefusesProviderDetails(ElevatedHelperOperation operation, string? profileId)
    {
        // Server addresses can arrive with one operation only. In particular the Quad9
        // operation cannot be given other servers to apply.
        ElevatedHelperRequest request = CreateUserProfileRequest() with { Operation = operation, ProfileId = profileId };

        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(request));
        Assert.Null(ElevatedHelperRequestValidator.FindRejectionReason(request with { UserProfile = null }));
    }

    // ---- FindApprovedProfile ---------------------------------------------------------

    [Fact]
    public void TheProfilesAppliedWithoutAConfirmationWindow_AreExactlyTheTwoQuad9Services()
    {
        // SECURITY: a profile in this list is applied by the elevated helper after the
        // Windows prompt alone. This test fails when the list grows, so that adding to it
        // is always a deliberate decision.
        Assert.Equal(["quad9-secure", "quad9-unfiltered"], DnsProfile.BuiltIn.Select(profile => profile.ProfileId));
        Assert.Same(DnsProfile.Quad9WithoutMalwareBlocking, ElevatedHelperRequestValidator.FindApprovedProfile("quad9-unfiltered"));
    }

    [Fact]
    public void FindApprovedProfile_ForQuad9Identifier_IsTheBuiltInQuad9Profile()
    {
        Assert.Same(DnsProfile.Quad9Secure, ElevatedHelperRequestValidator.FindApprovedProfile("quad9-secure"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("QUAD9-SECURE")]
    [InlineData("user-something")]
    [InlineData("cloudflare-secure")]
    public void FindApprovedProfile_ForAnyOtherIdentifier_FindsNothing(string? profileId)
    {
        Assert.Null(ElevatedHelperRequestValidator.FindApprovedProfile(profileId));
    }

    // ---- IsDecision ------------------------------------------------------------------

    [Theory]
    [InlineData(ElevatedHelperOperation.KeepAppliedChange, true)]
    [InlineData(ElevatedHelperOperation.RollBackAppliedChange, true)]
    [InlineData(ElevatedHelperOperation.None, false)]
    [InlineData(ElevatedHelperOperation.ReportHelperStatus, false)]
    [InlineData(ElevatedHelperOperation.ApplyApprovedDnsProfile, false)]
    [InlineData(ElevatedHelperOperation.UseAutomaticDns, false)]
    [InlineData(ElevatedHelperOperation.RestorePreviousDnsSettings, false)]
    [InlineData(ElevatedHelperOperation.ForgetConfirmedDnsProviders, false)]
    [InlineData(ElevatedHelperOperation.ForgetConfirmedDnsProvider, false)]
    [InlineData((ElevatedHelperOperation)9999, false)]
    public void IsDecision_IsTrueOnlyForKeepAndRollBack(ElevatedHelperOperation operation, bool expectedIsDecision)
    {
        Assert.Equal(expectedIsDecision, ElevatedHelperRequestValidator.IsDecision(operation));
    }
}
