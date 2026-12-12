namespace DnsGuardian.Windows.BlockedLookups;

/// <summary>
/// The fixed values of the one tracing session DNS Guardian uses to learn that a lookup
/// ended in "no such name". Compiled in: nothing here can be chosen at run time.
/// </summary>
public static class DnsLookupEventTracing
{
    /// <summary>
    /// The identifier of DNS Guardian's own tracing session. Windows checks the right to
    /// start, read and stop a session against the permissions kept for this identifier,
    /// so the permission the helper grants reaches this one session and no other.
    /// </summary>
    public static readonly Guid SessionIdentifier = new("285d2b29-2e00-4c51-a2c0-2a9c8d8d6704");

    /// <summary>
    /// The session's name. Descriptive, as Microsoft asks, so that whoever lists the
    /// sessions on a PC can tell whose it is. There is never more than one.
    /// </summary>
    public const string SessionName = "AppThrive DNS Guardian blocked-lookup notifications";

    /// <summary>The provider "Microsoft-Windows-DNS-Client", the only one the session enables.</summary>
    public static readonly Guid DnsClientProviderIdentifier = new("1c95126e-7eea-49a9-a3fe-a378b03ddb4d");

    /// <summary>
    /// The provider's event "DNS query is completed for the name …", the only event the
    /// session lets through. Its fields, in order: QueryName (text), QueryType (32 bits),
    /// QueryOptions (64 bits), QueryStatus (32 bits), QueryResults (text).
    /// </summary>
    public const ushort QueryCompletedEventId = 3008;

    /// <summary>The status of a completed query whose name does not exist (DNS_ERROR_RCODE_NAME_ERROR).</summary>
    public const uint NameDoesNotExistStatus = 9003;
}
