using DnsGuardian.Core.Observation;

namespace DnsGuardian.Core.Quad9Test;

/// <summary>What to do about Quad9's test after one reading of Windows.</summary>
public enum Quad9TestDecision
{
    /// <summary>No test: nothing changed, or Windows does not report normal Internet access.</summary>
    None = 0,

    /// <summary>Make the test now.</summary>
    RunNow = 1,

    /// <summary>
    /// A test is due, but one was made by itself less than a minute ago. It is made
    /// once, when that minute is over, for whatever is observed by then.
    /// </summary>
    RunWhenTheMinuteIsOver = 2,
}

/// <summary>
/// Decides when Quad9's test is made by itself (owner, 2026-12-10, request 13, part A).
/// </summary>
/// <remarks>
/// <para>
/// By itself the test is made after a reading of Windows that follows a network or DNS
/// change and found something changed, and after the readings named in
/// <see cref="IsDueWhateverWasObserved"/>. Never on a timer: without one of those events nothing
/// is looked up, however long the app runs. The one wait there is, for the rest of a
/// minute, ends in a single test and is not repeated.
/// </para>
/// <para>
/// Only while Windows reports normal Internet access: not without Internet access and
/// not on a network that still needs sign-in. This is not a connectivity check, and
/// Windows alone says whether there is Internet access (AGENTS.md, core rule).
/// </para>
/// <para>
/// The test made by itself is Quad9's own test and involves no third party. It raises
/// no notification, writes nothing to the history, never decides the state and never
/// leads to a change of DNS.
/// </para>
/// </remarks>
public static class Quad9TestSchedule
{
    /// <summary>The shortest time between two tests made by themselves.</summary>
    public static readonly TimeSpan ShortestTimeBetweenTests = TimeSpan.FromMinutes(1);

    /// <summary>
    /// True for the readings after which a test is due whether or not anything changed:
    /// the first reading after the app starts, Check again, the readings made for a DNS
    /// change the person chose in DNS Guardian, and the reading made when the window is
    /// opened again. Each follows something the person did. Readings that follow a
    /// signal from Windows lead to a test only when they found something changed.
    /// </summary>
    public static bool IsDueWhateverWasObserved(ObservationTrigger trigger) =>
        trigger is ObservationTrigger.Startup
            or ObservationTrigger.UserRequested
            or ObservationTrigger.OwnDnsChange
            or ObservationTrigger.WindowShownAgain;

    /// <summary>Decides for one reading of Windows.</summary>
    /// <param name="hasNormalInternetAccess">True when Windows reports normal Internet access.</param>
    /// <param name="whatWasObserved">A text that is the same exactly when what the app observed is the same.</param>
    /// <param name="whatWasObservedAtTheLastTest">That text for the observation the last test was made for, or null when none was made.</param>
    /// <param name="isDueWhateverWasObserved">What <see cref="IsDueWhateverWasObserved"/> says of the reading: a test is then due whether or not anything changed.</param>
    /// <param name="isTestWaitingForTheMinuteToEnd">True when a test was put off earlier and has not been made yet.</param>
    /// <param name="lastTestMadeByItselfAtUtc">When the last test was made by itself, or null.</param>
    /// <param name="nowUtc">The time now.</param>
    public static Quad9TestDecision Decide(
        bool hasNormalInternetAccess,
        string whatWasObserved,
        string? whatWasObservedAtTheLastTest,
        bool isDueWhateverWasObserved,
        bool isTestWaitingForTheMinuteToEnd,
        DateTimeOffset? lastTestMadeByItselfAtUtc,
        DateTimeOffset nowUtc)
    {
        ArgumentNullException.ThrowIfNull(whatWasObserved);

        if (!hasNormalInternetAccess)
        {
            return Quad9TestDecision.None;
        }

        bool isTestDue = isDueWhateverWasObserved
            || isTestWaitingForTheMinuteToEnd
            || !string.Equals(whatWasObserved, whatWasObservedAtTheLastTest, StringComparison.Ordinal);
        if (!isTestDue)
        {
            return Quad9TestDecision.None;
        }

        return lastTestMadeByItselfAtUtc is null || nowUtc - lastTestMadeByItselfAtUtc.Value >= ShortestTimeBetweenTests
            ? Quad9TestDecision.RunNow
            : Quad9TestDecision.RunWhenTheMinuteIsOver;
    }
}
