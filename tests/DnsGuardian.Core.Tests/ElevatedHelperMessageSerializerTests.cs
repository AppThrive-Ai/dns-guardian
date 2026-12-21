using System.Buffers.Binary;
using System.Text;
using DnsGuardian.Core.ElevatedHelperProtocol;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class ElevatedHelperMessageSerializerTests
{
    private const string ApplyProfileRequestTextWithoutClosingBrace =
        """{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ApplyApprovedDnsProfile","ProfileId":"quad9-secure" """;

    private static CancellationToken TestCancellationToken => TestContext.Current.CancellationToken;

    private static MemoryStream CreateStreamWithLengthPrefixedText(string messageText)
    {
        byte[] messageBytes = Encoding.UTF8.GetBytes(messageText);
        byte[] lengthPrefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, messageBytes.Length);
        return new MemoryStream([.. lengthPrefix, .. messageBytes]);
    }

    [Fact]
    public async Task WrittenRequest_IsReadBackUnchanged()
    {
        ElevatedHelperRequest originalRequest = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), ElevatedHelperOperation.ReportHelperStatus);
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteRequestAsync(stream, originalRequest, TestCancellationToken);
        stream.Position = 0;
        ElevatedHelperRequest readRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken);

        Assert.Equal(originalRequest, readRequest);
    }

    [Fact]
    public async Task WrittenResponse_IsReadBackUnchanged()
    {
        ElevatedHelperResponse originalResponse = new(Guid.NewGuid(), ElevatedHelperOutcome.Succeeded, true, "detail");
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteResponseAsync(stream, originalResponse, TestCancellationToken);
        stream.Position = 0;
        ElevatedHelperResponse readResponse = await ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken);

        Assert.Equal(originalResponse, readResponse);
    }

    [Fact]
    public async Task WrittenResponseNamingTheNetworkARestoreWaitsFor_IsReadBackWithTheName()
    {
        ElevatedHelperResponse originalResponse = new(Guid.NewGuid(), ElevatedHelperOutcome.RestoreWaitsForTheOtherNetwork, true, "detail", "Home 5G");
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteResponseAsync(stream, originalResponse, TestCancellationToken);
        stream.Position = 0;
        ElevatedHelperResponse readResponse = await ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken);

        Assert.Equal("Home 5G", readResponse.WaitingForNetworkName);
    }

    [Fact]
    public async Task RequestWithUndeclaredExtraMember_IsRejected()
    {
        string requestWithExtraMember =
            """{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ReportHelperStatus","CommandLine":"cmd.exe"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithExtraMember);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task RequestWithUnknownOperationName_IsRejected()
    {
        string requestWithUnknownOperation =
            """{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"RunPowerShell"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithUnknownOperation);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Theory]
    // An operation written as a number instead of a name.
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":1}""")]
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":9999}""")]
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"1"}""")]
    // The same member twice: which one wins must never be a question.
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ReportHelperStatus","Operation":"ReportHelperStatus"}""")]
    // A member left out.
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11"}""")]
    [InlineData("""{"ProtocolVersion":2,"Operation":"ReportHelperStatus"}""")]
    public async Task RequestThatIsAmbiguousOrIncomplete_IsRejected(string requestText)
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestText);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    // ---- Protocol version 2: operations by name, an optional profile identifier ------

    public static TheoryData<ElevatedHelperOperation> EveryNamedOperation => new(Enum.GetValues<ElevatedHelperOperation>());

    public static TheoryData<ElevatedHelperOutcome> EveryNamedOutcome => new(Enum.GetValues<ElevatedHelperOutcome>());

    [Theory]
    [MemberData(nameof(EveryNamedOperation))]
    public async Task RequestWithEachOperation_IsReadBackUnchanged(ElevatedHelperOperation operation)
    {
        string? profileId = operation == ElevatedHelperOperation.ApplyApprovedDnsProfile ? "quad9-secure" : null;
        ElevatedHelperRequest originalRequest = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), operation, profileId);
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteRequestAsync(stream, originalRequest, TestCancellationToken);
        stream.Position = 0;
        ElevatedHelperRequest readRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken);

        Assert.Equal(originalRequest, readRequest);
    }

    [Theory]
    [MemberData(nameof(EveryNamedOperation))]
    public async Task WrittenRequest_CarriesTheOperationAsItsName(ElevatedHelperOperation operation)
    {
        ElevatedHelperRequest request = new(ElevatedHelperProtocolConstants.CurrentProtocolVersion, Guid.NewGuid(), operation);
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteRequestAsync(stream, request, TestCancellationToken);

        string writtenText = Encoding.UTF8.GetString(stream.ToArray(), sizeof(int), (int)stream.Length - sizeof(int));
        Assert.Contains($"\"Operation\":\"{operation}\"", writtenText, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EveryNamedOutcome))]
    public async Task ResponseWithEachOutcome_IsReadBackUnchanged(ElevatedHelperOutcome outcome)
    {
        ElevatedHelperResponse originalResponse = new(Guid.NewGuid(), outcome, IsHelperProcessElevated: true, "detail");
        using MemoryStream stream = new();

        await ElevatedHelperMessageSerializer.WriteResponseAsync(stream, originalResponse, TestCancellationToken);
        stream.Position = 0;
        ElevatedHelperResponse readResponse = await ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken);

        Assert.Equal(originalResponse, readResponse);
    }

    [Fact]
    public async Task RequestNamingAProfile_IsRead()
    {
        // The control for the tests below: this exact text is accepted, so each rejection
        // there is caused by the one member that was added to it.
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(ApplyProfileRequestTextWithoutClosingBrace + "}");

        ElevatedHelperRequest readRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken);

        Assert.Equal(ElevatedHelperOperation.ApplyApprovedDnsProfile, readRequest.Operation);
        Assert.Equal("quad9-secure", readRequest.ProfileId);
    }

    // SECURITY: a request can never carry DNS server addresses, a DNS-over-HTTPS address,
    // or an adapter. The helper takes those from what is compiled into it.
    [Theory]
    [InlineData(""","ServerAddresses":["203.0.113.53"]""")]
    [InlineData(""","NameServer":"203.0.113.53" """)]
    [InlineData(""","Ipv4Resolvers":["203.0.113.53"]""")]
    [InlineData(""","DnsOverHttpsTemplate":"https://dns.attacker.example/dns-query" """)]
    [InlineData(""","AdapterId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11" """)]
    [InlineData(""","Profile":{"ProfileId":"quad9-secure","Ipv4Resolvers":["203.0.113.53"]}""")]
    public async Task RequestCarryingAddressesOrOtherSettings_IsRejected(string extraMemberText)
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(ApplyProfileRequestTextWithoutClosingBrace + extraMemberText + "}");

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task RequestWithProfileIdentifierWrittenTwice_IsRejected()
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(
            ApplyProfileRequestTextWithoutClosingBrace + ""","ProfileId":"quad9-secure"}""");

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task RequestWithoutProfileIdentifierMember_IsReadAsNamingNoProfile()
    {
        // The profile identifier is the one member that may be left out. Leaving it out is
        // the same as naming no profile, which the validator then rejects for the one
        // operation that needs a profile.
        string requestWithoutProfileId =
            """{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ApplyApprovedDnsProfile"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithoutProfileId);

        ElevatedHelperRequest readRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken);

        Assert.Null(readRequest.ProfileId);
        Assert.NotNull(ElevatedHelperRequestValidator.FindRejectionReason(readRequest));
    }

    [Fact]
    public async Task RequestWithProfileIdentifierWrittenAsNull_IsReadAsNamingNoProfile()
    {
        string requestWithNullProfileId =
            """{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"UseAutomaticDns","ProfileId":null}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithNullProfileId);

        ElevatedHelperRequest readRequest = await ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken);

        Assert.Null(readRequest.ProfileId);
    }

    [Theory]
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"UseAutomaticDns","ProfileId":7}""")]
    [InlineData("""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"UseAutomaticDns","ProfileId":["quad9-secure"]}""")]
    public async Task RequestWithProfileIdentifierThatIsNotText_IsRejected(string requestText)
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestText);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Theory]
    // Every operation number, including the ones added in protocol version 2.
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public async Task RequestWithOperationWrittenAsANumber_IsRejected(int operationNumber)
    {
        string requestText =
            $$"""{"ProtocolVersion":2,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":{{operationNumber}}}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestText);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Theory]
    // An outcome written as a number, as a number in quotes, or as a name that does not exist.
    [InlineData("1")]
    [InlineData("5")]
    [InlineData("9999")]
    [InlineData("\"1\"")]
    [InlineData("\"Done\"")]
    public async Task ResponseWithOutcomeThatIsNotAKnownName_IsRejected(string outcomeText)
    {
        string responseText =
            $$"""{"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Outcome":{{outcomeText}},"IsHelperProcessElevated":true,"Detail":"detail"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(responseText);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task ResponseWithUndeclaredExtraMember_IsRejected()
    {
        string responseWithExtraMember =
            """{"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Outcome":"Succeeded","IsHelperProcessElevated":true,"Detail":"detail","Verified":true}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(responseWithExtraMember);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task ResponseWithMissingDetailText_IsRejected()
    {
        string responseWithNullDetail =
            """{"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Outcome":"Succeeded","IsHelperProcessElevated":true,"Detail":null}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(responseWithNullDetail);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadResponseAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task MessageThatIsNotJson_IsRejected()
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText("not json");

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(ElevatedHelperProtocolConstants.MaximumMessageSizeInBytes + 1)]
    [InlineData(int.MaxValue)]
    public async Task DeclaredLengthOutsideAllowedRange_IsRejectedBeforeReadingTheBody(int declaredLength)
    {
        byte[] lengthPrefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, declaredLength);
        using MemoryStream stream = new(lengthPrefix);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task ConnectionClosedBeforeCompleteMessage_IsRejected()
    {
        byte[] lengthPrefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, 100);
        using MemoryStream stream = new([.. lengthPrefix, 1, 2, 3]);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }
}
