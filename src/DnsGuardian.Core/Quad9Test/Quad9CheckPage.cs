namespace DnsGuardian.Core.Quad9Test;

/// <summary>
/// The words around the link to Quad9's own check page, on.quad9.net (request 17, parts
/// F and H). The page is opened in the person's browser only when the link is pressed;
/// DNS Guardian makes no request to it. Pure text: nothing is read here.
/// </summary>
/// <remarks>
/// The app cannot see what a browser does with DNS, and it does not look: it reads no
/// file of a browser, no setting or policy of one, does not list browsers, and never
/// starts one by the path of its program. The only thing known of the browser is the
/// name Windows gives for the app that opens web addresses.
/// </remarks>
public static class Quad9CheckPage
{
    /// <summary>The page's address. Opened through the Windows launcher, never fetched by the app.</summary>
    public static Uri Address { get; } = new("https://on.quad9.net/");

    /// <summary>The link's text.</summary>
    public const string LinkText = "See Quad9's own check page";

    /// <summary>The second link on Details: the same address through Windows' Open with chooser.</summary>
    public const string TryAnotherBrowserLinkText = "Try another browser";

    /// <summary>
    /// The last line of the card on Details: what it means when the page and the app's
    /// own test disagree.
    /// </summary>
    public const string WhatANoMeans =
        "If that page says No while DNS Guardian says Quad9 answered, that browser is not using Windows' DNS. Look for \"secure DNS\" or \"DNS over HTTPS\" in its settings.";

    /// <summary>
    /// True when the link is shown: only when the app's own test says Quad9 answered,
    /// by any protocol. When another service answered or the test gave no result, the
    /// page would only say "No", which the app already knows.
    /// </summary>
    /// <param name="testReport">The result of Quad9's test made for the settings as they are, or null.</param>
    public static bool IsLinkShown(Quad9TestReport? testReport)
    {
        return testReport?.Outcome is Quad9TestOutcome.AnsweredOverDnsOverHttps
            or Quad9TestOutcome.AnsweredOverDnsOverTls
            or Quad9TestOutcome.AnsweredOverDnsCrypt
            or Quad9TestOutcome.AnsweredOverPlainDns
            or Quad9TestOutcome.AnsweredNotRecognized;
    }

    /// <summary>What follows the link: where the page opens.</summary>
    /// <param name="browserName">The name Windows gives for the app that opens web addresses, or null when none could be read.</param>
    public static string DescribeWhereItOpens(string? browserName)
    {
        return string.IsNullOrWhiteSpace(browserName)
            ? "Opens on.quad9.net in your browser."
            : $"Opens on.quad9.net in {browserName.Trim()}.";
    }

    /// <summary>
    /// The caution under the link. Quad9's page itself names Firefox and Brave as a
    /// reason for a "No": they "are configured to use Cloudflare by default for DNS in
    /// some countries" (https://on.quad9.net/, read 2026-12-11). For any other
    /// browser, and when no name could be read, the general caution.
    /// </summary>
    /// <remarks>
    /// The name is matched only to choose between two cautions about a web page's
    /// answer. Nothing about the state, the path a lookup takes or any change of DNS
    /// depends on it.
    /// </remarks>
    /// <param name="browserName">The name Windows gives for the app that opens web addresses, or null when none could be read.</param>
    public static string DescribeCaution(string? browserName)
    {
        if (string.IsNullOrWhiteSpace(browserName))
        {
            return "That page shows what your browser uses. A browser with its own secure DNS setting, or a VPN, can show a different answer from Windows.";
        }

        string name = browserName.Trim();
        bool usesItsOwnDnsServiceByDefault = name.Contains("Firefox", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Brave", StringComparison.OrdinalIgnoreCase);
        return usesItsOwnDnsServiceByDefault
            ? $"{name} can use its own DNS service by default. If the page says No, look at DNS over HTTPS in {name}'s settings."
            : $"That page shows what {name} uses. A browser with its own secure DNS setting, or a VPN, can show a different answer from Windows.";
    }
}
