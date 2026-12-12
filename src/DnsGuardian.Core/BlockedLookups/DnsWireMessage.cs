using System.Buffers.Binary;
using System.Text;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>
/// One Extended DNS Error a DNS server attached to its answer (RFC 8914).
/// </summary>
/// <param name="InfoCode">The code that says why, for example 17 for "Filtered".</param>
/// <param name="ExtraText">
/// Free text from the server, exactly as received. UNTRUSTED: it comes from the network
/// and must go through <see cref="ExtraTextSanitizer"/> before it is shown.
/// </param>
public sealed record ExtendedDnsError(ushort InfoCode, string ExtraText);

/// <summary>What DNS Guardian reads from a DNS answer in wire format. Nothing of the answer's records is kept.</summary>
/// <param name="TransactionId">The identifier the answer echoes from its query.</param>
/// <param name="IsResponse">True when the message is an answer, not a query.</param>
/// <param name="ResponseCode">The response code, with the upper bits an OPT record adds. 3 is "no such name" (NXDOMAIN).</param>
/// <param name="IsRecursionAvailable">The header's "recursion available" bit.</param>
/// <param name="AnswerCount">How many records the answer section announces.</param>
/// <param name="AuthorityCount">How many records the authority section announces.</param>
/// <param name="HasOptRecord">True when the answer carries an OPT record (EDNS0, RFC 6891).</param>
/// <param name="ExtendedErrors">Every Extended DNS Error in the OPT record, in order.</param>
public sealed record DnsWireResponse(
    ushort TransactionId,
    bool IsResponse,
    int ResponseCode,
    bool IsRecursionAvailable,
    int AnswerCount,
    int AuthorityCount,
    bool HasOptRecord,
    IReadOnlyList<ExtendedDnsError> ExtendedErrors);

/// <summary>
/// Writes one DNS question and reads the few parts of a DNS answer that the block check
/// needs, in the wire format of RFC 1035. Pure: no network, no state.
/// </summary>
/// <remarks>
/// <para>
/// Why DNS Guardian has this at all: Windows tells an application only that a name does
/// not exist. Whether a resolver withheld the answer on purpose is said in an Extended DNS
/// Error, which travels in the answer's OPT record, and Windows' ordinary lookup functions
/// do not hand that record to the caller. So the follow-up question is written and its
/// answer read here, byte by byte. No DNS library is used: the product keeps its
/// dependencies few, and what is needed is small.
/// </para>
/// <para>
/// SECURITY: an answer is untrusted input from the network. The reader never throws on a
/// malformed message, never reads outside the buffer, never follows a compression pointer
/// (it only steps over names), and bounds how much text it takes.
/// </para>
/// </remarks>
public static class DnsWireMessage
{
    /// <summary>The longest name the wire format can carry, written with dots and no final dot.</summary>
    public const int MaximumNameLength = 253;

    /// <summary>The longest single label of a name.</summary>
    public const int MaximumLabelLength = 63;

    /// <summary>The record type of the pseudo-record that carries EDNS0 options (RFC 6891).</summary>
    public const ushort OptRecordType = 41;

    /// <summary>The EDNS0 option that carries an Extended DNS Error (RFC 8914).</summary>
    public const ushort ExtendedDnsErrorOptionCode = 15;

    /// <summary>The response code "no such name".</summary>
    public const int NameDoesNotExistResponseCode = 3;

    /// <summary>
    /// The largest answer over UDP the question says it accepts. 1232 bytes is the size
    /// resolvers agreed on as safe from fragmentation (DNS Flag Day 2020). Over DNS over
    /// HTTPS, which is how the follow-up normally travels, it has no effect.
    /// </summary>
    private const ushort AdvertisedUdpPayloadSize = 1232;

    /// <summary>More text than this in one Extended DNS Error is cut off while reading.</summary>
    private const int MaximumExtraTextBytes = 512;

    private const int HeaderLength = 12;

    /// <summary>
    /// Writes a query with one question, recursion desired, and an empty OPT record. The
    /// OPT record is what makes a resolver that supports Extended DNS Errors send one.
    /// </summary>
    /// <param name="name">A name of ASCII labels, as <see cref="LookupName.TryNormalize"/> returns it.</param>
    /// <param name="queryType">The record type asked for, for example 1 for an IPv4 address.</param>
    /// <param name="transactionId">Any number; the answer echoes it.</param>
    /// <exception cref="ArgumentException">The name cannot be written in the wire format.</exception>
    public static byte[] EncodeQuery(string name, ushort queryType, ushort transactionId)
    {
        ArgumentNullException.ThrowIfNull(name);
        string[] labels = name.Split('.');
        if (name.Length is 0 or > MaximumNameLength || labels.Any(label => label.Length is 0 or > MaximumLabelLength || !Ascii.IsValid(label)))
        {
            throw new ArgumentException("The name cannot be written as a DNS question.", nameof(name));
        }

        // Header, the name as length-prefixed labels with the root's empty label, type and
        // class, then the OPT record: root name, type, payload size, four zero bytes for
        // "extended response code, version, flags", and a data length of zero.
        byte[] message = new byte[HeaderLength + name.Length + 2 + 4 + 11];
        Span<byte> writer = message;
        BinaryPrimitives.WriteUInt16BigEndian(writer, transactionId);
        BinaryPrimitives.WriteUInt16BigEndian(writer[2..], 0x0100); // a standard query, recursion desired
        BinaryPrimitives.WriteUInt16BigEndian(writer[4..], 1);      // one question
        BinaryPrimitives.WriteUInt16BigEndian(writer[10..], 1);     // one additional record: OPT
        int position = HeaderLength;
        foreach (string label in labels)
        {
            message[position++] = (byte)label.Length;
            position += Encoding.ASCII.GetBytes(label, writer[position..]);
        }

        message[position++] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(writer[position..], queryType);
        BinaryPrimitives.WriteUInt16BigEndian(writer[(position + 2)..], 1); // class IN
        position += 4;
        message[position++] = 0;
        BinaryPrimitives.WriteUInt16BigEndian(writer[position..], OptRecordType);
        BinaryPrimitives.WriteUInt16BigEndian(writer[(position + 2)..], AdvertisedUdpPayloadSize);
        return message;
    }

