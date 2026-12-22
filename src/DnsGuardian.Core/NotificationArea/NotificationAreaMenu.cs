using DnsGuardian.Core.Evaluation;
using DnsGuardian.Core.Home;

namespace DnsGuardian.Core.NotificationArea;

/// <summary>The one item of the notification-area menu that leads to a DNS change, when there is one.</summary>
public enum NotificationAreaMenuAction
{
    /// <summary>The menu has no such item.</summary>
    None,

    /// <summary><c>Use Quad9…</c>: opens the window on Home, where the button is.</summary>
    UseQuad9,

    /// <summary><c>Use Windows Defaults…</c>: opens the window and asks the question that the DNS options page asks.</summary>
    UseAutomaticDns,
}

/// <summary>
/// Decides what the menu of the notification-area icon holds besides the state line and
/// Exit, and holds its words. Reads nothing and changes nothing.
/// </summary>
/// <remarks>
/// Nothing in the menu changes DNS. Its one action item only opens the window at the
/// place where that change is confirmed, and Windows asks for approval after that. An
/// item that does not apply is left out, not greyed out.
/// </remarks>
public static class NotificationAreaMenu
{
    /// <summary>What every item's tooltip ends with when the item leads to a change.</summary>
    private const string NothingChangesYet = "Nothing changes until you confirm.";

    /// <summary>The tooltip of the first item, which is the state in words.</summary>
    public const string StateLineTooltip = "Opens DNS Guardian.";

    /// <summary>The label of Exit. The ampersand marks the access key.</summary>
    public const string ExitLabel = "E&xit";

    /// <summary>The tooltip of Exit.</summary>
    public const string ExitTooltip = "Closes DNS Guardian. Your DNS settings stay as they are.";

    /// <summary>
    /// Chooses the action item: <c>Use Quad9…</c> when Home recommends it, otherwise
    /// <c>Use Windows Defaults…</c> when the window offers that, otherwise none.
    /// </summary>
    /// <param name="homeSummary">What Home shows, or null before the first check.</param>
    /// <param name="isHomeShowingItsAction">False while a DNS change runs or the result of one stands in the action's place on Home.</param>
    /// <param name="areThereSignsOfAnOrganizationOrVpn">True when Home shows <c>Secure my DNS</c> as an ordinary button with a caution, not as the recommended action.</param>
    /// <param name="state">The protection state shown.</param>
    /// <param name="isAutomaticDnsInUse">True when automatic DNS is what Windows already has, so that the DNS options page does not offer it.</param>
    /// <param name="isDnsChangeRunning">True while a DNS change runs. No change is offered then.</param>
    public static NotificationAreaMenuAction ChooseAction(
        HomeSummary? homeSummary,
        bool isHomeShowingItsAction,
        bool areThereSignsOfAnOrganizationOrVpn,
        DnsProtectionState state,
        bool isAutomaticDnsInUse,
        bool isDnsChangeRunning)
    {
        if (homeSummary is null || isDnsChangeRunning)
        {
            return NotificationAreaMenuAction.None;
        }

        if (homeSummary.OffersUseQuad9 && isHomeShowingItsAction && !areThereSignsOfAnOrganizationOrVpn)
        {
            return NotificationAreaMenuAction.UseQuad9;
        }

        bool isOfferedOnHome = homeSummary.OffersUseAutomaticDns && isHomeShowingItsAction;
        bool isOfferedOnChangeDns = state == DnsProtectionState.DnsSecured && !isAutomaticDnsInUse;
        return isOfferedOnHome || isOfferedOnChangeDns
            ? NotificationAreaMenuAction.UseAutomaticDns
            : NotificationAreaMenuAction.None;
    }

    /// <summary>
    /// The item's label, or null when there is no item. The ellipsis says that more steps
    /// follow; the ampersand marks the access key.
    /// </summary>
    public static string? DescribeLabel(NotificationAreaMenuAction action)
    {
        return action switch
        {
            NotificationAreaMenuAction.UseQuad9 => "Use &Quad9…",
            NotificationAreaMenuAction.UseAutomaticDns => "Use &Windows Defaults…",
            _ => null,
        };
    }

    /// <summary>The item's tooltip. Null when there is no item.</summary>
    public static string? DescribeTooltip(NotificationAreaMenuAction action)
    {
        return action switch
        {
            NotificationAreaMenuAction.UseQuad9 => $"Opens DNS Guardian to set encrypted DNS from Quad9. {NothingChangesYet}",
            NotificationAreaMenuAction.UseAutomaticDns => $"Opens DNS Guardian to go back to the network's DNS, usually not encrypted. {NothingChangesYet}",
            _ => null,
        };
    }
}
