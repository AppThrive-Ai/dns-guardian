using DnsGuardian.Core.Observation;
using DnsGuardian.Core.Quad9Test;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// When Quad9's test is made by itself, and when it must not be (request 13, part A;
/// owner decision 145): never without normal Internet access, never while the window
/// is not open, never twice within ten seconds, and only when something changed, at
/// the first reading, or after something the person did.
/// </summary>
public sealed class Quad9TestScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AtTheFirstReading_AndOnCheckAgain_ATestIsMade_AlsoWhenNothingChanged()
    {
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", null, isDueWhateverWasObserved: true, false, null, Now));
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", isDueWhateverWasObserved: true, false, Now.AddMinutes(-5), Now));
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
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, isWindowOpen: true, "b", "a", false, false, Now.AddMinutes(-5), Now));
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", false, false, Now.AddMinutes(-5), Now));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithoutNormalInternetAccess_NoTestIsMade_WhateverElseHolds(bool isDueWhateverWasObserved)
    {
        // No Internet access, and a network that still needs sign-in, are both "not normal".
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(false, isWindowOpen: true, "b", "a", isDueWhateverWasObserved, true, null, Now));
    }

    [Fact]
    public void WhileTheWindowIsNotOpen_NoTestIsMade_AndTheOneThatIsDueWaitsForTheWindow()
    {
        // Nothing shows the result while the window is not open, so nothing is looked up.
        Assert.Equal(Quad9TestDecision.RunWhenTheWindowIsOpened, Quad9TestSchedule.Decide(true, isWindowOpen: false, "b", "a", false, false, Now.AddMinutes(-5), Now));
        Assert.Equal(Quad9TestDecision.RunWhenTheWindowIsOpened, Quad9TestSchedule.Decide(true, isWindowOpen: false, "a", null, isDueWhateverWasObserved: true, false, null, Now));

        // Nothing due: nothing to wait for.
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(true, isWindowOpen: false, "a", "a", false, false, Now.AddMinutes(-5), Now));

        // Once the window is open the test that waited is made, also when what is
        // observed is by then what was tested before.
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", false, isTestOwed: true, Now.AddMinutes(-5), Now));
    }

    [Fact]
    public void WithinTenSecondsOfTheLastTest_ItIsPutOff_AndMadeOnceWhenTheWaitIsOver()
    {
        Assert.Equal(TimeSpan.FromSeconds(10), Quad9TestSchedule.ShortestTimeBetweenTests);
        DateTimeOffset lastTest = Now.AddSeconds(-4);

        Assert.Equal(Quad9TestDecision.RunWhenTheWaitIsOver, Quad9TestSchedule.Decide(true, isWindowOpen: true, "b", "a", false, false, lastTest, Now));
        Assert.Equal(Quad9TestDecision.RunWhenTheWaitIsOver, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", isDueWhateverWasObserved: true, false, lastTest, Now));

        // When the wait is over the test that waited is made, also when what is
        // observed is by then what was tested before.
        Assert.Equal(Quad9TestDecision.RunNow, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", false, isTestOwed: true, lastTest, lastTest.AddSeconds(10)));

        // And after it, with nothing changed and nothing waiting, no further test: there is no timer.
        Assert.Equal(Quad9TestDecision.None, Quad9TestSchedule.Decide(true, isWindowOpen: true, "a", "a", false, false, lastTest.AddSeconds(10), lastTest.AddHours(5)));
    }
}
