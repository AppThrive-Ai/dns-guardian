namespace DnsGuardian.Core.ManagedEnvironment;

/// <summary>Whether this PC is joined to an Active Directory domain.</summary>
public enum DomainJoinState
{
    /// <summary>Windows could not say. Never treated as joined or as not joined.</summary>
    Unknown = 0,

    /// <summary>The PC is not joined to a domain.</summary>
    NotJoined = 1,

    /// <summary>The PC is joined to a domain, as PCs run by an organization usually are.</summary>
    Joined = 2,
}

/// <summary>Whether this PC or its user is connected to Microsoft Entra ID.</summary>
public enum EntraJoinState
{
    /// <summary>Windows could not say. Never treated as joined or as not joined.</summary>
    Unknown = 0,

    /// <summary>Neither the PC nor the user is connected.</summary>
    NotJoined = 1,

    /// <summary>
    /// A work or school account was added to this PC. Common on personal PCs too, so on its
    /// own it does not show that an organization runs the PC.
    /// </summary>
    WorkAccountRegistered = 2,

    /// <summary>The PC itself is joined, as PCs run by an organization are.</summary>
    DeviceJoined = 3,
}

/// <summary>
/// What Windows reports about whether an organization manages this PC or its DNS
/// (PRD section 16). Read-only facts with no verdict.
/// </summary>
/// <remarks>
/// Nothing here identifies the organization: no domain name, tenant, or account name is
/// read into this record, because the assessment does not need them.
/// </remarks>
/// <param name="DomainJoinState">Active Directory domain membership.</param>
/// <param name="EntraJoinState">Microsoft Entra ID join state.</param>
/// <param name="IsEnrolledInDeviceManagement">
/// True when the PC is enrolled in device management (such as Microsoft Intune), false when
/// it is not, null when Windows could not say.
/// </param>
/// <param name="PolicyNameResolutionRuleCount">
/// The number of name-resolution rules (the Name Resolution Policy Table) set by policy.
/// Such rules send lookups for chosen names to chosen DNS servers.
/// </param>
/// <param name="LocalNameResolutionRuleCount">
/// The number of name-resolution rules set on this PC other than by policy. VPN products
/// add these as well as organizations.
/// </param>
/// <param name="HasPolicyDnsClientSettings">
/// True when policy sets DNS servers, a DNS suffix search list or a primary DNS suffix for
/// this PC.
/// </param>
public sealed record ManagedEnvironmentSignals(
    DomainJoinState DomainJoinState,
    EntraJoinState EntraJoinState,
    bool? IsEnrolledInDeviceManagement,
    int PolicyNameResolutionRuleCount,
    int LocalNameResolutionRuleCount,
    bool HasPolicyDnsClientSettings)
{
    /// <summary>Nothing could be read. Gives no indication either way.</summary>
    public static ManagedEnvironmentSignals NothingKnown { get; } =
        new(DomainJoinState.Unknown, EntraJoinState.Unknown, null, 0, 0, false);
}

/// <summary>Reads <see cref="ManagedEnvironmentSignals"/> from Windows.</summary>
/// <remarks>
/// A real operating-system boundary, replaced by a test double in unit tests.
/// Implementations are read-only, need no elevation, and contact nothing on the network.
/// </remarks>
public interface IManagedEnvironmentReader
{
    /// <summary>Reads the signals now. A signal that cannot be read is reported as unknown, never guessed.</summary>
    ManagedEnvironmentSignals ReadSignals();
}
