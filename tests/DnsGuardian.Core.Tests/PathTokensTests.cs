using DnsGuardian.Core.Adapters;
using DnsGuardian.Core.Home;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The tokens over Home's path (owner choice, decision 172, option B): each stretch shows
/// what someone there could read, only where the path already says so, and a name that
/// is only an example says so in its hover text.
/// </summary>
public sealed class PathTokensTests
{
    private const string ExampleNote = " example.com is an example, not a name you looked up.";

    [Theory]
    [InlineData(PathStretchMark.Encrypted, PathTokenKind.NameHidden)]
    [InlineData(PathStretchMark.InsideEncryptingVpn, PathTokenKind.NameHidden)]
    [InlineData(PathStretchMark.EncryptedWithFallback, PathTokenKind.NameHiddenUnlessFallback)]
    [InlineData(PathStretchMark.Readable, PathTokenKind.NameReadable)]
    public void AStretchTheAppCanJudge_HasATokenThatSaysWhatCanBeRead(PathStretchMark mark, PathTokenKind expectedKind)
    {
        PathToken token = PathTokens.ForStretch(mark);

        Assert.Equal(expectedKind, token.Kind);
        Assert.EndsWith(ExampleNote, token.HoverText);
    }

    [Theory]
    [InlineData(PathStretchMark.NotKnown)]
    [InlineData(PathStretchMark.InsideVpn)]
    [InlineData(PathStretchMark.ByRule)]
    [InlineData(PathStretchMark.BeingChecked)]
    public void AStretchTheAppCannotSeeInto_HasNoToken(PathStretchMark mark)
    {
        Assert.Equal(PathTokenKind.None, PathTokens.ForStretch(mark).Kind);
        Assert.Equal(string.Empty, PathTokens.ForStretch(mark).HoverText);
    }

    [Fact]
    public void TheHoverTextsOfTheStretches_SaySoPlainly()
    {
        Assert.Equal(
            "Encrypted on this stretch: someone here cannot read which name is looked up." + ExampleNote,
            PathTokens.ForStretch(PathStretchMark.Encrypted).HoverText);
        Assert.Equal(
            "Encrypted on this stretch: someone here cannot read which name is looked up, unless Windows falls back to unencrypted DNS, when they could." + ExampleNote,
            PathTokens.ForStretch(PathStretchMark.EncryptedWithFallback).HoverText);
        Assert.Equal(
            "Not encrypted on this stretch: someone here can read each name looked up, such as example.com." + ExampleNote,
            PathTokens.ForStretch(PathStretchMark.Readable).HoverText);
    }

    [Fact]
    public void TheStartOfARow_ShowsTheSampleName_UnlessTheFirstStretchIsReadable()
    {
        LookupPathLine encryptedFirst = Line([PathStretchMark.Encrypted], [Service("Quad9")]);
        LookupPathLine readableFirst = Line([PathStretchMark.Readable, PathStretchMark.NotKnown], [new PathStop("Your router", PathStopKind.LocalNetwork), new PathStop("Not known", PathStopKind.NotKnown)]);

        PathToken start = PathTokens.ForStart(encryptedFirst);

        Assert.Equal(PathTokenKind.NameAsked, start.Kind);
        Assert.Equal("This PC asks for a name, such as example.com." + ExampleNote, start.HoverText);
        Assert.Equal(PathTokenKind.None, PathTokens.ForStart(readableFirst).Kind);
    }

    [Fact]
    public void TheEndOfARow_ShowsTheSampleName_OnlyOverANamedDnsService()
    {
        LookupPathLine named = Line([PathStretchMark.Encrypted], [Service("Quad9")]);
        LookupPathLine viaVpn = Line([PathStretchMark.InsideVpn], [Service("Its own DNS")]);
        LookupPathLine notKnown = Line([PathStretchMark.Readable, PathStretchMark.NotKnown], [new PathStop("Your router", PathStopKind.LocalNetwork), new PathStop("Not known", PathStopKind.NotKnown)]);
        LookupPathLine beingChecked = Line([PathStretchMark.BeingChecked], [new PathStop("Asking Quad9…", PathStopKind.BeingChecked)]);

        Assert.Equal(PathTokenKind.NameAsked, PathTokens.ForEnd(named).Kind);
        Assert.Equal("Quad9 reads each name to answer it, as every DNS service must." + ExampleNote, PathTokens.ForEnd(named).HoverText);
        Assert.Equal(PathTokenKind.NameAsked, PathTokens.ForEnd(viaVpn).Kind);
        Assert.Equal(PathTokenKind.None, PathTokens.ForEnd(notKnown).Kind);
        Assert.Equal(PathTokenKind.None, PathTokens.ForEnd(beingChecked).Kind);
    }

    private static PathStop Service(string name) => new(name, PathStopKind.DnsService);

    private static LookupPathLine Line(PathStretchMark[] stretches, PathStop[] stops) =>
        new("Ethernet", AdapterCategory.PhysicalEthernet, null, stretches, stops);
}
