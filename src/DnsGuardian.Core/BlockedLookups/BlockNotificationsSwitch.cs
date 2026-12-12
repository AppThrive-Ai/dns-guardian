using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.ElevatedHelperProtocol;
using DnsGuardian.Core.Evaluation;

namespace DnsGuardian.Core.BlockedLookups;

/// <summary>What became of an attempt to read the DNS client's lookup events.</summary>
public enum LookupEventListening
{
    /// <summary>Not attempted: the feature is off, or nothing is to be listened for just now.</summary>
    NotStarted = 0,

    /// <summary>The session runs and events arrive.</summary>
    Listening = 1,

    /// <summary>Windows refused: the approval is not, or no longer, in place.</summary>
    RefusedByWindows = 2,

    /// <summary>The session could not be started for another reason.</summary>
    Failed = 3,
}

/// <summary>What the Settings page shows for the switch.</summary>
/// <param name="IsOn">Where the switch stands.</param>
/// <param name="StatusText">One plain line under it, or empty.</param>
public sealed record BlockNotificationsView(bool IsOn, string StatusText);

/// <summary>How a turn of the switch ended.</summary>
/// <param name="IsOnAfterwards">Whether the feature is on now.</param>
/// <param name="Reason">One plain line when the turn did not do what was asked, otherwise empty.</param>
public sealed record BlockNotificationsSwitchResult(bool IsOnAfterwards, string Reason);

/// <summary>
/// The words and the decisions of the switch "Get protection notifications when Quad9
/// blocks a malware site". Pure: it turns what happened into what is shown.
/// </summary>
/// <remarks>
/// The switch shows what is really so, not only what was chosen: it is on while the
/// person's choice is on and Windows lets DNS Guardian listen. An unelevated program
/// cannot read the permission itself (Windows refuses the query), so "Windows lets it" is
/// learned by starting the session.
/// </remarks>
public static class BlockNotificationsSwitch
{
    /// <summary>The switch's label, as the owner worded it.</summary>
    public const string Label = "Get protection notifications when Quad9 blocks a malware site";

    /// <summary>
    /// The explanation beside the switch. It says before the person flips it that Windows
    /// asks for approval both ways, and what the app then sees.
    /// </summary>
    public const string Explanation =
        "Windows asks for your approval when you switch this on, and again when you switch it off. "
        + "While it is on, DNS Guardian sees the names this PC looks up, to find those Quad9 blocks. "
        + "The names stay on this PC; only blocked ones are kept, in History.";

    /// <summary>Shown while the feature is on and working.</summary>
    public const string ListeningText = "On. You get a notification when Quad9 blocks a name looked up on this PC.";

    /// <summary>What a request to switch on led to.</summary>
    public static BlockNotificationsSwitchResult DescribeSwitchOn(ElevatedHelperLaunchResult launchResult)
    {
        ArgumentNullException.ThrowIfNull(launchResult);
        return IsDone(launchResult)
            ? new BlockNotificationsSwitchResult(true, string.Empty)
            : new BlockNotificationsSwitchResult(false, $"Not switched on: {DescribeWhyNot(launchResult)}");
    }

    /// <summary>What a request to switch off led to. When the approval is declined, the permission is still there, and so the switch stays on.</summary>
    public static BlockNotificationsSwitchResult DescribeSwitchOff(ElevatedHelperLaunchResult launchResult)
    {
        ArgumentNullException.ThrowIfNull(launchResult);
        return IsDone(launchResult)
            ? new BlockNotificationsSwitchResult(false, string.Empty)
            : new BlockNotificationsSwitchResult(true, $"Still on: {DescribeWhyNot(launchResult)}");
    }

    /// <summary>
    /// What the switch shows.
    /// </summary>
    /// <param name="isChosen">The person's stored choice.</param>
    /// <param name="listening">What became of listening.</param>
    /// <param name="inactiveReason">Why nothing is listened for just now, from <see cref="FindInactiveReason"/>, or null.</param>
    public static BlockNotificationsView Describe(bool isChosen, LookupEventListening listening, string? inactiveReason)
    {
        if (!isChosen)
        {
            return new BlockNotificationsView(false, string.Empty);
        }

        if (inactiveReason is not null)
        {
            return new BlockNotificationsView(true, inactiveReason);
        }

        return listening switch
        {
            LookupEventListening.Listening => new BlockNotificationsView(true, ListeningText),

            // The approval is gone: switched off by another program with an administrator's
            // approval, or removed by hand. The switch says so and stands at off.
            LookupEventListening.RefusedByWindows => new BlockNotificationsView(false, "Switched off: Windows no longer lets DNS Guardian see lookups. Switch it on to approve it again."),
            LookupEventListening.Failed => new BlockNotificationsView(true, "On, but not working: Windows could not start the listening session. It is tried again when the app starts."),
            _ => new BlockNotificationsView(true, string.Empty),
        };
    }

    /// <summary>
    /// Why the feature, though on, has nothing to do: it works only while this PC uses
    /// Quad9 with malware blocking, as <c>Use Quad9</c> sets it. Null when it can work.
    /// </summary>
    /// <remarks>
    /// On any other setting no follow-up question is sent at all: another provider would
    /// be asked something it was not asked before, and Quad9's service without blocking
    /// never blocks. While a VPN or a rule for every name is asked first, lookups do not
    /// go to Quad9, so nothing is listened for either.
    /// </remarks>
    public static string? FindInactiveReason(DnsSettingInUse settingInUse, DnsProtectionState? protectionState)
    {
        ArgumentNullException.ThrowIfNull(settingInUse);
        if (settingInUse.Kind != DnsSettingKind.Quad9)
        {
            return settingInUse.Kind == DnsSettingKind.NoConnection
                ? "Waiting: there is no active Wi-Fi or Ethernet connection."
                : $"Waiting: this works while this PC uses Quad9 with malware blocking. {settingInUse.DescriptionOnHome}.";
        }

        return protectionState == DnsProtectionState.DnsSecured
            ? null
            : "Waiting: lookups do not go straight to Quad9 just now.";
    }

    private static bool IsDone(ElevatedHelperLaunchResult launchResult)
    {
        return launchResult.Status == ElevatedHelperLaunchStatus.HelperResponded
            && launchResult.Response?.Outcome is ElevatedHelperOutcome.Succeeded or ElevatedHelperOutcome.NoChangeNeeded;
    }

    private static string DescribeWhyNot(ElevatedHelperLaunchResult launchResult)
    {
        return launchResult.Status switch
        {
            ElevatedHelperLaunchStatus.ElevationDeclinedByUser => "the Windows approval was declined.",
            ElevatedHelperLaunchStatus.HelperResponded => launchResult.Response?.Detail ?? "the helper gave no reason.",
            ElevatedHelperLaunchStatus.HelperExecutableMissing => "a part of DNS Guardian is missing. Install the app again.",
            _ => "the helper that asks Windows did not finish.",
        };
    }
}
