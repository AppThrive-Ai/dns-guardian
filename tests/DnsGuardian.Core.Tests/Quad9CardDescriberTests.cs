using DnsGuardian.Core.DnsChange;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The one Quad9 card on the DNS setting page (owner, 2026-12-12). The rules these
/// tests protect: the second row, with its value "On" or "Off", is shown only when
/// Windows holds exactly one of DNS Guardian's two Quad9 choices, so that the value
/// always says what was read from Windows and never what a button was meant to do;
/// and in every other case the card offers <c>Use Quad9</c> with its full description.
/// </summary>
public sealed class Quad9CardDescriberTests
{
    [Fact]
    public void WithQuad9InUse_TheSecondRowSaysMalwareBlockingIsOn()
    {
        Quad9Card card = Quad9CardDescriber.Describe(DnsSettingKind.Quad9);

        Assert.True(card.IsInUse);
        Assert.Equal("Encryption required. Quad9 states that it does not keep a record of your IP address.", card.Sentence);
        Assert.NotNull(card.MalwareBlocking);
        Assert.True(card.MalwareBlocking.IsOn);
        Assert.Equal("On", card.MalwareBlocking.Value);
        Assert.Equal(
            "Quad9 states that it blocks websites known to spread malware or steal passwords. Turn it off only when it blocks a website you are sure is safe.",
            card.MalwareBlocking.Sentence);
        Assert.Equal("Malware blocking, On", card.MalwareBlocking.NameForScreenReader);
    }

    [Fact]
    public void WithQuad9WithoutMalwareBlockingInUse_TheSecondRowSaysMalwareBlockingIsOff()
    {
        Quad9Card card = Quad9CardDescriber.Describe(DnsSettingKind.Quad9WithoutMalwareBlocking);

        Assert.True(card.IsInUse);
        Assert.Equal("Encryption required. Quad9 states that it does not keep a record of your IP address.", card.Sentence);
        Assert.NotNull(card.MalwareBlocking);
        Assert.False(card.MalwareBlocking.IsOn);
        Assert.Equal("Off", card.MalwareBlocking.Value);
        Assert.Equal("Off. Quad9 no longer blocks websites known to spread malware or steal passwords.", card.MalwareBlocking.Sentence);
        Assert.Equal("Malware blocking, Off", card.MalwareBlocking.NameForScreenReader);
    }

    /// <summary>
    /// Quad9's servers typed in Windows Settings in another way are "set in Windows"
    /// (<see cref="DnsSettingKind.ProviderSetInWindows"/>): the card must not say
    /// "In use" for them, and must not show a value it did not read.
    /// </summary>
    [Theory]
    [InlineData(DnsSettingKind.NoConnection)]
    [InlineData(DnsSettingKind.Automatic)]
    [InlineData(DnsSettingKind.ProviderSetInWindows)]
    [InlineData(DnsSettingKind.ServersSetInWindows)]
    [InlineData(DnsSettingKind.DifferentOnDifferentConnections)]
    public void WithNeitherQuad9ChoiceInUse_TheCardIsOneRowThatOffersUseQuad9(DnsSettingKind settingInUse)
    {
        Quad9Card card = Quad9CardDescriber.Describe(settingInUse);

        Assert.False(card.IsInUse);
        Assert.Null(card.MalwareBlocking);
        Assert.Equal(
            "Encryption required. Quad9 states that it blocks websites known to spread malware or steal passwords, and that it does not keep a record of your IP address.",
            card.Sentence);
    }

    [Fact]
    public void EveryKindOfSetting_GivesACard()
    {
        foreach (DnsSettingKind settingInUse in Enum.GetValues<DnsSettingKind>())
        {
            Quad9Card card = Quad9CardDescriber.Describe(settingInUse);

            Assert.False(string.IsNullOrWhiteSpace(card.Sentence));
            Assert.Equal(
                settingInUse is DnsSettingKind.Quad9 or DnsSettingKind.Quad9WithoutMalwareBlocking,
                card.IsInUse);
        }
    }
}
