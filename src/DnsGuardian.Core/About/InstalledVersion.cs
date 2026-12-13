namespace DnsGuardian.Core.About;

/// <summary>
/// The version of the installed package in words, for the About card on Settings and
/// the build line on Technical details. One place writes it, so the two cannot differ.
/// </summary>
public static class InstalledVersion
{
    /// <summary>
    /// The line the About card shows, such as "Version 0.1.1169.0": the four parts of
    /// the package's own version, as Windows shows them under Installed apps.
    /// </summary>
    /// <param name="major">The first part of the package version.</param>
    /// <param name="minor">The second part.</param>
    /// <param name="build">The third part, which tells one build from the next.</param>
    /// <param name="revision">The fourth part.</param>
    public static string Describe(ushort major, ushort minor, ushort build, ushort revision) =>
        $"Version {major}.{minor}.{build}.{revision}";
}
