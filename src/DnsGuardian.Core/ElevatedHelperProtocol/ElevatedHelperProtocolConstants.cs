namespace DnsGuardian.Core.ElevatedHelperProtocol;

/// <summary>Fixed values shared by the app and the elevated helper.</summary>
public static class ElevatedHelperProtocolConstants
{
    /// <summary>
    /// Incremented whenever the message shape changes. The app and helper ship in the same
    /// package, so a mismatch indicates a broken or tampered installation and is rejected.
    /// </summary>
    public const int CurrentProtocolVersion = 3;

    /// <summary>
    /// Upper bound for one serialized message. Messages are small; the limit stops a
    /// misbehaving peer from making the elevated helper allocate unbounded memory.
    /// </summary>
    public const int MaximumMessageSizeInBytes = 64 * 1024;

    /// <summary>How long either side waits for the other's next message before giving up.</summary>
    public static readonly TimeSpan PeerResponseTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// How long the app waits for the helper's first answer when the helper may be showing
    /// its confirmation window for a provider the user added. If the window is answered
    /// later than this, the app has stopped listening and the helper puts any change back.
    /// </summary>
    public static readonly TimeSpan AdministratorConfirmationTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// How long the helper waits, after changing settings, to be told whether to keep them.
    /// When the time runs out the helper puts the previous settings back by itself, so a
    /// change is never left unconfirmed because the app stopped.
    /// </summary>
    public static readonly TimeSpan HelperDecisionTimeout = TimeSpan.FromSeconds(60);

    /// <summary>
    /// The longest the app may take to decide. Shorter than <see cref="HelperDecisionTimeout"/>
    /// so the app's decision always reaches a helper that is still waiting for it.
    /// </summary>
    public static readonly TimeSpan AppDecisionDeadline = TimeSpan.FromSeconds(40);

    /// <summary>The helper's executable file name, located next to the app's own executable.</summary>
    public const string HelperExecutableFileName = "DnsGuardian.ElevatedHelper.exe";

    /// <summary>
    /// Prefix of the one-time named pipe. The suffix is a random GUID generated per launch.
    /// </summary>
    public const string PipeNamePrefix = "DnsGuardian.ElevatedHelper.";
}
