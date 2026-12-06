using DnsGuardian.Core.ElevatedHelperProtocol;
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
}
