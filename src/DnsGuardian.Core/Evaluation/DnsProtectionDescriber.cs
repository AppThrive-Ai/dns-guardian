namespace DnsGuardian.Core.Evaluation;

/// <summary>
/// Turns an evaluation into the plain-language text the app shows.
/// </summary>
/// <remarks>
/// Wording rules: a state is always given as text, never by color alone. The app says
/// whether DNS is secured and by whom; it does not speak of policies. A DNS provider that is
/// not recognized is described as exactly that, never as unsafe. Loss of connectivity is
/// described as a connection matter, not a security incident.
/// </remarks>
public static class DnsProtectionDescriber
{
    /// <summary>The name of the state, exactly as the product defines it.</summary>
    public static string DescribeState(DnsProtectionState state)
    {
        return state switch
        {
            DnsProtectionState.DnsSecured => "DNS Secured",
            DnsProtectionState.DnsPartlySecured => "DNS Partly Secured",
            DnsProtectionState.DnsNotSecured => "DNS Not Secured",
            DnsProtectionState.DnsViaVpn => "DNS via VPN",
            DnsProtectionState.DnsViaRule => "DNS via Rule",
            _ => "No Internet",
        };
    }

    /// <summary>One or two sentences saying what the state means for this evaluation.</summary>
    public static string DescribeSummary(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        return evaluation.State switch
        {
            DnsProtectionState.DnsSecured =>
                $"Your DNS lookups are set to be encrypted, and are provided by {DescribeProviders(evaluation)}.",
            DnsProtectionState.DnsPartlySecured =>
                $"Not fully private. Your DNS lookups are set to be encrypted, and are provided by {DescribeProviders(evaluation)}, but Windows is allowed to fall back to unencrypted DNS, which is not private.",
            DnsProtectionState.DnsNotSecured =>
                "Some or all of your DNS lookups are not set to be encrypted. The reasons are listed below.",
            _ => "Windows does not report normal Internet access, so DNS is not being checked right now.",
        };
    }

    /// <summary>
    /// Says, for a provider Windows is set to that DNS Guardian recognizes but does not
    /// set, that DNS Guardian did not set it. Returns an empty text when every named
    /// provider is one DNS Guardian sets, or when DNS is not being evaluated.
    /// </summary>
    /// <remarks>
    /// DNS Guardian sets Quad9 only, so it can say that it did not set another provider.
    /// It does not say who did: it does not know (attribution rule). The sentence tells
    /// the user why there is no button for a provider the status names.
    /// </remarks>
    /// <param name="evaluation">The evaluation shown.</param>
    /// <param name="namesOfProvidersDnsGuardianSets">The names of the providers DNS Guardian can set.</param>
    public static string DescribeProvidersDnsGuardianDoesNotSet(DnsProtectionEvaluation evaluation, IEnumerable<string> namesOfProvidersDnsGuardianSets)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        ArgumentNullException.ThrowIfNull(namesOfProvidersDnsGuardianSets);

        // When DNS is not secured the status says who answers in full instead
        // (DnsExplainer.ExplainWhoAnswers), and without Internet access nothing is evaluated.
        if (evaluation.State is not (DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured))
        {
            return string.Empty;
        }

        HashSet<string> namesDnsGuardianSets = new(namesOfProvidersDnsGuardianSets, StringComparer.Ordinal);
        List<string> namesOfOtherProviders = evaluation.ProviderNames.Where(providerName => !namesDnsGuardianSets.Contains(providerName)).ToList();
        if (namesOfOtherProviders.Count == 0)
        {
            return string.Empty;
        }

