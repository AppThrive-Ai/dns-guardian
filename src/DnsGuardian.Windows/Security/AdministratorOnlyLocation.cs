using System.Security.AccessControl;
using System.Security.Principal;

namespace DnsGuardian.Windows.Security;

/// <summary>
/// Checks, and creates, folders that only administrators and Windows itself can change.
/// </summary>
/// <remarks>
/// SECURITY BOUNDARY: the elevated helper acts on two folders. It runs only from a folder
/// that passes <see cref="IsChangeableOnlyByAdministrators"/> (the installed app), and it
/// keeps its rollback snapshot only in a folder that passes it. If an unprivileged program
/// could write to either folder, it could decide what the helper does with administrator
/// rights. Any doubt counts as "not safe".
/// </remarks>
public static class AdministratorOnlyLocation
{
    /// <summary>
    /// The access rights that let someone change a folder, its contents, or its protection.
    /// The last two are the generic "write" and "all" rights.
    /// </summary>
    private const int ChangeRightsMask =
        (int)(FileSystemRights.WriteData
            | FileSystemRights.AppendData
            | FileSystemRights.WriteExtendedAttributes
            | FileSystemRights.DeleteSubdirectoriesAndFiles
            | FileSystemRights.WriteAttributes
            | FileSystemRights.Delete
            | FileSystemRights.ChangePermissions
            | FileSystemRights.TakeOwnership)
        | 0x40000000
        | 0x10000000;

    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier CreatorOwner = new(WellKnownSidType.CreatorOwnerSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    // The Windows Modules Installer service, which owns Windows' own files.
    private static readonly SecurityIdentifier TrustedInstaller = new("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464");

    /// <summary>
    /// True when the folder exists, is a real folder (not a link to somewhere else), is owned
    /// by administrators or Windows, and grants rights to change it to nobody else.
    /// </summary>
    public static bool IsChangeableOnlyByAdministrators(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);

        try
        {
            DirectoryInfo directory = new(directoryPath);
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                return false;
            }

            DirectorySecurity directorySecurity = directory.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
            return DescriptorAllowsOnlyAdministratorsToChange(new RawSecurityDescriptor(directorySecurity.GetSecurityDescriptorBinaryForm(), 0));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SystemException)
        {
            return false;
        }
    }

    /// <summary>
    /// Makes sure the folder exists and only administrators can change it.
    /// </summary>
    /// <remarks>
    /// PRIVILEGE: creating the folder requires administrator rights. A folder that already
    /// exists is never repaired: if it does not pass the check it may have been prepared by
    /// someone else, and it is refused.
    /// Users of the PC may read the folder, and nothing more. The app, which runs without
    /// administrator rights, reads the list of confirmed providers there to know whether
    /// removing a provider needs the helper. What the folder holds (DNS server addresses
    /// and provider names) is nothing a user cannot already read from Windows. A folder made
    /// by an earlier version, which passes the check, is given the same read entry.
    /// </remarks>
    /// <returns>True when the folder exists afterwards and passes <see cref="IsChangeableOnlyByAdministrators"/>.</returns>
    public static bool TryCreateOrConfirm(string directoryPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);

        try
        {
            if (!Directory.Exists(directoryPath))
            {
                DirectorySecurity directorySecurity = new();
                directorySecurity.SetOwner(Administrators);

                // Protected: nothing is inherited from the parent folder, whose rules let
                // ordinary users create files.
                directorySecurity.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                foreach (SecurityIdentifier trustedIdentity in new[] { LocalSystem, Administrators })
                {
                    directorySecurity.AddAccessRule(new FileSystemAccessRule(
                        trustedIdentity,
                        FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow));
                }

                directorySecurity.AddAccessRule(CreateReadRuleForUsers());

                // Created with its protection in one step, so there is no moment at which
                // the folder exists with weaker rules.
                directorySecurity.CreateDirectory(directoryPath);
            }

            if (!IsChangeableOnlyByAdministrators(directoryPath))
            {
                return false;
            }

            LetUsersReadWhenTheyCannot(directoryPath);
            return IsChangeableOnlyByAdministrators(directoryPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SystemException)
        {
            return false;
        }
    }

    private static FileSystemAccessRule CreateReadRuleForUsers()
    {
        return new FileSystemAccessRule(
            Users,
            FileSystemRights.ReadAndExecute,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow);
    }

    /// <summary>
    /// Adds the read entry for users to a folder that has none. Called only for a folder
    /// that has just passed <see cref="IsChangeableOnlyByAdministrators"/>, so only
    /// administrators could have shaped it. Adds no right to change anything.
    /// </summary>
    private static void LetUsersReadWhenTheyCannot(string directoryPath)
    {
        DirectoryInfo directory = new(directoryPath);
        DirectorySecurity directorySecurity = directory.GetAccessControl(AccessControlSections.Access);

        bool usersCanRead = directorySecurity
            .GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))
            .OfType<FileSystemAccessRule>()
            .Any(accessRule =>
                accessRule.AccessControlType == AccessControlType.Allow
                && accessRule.IdentityReference.Equals(Users)
                && accessRule.FileSystemRights.HasFlag(FileSystemRights.ReadAndExecute));
        if (usersCanRead)
        {
            return;
        }

        directorySecurity.AddAccessRule(CreateReadRuleForUsers());
        directory.SetAccessControl(directorySecurity);
    }

    /// <summary>The rule itself, separated from the file system so it can be tested with any security descriptor.</summary>
    internal static bool DescriptorAllowsOnlyAdministratorsToChange(RawSecurityDescriptor securityDescriptor)
    {
        if (securityDescriptor.Owner is null || !IsTrustedIdentity(securityDescriptor.Owner))
        {
            return false;
        }

        // No access list at all means everyone has full access.
        if (securityDescriptor.DiscretionaryAcl is null)
        {
            return false;
        }

        foreach (GenericAce accessEntry in securityDescriptor.DiscretionaryAcl)
        {
            bool isDenyEntry = accessEntry.AceType
                is AceType.AccessDenied
                or AceType.AccessDeniedCallback
                or AceType.AccessDeniedObject
                or AceType.AccessDeniedCallbackObject;
            if (isDenyEntry)
            {
                continue;
            }

            // An entry of a kind this code does not understand might grant anything.
            if (accessEntry is not KnownAce knownAccessEntry)
            {
                return false;
            }

            // "Creator owner" entries that apply only to new items give whoever creates a
            // file control of that file. They let nobody create one: that still needs a
            // right on the folder itself, which the other entries decide. Windows' own
            // folders, such as Program Files, carry such an entry.
            bool isCreatorOwnerTemplate =
                knownAccessEntry.SecurityIdentifier.Equals(CreatorOwner)
                && accessEntry.AceFlags.HasFlag(AceFlags.InheritOnly);
            if (isCreatorOwnerTemplate)
            {
                continue;
            }

            bool grantsChangeRights = (knownAccessEntry.AccessMask & ChangeRightsMask) != 0;
            if (grantsChangeRights && !IsTrustedIdentity(knownAccessEntry.SecurityIdentifier))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsTrustedIdentity(SecurityIdentifier identity)
    {
        return identity.Equals(LocalSystem) || identity.Equals(Administrators) || identity.Equals(TrustedInstaller);
    }
}
