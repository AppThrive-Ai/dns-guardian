using DnsGuardian.Core.Windowing;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Whether the page has the size of its window, with the sizes read on the developer's
/// guest on build 0.1.1203.0 (draft 44): the window's client area, and the window of
/// the content inside it.
/// </summary>
public sealed class PageSizeCheckTests
{
    [Theory]
    [InlineData(752, 721, 752, 720)] // Text size 120%, as it should be
    [InlineData(624, 663, 624, 662)]
    [InlineData(624, 663, 624, 663)]
    [InlineData(624, 663, 624, 661)]
    public void APageAsLargeAsTheClientArea_LessTheWindowsUpperEdge_HasFollowed(int clientWidth, int clientHeight, double pageWidth, double pageHeight)
    {
        Assert.False(PageSizeCheck.HasThePageNotFollowedTheWindow(clientWidth, clientHeight, pageWidth, pageHeight, 1.0));
    }

    [Theory]
    [InlineData(624, 663, 752, 720)] // 120% to 100%: the page kept the larger size, cut at the right
    [InlineData(688, 697, 688, 692)] // 100% to 110%: the second resize, 4 pixels taller, was missed
    [InlineData(752, 721, 752, 718)] // the page 2 pixels short of its place
    [InlineData(752, 721, 752, 731)] // the page 11 pixels too tall, its lower edge cut
    public void APageThatKeptAnEarlierSize_HasNotFollowed(int clientWidth, int clientHeight, double pageWidth, double pageHeight)
    {
        Assert.True(PageSizeCheck.HasThePageNotFollowedTheWindow(clientWidth, clientHeight, pageWidth, pageHeight, 1.0));
    }

    [Fact]
    public void ThePagesUnitsAreMultipliedByTheDisplayScale()
    {
        // 150%: a page of 640 by 441.33 units is 960 by 662 pixels.
        Assert.False(PageSizeCheck.HasThePageNotFollowedTheWindow(960, 663, 640, 441.33, 1.5));
        Assert.True(PageSizeCheck.HasThePageNotFollowedTheWindow(960, 663, 500, 441.33, 1.5));
    }

    [Theory]
    [InlineData(0, 663, 624, 662, 1.0)]
    [InlineData(624, 663, 0, 0, 1.0)]
    [InlineData(624, 663, 624, 662, 0)]
    [InlineData(624, 663, 624, 662, double.NaN)]
    public void SizesThatSayNothing_AreNotTakenForAFault(int clientWidth, int clientHeight, double pageWidth, double pageHeight, double displayScale)
    {
        Assert.False(PageSizeCheck.HasThePageNotFollowedTheWindow(clientWidth, clientHeight, pageWidth, pageHeight, displayScale));
    }
}
