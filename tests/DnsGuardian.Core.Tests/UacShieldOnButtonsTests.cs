using System.Xml.Linq;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Every button that leads to Windows' prompt for approval carries Windows' own shield
/// (docs/product-decisions.md, decision 91 and the request that made the shield
/// Windows' colored one). The handlers named here are the four that start a DNS change.
/// </summary>
public sealed class UacShieldOnButtonsTests
{
    private static readonly string[] HandlersThatLeadToThePrompt =
    [
        "OnUseQuad9Clicked",
        "OnUseQuad9WithoutMalwareBlockingClicked",
        "OnUseAutomaticDnsClicked",
        "OnRestorePreviousSettingsClicked",
    ];

    [Fact]
    public void EveryButtonThatLeadsToThePrompt_ContainsTheShieldControl()
    {
        List<XElement> buttons = MainWindowXaml.Read().Descendants()
            .Where(element => element.Name.LocalName == "Button"
                && HandlersThatLeadToThePrompt.Contains((string?)element.Attribute("Click")))
            .ToList();

        // The nine buttons of the window: Home's Restore, Secure my DNS and Use Windows Defaults, the lookup page's Secure my DNS,
        // the DNS options page's Use Quad9, Turn off, Turn on, Use Windows Defaults and Restore.
        Assert.Equal(
            [
                "LookupViewSecureMyDnsButton",
                "RestoreFromResultButton",
                "RestorePreviousSettingsButton",
                "TurnOffMalwareBlockingButton",
                "TurnOnMalwareBlockingButton",
                "UseAutomaticDnsButton",
                "UseAutomaticDnsHomeButton",
                "UseQuad9Button",
                "UseQuad9HomeButton",
            ],
            buttons.Select(button => MainWindowXaml.XamlName(button)).Order(StringComparer.Ordinal).ToList());

        foreach (XElement button in buttons)
        {
            Assert.Contains(button.Descendants(), element => element.Name.LocalName == "UacShield");
        }
    }
}
