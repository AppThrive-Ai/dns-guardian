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
        List<XElement> buttons = ReadMainWindow().Descendants()
            .Where(element => element.Name.LocalName == "Button"
                && HandlersThatLeadToThePrompt.Contains((string?)element.Attribute("Click")))
            .ToList();

        // The eight buttons of the window: Home's Restore, Secure my DNS and Use Windows Defaults,
        // the DNS options page's Use Quad9, Turn off, Turn on, Use Windows Defaults and Restore.
        Assert.Equal(
            [
                "RestoreFromResultButton",
                "RestorePreviousSettingsButton",
                "TurnOffMalwareBlockingButton",
                "TurnOnMalwareBlockingButton",
                "UseAutomaticDnsButton",
                "UseAutomaticDnsHomeButton",
                "UseQuad9Button",
                "UseQuad9HomeButton",
            ],
            buttons.Select(button => XamlName(button)).Order(StringComparer.Ordinal).ToList());

        foreach (XElement button in buttons)
        {
            Assert.Contains(button.Descendants(), element => element.Name.LocalName == "UacShield");
        }
    }

    private static string XamlName(XElement element)
    {
        return (string?)element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? "(a button without a name)";
    }

    private static XDocument ReadMainWindow()
    {
        return XDocument.Load(MainWindowPath());
    }

    private static string MainWindowPath()
    {
        return Path.Combine(FindRepositoryRoot(), "src", "DnsGuardian.App", "MainWindow.xaml");
    }

    private static string FindRepositoryRoot()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "DnsGuardian.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("The repository root (the folder with DnsGuardian.slnx) was not found above the test's folder.");
    }
}
