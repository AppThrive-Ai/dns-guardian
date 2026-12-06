using System.Buffers.Binary;
using System.Text;
using DnsGuardian.Core.ElevatedHelperProtocol;
using Xunit;

namespace DnsGuardian.Core.Tests;

public sealed class ElevatedHelperMessageSerializerTests
{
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
        ElevatedHelperRequest originalRequest = new(1, Guid.NewGuid(), ElevatedHelperOperation.ReportHelperStatus);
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
    public async Task RequestWithUndeclaredExtraMember_IsRejected()
    {
        string requestWithExtraMember =
            """{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ReportHelperStatus","CommandLine":"cmd.exe"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithExtraMember);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Fact]
    public async Task RequestWithUnknownOperationName_IsRejected()
    {
        string requestWithUnknownOperation =
            """{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"RunPowerShell"}""";
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestWithUnknownOperation);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
    }

    [Theory]
    // An operation written as a number instead of a name.
    [InlineData("""{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":1}""")]
    [InlineData("""{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":9999}""")]
    [InlineData("""{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"1"}""")]
    // The same member twice: which one wins must never be a question.
    [InlineData("""{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11","Operation":"ReportHelperStatus","Operation":"ReportHelperStatus"}""")]
    // A member left out.
    [InlineData("""{"ProtocolVersion":1,"RequestId":"6f1d2c0a-5a51-4a0e-9a53-0d5b6f0f5a11"}""")]
    [InlineData("""{"ProtocolVersion":1,"Operation":"ReportHelperStatus"}""")]
    public async Task RequestThatIsAmbiguousOrIncomplete_IsRejected(string requestText)
    {
        using MemoryStream stream = CreateStreamWithLengthPrefixedText(requestText);

        await Assert.ThrowsAsync<InvalidDataException>(() => ElevatedHelperMessageSerializer.ReadRequestAsync(stream, TestCancellationToken));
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
