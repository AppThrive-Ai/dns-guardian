using System.Xml.Linq;
using DnsGuardian.Core.Home;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Owner decision of 2026-12-22 (docs/product-decisions.md, decision 180): Home's accent
/// button names the outcome, "Secure my DNS", for sight, for a screen reader and in the eye
/// panel alike, and its access key is S. The sentence beside it names Quad9
/// (<see cref="HomeReviewedTests"/>).
/// </summary>
public sealed class HomeButtonLabelTests
{
    [Fact]
    public void HomesButton_ReadsSecureMyDns_IsNamedSo_AndHasAccessKeyS()
    {
        XElement homeButton = MainWindowXaml.FindByXamlName(MainWindowXaml.Read(), "UseQuad9HomeButton");

        Assert.Equal("Secure my DNS", VisibleLabel(homeButton));
        Assert.Equal("Secure my DNS", (string?)homeButton.Attribute("AutomationProperties.Name"));
        Assert.Equal("S", (string?)homeButton.Attribute("AccessKey"));
    }

    [Fact]
    public void NoOtherControlInTheWindow_HasTheAccessKeyS()
    {
        List<string> controlsWithS = MainWindowXaml.Read().Descendants()
            .Where(element => (string?)element.Attribute("AccessKey") == "S")
            .Select(MainWindowXaml.XamlName)
            .ToList();

        Assert.Equal(["UseQuad9HomeButton"], controlsWithS);
    }

    [Fact]
    public void TheEyePanelsButton_HasTheLabelOfHomesButton()
    {
        XElement homeButton = MainWindowXaml.FindByXamlName(MainWindowXaml.Read(), "UseQuad9HomeButton");

        Assert.Equal(ReadableStretchHelp.ButtonLabel, VisibleLabel(homeButton));
    }

    /// <summary>The text drawn on the button: its one text block beside the shield.</summary>
    private static string? VisibleLabel(XElement button)
    {
        return button.Descendants().Single(element => element.Name.LocalName == "TextBlock").Attribute("Text")?.Value;
    }
}
