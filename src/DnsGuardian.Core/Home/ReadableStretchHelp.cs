using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.Home;

/// <summary>Which of the panel's four cases the eye on a readable stretch opens.</summary>
public enum ReadableStretchCase
{
    /// <summary>Home offers <c>Secure my DNS</c>: three steps that end in the app's own check.</summary>
    UseQuad9Steps = 0,

    /// <summary>Signs of an organization or a VPN, or a rule for every name: the steps, with a caution first and a plain <c>Secure my DNS</c> that asks first.</summary>
    OrganizationOrVpn = 1,

    /// <summary>Quad9 is set on another connection, yet this one still uses its own DNS setting and sends lookups unencrypted.</summary>
    Quad9SetOnAnotherConnection = 2,

    /// <summary>A DNS change is running: its own message, and no button.</summary>
    ChangeRunning = 3,

    /// <summary>Home does not offer <c>Secure my DNS</c> now: the panel says who can read here and where to look.</summary>
    NothingToPress = 4,
}

/// <summary>What the window knows that the panel's words depend on, and Home's own choice of action.</summary>
/// <param name="IsUseQuad9OfferedOnHome">True when Home shows <c>Secure my DNS</c> now, so the panel may carry the same button.</param>
/// <param name="IsUseQuad9Recommended">True when Home draws that button in the accent: the change is not confirmed first.</param>
/// <param name="SignsFound">The signs of an organization, one sentence each, as <c>OrganizationManagementDescriber.DescribeFinding</c> words them.</param>
/// <param name="ChangeInProgress">Words for the step a running change is at, or null when none runs.</param>
public sealed record ReadableStretchSituation(
    bool IsUseQuad9OfferedOnHome,
    bool IsUseQuad9Recommended,
    IReadOnlyList<string> SignsFound,
    string? ChangeInProgress)
{
    /// <summary>A PC with nothing running, Home offering <c>Secure my DNS</c> as the recommended action, and no signs.</summary>
    public static ReadableStretchSituation Ordinary { get; } = new(true, true, [], null);
}

