using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DnsGuardian.Core.Evaluation;


namespace DnsGuardian.Core.Profiles;

/// <summary>The outcome of checking the details of a provider the user wants to add.</summary>
/// <param name="Profile">The profile, when every check passed; otherwise null.</param>
/// <param name="Problems">What is wrong, one plain-language sentence each. Empty when <paramref name="Profile"/> is set.</param>
public sealed record DnsProfileValidationResult(DnsProfile? Profile, IReadOnlyList<string> Problems)
{
    /// <summary>True when every check passed.</summary>
    public bool IsValid => Profile is not null;
}

/// <summary>
/// Checks the details of a DNS provider the user wants to add, and builds the profile.
/// </summary>
/// <remarks>
/// <para>
/// Everything given to this class is untrusted text: typed by the user, or read back from a
/// file any program running as the user could have edited. The same checks run in both
/// cases, so a stored profile is never trusted more than a typed one.
/// </para>
/// <para>
/// A user-added profile always asks for required encryption. Only an https address is
/// accepted for DNS over HTTPS, so a user-added provider can never describe unencrypted DNS
/// as secure.
/// </para>
/// </remarks>
public static class DnsProfileValidator
{
    /// <summary>The longest provider name accepted.</summary>
    public const int MaximumDisplayNameLength = 60;

    /// <summary>The longest DNS-over-HTTPS address accepted.</summary>
    public const int MaximumDnsOverHttpsTemplateLength = 512;

    /// <summary>The most server addresses accepted per address family. Windows uses a preferred and an alternate server.</summary>
    public const int MaximumResolversPerAddressFamily = 2;

    /// <summary>Checks the details and, when they pass, builds the profile.</summary>
    /// <param name="profileId">The identifier the profile is to have. Must start with <see cref="DnsProfile.UserProfileIdPrefix"/>.</param>
    /// <param name="displayName">The provider's name as the user wrote it.</param>
    /// <param name="ipv4ResolverTexts">The IPv4 server addresses as text. Blank entries are ignored.</param>
    /// <param name="ipv6ResolverTexts">The IPv6 server addresses as text. Blank entries are ignored.</param>
    /// <param name="dnsOverHttpsTemplate">The DNS-over-HTTPS address as text.</param>
    /// <param name="existingProfiles">The profiles that already exist, built-in and user-added.</param>
    public static DnsProfileValidationResult Validate(
        string profileId,
        string? displayName,
        IEnumerable<string?> ipv4ResolverTexts,
        IEnumerable<string?> ipv6ResolverTexts,
        string? dnsOverHttpsTemplate,
        IReadOnlyList<DnsProfile> existingProfiles)
    {
        ArgumentNullException.ThrowIfNull(profileId);
        ArgumentNullException.ThrowIfNull(ipv4ResolverTexts);
        ArgumentNullException.ThrowIfNull(ipv6ResolverTexts);
        ArgumentNullException.ThrowIfNull(existingProfiles);

        List<string> problems = [];

        if (!IsValidUserProfileId(profileId))
        {
            problems.Add("The provider's identifier is not valid.");
        }
        else if (existingProfiles.Any(profile => string.Equals(profile.ProfileId, profileId, StringComparison.Ordinal)))
        {
            problems.Add("A provider with this identifier already exists.");
        }

        string trimmedDisplayName = (displayName ?? string.Empty).Trim();
        string trimmedTemplate = (dnsOverHttpsTemplate ?? string.Empty).Trim();

        // Parsed into a separate list first, so that the messages keep their order: name,
        // then addresses.
        List<string> addressProblems = [];
        List<IPAddress> ipv4Resolvers = ParseResolvers(ipv4ResolverTexts, AddressFamily.InterNetwork, "IPv4", addressProblems);
        List<IPAddress> ipv6Resolvers = ParseResolvers(ipv6ResolverTexts, AddressFamily.InterNetworkV6, "IPv6", addressProblems);

        // A well-known provider that DNS Guardian names but does not offer may be added by
        // the user, but only as itself: its own servers, under its own name, with its own
        // DNS-over-HTTPS address. Anything else that touches its name, servers or address
        // is refused below, as before.
        DnsProvider? wellKnownProviderBeingAdded = FindWellKnownProviderOwningAll([.. ipv4Resolvers, .. ipv6Resolvers]);
        if (wellKnownProviderBeingAdded is not null)
        {
            if (!string.Equals(trimmedDisplayName, wellKnownProviderBeingAdded.ProviderName, StringComparison.Ordinal))
            {
                problems.Add($"These DNS servers belong to {wellKnownProviderBeingAdded.ProviderName}. Use the name {wellKnownProviderBeingAdded.ProviderName}.");
            }

            if (!string.Equals(trimmedTemplate, wellKnownProviderBeingAdded.DnsOverHttpsTemplate, StringComparison.Ordinal))
            {
                problems.Add($"The DNS over HTTPS address of {wellKnownProviderBeingAdded.ProviderName} is {wellKnownProviderBeingAdded.DnsOverHttpsTemplate}.");
            }
        }

        AddDisplayNameProblems(trimmedDisplayName, trimmedTemplate, existingProfiles, wellKnownProviderBeingAdded, problems);

        int problemCountBeforeAddresses = problems.Count;
        problems.AddRange(addressProblems);

        // Said only when nothing was entered. When an address was entered but refused, the
        // message about that address is the useful one.
        if (ipv4Resolvers.Count == 0 && ipv6Resolvers.Count == 0 && problems.Count == problemCountBeforeAddresses)
        {
            problems.Add("Enter at least one DNS server address.");
        }

        AddAddressOwnershipProblems([.. ipv4Resolvers, .. ipv6Resolvers], existingProfiles, wellKnownProviderBeingAdded, problems);

        AddDnsOverHttpsTemplateProblems(trimmedTemplate, wellKnownProviderBeingAdded, problems);

        if (problems.Count > 0)
        {
            return new DnsProfileValidationResult(null, problems);
        }

        DnsProfile profile = new(
            profileId,
            trimmedDisplayName,
            Description: "A DNS provider you added.",
            ipv4Resolvers,
            ipv6Resolvers,
            trimmedTemplate,
            ProfileEncryptionBehavior.EncryptionRequired,
            FilteringDescription: "Not known to DNS Guardian. See the provider's own documentation.",
            VerificationDescription: "DNS Guardian verifies that Windows is set to use these servers with encryption. It cannot vouch for the provider.",
            DocumentationUrl: null,
            IsBuiltIn: false);

        return new DnsProfileValidationResult(profile, []);
    }

