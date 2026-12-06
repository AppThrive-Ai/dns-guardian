using DnsGuardian.Core.DnsChange;
using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Profiles;

namespace DnsGuardian.Core.Preferences;

/// <summary>
/// Decides what DNS Guardian offers when it starts and when the user exits it, for users who
/// chose not to keep their DNS settings between runs (PRD section 26, owner decision of
/// 2026-12-06).
/// </summary>
/// <remarks>
/// These methods only decide whether to ASK. Starting or exiting the app never changes DNS
/// by itself: a change happens only when the user accepts the offer, and then through the
/// ordinary transactional path with its Windows approval prompt.
/// </remarks>
public static class BetweenRunsDnsOffer
{
    /// <summary>
    /// The provider to offer to set again after the app started, or null when nothing
    /// should be offered.
    /// </summary>
    /// <param name="preferences">The user's preferences.</param>
    /// <param name="availableProfiles">Every profile the app currently has, built-in and user-added.</param>
    /// <param name="observation">What Windows reports now.</param>
    public static DnsProfile? FindProfileToOfferAfterStart(
        AppPreferences preferences,
        IEnumerable<DnsProfile> availableProfiles,
        DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(availableProfiles);
        ArgumentNullException.ThrowIfNull(observation);

        DnsProfile? lastAppliedProfile = FindLastAppliedProfile(preferences, availableProfiles);
        if (preferences.KeepDnsSettingsBetweenRuns || lastAppliedProfile is null)
        {
            return null;
        }

        // Captive portal rule: secure DNS is not even offered while Windows reports
        // anything other than normal Internet access.
        if (!observation.WindowsConnectivityState.HasNormalInternetAccess)
        {
            return null;
        }

        bool isAlreadyInEffect = DnsChangeCoordinator.FindProfileVerificationProblem(observation, lastAppliedProfile) is null;
        return isAlreadyInEffect ? null : lastAppliedProfile;
    }

    /// <summary>
    /// True when, as the user exits, the app should ask whether to return to automatic DNS:
    /// the user chose not to keep settings between runs, and the provider they last set
    /// through DNS Guardian is what Windows uses now.
    /// </summary>
    public static bool ShouldOfferAutomaticDnsOnExit(
        AppPreferences preferences,
        IEnumerable<DnsProfile> availableProfiles,
        DnsObservation observation)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(availableProfiles);
        ArgumentNullException.ThrowIfNull(observation);

        DnsProfile? lastAppliedProfile = FindLastAppliedProfile(preferences, availableProfiles);
        return !preferences.KeepDnsSettingsBetweenRuns
            && lastAppliedProfile is not null
            && DnsChangeCoordinator.FindProfileVerificationProblem(observation, lastAppliedProfile) is null;
    }

    /// <summary>The profile the preferences name, or null when it no longer exists.</summary>
    public static DnsProfile? FindLastAppliedProfile(AppPreferences preferences, IEnumerable<DnsProfile> availableProfiles)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        ArgumentNullException.ThrowIfNull(availableProfiles);

        return preferences.LastAppliedProfileId is null
            ? null
            : availableProfiles.FirstOrDefault(profile => string.Equals(profile.ProfileId, preferences.LastAppliedProfileId, StringComparison.Ordinal));
    }
}
