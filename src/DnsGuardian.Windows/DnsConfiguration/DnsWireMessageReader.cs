using System.Text;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Reads the text records out of a DNS reply as it travelled (RFC 1035 message format),
/// which is what <c>DnsQueryRaw</c> hands back. Strict: a reply that is cut short, loops,
/// or is not shaped as the standard says is read as no reply, never guessed at.
/// </summary>
internal static class DnsWireMessageReader
{
    private const int HeaderLength = 12;
    private const ushort TypeText = 16;
    private const int ResponseCodeNameError = 3;

    // More than any honest reply holds. A bound on what is read out of a reply.
    private const int MaximumRecordCount = 16;
    private const int MaximumStringCountPerRecord = 8;

    /// <summary>
    /// Reads a reply to a question for text records. A reply with the response code
    /// "name error" is <see cref="DnsTestLookupOutcome.NameDoesNotExist"/>; so is one that
    /// answers with no text record, as <c>DnsQuery</c> reports it. Any other response code,
    /// or a malformed reply, is <see cref="DnsTestLookupResult.NoReply"/>.
    /// </summary>
    internal static DnsTestLookupResult ReadTextReply(ReadOnlySpan<byte> message)
    {
        if (message.Length < HeaderLength || (message[2] & 0x80) == 0)
        {
            return DnsTestLookupResult.NoReply;
        }

        int responseCode = message[3] & 0x0F;
        if (responseCode == ResponseCodeNameError)
        {
            return new DnsTestLookupResult(DnsTestLookupOutcome.NameDoesNotExist, []);
        }

        if (responseCode != 0)
        {
            return DnsTestLookupResult.NoReply;
        }

        int questionCount = (message[4] << 8) | message[5];
        int answerCount = (message[6] << 8) | message[7];
        int position = HeaderLength;
        for (int question = 0; question < questionCount; question++)
        {
            if (!TrySkipName(message, ref position) || position + 4 > message.Length)
            {
                return DnsTestLookupResult.NoReply;
            }

            position += 4;
        }

        List<IReadOnlyList<string>> textRecords = [];
        for (int answer = 0; answer < answerCount && textRecords.Count < MaximumRecordCount; answer++)
        {
            if (!TrySkipName(message, ref position) || position + 10 > message.Length)
            {
                return DnsTestLookupResult.NoReply;
            }

            int type = (message[position] << 8) | message[position + 1];
            int dataLength = (message[position + 8] << 8) | message[position + 9];
            position += 10;
            if (position + dataLength > message.Length)
            {
                return DnsTestLookupResult.NoReply;
            }

            if (type == TypeText && TryReadStrings(message.Slice(position, dataLength)) is { Count: > 0 } strings)
            {
                textRecords.Add(strings);
            }

            position += dataLength;
        }

        return textRecords.Count > 0
            ? new DnsTestLookupResult(DnsTestLookupOutcome.Answered, textRecords)
            : new DnsTestLookupResult(DnsTestLookupOutcome.NameDoesNotExist, []);
    }

    // A name is labels ending in a zero byte, or a pointer (two bytes, top two bits set)
    // that ends it. The name itself is not needed, only where it ends.
    private static bool TrySkipName(ReadOnlySpan<byte> message, ref int position)
    {
        while (true)
        {
            if (position >= message.Length)
            {
                return false;
            }

            int first = message[position];
            if (first == 0)
            {
                position++;
                return true;
            }

            if ((first & 0xC0) == 0xC0)
            {
                position += 2;
                return position <= message.Length;
            }

            if ((first & 0xC0) != 0)
            {
                return false;
            }

            position += 1 + first;
        }
    }

    private static List<string>? TryReadStrings(ReadOnlySpan<byte> data)
    {
        List<string> strings = [];
        int position = 0;
        while (position < data.Length && strings.Count < MaximumStringCountPerRecord)
        {
            int length = data[position++];
            if (position + length > data.Length)
            {
                return null;
            }

            strings.Add(Encoding.UTF8.GetString(data.Slice(position, length)));
            position += length;
        }

        return strings;
    }
}