    /// <summary>
    /// Finds the well-known provider a DNS server address belongs to, for filling in the
    /// rest of the "Add a provider" form. Returns null for text that is not an address, for
    /// an address of no well-known provider, and for the Quad9 services, which are already offered.
    /// </summary>
    /// <remarks>
    /// The details come from the fixed list in <see cref="DnsProvider.BuiltIn"/>, which
    /// matches what Windows ships. The list Windows holds on a PC is not read for this,
    /// because any program with administrator rights can add entries to it.
    /// </remarks>
    public static DnsProvider? FindWellKnownProviderForAddress(string? addressText)
    {
        return IPAddress.TryParse((addressText ?? string.Empty).Trim(), out IPAddress? serverAddress)
            ? FindWellKnownProviderOwningAll([serverAddress])
            : null;
    }

    /// <summary>
    /// Finds the well-known provider a DNS-over-HTTPS address belongs to, for filling in
    /// the rest of the "Add a provider" form. Returns null for any other text and for
    /// the Quad9 services, which are already offered.
    /// </summary>
    public static DnsProvider? FindWellKnownProviderForDnsOverHttpsAddress(string? dnsOverHttpsAddressText)
    {
        string trimmedText = (dnsOverHttpsAddressText ?? string.Empty).Trim();
        return DnsProvider.BuiltIn.FirstOrDefault(provider =>
            !IsOfferedByDnsGuardian(provider)
            && string.Equals(provider.DnsOverHttpsTemplate, trimmedText, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// True for the providers DNS Guardian offers with a button of their own. They cannot
    /// also be added by hand, and the form is never filled in with their details.
    /// </summary>
    public static bool IsOfferedByDnsGuardian(DnsProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        return provider == DnsProvider.Quad9 || provider == DnsProvider.Quad9WithoutMalwareBlocking;
    }

    private static DnsProvider? FindWellKnownProviderOwningAll(List<IPAddress> resolvers)
    {
        return resolvers.Count == 0
            ? null
            : DnsProvider.BuiltIn.FirstOrDefault(provider =>
                !IsOfferedByDnsGuardian(provider) && resolvers.All(provider.ServerAddresses.Contains));
    }

    /// <summary>
    /// A user profile identifier is the fixed prefix followed by 1 to 40 lowercase letters,
    /// digits, or hyphens. It is used as a key only, never as a path or a command.
    /// </summary>
    public static bool IsValidUserProfileId(string profileId)
    {
        ArgumentNullException.ThrowIfNull(profileId);

        if (!profileId.StartsWith(DnsProfile.UserProfileIdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string suffix = profileId[DnsProfile.UserProfileIdPrefix.Length..];
        return suffix.Length is >= 1 and <= 40
            && suffix.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-');
    }

    private static void AddDisplayNameProblems(
        string trimmedDisplayName,
        string trimmedTemplate,
        IReadOnlyList<DnsProfile> existingProfiles,
        DnsProvider? wellKnownProviderBeingAdded,
        List<string> problems)
    {
        if (trimmedDisplayName.Length == 0)
        {
            problems.Add("Enter a name for the provider.");
            return;
        }

        if (trimmedDisplayName.Length > MaximumDisplayNameLength)
        {
            problems.Add($"The name is too long. Use at most {MaximumDisplayNameLength} characters.");
        }

        // SECURITY: the name is shown in the elevated confirmation window, above the servers
        // an administrator is asked to approve. Only plain English letters, digits and a few
        // marks are allowed, so that no invisible character, full-width digit or letter of
        // another alphabet can make one name look like another. The elevated helper cannot
        // rely on Unicode normalization: it is built without the tables normalization needs.
        if (!trimmedDisplayName.All(IsAllowedNameCharacter))
        {
            problems.Add("The name can use only English letters, digits, spaces, and these marks: period, hyphen, round brackets, ampersand and apostrophe.");
            return;
        }

        // A user-added provider must not be able to pass itself off as one DNS Guardian
        // already names, so the names of existing and well-known providers are taken. Names
        // are compared without spaces, punctuation or case.
        string comparableName = ToComparableName(trimmedDisplayName);
        IEnumerable<string> takenNames = existingProfiles.Select(profile => profile.DisplayName)
            .Concat(DnsProvider.BuiltIn.Where(provider => provider != wellKnownProviderBeingAdded).Select(provider => provider.ProviderName));
        if (takenNames.Any(takenName => string.Equals(ToComparableName(takenName), comparableName, StringComparison.Ordinal)))
        {
            problems.Add($"There is already a provider called {trimmedDisplayName}. Choose another name.");
            return;
        }

        // Nor may a name merely contain a well-known provider's name ("Quad9 Secure",
        // "Cloudflare DNS") unless lookups really go to that provider. That is so when the
        // DNS-over-HTTPS address is in the provider's own domain: encryption is required
        // for every provider the user adds, and Windows then accepts only a server that
        // proves it is that address. Other services of the same provider stay addable.
        string templateHost = Uri.TryCreate(trimmedTemplate, UriKind.Absolute, out Uri? templateAddress)
            ? templateAddress.Host
            : string.Empty;
        foreach (DnsProvider wellKnownProvider in DnsProvider.BuiltIn.Where(provider => provider != wellKnownProviderBeingAdded))
        {
            string providerWord = wellKnownProvider.ProviderName.Split(' ')[0];
            string providerDomain = GetDomain(wellKnownProvider);
            if (comparableName.Contains(ToComparableName(providerWord), StringComparison.Ordinal) && !IsHostInDomain(templateHost, providerDomain))
            {
                problems.Add($"A name with {providerWord} in it can be used only with a DNS over HTTPS address of {providerWord}'s own, ending in {providerDomain}. Choose another name.");
                return;
            }
        }
    }

    private static bool IsAllowedNameCharacter(char character)
    {
        return character is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9')
            or ' ' or '.' or '-' or '(' or ')' or '&' or '\'';
    }

    private static string ToComparableName(string name)
    {
        return new string(name.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
    }

    /// <summary>The last two parts of the host of a well-known provider's DNS-over-HTTPS address, for example "quad9.net".</summary>
    private static string GetDomain(DnsProvider wellKnownProvider)
    {
        string[] hostParts = new Uri(wellKnownProvider.DnsOverHttpsTemplate).Host.Split('.');
        return string.Join('.', hostParts.TakeLast(2));
    }

    private static bool IsHostInDomain(string host, string domain)
    {
        return string.Equals(host, domain, StringComparison.OrdinalIgnoreCase)
            || host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase);
    }

    private static List<IPAddress> ParseResolvers(
        IEnumerable<string?> resolverTexts,
        AddressFamily expectedAddressFamily,
        string addressFamilyName,
        List<string> problems)
    {
        List<IPAddress> resolvers = [];

        foreach (string? resolverText in resolverTexts)
        {
            string trimmedText = (resolverText ?? string.Empty).Trim();
            if (trimmedText.Length == 0)
            {
                continue;
            }

            if (!TryParseAddress(trimmedText, expectedAddressFamily, out IPAddress? serverAddress))
            {
                problems.Add($"{trimmedText} is not a valid {addressFamilyName} address.");
                continue;
            }

            if (!IsUsableAsDnsServer(serverAddress))
            {
                problems.Add($"{trimmedText} cannot be used as a DNS server address.");
                continue;
            }

            if (resolvers.Contains(serverAddress))
            {
                problems.Add($"{trimmedText} is entered twice.");
                continue;
            }

            resolvers.Add(serverAddress);
        }

        if (resolvers.Count > MaximumResolversPerAddressFamily)
        {
            problems.Add($"Enter at most {MaximumResolversPerAddressFamily} {addressFamilyName} addresses.");
        }

        return resolvers;
    }

    private static bool TryParseAddress(string addressText, AddressFamily expectedAddressFamily, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out IPAddress? serverAddress)
    {
        if (!IPAddress.TryParse(addressText, out serverAddress) || serverAddress.AddressFamily != expectedAddressFamily)
        {
            serverAddress = null;
            return false;
        }

        // IPAddress.TryParse accepts shorthand such as "9" or "9.9" and reads it as an IPv4
        // address the user did not mean. Only the full four-part form is accepted. IPv6
        // with a zone ("%12") names a network adapter on this PC and is not a server address.
        if (expectedAddressFamily == AddressFamily.InterNetwork)
        {
            return string.Equals(serverAddress.ToString(), addressText, StringComparison.Ordinal);
        }

        // Only the plain address is accepted: no zone, and no brackets or port, which
        // IPAddress.TryParse would silently drop.
        return addressText.All(character => char.IsAsciiHexDigit(character) || character is ':' or '.');
    }

    private static bool IsUsableAsDnsServer(IPAddress serverAddress)
    {
        if (IPAddress.IsLoopback(serverAddress)
            || serverAddress.Equals(IPAddress.Any)
            || serverAddress.Equals(IPAddress.IPv6Any)
            || serverAddress.Equals(IPAddress.Broadcast)
            || serverAddress.IsIPv6Multicast
            || serverAddress.IsIPv4MappedToIPv6)
        {
            return false;
        }

        if (serverAddress.AddressFamily == AddressFamily.InterNetwork)
        {
            byte[] addressBytes = serverAddress.GetAddressBytes();

            // 0.x.x.x is "this network", 169.254.x.x is self-assigned, and 224.0.0.0 and
            // above are multicast and reserved addresses.
            bool isSelfAssigned = addressBytes[0] == 169 && addressBytes[1] == 254;
            return addressBytes[0] != 0 && addressBytes[0] < 224 && !isSelfAssigned;
        }

        // Link-local addresses work only with a network adapter named, and the withdrawn
        // site-local range holds the addresses Windows shows when no IPv6 DNS server is
        // configured. An address that starts with 96 zero bits is an embedded IPv4 address.
        bool isEmbeddedIpv4Address = serverAddress.GetAddressBytes().Take(12).All(addressByte => addressByte == 0);
        return !serverAddress.IsIPv6LinkLocal && !serverAddress.IsIPv6SiteLocal && !isEmbeddedIpv4Address;
    }

    private static void AddAddressOwnershipProblems(
        List<IPAddress> resolvers,
        IReadOnlyList<DnsProfile> existingProfiles,
        DnsProvider? wellKnownProviderBeingAdded,
        List<string> problems)
    {
        // One address must mean one provider, or the app could not say who answers lookups.
        IEnumerable<DnsProvider> knownProviders = DnsProvider.BuiltIn
            .Where(provider => provider != wellKnownProviderBeingAdded)
            .Concat(existingProfiles.Select(profile => profile.ToRecognizedProvider()));

        foreach (DnsProvider knownProvider in knownProviders)
        {
            List<IPAddress> sharedAddresses = resolvers.Where(knownProvider.ServerAddresses.Contains).ToList();
            if (sharedAddresses.Count > 0)
            {
                string verb = sharedAddresses.Count == 1 ? "belongs" : "belong";
                problems.Add($"{string.Join(", ", sharedAddresses)} already {verb} to {knownProvider.ProviderName}, which DNS Guardian already knows.");
            }
        }
    }

    private static void AddDnsOverHttpsTemplateProblems(string trimmedTemplate, DnsProvider? wellKnownProviderBeingAdded, List<string> problems)
    {
        if (trimmedTemplate.Length == 0)
        {
            problems.Add("Enter the provider's DNS over HTTPS address. It starts with https:// and the provider publishes it.");
            return;
        }

        if (trimmedTemplate.Length > MaximumDnsOverHttpsTemplateLength)
        {
            problems.Add("The DNS over HTTPS address is too long.");
            return;
        }

        bool isHttpsAddress = Uri.TryCreate(trimmedTemplate, UriKind.Absolute, out Uri? templateAddress)
            && templateAddress.Scheme == Uri.UriSchemeHttps
            && trimmedTemplate.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            && templateAddress.Host.Length > 0;
        if (!isHttpsAddress)
        {
            problems.Add("The DNS over HTTPS address must start with https://. Without it lookups would not be encrypted.");
            return;
        }

        // Windows refused such an address with error 87 when it was applied (issue 13), so
        // it is refused here, before anyone is asked to approve anything.
        if (templateAddress!.HostNameType != UriHostNameType.Dns)
        {
            problems.Add("The DNS over HTTPS address must use the provider's name, such as dns.example.com, not a numeric address. Windows does not accept a numeric address there.");
            return;
        }

        // Plain visible ASCII only: no spaces, no invisible characters, no lookalike letters.
        if (trimmedTemplate.Any(character => character is < '!' or > '~'))
        {
            problems.Add("The DNS over HTTPS address must not contain spaces or special characters.");
            return;
        }

        if (trimmedTemplate.Contains('{', StringComparison.Ordinal) || trimmedTemplate.Contains('}', StringComparison.Ordinal))
        {
            problems.Add("Leave out the part in curly brackets, such as {?dns}. Windows uses the address without it.");
        }

        if (trimmedTemplate.Contains('@', StringComparison.Ordinal) || trimmedTemplate.Contains('#', StringComparison.Ordinal))
        {
            problems.Add("The DNS over HTTPS address must not contain a user name, a password, or a # part.");
        }

        if (templateAddress!.IsLoopback || templateAddress.Port == 0)
        {
            problems.Add("The DNS over HTTPS address must name the provider's server, not this PC.");
        }

        // An address that only looks like a well-known provider's, with that provider's
        // domain somewhere other than at the end ("dns.quad9.net.example.com"), is refused.
        foreach (DnsProvider wellKnownProvider in DnsProvider.BuiltIn)
        {
            string providerDomain = GetDomain(wellKnownProvider);
            bool containsDomain = ("." + templateAddress.Host + ".").Contains("." + providerDomain + ".", StringComparison.OrdinalIgnoreCase);
            if (containsDomain && !IsHostInDomain(templateAddress.Host, providerDomain))
            {
                problems.Add($"That DNS over HTTPS address looks like one of {wellKnownProvider.ProviderName.Split(' ')[0]}'s but is not. Check it against what the provider publishes.");
                break;
            }
        }

        // A provider the user adds must not claim the DNS-over-HTTPS address of a provider
        // DNS Guardian names itself. Two of the user's own entries may share one: a provider
        // can offer several services through the same address.
        DnsProvider? templateOwner = DnsProvider.BuiltIn.FirstOrDefault(provider =>
            provider != wellKnownProviderBeingAdded
            && string.Equals(provider.DnsOverHttpsTemplate, trimmedTemplate, StringComparison.OrdinalIgnoreCase));
        if (templateOwner is not null)
        {
            problems.Add($"That DNS over HTTPS address already belongs to {templateOwner.ProviderName}, which DNS Guardian already knows.");
        }
    }
}
