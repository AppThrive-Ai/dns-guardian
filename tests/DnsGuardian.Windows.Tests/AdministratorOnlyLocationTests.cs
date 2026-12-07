using System.Security.AccessControl;
using System.Security.Principal;
using DnsGuardian.Windows.Security;
using Xunit;

namespace DnsGuardian.Windows.Tests;

/// <summary>
/// The rule that decides whether a folder can be changed only by administrators and Windows.
/// The elevated helper runs only from such a folder and keeps its snapshot only in one.
/// </summary>
/// <remarks>
/// The descriptor cases are written in SDDL, the text form Windows itself prints
/// (for example with <c>icacls</c> or <c>Get-Acl</c>). BU is Users, AU is Authenticated
/// Users, WD is Everyone, SY is SYSTEM, BA is Administrators.
/// The file-system cases only create and delete folders under the temporary folder.
/// </remarks>
public sealed class AdministratorOnlyLocationTests
{
    private const string TrustedInstallerSid = "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464";

    /// <summary>Read and execute: what ordinary users hold on an installed program's folder.</summary>
    private const string ReadAndExecuteForUsers = "(A;OICI;0x1200a9;;;BU)";

    /// <summary>
    /// The descriptor of an installed app's package folder, as read from a real installation.
    /// It contains a conditional entry (XA), which Windows uses for packaged apps.
    /// </summary>
    private const string InstalledAppFolderDescriptor =
        "O:SYG:SYD:AI"
        + "(XA;OICI;0x1200a9;;;BU;(WIN://SYSAPPID Contains \"X\"))"
        + "(A;OICI;FR;;;BU)"
        + "(A;OICIID;FA;;;" + TrustedInstallerSid + ")"
        + "(A;OICIID;FA;;;SY)"
        + "(A;CIID;0x1200a9;;;BA)"
        + "(A;OICIID;0x1200a9;;;LS)";

    private static bool AllowsOnlyAdministratorsToChange(string securityDescriptorInSddl)
    {
        return AdministratorOnlyLocation.DescriptorAllowsOnlyAdministratorsToChange(new RawSecurityDescriptor(securityDescriptorInSddl));
    }

    // ---- The rule, on security descriptors ----

