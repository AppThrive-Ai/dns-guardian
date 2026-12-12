using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// When Quad9's test is made by itself, and when it must not be (request 13, part A):
/// never without normal Internet access, never twice within a minute, and only when
/// something changed, at the first reading, or on Check again.
/// </summary>
public sealed class Quad9TestScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AtTheFirstReading_AndOnCheckAgain_ATestIsMade_AlsoWhenNothingChanged()
    {
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, "a", null, isDueWhateverWasObserved: true, false, null, Now));
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, "a", "a", isDueWhateverWasObserved: true, false, Now.AddMinutes(-5), Now));
    }

    [Theory]
    [InlineData(ObservationTrigger.Startup, true)]
    [InlineData(ObservationTrigger.UserRequested, true)]
    [InlineData(ObservationTrigger.OwnDnsChange, true)]
    [InlineData(ObservationTrigger.WindowShownAgain, true)]
    [InlineData(ObservationTrigger.WindowsNetworkStatusChanged, false)]
    [InlineData(ObservationTrigger.DnsConfigurationChangeSignal, false)]
    [InlineData(ObservationTrigger.SystemResumed, false)]
    [InlineData(ObservationTrigger.HeldNotificationDue, false)]
    public void ATestIsDueWhateverWasObserved_OnlyAfterReadingsThatFollowSomethingThePersonDid(ObservationTrigger trigger, bool expected)
    {
        // The readings for a DNS change and for the window opened again were named as
        // Check again until 0.1.1154.0 and so led to a test; they still do.
        Assert.Equal(expected, Quad9TestSchedule.IsDueWhateverWasObserved(trigger));
    }

    [Fact]
    public void AfterAChange_ATestIsMade_AndWithoutAChangeNone()
    {
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, "b", "a", false, false, Now.AddMinutes(-5), Now));
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(true, "a", "a", false, false, Now.AddMinutes(-5), Now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutNormalInternetAccess_NoTestIsMade_WhateverElseHolds(bool isDueWhateverWasObserved)
    {
        // No Internet access, and a network that still needs sign-in, are both "not normal".
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(false, "b", "a", isDueWhateverWasObserved, true, null, Now));
    }

    [Fact]
    public void WithinAMinuteOfTheLastTest_ItIsPutOff_AndMadeOnceWhenTheMinuteIsOver()
    {
        DateTimeOffset lastTest = Now.AddSeconds(-20);

        Assert.Equal(Quad9TestDecision.RunWhenTheMinuteIsOver, Quad9TestSchedule.Decide(true, "b", "a", false, false, lastTest, Now));
        Assert.Equal(Quad9TestDecision.RunWhenTheMinuteIsOver, Quad9TestSchedule.Decide(true, "a", "a", isDueWhateverWasObserved: true, false, lastTest, Now));

        // When the minute is over the test that waited is made, also when what is
        // observed is by then what was tested before.
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, "a", "a", false, isTestWaitingForTheMinuteToEnd: true, lastTest, lastTest.AddMinutes(1)));

        // And after it, with nothing changed and nothing waiting, no further test: there is no timer.
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(true, "a", "a", false, false, lastTest.AddMinutes(1), lastTest.AddHours(5)));
    }
}