    /// <summary>
    /// Reads an answer. Returns null for anything that is not a well-formed DNS message;
    /// the caller then treats the name as not blocked.
    /// </summary>
    public static DnsWireResponse? TryParseResponse(ReadOnlySpan<byte> message)
    {
        if (message.Length < HeaderLength)
        {
            return null;
        }

        ushort flags = BinaryPrimitives.ReadUInt16BigEndian(message[2..]);
        int questionCount = BinaryPrimitives.ReadUInt16BigEndian(message[4..]);
        int answerCount = BinaryPrimitives.ReadUInt16BigEndian(message[6..]);
        int authorityCount = BinaryPrimitives.ReadUInt16BigEndian(message[8..]);
        int additionalCount = BinaryPrimitives.ReadUInt16BigEndian(message[10..]);

        int position = HeaderLength;
        for (int questionIndex = 0; questionIndex < questionCount; questionIndex++)
        {
            if (!TrySkipName(message, ref position) || position + 4 > message.Length)
            {
                return null;
            }

            position += 4; // type and class
        }

        int responseCode = flags & 0x000F;
        bool hasOptRecord = false;
        List<ExtendedDnsError> extendedErrors = [];
        for (int recordIndex = 0; recordIndex < answerCount + authorityCount + additionalCount; recordIndex++)
        {
            // Every record: name, type (2), class (2), time to live (4), data length (2), data.
            if (!TrySkipName(message, ref position) || position + 10 > message.Length)
            {
                return null;
            }

            ushort recordType = BinaryPrimitives.ReadUInt16BigEndian(message[position..]);
            uint timeToLive = BinaryPrimitives.ReadUInt32BigEndian(message[(position + 4)..]);
            int dataLength = BinaryPrimitives.ReadUInt16BigEndian(message[(position + 8)..]);
            position += 10;
            if (position + dataLength > message.Length)
            {
                return null;
            }

            if (recordType == OptRecordType)
            {
                // In an OPT record the "time to live" field is reused: its highest byte
                // holds the upper eight bits of the response code (RFC 6891, 6.1.3).
                hasOptRecord = true;
                responseCode |= (int)(timeToLive >> 24) << 4;
                if (!TryReadOptions(message.Slice(position, dataLength), extendedErrors))
                {
                    return null;
                }
            }

            position += dataLength;
        }

        return new DnsWireResponse(
            BinaryPrimitives.ReadUInt16BigEndian(message),
            IsResponse: (flags & 0x8000) != 0,
            responseCode,
            IsRecursionAvailable: (flags & 0x0080) != 0,
            answerCount,
            authorityCount,
            hasOptRecord,
            extendedErrors);
    }

    /// <summary>
    /// Steps over a name without reading it. A name is a run of length-prefixed labels
    /// that ends with a zero byte or with a two-byte pointer to an earlier name
    /// (compression, RFC 1035 section 4.1.4). The pointer is never followed, so a message
    /// whose pointers form a loop cannot keep the reader busy.
    /// </summary>
    private static bool TrySkipName(ReadOnlySpan<byte> message, ref int position)
    {
        while (position < message.Length)
        {
            byte length = message[position];
            if (length == 0)
            {
                position++;
                return true;
            }

            if ((length & 0xC0) == 0xC0)
            {
                position += 2;
                return position <= message.Length;
            }

            if ((length & 0xC0) != 0)
            {
                return false; // the two other bit patterns are reserved
            }

            position += 1 + length;
        }

        return false;
    }

    /// <summary>Reads the options of an OPT record: each is a code (2), a length (2) and that many bytes.</summary>
    private static bool TryReadOptions(ReadOnlySpan<byte> options, List<ExtendedDnsError> extendedErrors)
    {
        int position = 0;
        while (position < options.Length)
        {
            if (position + 4 > options.Length)
            {
                return false;
            }

            ushort optionCode = BinaryPrimitives.ReadUInt16BigEndian(options[position..]);
            int optionLength = BinaryPrimitives.ReadUInt16BigEndian(options[(position + 2)..]);
            position += 4;
            if (position + optionLength > options.Length)
            {
                return false;
            }

            if (optionCode == ExtendedDnsErrorOptionCode)
            {
                // An Extended DNS Error is its info code (2) and then text in UTF-8, which
                // may be empty and has no terminator. Fewer than two bytes is malformed.
                if (optionLength < 2)
                {
                    return false;
                }

                ReadOnlySpan<byte> extraText = options.Slice(position + 2, Math.Min(optionLength - 2, MaximumExtraTextBytes));
                extendedErrors.Add(new ExtendedDnsError(
                    BinaryPrimitives.ReadUInt16BigEndian(options[position..]),
                    Encoding.UTF8.GetString(extraText)));
            }

            position += optionLength;
        }

        return true;
    }
}