    [Theory]
    [InlineData("SY")]
    [InlineData("BA")]
    [InlineData(TrustedInstallerSid)]
    public void FolderOwnedByWindowsOrAdministrators_ThatUsersCanOnlyRead_IsAccepted(string trustedOwner)
    {
        string descriptor = $"O:{trustedOwner}G:SYD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA){ReadAndExecuteForUsers}";

        Assert.True(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Fact]
    public void DescriptorOfARealInstalledAppFolder_IsAccepted()
    {
        Assert.True(AllowsOnlyAdministratorsToChange(InstalledAppFolderDescriptor));
    }

    [Fact]
    public void DescriptorOfARealInstalledAppFolder_IsReadWithItsConditionalEntry()
    {
        // Guards the test above: if the conditional entry were silently dropped while the
        // text is parsed, that test would no longer cover the kind of entry it is about.
        RawSecurityDescriptor descriptor = new(InstalledAppFolderDescriptor);

        Assert.Contains(descriptor.DiscretionaryAcl!.Cast<GenericAce>(), accessEntry => accessEntry.AceType == AceType.AccessAllowedCallback);
    }

    [Fact]
    public void ConditionalEntryThatGrantsUsersWriteAccess_IsRefused()
    {
        string descriptor = "O:SYG:SYD:(XA;OICI;FA;;;BU;(WIN://SYSAPPID Contains \"X\"))(A;OICI;FA;;;SY)";

        Assert.False(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Theory]
    [InlineData("S-1-5-21-1111111111-2222222222-3333333333-1001")]
    [InlineData("BU")]
    [InlineData("AU")]
    [InlineData("WD")]
    public void FolderOwnedByAnyoneElse_IsRefused(string untrustedOwner)
    {
        // The access list is flawless. The owner alone is the problem: an owner can always
        // rewrite the access list.
        string descriptor = $"O:{untrustedOwner}G:SYD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA){ReadAndExecuteForUsers}";

        Assert.False(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Fact]
    public void FolderOwnedByTheCurrentUser_IsRefused()
    {
        string currentUserSid = WindowsIdentity.GetCurrent().User!.Value;
        string descriptor = $"O:{currentUserSid}G:SYD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

        Assert.False(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Theory]
    [InlineData("FW", "write")]
    [InlineData("0x1301bf", "modify")]
    [InlineData("FA", "full control")]
    [InlineData("SD", "delete")]
    [InlineData("WD", "change permissions")]
    [InlineData("WO", "take ownership")]
    [InlineData("GW", "generic write")]
    [InlineData("GA", "generic all")]
    [InlineData("0x2", "create files only")]
    [InlineData("0x4", "create folders only")]
    [InlineData("0x40", "delete contents only")]
    public void FolderThatGrantsOrdinaryUsersAnyRightToChangeIt_IsRefused(string grantedRights, string rightsDescription)
    {
        foreach (string ordinaryIdentity in new[] { "BU", "AU", "WD" })
        {
            string descriptor = $"O:SYG:SYD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;{grantedRights};;;{ordinaryIdentity})";

            Assert.False(
                AllowsOnlyAdministratorsToChange(descriptor),
                $"A folder granting {rightsDescription} to {ordinaryIdentity} was accepted.");
        }
    }

    [Fact]
    public void WriteEntryForUsersThatOnlyAppliesToContents_IsRefused()
    {
        // "Inherit only" (IO) does not apply to the folder itself, but it applies to every
        // file created in it, which is where the helper and the snapshot live.
        string descriptor = "O:SYG:SYD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICIIO;GW;;;BU)";

        Assert.False(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Theory]
    [InlineData("O:SYG:SY")]
    [InlineData("O:SYG:SYD:NO_ACCESS_CONTROL")]
    public void FolderWithNoAccessListAtAll_IsRefused(string descriptorWithoutAccessList)
    {
        // Without an access list Windows gives everyone full access.
        Assert.False(AllowsOnlyAdministratorsToChange(descriptorWithoutAccessList));
    }

    [Fact]
    public void FolderWithoutAnOwner_IsRefused()
    {
        Assert.False(AllowsOnlyAdministratorsToChange("D:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)"));
    }

    [Fact]
    public void DenyEntryForUsers_DoesNotMakeAFolderUnsafe()
    {
        // A deny entry mentions write rights and an untrusted identity, but it takes access away.
        string descriptor = "O:SYG:SYD:(D;OICI;FA;;;BU)(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";

        Assert.True(AllowsOnlyAdministratorsToChange(descriptor));
    }

    // ---- The rule, on real folders ----

    // Windows puts a "CREATOR OWNER, contents only" entry (A;OICIIO;GA;;;CO) on System32 and
    // Program Files. It gives full control of a new file to whoever created it, and only
    // identities that may create files there can ever be that creator, so it is accepted.
    [Fact]
    public void WindowsSystemFolder_IsChangeableOnlyByAdministrators()
    {
        Assert.True(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(Environment.SystemDirectory));
    }

    [Fact]
    public void DescriptorOfTheWindowsSystemFolder_IsAccepted()
    {
        // As printed by Get-Acl for C:\Windows\System32 on Windows 11 (build 26320).
        string descriptor =
            $"O:{TrustedInstallerSid}G:{TrustedInstallerSid}D:PAI"
            + "(A;OICIIO;GA;;;CO)(A;OICIIO;GA;;;SY)(A;;0x1301bf;;;SY)(A;OICIIO;GA;;;BA)(A;;0x1301bf;;;BA)"
            + "(A;OICIIO;GXGR;;;BU)(A;;0x1200a9;;;BU)"
            + $"(A;CIIO;GA;;;{TrustedInstallerSid})(A;;FA;;;{TrustedInstallerSid})"
            + "(A;;0x1200a9;;;AC)(A;OICIIO;GXGR;;;AC)(A;;0x1200a9;;;S-1-15-2-2)(A;OICIIO;GXGR;;;S-1-15-2-2)";

        Assert.True(AllowsOnlyAdministratorsToChange(descriptor));
    }

    [Fact]
    public void WindowsSystemFolder_IsCheckedWithoutThrowing()
    {
        // Read-only. Holds whatever the answer is, so it keeps passing once the defect
        // described above is fixed.
        Exception? exception = Record.Exception(() => AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(Environment.SystemDirectory));

        Assert.Null(exception);
    }

    [Fact]
    public void FolderThatDoesNotExist_IsNotTrusted()
    {
        string missingFolderPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Missing." + Guid.NewGuid().ToString("N"));

        Assert.False(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(missingFolderPath));
    }

    [Fact]
    public void UserWritableFolder_IsNotTrusted()
    {
        using UserWritableTemporaryFolder userWritableFolder = new();

        Assert.False(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(userWritableFolder.FolderPath));
    }

    [Fact]
    public void ExistingUserWritableFolder_IsRefusedAndNeverRepaired()
    {
        using UserWritableTemporaryFolder userWritableFolder = new();
        string descriptorBefore = userWritableFolder.ReadAccessListInSddl();

        bool wasConfirmed = AdministratorOnlyLocation.TryCreateOrConfirm(userWritableFolder.FolderPath);

        // A folder someone else may have prepared is refused as it is. Tightening its access
        // list would not remove what was already planted in it.
        Assert.False(wasConfirmed);
        Assert.Equal(descriptorBefore, userWritableFolder.ReadAccessListInSddl());
    }

    // The app runs without administrator rights and reads the list of confirmed providers
    // in this folder, to know whether removing a provider needs the helper at all.
    [Fact]
    public void NewProtectedFolder_CanBeReadByUsers_AndChangedOnlyByAdministrators()
    {
        if (!Environment.IsPrivilegedProcess)
        {
            Assert.Skip("Creating an administrator-owned folder needs administrator rights.");
        }

        string folderPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Protected." + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.True(AdministratorOnlyLocation.TryCreateOrConfirm(folderPath));

            Assert.Equal("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)", ReadOwnerAndAccessListInSddl(folderPath));
            Assert.True(AdministratorOnlyLocation.IsChangeableOnlyByAdministrators(folderPath));
        }
        finally
        {
            Directory.Delete(folderPath, recursive: true);
        }
    }

    [Fact]
    public void ProtectedFolderOfAnEarlierVersion_IsGivenTheReadEntryForUsers_AndNothingElse()
    {
        if (!Environment.IsPrivilegedProcess)
        {
            Assert.Skip("Creating an administrator-owned folder needs administrator rights.");
        }

        // As earlier versions created it: administrators and Windows only.
        string folderPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.Protected." + Guid.NewGuid().ToString("N"));
        DirectorySecurity earlierSecurity = new();
        earlierSecurity.SetSecurityDescriptorSddlForm("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)");
        earlierSecurity.CreateDirectory(folderPath);
        try
        {
            Assert.True(AdministratorOnlyLocation.TryCreateOrConfirm(folderPath));
            string descriptorAfterFirstUse = ReadOwnerAndAccessListInSddl(folderPath);
            Assert.True(AdministratorOnlyLocation.TryCreateOrConfirm(folderPath));

            Assert.Equal("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)", descriptorAfterFirstUse);
            Assert.Equal(descriptorAfterFirstUse, ReadOwnerAndAccessListInSddl(folderPath));
        }
        finally
        {
            Directory.Delete(folderPath, recursive: true);
        }
    }

    private static string ReadOwnerAndAccessListInSddl(string folderPath)
    {
        return new DirectoryInfo(folderPath)
            .GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access)

            // Windows marks an access list it has rewritten as "auto-inherited" (AI). The
            // mark grants nothing and is left out of the comparison.
            .Replace("D:PAI", "D:P", StringComparison.Ordinal);
    }
}

/// <summary>
/// A new folder under the temporary folder that ordinary users are explicitly allowed to
/// change, deleted again when disposed.
/// </summary>
/// <remarks>
/// The grant is explicit so that the folder is user-writable whatever account runs the tests
/// and whatever the temporary folder's own access list says (CI runs elevated).
/// </remarks>
internal sealed class UserWritableTemporaryFolder : IDisposable
{
    internal UserWritableTemporaryFolder()
    {
        FolderPath = Path.Combine(Path.GetTempPath(), "DnsGuardian.Tests.UserWritable." + Guid.NewGuid().ToString("N"));

        DirectoryInfo folder = Directory.CreateDirectory(FolderPath);
        DirectorySecurity folderSecurity = folder.GetAccessControl(AccessControlSections.Access);
        folderSecurity.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            FileSystemRights.Modify,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        folder.SetAccessControl(folderSecurity);
    }

    internal string FolderPath { get; }

    internal string ReadAccessListInSddl()
    {
        return new DirectoryInfo(FolderPath)
            .GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Owner | AccessControlSections.Access);
    }

    public void Dispose()
    {
        if (Directory.Exists(FolderPath))
        {
            Directory.Delete(FolderPath, recursive: true);
        }
    }
}
