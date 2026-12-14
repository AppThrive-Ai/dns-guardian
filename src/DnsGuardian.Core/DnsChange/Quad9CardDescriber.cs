namespace DnsGuardian.Core.DnsChange;

/// <summary>
/// The second row of the Quad9 card on the DNS options page: whether Quad9's malware
/// blocking is on, in the words the row shows.
/// </summary>
/// <param name="IsOn">
/// True when Windows holds exactly what <c>Use Quad9</c> sets; false when it holds what
/// <c>Quad9 without malware blocking</c> sets.
/// </param>
/// <param name="Value">"On" or "Off", shown beside the row's button.</param>
/// <param name="Sentence">The row's description.</param>
/// <param name="NameForScreenReader">The row's title and its value, read as one: "Malware blocking, On".</param>
public sealed record MalwareBlockingSetting(bool IsOn, string Value, string Sentence, string NameForScreenReader);

/// <summary>What the Quad9 card on the DNS options page says.</summary>
/// <param name="Sentence">The description under the card's title.</param>
/// <param name="MalwareBlocking">
/// The second row, or null when neither of DNS Guardian's two Quad9 choices is in use:
/// the card is then one row with <c>Use Quad9</c>.
/// </param>
public sealed record Quad9Card(string Sentence, MalwareBlockingSetting? MalwareBlocking)
{
    /// <summary>True when one of the two Quad9 choices is what Windows holds.</summary>
    public bool IsInUse => MalwareBlocking is not null;
}

/// <summary>
/// Says what the one Quad9 card on the DNS options page shows (owner, 2026-12-12): the
/// two Quad9 choices are one card, and malware blocking is a setting inside it once
/// Quad9 is in use. Pure: it turns the kind of setting already found in use into words.
/// It reads nothing and decides nothing about a change; the buttons the card shows
/// apply the same two profiles, by the same path, as the two rows did before.
/// </summary>
public static class Quad9CardDescriber
{
    /// <summary>The second row's title.</summary>
    public const string MalwareBlockingTitle = "Malware blocking";

    /// <summary>The card's description while it offers <c>Use Quad9</c>: everything that choice brings.</summary>
    public const string SentenceWhenOffered = "Encryption required. Quad9 states that it blocks websites known to spread malware or steal passwords, and that it does not keep a record of your IP address.";

    /// <summary>
    /// The card's description while Quad9 is in use. It says nothing of blocking,
    /// because the second row says whether that is on.
    /// </summary>
    public const string SentenceWhenInUse = "Encryption required. Quad9 states that it does not keep a record of your IP address.";

    private const string SentenceWhenBlockingIsOn = "Quad9 states that it blocks websites known to spread malware or steal passwords. Turn it off only when it blocks a website you are sure is safe.";

    private const string SentenceWhenBlockingIsOff = "Off. Quad9 no longer blocks websites known to spread malware or steal passwords.";

    /// <summary>The card for the kind of setting that is in use.</summary>
    /// <param name="settingInUse">
    /// The kind <see cref="DnsSettingDescriber.Describe"/> found. Only the two kinds that
    /// are exactly one of DNS Guardian's own choices give the second row: Quad9's
    /// servers typed in Windows in another way are "set in Windows", and the card
    /// keeps offering <c>Use Quad9</c> for them.
    /// </param>
    public static Quad9Card Describe(DnsSettingKind settingInUse)
    {
        return settingInUse switch
        {
            DnsSettingKind.Quad9 => new Quad9Card(
                SentenceWhenInUse,
                new MalwareBlockingSetting(IsOn: true, "On", SentenceWhenBlockingIsOn, $"{MalwareBlockingTitle}, On")),
            DnsSettingKind.Quad9WithoutMalwareBlocking => new Quad9Card(
                SentenceWhenInUse,
                new MalwareBlockingSetting(IsOn: false, "Off", SentenceWhenBlockingIsOff, $"{MalwareBlockingTitle}, Off")),
            _ => new Quad9Card(SentenceWhenOffered, MalwareBlocking: null),
        };
    }
}
