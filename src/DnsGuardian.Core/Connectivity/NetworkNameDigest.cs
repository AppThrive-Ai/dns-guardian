using System.Security.Cryptography;
using System.Text;

namespace DnsGuardian.Core.Connectivity;

/// <summary>
/// A one-way digest of the name Windows saved for a network, used only to tell whether a
/// Wi-Fi network has been seen before.
/// </summary>
/// <remarks>
/// The name of a network says where a person has been, so it is never stored or shown:
/// the monitoring file keeps these digests and nothing else about the network (PRD
/// sections 14B and 23). Two networks that share a name count as one, which is also how
/// Windows remembers them.
/// </remarks>
public static class NetworkNameDigest
{
    /// <summary>The length of a digest in characters: SHA-256 as hexadecimal.</summary>
    public const int Length = 64;

    /// <summary>Digest of a network's saved name, or null when there is no name to digest.</summary>
    /// <param name="networkName">The name Windows saved for the network.</param>
    public static string? TryCompute(string? networkName)
    {
        if (string.IsNullOrWhiteSpace(networkName))
        {
            return null;
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(networkName.Trim().ToUpperInvariant()));
        return Convert.ToHexString(hash);
    }

    /// <summary>True for text that has the shape of a digest this class makes.</summary>
    public static bool IsDigest(string? text)
    {
        return text is { Length: Length } && text.All(character => character is (>= '0' and <= '9') or (>= 'A' and <= 'F'));
    }
}
