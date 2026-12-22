using System.Xml.Linq;

namespace DnsGuardian.Core.Tests;

/// <summary>
/// Reads the window's markup, <c>src/DnsGuardian.App/MainWindow.xaml</c>, for tests that
/// check what it declares. The App project targets Windows only and is not referenced by
/// these tests, so its markup is read as a file from the repository.
/// </summary>
internal static class MainWindowXaml
{
    private const string XamlNamespace = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The window's markup as an XML document.</summary>
    public static XDocument Read()
    {
        return XDocument.Load(Path.Combine(FindRepositoryRoot(), "src", "DnsGuardian.App", "MainWindow.xaml"));
    }

    /// <summary>The element's <c>x:Name</c>, or a placeholder for an element without one.</summary>
    public static string XamlName(XElement element)
    {
        return (string?)element.Attribute(XName.Get("Name", XamlNamespace)) ?? "(a button without a name)";
    }

    /// <summary>The element whose <c>x:Name</c> is the given name.</summary>
    public static XElement FindByXamlName(XDocument window, string name)
    {
        return window.Descendants().Single(element => (string?)element.Attribute(XName.Get("Name", XamlNamespace)) == name);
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
