using System.Text.RegularExpressions;
using DnsGuardian.Core.Evaluation;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// What each recognized provider's own policy states about logging IP addresses
/// (who-records lesson, decision 177). docs/dns-providers.md owns the table.
/// </summary>
public sealed partial class ProviderLoggingStatementTests
{
    [GeneratedRegex(@"^[A-Z][a-z]+ \d{1,2}, \d{4}$")]
    private static partial Regex DayRead();

    [Fact]
    public void EveryRecognizedProvider_HasAStatementWithAKnownVerdictAQuoteAnHttpsPageAndADayRead()
    {
        foreach (DnsProvider provider in DnsProvider.BuiltIn)
        {
            ProviderLoggingStatement? statement = provider.LoggingStatement;

            Assert.True(statement is not null, $"{provider.ProviderName} has no logging statement.");
            Assert.True(Enum.IsDefined(statement.Verdict), $"{provider.ProviderName} has no verdict.");
            Assert.False(string.IsNullOrWhiteSpace(statement.Quote), $"{provider.ProviderName} has no quote.");
            Assert.Equal(Uri.UriSchemeHttps, statement.PrivacyPage.Scheme);
            Assert.Matches(DayRead(), statement.DateRead);
        }
    }

    [Fact]
    public void TheFourSentences_SayStatesAndNeverTheAppsOwnClaim()
    {
        Assert.Equal("Quad9 states it does not log your IP address.", ProviderLoggingStatement.Quad9.Sentence);
        Assert.Equal("Cloudflare states it logs a shortened IP address for up to 25 hours.", ProviderLoggingStatement.Cloudflare.Sentence);
        Assert.Equal("Google Public DNS states it logs your full IP address for 24 to 48 hours.", ProviderLoggingStatement.Google.Sentence);
        Assert.Equal("AdGuard's policy does not say whether it logs IP addresses.", ProviderLoggingStatement.AdGuard.Sentence);
    }

    [Fact]
    public void VariantsOfOneService_ShareThatServicesStatement()
    {
        DnsProvider[] quad9Services = [.. DnsProvider.BuiltIn.Where(provider => provider.ProviderName.StartsWith("Quad9", StringComparison.Ordinal))];

        Assert.Equal(4, quad9Services.Length);
        Assert.All(quad9Services, provider => Assert.Same(ProviderLoggingStatement.Quad9, provider.LoggingStatement));
    }

    [Fact]
    public void TheTableInTheProviderDocument_HoldsEachStatementsSentenceQuotePageAndDayInOneRow()
    {
        string document = File.ReadAllText(Path.Combine(FindRepositoryRoot(), "docs", "dns-providers.md"));
        string[] rows = [.. document.Split('\n').Where(line => line.StartsWith('|'))];

        foreach (ProviderLoggingStatement statement in ProviderLoggingStatement.All)
        {
            Assert.True(
                rows.Any(row => row.Contains(statement.Sentence, StringComparison.Ordinal)
                    && row.Contains($"\"{statement.Quote}\"", StringComparison.Ordinal)
                    && row.Contains(statement.PrivacyPage.AbsoluteUri, StringComparison.Ordinal)
                    && row.Contains(statement.DateRead, StringComparison.Ordinal)),
                $"docs/dns-providers.md has no table row for {statement.Speaker} with its sentence, quote, page and day.");
        }
    }

    private static string FindRepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DnsGuardian.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("The repository's root was not found above the test's folder.");
    }
}
