using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The breadcrumb at the top of a page and Back go by one list of pages (owner,
/// 2026-12-12). The rules these tests protect: the first step is always Home and the
/// last is the page shown; going back to an earlier step forgets every later one, so
/// that Back afterwards leads where the breadcrumb says; and the last step leads nowhere.
/// </summary>
public sealed class PageTrailTests
{
    [Fact]
    public void OnHome_TheOnlyStepIsHome()
    {
        Assert.Equal(["Home"], PageTrail.ListSteps("Home", [], "Home"));
    }

    [Fact]
    public void APageOpenedFromHome_HasTwoSteps()
    {
        Assert.Equal(["Home", "DNS setting"], PageTrail.ListSteps("Home", [], "DNS setting"));
        Assert.Equal(["Home", "History"], PageTrail.ListSteps("Home", [], "History"));
    }

    [Fact]
    public void APageOpenedFromDetails_NamesDetailsOnTheWay()
    {
        Assert.Equal(["Home", "Details", "Technical details"], PageTrail.ListSteps("Home", ["Details"], "Technical details"));
        Assert.Equal(["Home", "Details", "History"], PageTrail.ListSteps("Home", ["Details"], "History"));
    }

    [Fact]
    public void Back_LeadsToTheStepBeforeTheCurrentPage()
    {
        List<string> pagesBehind = ["Details"];

        Assert.True(PageTrail.TryGoBackTo("Home", pagesBehind, PageTrail.IndexOfStepBehind(pagesBehind), out string pageToShow));

        Assert.Equal("Details", pageToShow);
        Assert.Empty(pagesBehind);

        // And from there, Back leads Home.
        Assert.True(PageTrail.TryGoBackTo("Home", pagesBehind, PageTrail.IndexOfStepBehind(pagesBehind), out pageToShow));
        Assert.Equal("Home", pageToShow);
    }

    [Fact]
    public void ChoosingHomeInTheBreadcrumb_ForgetsEveryPageBehind()
    {
        List<string> pagesBehind = ["Details"];

        Assert.True(PageTrail.TryGoBackTo("Home", pagesBehind, stepIndex: 0, out string pageToShow));

        Assert.Equal("Home", pageToShow);
        Assert.Empty(pagesBehind);
    }

    [Fact]
    public void ChoosingAnEarlierStep_ForgetsThatStepAndEveryLaterOne_SoThatBackAgreesAfterwards()
    {
        // A longer way than the app has today, to pin the rule down.
        List<string> pagesBehind = ["Details", "Technical details", "One more"];

        Assert.True(PageTrail.TryGoBackTo("Home", pagesBehind, stepIndex: 2, out string pageToShow));

        Assert.Equal("Technical details", pageToShow);
        Assert.Equal(["Details"], pagesBehind);
        Assert.Equal(["Home", "Details", "Technical details"], PageTrail.ListSteps("Home", pagesBehind, pageToShow));
    }

    [Fact]
    public void TheLastStep_IsNotALink()
    {
        List<string> pagesBehind = ["Details"];

        // Step 2 of "Home > Details > Technical details" is the page shown.
        Assert.False(PageTrail.TryGoBackTo("Home", pagesBehind, stepIndex: 2, out _));
        Assert.Equal(["Details"], pagesBehind);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(5)]
    public void AStepThatDoesNotExist_ChangesNothing(int stepIndex)
    {
        List<string> pagesBehind = ["Details"];

        Assert.False(PageTrail.TryGoBackTo("Home", pagesBehind, stepIndex, out _));
        Assert.Equal(["Details"], pagesBehind);
    }
}