/// <summary>
/// What the eye on a row's first readable stretch shows when the person presses it: who can
/// read and record a lookup there, and how to encrypt it on this PC, as one of five cases
/// (lesson A of the Mac app's, as decision 178). The window only draws what is chosen here.
/// </summary>
/// <remarks>
/// The panel opens only on a press, never by itself, and presses nothing: <c>Secure my DNS</c>
/// in it is Home's own button. It changes no DNS setting and makes no network contact.
/// </remarks>
public sealed record ReadableStretchHelp(
    ReadableStretchCase Kind,
    string Title,
    string Sentence,
    string? FarEndSentence,
    string Heading,
    IReadOnlyList<string> Caution,
    IReadOnlyList<string> Steps,
    string? Paragraph,
    string? PhaseMessage,
    bool ShowsUseQuad9,
    bool IsUseQuad9Accent,
    string? UseQuad9Caption,
    bool ShowsCheckAgainAndDetails)
{
    /// <summary>The hover text of the eye, and what a screen reader says it does after its name.</summary>
    public const string HoverText = "Not encrypted on this stretch: someone here can read each name looked up, such as example.com. Press to see how to encrypt it on this PC.";

    /// <summary>The eye's name for a screen reader and for the keyboard.</summary>
    public const string AccessibilityName = "How to encrypt this stretch";

    /// <summary>The sentence under the title.</summary>
    public const string ReadableSentence = "Someone on this network can read and record each name this PC looks up here, such as example.com.";

    /// <summary>Said before the steps where Quad9's test arrived encrypted beyond the first stop.</summary>
    public const string FarEndArrivedEncrypted = "Quad9's test lookup arrived encrypted, so a device on the way encrypted it after it left this PC.";

    /// <summary>The heading over the steps.</summary>
    public const string SectionHeading = "To encrypt it on this PC";

    /// <summary>
    /// The label of the panel's button, which is Home's own: Home never shows two names for
    /// one action (owner decision, 2026-12-22).
    /// </summary>
    public const string ButtonLabel = "Secure my DNS";

    /// <summary>
    /// The first step. It names Quad9 because the button no longer does, and the provider is
    /// named before the press (owner decision, 2026-12-22); the open panel covers the sentence
    /// on Home's card that names it there.
    /// </summary>
    public const string PressUseQuad9 = "Press Secure my DNS to switch this PC to Quad9's encrypted DNS.";

    /// <summary>The second step.</summary>
    public const string WindowsAsksForApproval = "Windows asks for your approval.";

    /// <summary>The second step where the app asks first.</summary>
    public const string AppAsksThenWindowsAsks = "DNS Guardian asks you to confirm, then Windows asks for your approval.";

    /// <summary>The last step: the app's own check after a change (<c>DnsChangeResultDescriber.CheckingInternetStillWorks</c>).</summary>
    public const string TheAppsOwnCheck = "DNS Guardian checks that the Internet still works, for less than a minute. If it stops, your previous settings are put back.";

    /// <summary>The line under the button where the app asks first.</summary>
    public const string AskFirstCaption = "DNS Guardian asks first.";

    /// <summary>The line that ends the caution.</summary>
    public const string CheckFirst = "An organization or a VPN may manage DNS on this PC, so check before you change it.";

    /// <summary>The paragraph where Home does not offer <c>Secure my DNS</c>.</summary>
    public const string NothingToPressParagraph = "Home does not offer Secure my DNS now, so there is nothing to press here. Details says what Windows holds for each connection.";

    /// <summary>The panel for a row, or null unless the row's first stretch is the readable one with a stop to name.</summary>
    /// <param name="line">The row of the strip the eye is on.</param>
    /// <param name="homeSummary">What Home says about the observation.</param>
    /// <param name="situation">What the window knows besides.</param>
    public static ReadableStretchHelp? Make(LookupPathLine line, HomeSummary homeSummary, ReadableStretchSituation situation)
    {
        ArgumentNullException.ThrowIfNull(line);
        ArgumentNullException.ThrowIfNull(homeSummary);
        ArgumentNullException.ThrowIfNull(situation);

        if (line.Stretches.Count == 0 || line.Stretches[0] != PathStretchMark.Readable || line.Stops.Count == 0)
        {
            return null;
        }

        string title = $"Not encrypted between {line.StartLabel} and {LowercaseFirst(line.Stops[0].SpokenLabel ?? line.Stops[0].Label)}";
        string? farEnd = line.Stretches.Count > 1 && line.Stretches[^1] == PathStretchMark.Encrypted ? FarEndArrivedEncrypted : null;

        ReadableStretchHelp Build(
            ReadableStretchCase kind,
            IReadOnlyList<string>? caution = null,
            IReadOnlyList<string>? steps = null,
            string? paragraph = null,
            string? phaseMessage = null,
            bool showsUseQuad9 = false,
            bool isAccent = false,
            string? caption = null,
            bool showsCheckAgainAndDetails = false)
        {
            return new ReadableStretchHelp(
                kind, title, ReadableSentence, farEnd, SectionHeading, caution ?? [], steps ?? [], paragraph, phaseMessage,
                showsUseQuad9, isAccent, caption, showsCheckAgainAndDetails);
        }

        if (situation.ChangeInProgress is not null)
        {
            return Build(ReadableStretchCase.ChangeRunning, phaseMessage: situation.ChangeInProgress);
        }

        List<string> namesOfConnectionsWithQuad9 = homeSummary.EvidenceRows
            .Where(row => row.Group == HomeConnectionGroup.WifiAndEthernet
                && row.LineKind == EvidenceLineKind.EncryptionRequired
                && row.ProviderLabel.StartsWith("Quad9", StringComparison.Ordinal)
                && row.ConnectionName != line.StartLabel)
            .Select(row => row.ConnectionName)
            .ToList();
        if (namesOfConnectionsWithQuad9.Count > 0)
        {
            string where = JoinWithAnd(namesOfConnectionsWithQuad9);
            return Build(
                ReadableStretchCase.Quad9SetOnAnotherConnection,
                paragraph: $"Quad9 is set on {where}. {line.StartLabel} still uses its own DNS setting, so its lookups are not encrypted.",
                steps: situation.IsUseQuad9OfferedOnHome ? [PressUseQuad9, WindowsAsksForApproval, TheAppsOwnCheck] : null,
                showsUseQuad9: situation.IsUseQuad9OfferedOnHome,
                isAccent: situation.IsUseQuad9OfferedOnHome && situation.IsUseQuad9Recommended,
                showsCheckAgainAndDetails: true);
        }

        if (!situation.IsUseQuad9OfferedOnHome)
        {
            return Build(ReadableStretchCase.NothingToPress, paragraph: NothingToPressParagraph, showsCheckAgainAndDetails: true);
        }

        List<string> signs = [.. situation.SignsFound];
        if (homeSummary.NameOfVpnAskedFirst is string vpn)
        {
            signs.Add($"A VPN is asked first: {vpn}.");
        }

        if (homeSummary.WhereTheRuleForEveryNameSends is string rule)
        {
            signs.Add($"A rule for every name sends lookups to {rule} first.");
        }

        if (signs.Count > 0)
        {
            return Build(
                ReadableStretchCase.OrganizationOrVpn,
                caution: [.. signs, CheckFirst],
                steps: [PressUseQuad9, AppAsksThenWindowsAsks, TheAppsOwnCheck],
                showsUseQuad9: true,
                isAccent: false,
                caption: AskFirstCaption);
        }

        return Build(
            ReadableStretchCase.UseQuad9Steps,
            steps: [PressUseQuad9, WindowsAsksForApproval, TheAppsOwnCheck],
            showsUseQuad9: true,
            isAccent: situation.IsUseQuad9Recommended);
    }

    private static string LowercaseFirst(string text)
    {
        return text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text[1..];
    }

    private static string JoinWithAnd(List<string> names)
    {
        return names.Count switch
        {
            1 => names[0],
            2 => $"{names[0]} and {names[1]}",
            _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
        };
    }
}
