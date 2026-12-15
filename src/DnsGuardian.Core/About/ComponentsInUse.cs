namespace DnsGuardian.Core.About;

/// <summary>One component from someone else that the app runs on, with the version in use.</summary>
/// <param name="Name">The component's name, such as "Windows App SDK".</param>
/// <param name="Version">The version as the component reports it, or null when it could not be read.</param>
public sealed record ComponentInUse(string Name, string? Version);

/// <summary>
/// The line on Technical details that names the components the app runs on, for
/// someone who reports a problem: the version of each is the one loaded now, which for
/// the Windows App SDK can differ from the one the app was built with, because Windows
/// updates that runtime by itself.
/// </summary>
public static class ComponentsInUse
{
    /// <summary>What stands in place of a version that could not be read.</summary>
    public const string VersionNotReported = "version not reported";

    /// <summary>
    /// Describes the components in one line, such as "Components in use: .NET 11.0.0,
    /// Windows App SDK 2.7.0, Windows Community Toolkit 8.3.261208."
    /// </summary>
    /// <param name="components">The components, in the order they are shown.</param>
    public static string Describe(IReadOnlyList<ComponentInUse> components)
    {
        ArgumentNullException.ThrowIfNull(components);
        return $"Components in use: {string.Join(", ", components.Select(DescribeOne))}.";
    }

    private static string DescribeOne(ComponentInUse component)
    {
        string version = TrimSourceRevision(component.Version);
        return version.Length > 0 ? $"{component.Name} {version}" : $"{component.Name} ({VersionNotReported})";
    }

    /// <summary>
    /// A version as its assembly states it can end with "+" and the revision of the
    /// source it was built from ("8.3.261208+a1b2c3"). That part names no release and
    /// is left out.
    /// </summary>
    private static string TrimSourceRevision(string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            return string.Empty;
        }

        int startOfRevision = version.IndexOf('+', StringComparison.Ordinal);
        return (startOfRevision < 0 ? version : version[..startOfRevision]).Trim();
    }
}
