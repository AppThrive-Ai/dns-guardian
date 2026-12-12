using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// The package manifest against docs/store/permissions.md. The rule this test protects
/// (owner, 2026-12-11): the package declares no capability, extension or service account
/// that is not written down, with its reason, in that document; and the document lists
/// none the package does not declare. Adding one to the manifest alone fails the build.
/// </summary>
public sealed partial class PackageManifestPermissionsTests
{
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Fact]
    public void EveryCapabilityAndExtensionOfThePackage_IsInThePermissionsDocument_AndNoOther()
    {
        XDocument manifest = XDocument.Load(Path.Combine(RepositoryRoot, "src", "DnsGuardian.App", "Package.appxmanifest"));

        // Capabilities of every kind (general, device, restricted, custom) by their name,
        // extensions of every namespace by their category.
        List<string> declaredInTheManifest = manifest.Descendants()
            .Where(element => element.Name.LocalName.EndsWith("Capability", StringComparison.Ordinal))
            .Select(element => (string?)element.Attribute("Name") ?? "(a capability without a name)")
            .Concat(manifest.Descendants()
                .Where(element => element.Name.LocalName == "Extension")
                .Select(element => (string?)element.Attribute("Category") ?? "(an extension without a category)"))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.Equal(ReadDeclarationsFromTheDocument(), declaredInTheManifest);
    }

    [Fact]
    public void ThePackage_HasNoServiceAndNoServiceAccount_AndAsksForNoElevation()
    {
        string manifestText = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "DnsGuardian.App", "Package.appxmanifest"));
        XDocument manifest = XDocument.Parse(manifestText);

        Assert.DoesNotContain(manifest.Descendants(), element => element.Name.LocalName == "Service");
        Assert.DoesNotContain(manifest.Descendants().Attributes(), attribute => attribute.Name.LocalName == "StartAccount");
        Assert.DoesNotContain(manifest.Descendants(), element => (string?)element.Attribute("Name") is "allowElevation" or "packagedServices" or "localSystemServices");

        // The app's own manifest asks for no execution level; the helper's says asInvoker.
        Assert.DoesNotContain("requestedExecutionLevel", File.ReadAllText(Path.Combine(RepositoryRoot, "src", "DnsGuardian.App", "app.manifest")), StringComparison.OrdinalIgnoreCase);
        string helperManifest = File.ReadAllText(Path.Combine(RepositoryRoot, "src", "DnsGuardian.ElevatedHelper", "app.manifest"));
        Assert.Contains("level=\"asInvoker\"", helperManifest, StringComparison.Ordinal);
        Assert.DoesNotContain("requireAdministrator", helperManifest, StringComparison.Ordinal);
        Assert.DoesNotContain("highestAvailable", helperManifest, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryOperationOfTheHelper_HasItsRowInThePermissionsDocument()
    {
        string document = File.ReadAllText(Path.Combine(RepositoryRoot, "docs", "store", "permissions.md"));

        foreach (string operation in Enum.GetNames<DnsGuardian.Core.ElevatedHelperProtocol.ElevatedHelperOperation>().Where(name => name != "None"))
        {
            Assert.Contains($"`{operation}`", document, StringComparison.Ordinal);
        }
    }

    /// <summary>The first column of the table under "What the package manifest declares": each declaration in backticks.</summary>
    private static List<string> ReadDeclarationsFromTheDocument()
    {
        string[] lines = File.ReadAllLines(Path.Combine(RepositoryRoot, "docs", "store", "permissions.md"));
        int tableStart = Array.FindIndex(lines, line => line.StartsWith("## What the package manifest declares", StringComparison.Ordinal));
        Assert.True(tableStart >= 0, "docs/store/permissions.md has no section \"What the package manifest declares\".");

        return lines
            .Skip(tableStart + 1)
            .TakeWhile(line => !line.StartsWith("## ", StringComparison.Ordinal))
            .Select(line => FirstCellInBackticks().Match(line))
            .Where(match => match.Success)
            .Select(match => match.Groups[1].Value)
            .Order(StringComparer.Ordinal)
            .ToList();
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

    [GeneratedRegex(@"^\|\s*`([^`]+)`\s*\|")]
    private static partial Regex FirstCellInBackticks();
}
