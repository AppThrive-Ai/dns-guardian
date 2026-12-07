using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The app tells the user to delete the data folder only when that folder is what stops
/// the elevated helper. These tests protect the "only when": the advice deletes the saved
/// previous settings, so it must not appear for a missing or a properly protected folder.
/// </summary>
public sealed class DataFolderProblemTests
{
    [Fact]
    public void MissingDataFolder_IsNotReportedAsAProblem()
    {
        string missingFolderPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Missing." + Guid.NewGuid().ToString("N"));

        Assert.False(AdministratorOnlySnapshotFile.IsExistingFolderNotProtected(missingFolderPath));
    }

    [Fact]
    public void ProtectedFolder_IsNotReportedAsAProblem()
    {
        Assert.False(AdministratorOnlySnapshotFile.IsExistingFolderNotProtected(Environment.SystemDirectory));
    }

    [Fact]
    public void ExistingFolderAUserCanChange_IsReportedAsAProblem()
    {
        string userWritableFolderPath = Directory.CreateTempSubdirectory("DnsGuardian.Tests.UserWritable.").FullName;
        try
        {
            Assert.True(AdministratorOnlySnapshotFile.IsExistingFolderNotProtected(userWritableFolderPath));
        }
        finally
        {
            Directory.Delete(userWritableFolderPath);
        }
    }
}
