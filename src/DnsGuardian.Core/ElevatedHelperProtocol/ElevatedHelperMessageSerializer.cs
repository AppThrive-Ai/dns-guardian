using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>
/// Reads and writes helper protocol messages on a stream.
/// </summary>
/// <remarks>
/// Wire format: a 4-byte little-endian length followed by that many bytes of UTF-8 JSON.
/// The length is checked against <see cref="ElevatedHelperProtocolConstants.MaximumMessageSizeInBytes"/>
/// before any buffer is allocated. JSON members that the message type does not declare are
/// rejected, as are duplicate members, missing members, nulls, and enumeration values written
/// as numbers, so a request can never carry extra or ambiguous instructions.
/// </remarks>
public static class ElevatedHelperMessageSerializer
{
    private const int LengthPrefixSizeInBytes = sizeof(int);

    /// <summary>Writes one request.</summary>
    public static Task WriteRequestAsync(Stream stream, ElevatedHelperRequest request, CancellationToken cancellationToken)
    {
        byte[] messageBytes = JsonSerializer.SerializeToUtf8Bytes(request, ElevatedHelperJsonContext.Default.ElevatedHelperRequest);
        return WriteLengthPrefixedMessageAsync(stream, messageBytes, cancellationToken);
    }

    /// <summary>Writes one response.</summary>
    public static Task WriteResponseAsync(Stream stream, ElevatedHelperResponse response, CancellationToken cancellationToken)
    {
        byte[] messageBytes = JsonSerializer.SerializeToUtf8Bytes(response, ElevatedHelperJsonContext.Default.ElevatedHelperResponse);
        return WriteLengthPrefixedMessageAsync(stream, messageBytes, cancellationToken);
    }

    /// <summary>Reads one request.</summary>
    /// <exception cref="InvalidDataException">The message is oversized, truncated, or not a valid request.</exception>
    public static async Task<ElevatedHelperRequest> ReadRequestAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] messageBytes = await ReadLengthPrefixedMessageAsync(stream, cancellationToken).ConfigureAwait(false);
        return Deserialize(messageBytes, ElevatedHelperJsonContext.Default.ElevatedHelperRequest);
    }

    /// <summary>Reads one response.</summary>
    /// <exception cref="InvalidDataException">The message is oversized, truncated, or not a valid response.</exception>
    public static async Task<ElevatedHelperResponse> ReadResponseAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] messageBytes = await ReadLengthPrefixedMessageAsync(stream, cancellationToken).ConfigureAwait(false);
        return Deserialize(messageBytes, ElevatedHelperJsonContext.Default.ElevatedHelperResponse);
    }

    private static TMessage Deserialize<TMessage>(byte[] messageBytes, System.Text.Json.Serialization.Metadata.JsonTypeInfo<TMessage> messageTypeInfo)
        where TMessage : class
    {
        try
        {
            return JsonSerializer.Deserialize(messageBytes, messageTypeInfo)
                ?? throw new InvalidDataException("The message was empty.");
        }
        catch (JsonException jsonException)
        {
            throw new InvalidDataException("The message was not valid.", jsonException);
        }
    }

    private static async Task WriteLengthPrefixedMessageAsync(Stream stream, byte[] messageBytes, CancellationToken cancellationToken)
    {
        if (messageBytes.Length > ElevatedHelperProtocolConstants.MaximumMessageSizeInBytes)
        {
            throw new InvalidDataException("The message exceeds the maximum allowed size.");
        }

        byte[] lengthPrefix = new byte[LengthPrefixSizeInBytes];
        BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, messageBytes.Length);

        await stream.WriteAsync(lengthPrefix, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(messageBytes, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadLengthPrefixedMessageAsync(Stream stream, CancellationToken cancellationToken)
    {
        byte[] lengthPrefix = new byte[LengthPrefixSizeInBytes];
        await ReadExactlyOrThrowAsync(stream, lengthPrefix, cancellationToken).ConfigureAwait(false);

        int messageLength = BinaryPrimitives.ReadInt32LittleEndian(lengthPrefix);
        if (messageLength <= 0 || messageLength > ElevatedHelperProtocolConstants.MaximumMessageSizeInBytes)
        {
            throw new InvalidDataException("The message length is outside the allowed range.");
        }

        byte[] messageBytes = new byte[messageLength];
        await ReadExactlyOrThrowAsync(stream, messageBytes, cancellationToken).ConfigureAwait(false);
        return messageBytes;
    }

    private static async Task ReadExactlyOrThrowAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
    {
        try
        {
            await stream.ReadExactlyAsync(buffer, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException endOfStreamException)
        {
            throw new InvalidDataException("The peer closed the connection before sending a complete message.", endOfStreamException);
        }
    }
}

/// <summary>
/// Source-generated JSON metadata for the protocol messages. Source generation avoids
/// reflection, which keeps the elevated helper small and its behavior statically visible.
/// </summary>
[JsonSourceGenerationOptions(
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    AllowDuplicateProperties = false,
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true)]
[JsonSerializable(typeof(ElevatedHelperRequest))]
[JsonSerializable(typeof(ElevatedHelperResponse))]
internal sealed partial class ElevatedHelperJsonContext : JsonSerializerContext
{
}

/// <summary>
/// Reads and writes <see cref="ElevatedHelperOperation"/> by name only. A number in place of
/// a name is rejected, so the set of accepted operations is exactly the named values.
/// </summary>
internal sealed class ElevatedHelperOperationJsonConverter()
    : JsonStringEnumConverter<ElevatedHelperOperation>(namingPolicy: null, allowIntegerValues: false);

/// <summary>Reads and writes <see cref="ElevatedHelperOutcome"/> by name only.</summary>
internal sealed class ElevatedHelperOutcomeJsonConverter()
    : JsonStringEnumConverter<ElevatedHelperOutcome>(namingPolicy: null, allowIntegerValues: false);
