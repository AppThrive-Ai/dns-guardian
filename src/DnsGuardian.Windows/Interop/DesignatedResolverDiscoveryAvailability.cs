namespace DnsGuardian.Windows.Interop;

/// <summary>
/// Whether this Windows has DDR (Discovery of Designated Resolvers), so that DNS Guardian
/// touches nothing about it on a Windows version that does not.
/// </summary>
internal static class DesignatedResolverDiscoveryAvailability
{
    /// <summary>
    /// The first Windows 11 build that has DDR. An older Windows may accept a structure
    /// version 4 call and ignore the DDR member, so a successful call alone is not proof
    /// that DDR exists; the build number is checked as well.
    /// </summary>
    /// <remarks>
    /// Windows 11 version 22H2 (build 22621). Confirm against docs/windows-dns.md,
    /// "Discovery of Designated Resolvers", before changing it.
    /// </remarks>
    internal const int FirstBuildWithDdr = 22621;

    /// <summary>True when the running Windows is at least <see cref="FirstBuildWithDdr"/>.</summary>
    internal static bool IsAvailableOnThisWindows => IsAvailableOnBuild(Environment.OSVersion.Version.Build);

    /// <summary>True when a Windows with this build number has DDR.</summary>
    internal static bool IsAvailableOnBuild(int windowsBuild) => windowsBuild >= FirstBuildWithDdr;
}
