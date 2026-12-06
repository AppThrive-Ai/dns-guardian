namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>Fixed values shared by the app and the elevated helper.</summary>
public static class ElevatedHelperProtocolConstants
{
    /// <summary>
    /// Incremented whenever the message shape changes. The app and helper ship in the same
    /// package, so a mismatch indicates a broken or tampered installation and is rejected.
    /// </summary>
    public const int CurrentProtocolVersion = 1;

    /// <summary>
    /// Upper bound for one serialized message. Messages are small; the limit stops a
    /// misbehaving peer from making the elevated helper allocate unbounded memory.
    /// </summary>
    public const int MaximumMessageSizeInBytes = 64 * 1024;

    /// <summary>How long either side waits for the other before giving up.</summary>
    public static readonly TimeSpan PeerResponseTimeout = TimeSpan.FromSeconds(30);

    /// <summary>The helper's executable file name, located next to the app's own executable.</summary>
    public const string HelperExecutableFileName = "DnsGuardian.ElevatedHelper.exe";

    /// <summary>
    /// Prefix of the one-time named pipe. The suffix is a random GUID generated per launch.
    /// </summary>
    public const string PipeNamePrefix = "DnsGuardian.ElevatedHelper.";
}
