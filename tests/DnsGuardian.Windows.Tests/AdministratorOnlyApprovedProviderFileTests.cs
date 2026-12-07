using DnsGuardian.Core.Profiles;
using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// SECURITY: the elevated helper applies a provider found in this file without asking an
/// administrator again. The file is therefore trusted only in a folder that ordinary users
/// cannot change. These tests only create and delete folders under the temporary folder.
/// </summary>
public sealed class AdministratorOnlyApprovedProviderFileTests(ITestOutputHelper testOutput)
{
    private const string ApprovedProvidersFileName = "confirmed-dns-providers.json";

    private static DnsProfile CreateUserProfile()
    {
        DnsProfile? profile = DnsProfileValidator.Validate(
            "user-home-provider",
            "Home provider",
            ["203.0.113.53"],
            [],
            "https://dns.home-provider.example/dns-query",
            DnsProfile.BuiltIn).Profile;
        Assert.NotNull(profile);
        return profile;
    }

    private static string CreatePathOfMissingFolder()
    {
        return Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Confirmed." + Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public void Loading_WhenTheFolderDoesNotExist_ReturnsAnEmptyList()
    {
        IReadOnlyList<DnsProfile>? confirmedProfiles = new AdministratorOnlyApprovedProviderFile(CreatePathOfMissingFolder()).TryLoad();

        Assert.NotNull(confirmedProfiles);
        Assert.Empty(confirmedProfiles);
    }

    [Fact]
    public void Loading_FromAUserWritableFolder_IsRefusedEvenWhenTheFileIsWellFormed()
    {
        // The "planted confirmation" attack: an unprivileged program writes a well-formed
        // list naming its own servers, so that the helper would apply them without asking.
        using UserWritableTemporaryFolder userWritableFolder = new();
        string plantedFilePath = Path.Combine(userWritableFolder.FolderPath, ApprovedProvidersFileName);
        new UserDnsProfileStore(plantedFilePath).Save([CreateUserProfile()]);
        Assert.Single(new UserDnsProfileStore(plantedFilePath).Load().Profiles);

        Assert.Null(new AdministratorOnlyApprovedProviderFile(userWritableFolder.FolderPath).TryLoad());
    }

    [Fact]
    public void Loading_FromAUserWritableFolderWithNoFile_IsRefusedToo()
    {
        using UserWritableTemporaryFolder userWritableFolder = new();

        Assert.Null(new AdministratorOnlyApprovedProviderFile(userWritableFolder.FolderPath).TryLoad());
    }

    [Fact]
    public void Saving_IntoAUserWritableFolder_IsRefusedAndWritesNoFile()
    {
        using UserWritableTemporaryFolder userWritableFolder = new();

        bool wasSaved = new AdministratorOnlyApprovedProviderFile(userWritableFolder.FolderPath).TrySave([CreateUserProfile()]);

        Assert.False(wasSaved);
        Assert.Empty(Directory.GetFileSystemEntries(userWritableFolder.FolderPath));
    }

    [Fact]
    public void Saving_IntoAFolderThatDoesNotExist_CreatesAProtectedFolderOrSavesNothing()
    {
        string folderPath = CreatePathOfMissingFolder();
        AdministratorOnlyApprovedProviderFile approvedProviderFile = new(folderPath);

        try
        {
            bool wasSaved = approvedProviderFile.TrySave([CreateUserProfile()]);
            testOutput.WriteLine($"Elevated: {Environment.IsPrivilegedProcess}. Saved: {wasSaved}.");

            if (Environment.IsPrivilegedProcess)
            {
                Assert.True(wasSaved, "An elevated process must be able to create the protected folder and save the list.");
            }

            if (wasSaved)
            {
                Assert.True(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(folderPath));
                IReadOnlyList<DnsProfile>? loadedProfiles = approvedProviderFile.TryLoad();
                Assert.NotNull(loadedProfiles);
                Assert.Equal("Home provider", Assert.Single(loadedProfiles).DisplayName);
            }
            else
            {
                // Without administrator rights the protected folder cannot be created, and
                // then nothing may be saved anywhere else instead.
                Assert.False(File.Exists(Path.Combine(folderPath, ApprovedProvidersFileName)));
            }
        }
        finally
        {
            if (Directory.Exists(folderPath))
            {
                Directory.Delete(folderPath, recursive: true);
            }
        }
    }
}
