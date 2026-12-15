namespace DnsGuardian.Core.About;

/// <summary>One document the About block on Settings names, with where it is published.</summary>
/// <param name="Name">The words shown, such as "Privacy policy".</param>
/// <param name="Address">The web address, or empty while the document is not published.</param>
public sealed record PublishedAddress(string Name, string Address);

/// <summary>
/// The web addresses the About block on Settings links to: the privacy policy, the terms
/// of use, the license agreement and the source code.
/// </summary>
/// <remarks>
/// <para>
/// SECURITY: these are fixed values compiled into the app. They are never read from a
/// file, a setting, the registry or anything a user or another program can supply, so
/// nothing but a new build can change where a link leads. The app opens an address only
/// when the user selects its link, and contacts none of them by itself.
/// </para>
/// <para>
/// Each is empty until an address is chosen for its document, and the app shows the name
/// followed by "(not published yet)" in place of a link until then. The privacy policy and terms of use are set
/// ahead of their pages being reachable (the repository is private and the page is not yet on
/// main), so a set address does not prove a page opens. A Store release must not ship with one
/// empty: <c>build/Assert-PublishedAddresses.ps1</c> reads this file and refuses.
/// Keep each value on one line, as the script reads them.
/// </para>
/// </remarks>
public static class PublishedAddresses
{
    /// <summary>The privacy policy. The Store requires one for a desktop app.</summary>
    public static string PrivacyPolicy { get; } = "https://github.com/bogdano2/dns-guardian/blob/main/docs/privacy-policy.md";

    /// <summary>The terms of use.</summary>
    public static string TermsOfUse { get; } = "https://github.com/bogdano2/dns-guardian/blob/main/docs/terms-of-use.md";

    /// <summary>The license agreement: the repository's LICENSE file, GPL-3.0-only.</summary>
    public static string LicenseAgreement { get; } = "https://github.com/bogdano2/dns-guardian/blob/main/LICENSE";

    /// <summary>The source code: the public repository's page.</summary>
    public static string SourceCode { get; } = "https://github.com/bogdano2/dns-guardian";

    /// <summary>What the About block says in place of the four names while none has an address.</summary>
    public const string NoneIsPublishedSentence = "Privacy policy, Terms of use, License agreement and Source code: not published yet.";

    /// <summary>The four documents, in the order the About block shows them.</summary>
    public static IReadOnlyList<PublishedAddress> All { get; } =
    [
        new("Privacy policy", PrivacyPolicy),
        new("Terms of use", TermsOfUse),
        new("License agreement", LicenseAgreement),
        new("Source code", SourceCode),
    ];

    /// <summary>
    /// The address as a link, or null when the document is not published. Only an
    /// absolute https address is a link: anything else is treated as not published, so
    /// that a mistyped value can never make the app open something other than a web page.
    /// </summary>
    public static Uri? FindLink(PublishedAddress publishedAddress)
    {
        ArgumentNullException.ThrowIfNull(publishedAddress);

        return Uri.TryCreate(publishedAddress.Address, UriKind.Absolute, out Uri? link) && link.Scheme == Uri.UriSchemeHttps
            ? link
            : null;
    }

    /// <summary>The names of the documents that have no link yet. Empty when all are published.</summary>
    public static IReadOnlyList<string> FindNotPublished(IEnumerable<PublishedAddress> publishedAddresses)
    {
        ArgumentNullException.ThrowIfNull(publishedAddresses);

        return publishedAddresses
            .Where(publishedAddress => FindLink(publishedAddress) is null)
            .Select(publishedAddress => publishedAddress.Name)
            .ToList();
    }
}
