using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Quad9Test;

namespace DnsGuardian.Core.Home;

/// <summary>Which of Home's two actions a recommendation card carries.</summary>
public enum HomeRecommendationAction
{
    /// <summary>The button <c>Use Quad9</c>.</summary>
    UseQuad9 = 0,

    /// <summary>The button <c>Use Windows Defaults</c>, without Internet access when DNS servers are set by hand.</summary>
    UseAutomaticDns = 1,
}

/// <summary>
/// The one card on Home that holds an action together with its reason (request 17,
/// part B): a title, a description, and the button at the right. Before request 17 the
/// button stood at the top right of the header and its reason at the lower left.
/// </summary>
/// <param name="Title">The card's title.</param>
/// <param name="Description">Why, and what happens: Windows asks first, and the change can be undone.</param>
/// <param name="Action">Which button the card carries.</param>
/// <param name="IsRecommended">
/// True when the card carries the tag <c>Recommended</c> and its button is the filled
/// one: in DNS Not Secured and DNS Partly Secured, unless the change is confirmed first
/// (signs of an organization or a VPN, or a rule for every name). The app does not
/// recommend a change it will first question.
/// </param>
/// <param name="IsAfterTheStrip">
/// True in DNS via VPN and DNS via Rule: the card then comes after the strip, which
/// shows what is asked first; the card is about what is asked after that.
/// </param>
public sealed record HomeRecommendation(
    string Title,
    string Description,
    HomeRecommendationAction Action,
    bool IsRecommended,
    bool IsAfterTheStrip);

/// <summary>
/// Writes Home's recommendation card. Pure: it restates what Home already knows and
/// decides nothing about when or how DNS is changed.
/// </summary>
public static class HomeRecommendationDescriber
{
    /// <summary>The tag on a recommended choice, here and on the DNS options page.</summary>
    public const string RecommendedTag = "Recommended";

    /// <summary>The ordinary title in DNS Not Secured.</summary>
    public const string EncryptYourLookupsWithQuad9 = "Encrypt your lookups with Quad9";

    /// <summary>The ordinary description in DNS Not Secured.</summary>
    public const string OrdinaryDescription = "A free DNS service run by a non-profit. Windows asks you first, and you can undo it.";

    /// <summary>The title when Quad9's test says Quad9 already answers through the router.</summary>
    public const string SetQuad9OnThisPcToo = "Set Quad9 on this PC too";

    /// <summary>The title in DNS Partly Secured, where setting Quad9 turns the unencrypted fallback off.</summary>
    public const string RequireEncryptionWithQuad9 = "Require encryption with Quad9";

    /// <summary>The title of the card with <c>Use Windows Defaults</c>, without Internet access.</summary>
    public const string UseThisNetworksOwnDns = "Use this network's own DNS";

    /// <summary>What a button that sets Quad9 through a VPN or a rule leaves as it is.</summary>
    private const string TheVpnIsStillAskedFirst = "The VPN is still asked first.";

    private const string TheRuleIsStillAskedFirst = "The rule is still asked first.";

    /// <summary>
    /// The card for what Home shows, or null when Home offers no action: in DNS
    /// Secured, without Internet access unless DNS servers are set by hand, and
    /// wherever <c>Use Quad9</c> would not change the state.
    /// </summary>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="testReport">The result of Quad9's test made for this observation, or null when there is none.</param>
    /// <param name="isChangeConfirmedFirst">True when the app asks for confirmation before it sets Quad9.</param>
    public static HomeRecommendation? Describe(HomeSummary homeSummary, Quad9TestReport? testReport, bool isChangeConfirmedFirst)
    {
        ArgumentNullException.ThrowIfNull(homeSummary);

        if (homeSummary.OffersUseAutomaticDns)
        {
            return new HomeRecommendation(
                UseThisNetworksOwnDns,
                homeSummary.SecondaryLine,
                HomeRecommendationAction.UseAutomaticDns,
                IsRecommended: false,
                IsAfterTheStrip: false);
        }

        if (!homeSummary.OffersUseQuad9)
        {
            return null;
        }

        string whatItDoes = $"{homeSummary.UseQuad9Note} {HomeDescriber.UseQuad9SecondLine}".Trim();

        // Something else is asked first. The card is about the person's own
        // connection, which is asked after it, and never the recommended action.
        if (homeSummary.StateAtTheTop is DnsProtectionState.DnsViaVpn or DnsProtectionState.DnsViaRule)
        {
            bool isVpn = homeSummary.StateAtTheTop == DnsProtectionState.DnsViaVpn;
            HomeEvidenceRow? ownConnection = homeSummary.EvidenceRows.FirstOrDefault(row =>
                row.Group == HomeConnectionGroup.WifiAndEthernet && row.LineKind != EvidenceLineKind.EncryptionRequired);
            string connectionName = ownConnection?.ConnectionName ?? "Your connection";
            bool mayFallBack = homeSummary.State == DnsProtectionState.DnsPartlySecured;

            // "Asked second" only behind a VPN, where Microsoft's stated order supports
            // it. Beside a rule the connection carries no number in the strip either:
            // what Windows does when a rule's servers do not answer is not documented.
            string title = (isVpn, mayFallBack) switch
            {
                (true, false) => $"{connectionName} is asked second, without encryption",
                (true, true) => $"{connectionName} is asked second, and may fall back to unencrypted DNS",
                (false, false) => $"{connectionName} is set without encryption",
                (false, true) => $"{connectionName} may fall back to unencrypted DNS",
            };
            string stillAskedFirst = isVpn ? TheVpnIsStillAskedFirst : TheRuleIsStillAskedFirst;
            string description = mayFallBack
                ? $"{homeSummary.UseQuad9Note} {stillAskedFirst} {HomeDescriber.UseQuad9SecondLine}"
                : $"You can set Quad9 on it. {stillAskedFirst} {HomeDescriber.UseQuad9SecondLine}";
            return new HomeRecommendation(title, description, HomeRecommendationAction.UseQuad9, IsRecommended: false, IsAfterTheStrip: true);
        }

        bool isRecommended = !isChangeConfirmedFirst;
        if (homeSummary.State == DnsProtectionState.DnsPartlySecured)
        {
            return new HomeRecommendation(RequireEncryptionWithQuad9, whatItDoes, HomeRecommendationAction.UseQuad9, isRecommended, IsAfterTheStrip: false);
        }

        if (LookupPathDescriber.DescribeUseQuad9WhenQuad9AlreadyAnswers(homeSummary, testReport) is string whenQuad9AlreadyAnswers)
        {
            return new HomeRecommendation(SetQuad9OnThisPcToo, whenQuad9AlreadyAnswers, HomeRecommendationAction.UseQuad9, isRecommended, IsAfterTheStrip: false);
        }

        // Where setting Quad9 replaces a provider or a server set by hand, the card
        // says so, as the line under the button did; otherwise the ordinary words.
        bool isOrdinary = homeSummary.UseQuad9Note == HomeDescriber.WhatUseQuad9UsuallyDoes;
        return new HomeRecommendation(
            EncryptYourLookupsWithQuad9,
            isOrdinary ? OrdinaryDescription : whatItDoes,
            HomeRecommendationAction.UseQuad9,
            isRecommended,
            IsAfterTheStrip: false);
    }
}
