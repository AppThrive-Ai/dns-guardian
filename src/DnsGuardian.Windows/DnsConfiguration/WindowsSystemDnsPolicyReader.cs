using System.Net;
using DnsGuardian.Core.Observation;
using DnsGuardian.Windows.Interop;
using Microsoft.Win32;

namespace DnsGuardian.Windows.DnsConfiguration;

/// <summary>
/// Reads the computer-wide Group Policy setting "Configure DNS over HTTPS (DoH) name
/// resolution". Read-only; needs no elevation.
/// </summary>
/// <remarks>
/// Group Policy stores its settings in the registry under the Policies key, which is where
/// this reads the value. An organization, or an administrator of this PC, sets it. It
/// overrides the per-connection encryption settings, so ignoring it could show a connection
/// as encrypted when policy has switched encryption off.
/// </remarks>
public sealed class WindowsSystemDnsPolicyReader : ISystemDnsPolicyReader
{
    private const string DnsClientPolicyKeyPath = @"SOFTWARE\Policies\Microsoft\Windows NT\DNSClient";
    private const string DnsOverHttpsPolicyValueName = "DoHPolicy";

    /// <inheritdoc />
    public DnsOverHttpsSystemPolicy ReadDnsOverHttpsSystemPolicy()
    {
        using RegistryKey? policyKey = Registry.LocalMachine.OpenSubKey(DnsClientPolicyKeyPath, writable: false);
        return InterpretPolicyValue(policyKey?.GetValue(DnsOverHttpsPolicyValueName));
    }

    /// <summary>
    /// Converts the stored value. The policy defines 1 as prohibit, 2 as allow and 3 as
    /// require. Anything else that is present is reported as not understood, never guessed.
    /// </summary>
    internal static DnsOverHttpsSystemPolicy InterpretPolicyValue(object? policyValue)
    {
        return policyValue switch
        {
            null => DnsOverHttpsSystemPolicy.NotConfigured,
            1 => DnsOverHttpsSystemPolicy.Prohibited,
            2 => DnsOverHttpsSystemPolicy.Allowed,
            3 => DnsOverHttpsSystemPolicy.Required,
            _ => DnsOverHttpsSystemPolicy.NotUnderstood,
        };
    }

    // Where Windows keeps the rules of the Name Resolution Policy Table: those set by
    // Group Policy, and those set on this PC (as Add-DnsClientNrptRule writes them, and
    // as VPN programs do). When policy sets any, Windows ignores the local ones.
    private const string PolicyNameResolutionRulesKeyPath = DnsClientPolicyKeyPath + @"\DnsPolicyConfig";
    private const string LocalNameResolutionRulesKeyPath = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig";
    private const string RuleNamesValueName = "Name";
    private const string RuleDnsServersValueName = "GenericDNSServers";

    // More than any real table holds. A bound, so that a damaged or hostile table
    // cannot make the app read without end.
    private const int MaximumRuleCount = 500;
    private const int MaximumNameCountPerRule = 2000;

    /// <inheritdoc />
    /// <remarks>
    /// Read-only, from the registry keys above; needs no elevation. Validated on
    /// Windows 11 against <c>Get-DnsClientNrptPolicy -Effective</c> (2026-12-10): the
    /// same names and servers. Only rules that name DNS servers are returned; a rule
    /// that sets something else (DNSSEC, a proxy) sends no lookups anywhere by itself.
    /// </remarks>
    public IReadOnlyList<NameResolutionRule> ReadNameResolutionRules()
    {
        try
        {
            List<NameResolutionRule> rulesFromPolicy = ReadRules(PolicyNameResolutionRulesKeyPath, isSetByPolicy: true, out bool doesPolicySetRules);
            return doesPolicySetRules ? rulesFromPolicy : ReadRules(LocalNameResolutionRulesKeyPath, isSetByPolicy: false, out _);
        }
        catch (Exception exception) when (exception is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            // Not readable: nothing is then said about rules.
            return [];
        }
    }

    private static List<NameResolutionRule> ReadRules(string rulesKeyPath, bool isSetByPolicy, out bool hasAnyRule)
    {
        List<NameResolutionRule> rules = [];
        using RegistryKey? rulesKey = Registry.LocalMachine.OpenSubKey(rulesKeyPath, writable: false);
        string[] ruleKeyNames = rulesKey?.GetSubKeyNames() ?? [];
        hasAnyRule = ruleKeyNames.Length > 0;

        foreach (string ruleKeyName in ruleKeyNames.Take(MaximumRuleCount))
        {
            using RegistryKey? ruleKey = rulesKey!.OpenSubKey(ruleKeyName, writable: false);
            NameResolutionRule? rule = InterpretRule(ruleKey?.GetValue(RuleNamesValueName), ruleKey?.GetValue(RuleDnsServersValueName), BestInterfaceReader.TryFindAdapterId);
            if (rule is not null)
            {
                // Of the name the rule is stored under, only whether it carries Windows'
                // own label is kept (NameResolutionRule.IsStoredUnderWindowsOwnLabel).
                rules.Add(rule with { IsSetByPolicy = isSetByPolicy, IsStoredUnderWindowsOwnLabel = NameResolutionRule.IsWindowsOwnRuleName(ruleKeyName) });
            }
        }

        return rules;
    }

    /// <summary>
    /// Converts one rule's stored values. The names are a list of strings (or one
    /// string); the DNS servers are addresses separated by semicolons. Anything else is
    /// left out, never guessed: a rule without names or without an address that parses
    /// is not returned.
    /// </summary>
    internal static NameResolutionRule? InterpretRule(object? namesValue, object? dnsServersValue, Func<IPAddress, Guid?> findAdapterIdThatReaches)
    {
        List<string> names = namesValue switch
        {
            string[] severalNames => [.. severalNames],
            string oneName => [oneName],
            _ => [],
        };
        names = names
            .Select(name => name.Trim())
            .Where(name => name.Length > 0)
            .Take(MaximumNameCountPerRule)
            .ToList();

        List<IPAddress> dnsServers = [];
        if (dnsServersValue is string dnsServersText)
        {
            foreach (string addressText in dnsServersText.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (IPAddress.TryParse(addressText, out IPAddress? address))
                {
                    dnsServers.Add(address);
                }
            }
        }

        if (names.Count == 0 || dnsServers.Count == 0)
        {
            return null;
        }

        return new NameResolutionRule(names, dnsServers, findAdapterIdThatReaches(dnsServers[0]));
    }
}
