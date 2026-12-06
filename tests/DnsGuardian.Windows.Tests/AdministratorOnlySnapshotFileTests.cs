using DnsGuardian.Core.DnsChange;
using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The file that holds the settings "restore previous settings" writes back with
/// administrator rights. It may only ever be read from a folder ordinary users cannot change.
/// </summary>
/// <remarks>
/// Every test uses its own new folder under the temporary folder and deletes it afterwards.
/// The real snapshot folder under ProgramData is never touched.
/// </remarks>
public sealed class AdministratorOnlySnapshotFileTests(ITestOutputHelper testOutput)
{
    // Must match the private file name in AdministratorOnlySnapshotFile, so that the planted
    // file is the one the product would read.
    private const string SnapshotFileName = "previous-dns-settings.json";

    private static DnsSettingsSnapshot CreateValidSnapshot()
    {
        return new DnsSettingsSnapshot(
        [
            DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualRouterSettings),
            DnsChangeTestData.CreateSnapshotEntry(Guid.NewGuid(), DnsChangeTestData.ManualEncryptedSettings),
        ]);
    }

    private static string CreatePathOfMissingFolder()
    {
        return Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Snapshot." + Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public void Loading_WhenTheFolderDoesNotExist_ReturnsTheEmptySnapshot()
    {
        AdministratorOnlySnapshotFile snapshotFile = new(CreatePathOfMissingFolder());

        DnsSettingsSnapshot? loadedSnapshot = snapshotFile.TryLoad();

        Assert.NotNull(loadedSnapshot);
        Assert.Empty(loadedSnapshot.Adapters);
    }

    [Fact]
    public void Loading_FromAUserWritableFolder_IsRefusedEvenWhenTheFileIsAValidSnapshot()
    {
        // The "planted snapshot" attack: an unprivileged program prepares the folder and a
        // perfectly well-formed file naming servers of its choice, then waits for the helper
        // to "restore" them with administrator rights.
        using UserWritableTemporaryFolder userWritableFolder = new();
        byte[] plantedSnapshotBytes = DnsSettingsSnapshotSerializer.Serialize(CreateValidSnapshot());
        File.WriteAllBytes(Path.Combine(userWritableFolder.FolderPath, SnapshotFileName), plantedSnapshotBytes);
        Assert.NotNull(DnsSettingsSnapshotSerializer.TryDeserialize(plantedSnapshotBytes));

        AdministratorOnlySnapshotFile snapshotFile = new(userWritableFolder.FolderPath);

        Assert.Null(snapshotFile.TryLoad());
    }

    [Fact]
    public void Loading_FromAUserWritableFolderWithNoFile_IsRefusedToo()
    {
        // Null, not the empty snapshot: null is what stops the helper from changing DNS
        // with its rollback state in a folder anyone can write to.
        using UserWritableTemporaryFolder userWritableFolder = new();
        AdministratorOnlySnapshotFile snapshotFile = new(userWritableFolder.FolderPath);

        Assert.Null(snapshotFile.TryLoad());
    }

    [Fact]
    public void Saving_IntoAUserWritableFolder_IsRefusedAndWritesNoFile()
    {
        using UserWritableTemporaryFolder userWritableFolder = new();
        AdministratorOnlySnapshotFile snapshotFile = new(userWritableFolder.FolderPath);

        bool wasSaved = snapshotFile.TrySave(CreateValidSnapshot());

        Assert.False(wasSaved);
        Assert.Empty(Directory.GetFileSystemEntries(userWritableFolder.FolderPath));
    }

    [Fact]
    public void Saving_IntoAFolderThatDoesNotExist_CreatesAProtectedFolderOrSavesNothing()
    {
        string folderPath = CreatePathOfMissingFolder();
        AdministratorOnlySnapshotFile snapshotFile = new(folderPath);
        DnsSettingsSnapshot snapshotToSave = CreateValidSnapshot();

        try
        {
            bool wasSaved = snapshotFile.TrySave(snapshotToSave);
            testOutput.WriteLine($"Elevated: {Environment.IsPrivilegedProcess}. Saved: {wasSaved}.");

            if (Environment.IsPrivilegedProcess)
            {
                Assert.True(wasSaved, "An elevated process must be able to create the protected folder and save the snapshot.");
            }

            // Without administrator rights the folder usually cannot be created with its
            // protection, and refusing is then the correct answer. What must never happen
            // is a reported success with the snapshot in a folder users can change.
            if (wasSaved)
            {
                Assert.True(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(folderPath));
                DnsChangeTestData.AssertSameSnapshot(snapshotToSave, snapshotFile.TryLoad());
            }
            else
            {
                Assert.False(File.Exists(Path.Combine(folderPath, SnapshotFileName)));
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