        string verb = namesOfOtherProviders.Count == 1 ? "was" : "were";
        return $"{JoinWithAnd(namesOfOtherProviders)} {verb} not set by DNS Guardian, which sets only Quad9.";
    }

    private static string JoinWithAnd(List<string> names)
    {
        return names.Count <= 2
            ? string.Join(" and ", names)
            : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];
    }

    /// <summary>
    /// Says who provides DNS on this PC's active adapters: recognized providers by name, any
    /// others by address.
    /// </summary>
    public static string DescribeProviders(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        List<string> providerDescriptions = [.. evaluation.ProviderNames];
        if (evaluation.UnrecognizedServerAddresses.Count > 0)
        {
            string noun = evaluation.UnrecognizedServerAddresses.Count == 1 ? "a provider" : "providers";
            providerDescriptions.Add($"{noun} DNS Guardian does not recognize ({string.Join(", ", evaluation.UnrecognizedServerAddresses)})");
        }

        return providerDescriptions.Count switch
        {
            0 => "an unknown provider",
            1 => providerDescriptions[0],
            _ => $"{string.Join(", ", providerDescriptions.Take(providerDescriptions.Count - 1))} and {providerDescriptions[^1]}",
        };
    }

    /// <summary>
    /// The state in one short line, with the provider when one recognized provider
    /// encrypts: "DNS Secured by Quad9", or just "DNS Not Secured". The first item of the
    /// tray menu.
    /// </summary>
    public static string DescribeStateLine(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);

        // The VPN's name is in quotation marks: a tunnel can be named like a provider.
        if (evaluation.StateAtTheTop == DnsProtectionState.DnsViaVpn)
        {
            return $"{DescribeState(DnsProtectionState.DnsViaVpn)} \"{evaluation.NameOfVpnAskedFirst}\"";
        }

        if (evaluation.StateAtTheTop == DnsProtectionState.DnsViaRule)
        {
            return DescribeState(DnsProtectionState.DnsViaRule);
        }

        string stateText = DescribeState(evaluation.State);
        bool isEncrypted = evaluation.State is DnsProtectionState.DnsSecured or DnsProtectionState.DnsPartlySecured;
        bool isOneRecognizedProvider = evaluation.ProviderNames.Count == 1 && evaluation.UnrecognizedServerAddresses.Count == 0;

        return isEncrypted && isOneRecognizedProvider
            ? $"{stateText} by {evaluation.ProviderNames[0]}"
            : stateText;
    }

    /// <summary>The tray icon's tooltip: the app's name and the state line.</summary>
    public static string DescribeForTooltip(DnsProtectionEvaluation evaluation)
    {
        return $"DNS Guardian: {DescribeStateLine(evaluation)}";
    }

    /// <summary>Every reason the state is not Secured, one per line. Empty when it is Secured.</summary>
    public static string DescribeFindings(DnsProtectionEvaluation evaluation)
    {
        ArgumentNullException.ThrowIfNull(evaluation);
        return string.Join(Environment.NewLine, evaluation.Findings.Select(DescribeFinding));
    }

    /// <summary>Describes one finding in a sentence.</summary>
    public static string DescribeFinding(ProtectionFinding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);

        string adapterName = finding.AdapterDisplayName ?? "a connection";
        string serverAddress = finding.ServerAddress?.ToString() ?? "a DNS server";

        return finding.Kind switch
        {
            ProtectionFindingKind.WindowsReportsNoInternet =>
                "Windows reports no Internet connection.",
            ProtectionFindingKind.WindowsReportsLimitedInternet =>
                "Windows reports limited Internet access. This network may require you to sign in first, as guest and hotel Wi-Fi often do.",
            ProtectionFindingKind.NoConnectionToEvaluate =>
                "No active Wi-Fi or Ethernet connection was found to check, so DNS Guardian cannot confirm how DNS is set up.",
            ProtectionFindingKind.NoDnsServersFound =>
                $"{adapterName}: no DNS servers were found to check.",
            ProtectionFindingKind.DnsSettingsUnreadable =>
                $"{adapterName}: Windows did not report this connection's DNS settings, so they could not be checked.",
            ProtectionFindingKind.EncryptionNotConfigured =>
                $"{adapterName}: no encryption is set up for DNS server {serverAddress}, so lookups to it are sent unencrypted.",
            ProtectionFindingKind.PlaintextFallbackAllowed =>
                $"{adapterName}: lookups to DNS server {serverAddress} are set to be encrypted, but Windows is allowed to fall back to unencrypted DNS if the encrypted connection fails.",
            ProtectionFindingKind.VpnOrVirtualAdapterUsesUnencryptedDns =>
                $"The VPN or virtual network \"{adapterName}\" uses its own DNS servers, for which Windows holds no encryption setting. Some lookups may go through it. This is common and expected with a work VPN.",
            ProtectionFindingKind.OtherConnectionUsesUnencryptedDns =>
                $"The other active connection \"{adapterName}\" uses DNS servers that are not set up for encryption, and some lookups may go through it. DNS Guardian only manages Wi-Fi and Ethernet.",
            ProtectionFindingKind.UnmanagedAdapterAllowsPlaintextFallback =>
                $"The connection \"{adapterName}\" has DNS set to be encrypted, but Windows is allowed to fall back to unencrypted DNS for it.",
            ProtectionFindingKind.SystemPolicyProhibitsDnsOverHttps =>
                "A Windows policy on this PC turns DNS over HTTPS off, so the encryption settings have no effect. An organization or an administrator sets this policy.",
            ProtectionFindingKind.EncryptionCouldNotBeConfirmed =>
                $"{adapterName}: DNS server {serverAddress} has an encryption setting, but DNS Guardian could not confirm that it leads to encrypted lookups.",
            ProtectionFindingKind.SystemPolicyNotUnderstood =>
                "A Windows policy for DNS over HTTPS is set to a value DNS Guardian does not recognize, so its effect could not be confirmed.",
            _ => "A check could not be completed.",
        };
    }
}
