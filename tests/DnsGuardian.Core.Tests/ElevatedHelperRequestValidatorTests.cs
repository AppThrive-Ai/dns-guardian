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
    public void ProtocolVersion_IsFour()
    {
        // A change of message shape must come with a new version number. This test makes
        // changing the number a deliberate act.
        Assert.Equal(4, ElevatedHelperProtocolConstants.CurrentProtocolVersion);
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
        ];

        Assert.Equal(expectedOperations, Enum.GetValues<ElevatedHelperOperation>());
    }

    // ---- FindApprovedProfile ---------------------------------------------------------

    [Fact]
    public void TheProfilesTheHelperCanSet_AreExactlyTheTwoQuad9Services()
    {
        // SECURITY: this list is everything the elevated helper can set as a provider
        // (owner decision 80: Quad9 only). This test fails when the list grows, so that
        // adding to it is always a deliberate decision.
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
    [InlineData((ElevatedHelperOperation)9999, false)]
    public void IsDecision_IsTrueOnlyForKeepAndRollBack(ElevatedHelperOperation operation, bool expectedIsDecision)
    {
        Assert.Equal(expectedIsDecision, ElevatedHelperRequestValidator.IsDecision(operation));
    }
}
