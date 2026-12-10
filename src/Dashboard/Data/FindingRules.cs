using System;
using System.Collections.Generic;
using System.Linq;

namespace Dashboard.Data
{
    // One of RepoScanner's rules as the dashboard words it: a short title for the grid, and the two paragraphs on a
    // finding's own page. RepoScanner stores only a finding's RuleId and Message, never a name or an explanation, so the
    // dashboard keeps its own catalog, as it keeps its own copy of the enums (Issue 5 design, decision 13; DASH-ADR-001).
    // WhyItMatters and HowToFix are null for a rule the catalog does not know.
    public sealed record FindingRule(string Id, string Title, string? WhyItMatters, string? HowToFix);

    // The catalog: one entry for each of RepoScanner's 15 rules, SEC001 to SEC007, PKG001 and PKG002, and CP001 to CP006
    // (Issue 5 design, decision 13). A secret rule's title is the scanner's own message; the others are short names. The
    // text is written from the rule classes in RepoScanner's src/RepoScanner.Scanner and from its design documents and
    // ADR-018, one to three plain sentences each, saying what the risk is and what to do. It claims nothing about the
    // scanner that its rules do not do, and it is reviewed in the pull request.
    public static class FindingRules
    {
        private static readonly FindingRule[] Rules =
        {
            new FindingRule(
                "SEC001",
                "Private key",
                "Whoever holds a private key can sign or decrypt as its owner, and anyone who can read this repository can copy it. It stays usable until it is revoked, however the file is changed afterwards.",
                "Treat the key as compromised: create a new key pair and revoke the old one. Keep the new private key in a key store such as Azure Key Vault, not in the repository."),
            new FindingRule(
                "SEC002",
                "Azure Storage or Service Bus key",
                "This shared key usually gives full access to the whole storage account or Service Bus namespace, unless its Service Bus policy is limited to one queue or topic. Anyone who can read this repository can use it.",
                "Regenerate the key in the Azure portal so the exposed one stops working, then take it out of the code. Prefer a managed identity, which needs no key, or keep the key in Azure Key Vault."),
            new FindingRule(
                "SEC003",
                "Password in a connection string",
                "A password in a connection string lets anyone who can read this repository sign in to that database with the same rights as the application.",
                "Change the password, since the old one is exposed, and take it out of the file. Use a managed identity if the database supports it, or read the password from configuration or Azure Key Vault at run time."),
            new FindingRule(
                "SEC004",
                "Credentials in a URL",
                "A user name and password written into a URL give access to that service to anyone who can read this repository. URLs are also often written to logs and error messages, which can spread the password further.",
                "Change the password, since the old one is exposed, and remove it from the URL. Pass credentials from configuration or a key store instead, for example in a request header."),
            new FindingRule(
                "SEC005",
                "Entra ID client secret",
                "A client secret lets anyone sign in as that application and use every permission it has been given.",
                "Create a new secret, update whatever uses it, then delete the exposed secret from the app registration. Prefer a managed identity, which has no secret to leak, or keep the secret in Azure Key Vault."),
            new FindingRule(
                "SEC006",
                "NuGet API key",
                "A nuget.org API key lets anyone publish packages as the key's owner, and anyone who installs them then runs that code.",
                "Revoke the key on nuget.org and create a new one, limited to the packages and permissions it needs. Keep the new key in a secret pipeline variable or a key store, not in the repository."),
            new FindingRule(
                "SEC007",
                "Password, secret or key in a named setting",
                "A setting named like a password, secret, token or key holds a value that looks real, so it may let anyone who can read this repository sign in or call a service. This rule goes by the setting's name, so some findings are harmless values.",
                "If the value is real, change it and move it out of the repository into configuration or a key store. If it is not a secret, mark the finding false positive and give the reason."),
            new FindingRule(
                "PKG001",
                "Vulnerable package",
                "This version of the package has a known security vulnerability, described in the advisory. Whether it can be used against this app depends on how the package is used, but the safe course is to update.",
                "Open the advisory to see which version fixes it, then update the package and test the app. If there is no fixed version yet, follow the advisory's advice or replace the package."),
            new FindingRule(
                "PKG002",
                "Deprecated package",
                "This version of the package is marked deprecated on nuget.org: it is no longer maintained, or it has critical bugs, and the finding's message says which. It may never get another fix, security or otherwise.",
                "Open the package page to read the author's notice and any package it suggests instead. Move to the suggested replacement, or to a newer version that is not deprecated, then rebuild and test."),
            new FindingRule(
                "CP001",
                "SQL built from strings",
                "SQL built by joining strings can let a value change the query, which is SQL injection. Someone who controls that value could read or change data they should not reach.",
                "Pass each value as a parameter: add it to the command's Parameters, or pass an interpolated string straight to FromSql or ExecuteSql, which make its values parameters. Do not build the query with +, string.Format, string.Concat or an interpolated string passed to anything but FromSql or ExecuteSql: new SqlCommand($\"SELECT * FROM Users WHERE Id = {id}\") is built from strings too."),
            new FindingRule(
                "CP002",
                "Unsafe deserialisation",
                "BinaryFormatter, LosFormatter, NetDataContractSerializer, ObjectStateFormatter and Newtonsoft.Json with a TypeNameHandling other than None let the data they read choose which types are created, so untrusted data can run an attacker's code.",
                "Use System.Text.Json, or set Newtonsoft.Json's TypeNameHandling to None. Never read data from outside the app with BinaryFormatter, LosFormatter, NetDataContractSerializer or ObjectStateFormatter."),
            new FindingRule(
                "CP003",
                "Certificate validation switched off",
                "A certificate check that accepts every certificate means the app cannot tell the real server from an impostor, so anyone between the app and the server can read or change the traffic.",
                "Remove the callback so the normal certificate check runs, or check the certificate inside it and accept only the one you expect. If it was added to get past a development certificate, trust that certificate on your machine instead."),
            new FindingRule(
                "CP004",
                "Weak algorithm",
                "MD5, DES, RC2, SHA1 and TripleDES are broken or weak, so data protected with them can be forged or decrypted. Used only for a checksum, they are often harmless.",
                "Use SHA-256 or stronger for hashing and AES for encryption. If it is only a checksum and nothing relies on it for security, mark the finding false positive and say so in the reason."),
            new FindingRule(
                "CP005",
                "Any website allowed by CORS",
                "Allowing any origin lets any website call this API from a user's browser. That matters most when the API trusts the user's cookies or sign-in.",
                "List the origins you trust with WithOrigins instead of allowing every one. If the API is public and uses no cookies or sign-in, mark the finding false positive and say so in the reason."),
            new FindingRule(
                "CP006",
                "Empty catch block",
                "A catch block with nothing in it makes an error disappear without a trace, so a failure goes unnoticed and is hard to diagnose later.",
                "Log or handle the exception. If ignoring it is deliberate, add a comment inside the block saying why: a catch block with a comment is not reported.")
        };

        // Looked up by the scanner's own id, which is upper case, so the match is exact
        private static readonly Dictionary<string, FindingRule> ById = Rules.ToDictionary(rule => rule.Id, StringComparer.Ordinal);

        // The 15 rules, secrets first, then packages, then code patterns
        public static IReadOnlyList<FindingRule> All { get; } = Array.AsReadOnly(Rules);

        // The rule's entry. An id the catalog does not know, such as a rule added to the scanner later, is its own title
        // and has no Why or How, so the page shows it without those sections and never fails (decision 13).
        public static FindingRule For(string ruleId)
        {
            return ById.TryGetValue(ruleId, out FindingRule? rule) ? rule : new FindingRule(ruleId, ruleId, null, null);
        }

        // The ids of the rules whose title contains the text, ignoring case, in catalog order. The titles live in code, so
        // the Findings page's search turns a title match into a RuleId in this list (decision 26).
        public static IReadOnlyList<string> IdsWhoseTitleContains(string text)
        {
            return Rules
                .Where(rule => rule.Title.Contains(text, StringComparison.OrdinalIgnoreCase))
                .Select(rule => rule.Id)
                .ToList();
        }
    }

    // A finding's name in two parts, so a page can mute the second: the rule's title alone, or for a package finding the
    // package and its version, then what is wrong with it (Issue 5 design, decision 14)
    public sealed record FindingName(string Main, string? Detail)
    {
        // A middle dot (U+00B7) with a space each side, as the design writes it
        private const string Separator = " · ";

        // "Empty catch block", or "System.Text.Json 8.0.3 · GHSA-hh2w-p6rv-4g7w"
        public override string ToString()
        {
            return Detail is null ? Main : Main + Separator + Detail;
        }
    }

    // Names a finding for the grid's Finding column, a finding's title and breadcrumb, the dialog's subtitle and the toasts
    // (Issue 5 design, decision 14)
    public static class FindingNames
    {
        private const string VulnerablePackageRuleId = "PKG001";

        // The prefix of an advisory in GitHub's database, as the advisory addresses nuget.org gives end
        private const string AdvisoryPrefix = "GHSA-";

        // Every finding is named by its rule's title, except a package finding that has a package, which is named by it:
        // {PackageName} {PackageVersion} · {what}. For PKG001 what is the advisory's ID, the last part of AdvisoryUrl when
        // it starts GHSA-, because RepoScanner writes one finding per advisory and one package version can have two; in
        // every other case it is the rule's title, which is "Vulnerable package" for PKG001 and "Deprecated package" for
        // PKG002.
        public static FindingName For(ScannerType type, string ruleId, string? packageName, string? packageVersion, string? advisoryUrl)
        {
            FindingRule rule = FindingRules.For(ruleId);

            if (type != ScannerType.Package || string.IsNullOrWhiteSpace(packageName))
            {
                return new FindingName(rule.Title, null);
            }

            string package = string.IsNullOrWhiteSpace(packageVersion) ? packageName : packageName + " " + packageVersion;
            string? advisoryId = ruleId == VulnerablePackageRuleId ? AdvisoryId(advisoryUrl) : null;
            return new FindingName(package, advisoryId ?? rule.Title);
        }

        // The last part of the address, if it is an advisory's ID. A query or a fragment and a trailing slash are not part
        // of it.
        private static string? AdvisoryId(string? advisoryUrl)
        {
            if (string.IsNullOrWhiteSpace(advisoryUrl))
            {
                return null;
            }

            int end = advisoryUrl.IndexOfAny(new[] { '?', '#' });
            string path = (end < 0 ? advisoryUrl : advisoryUrl[..end]).TrimEnd('/');
            string last = path[(path.LastIndexOf('/') + 1)..];
            return last.StartsWith(AdvisoryPrefix, StringComparison.Ordinal) ? last : null;
        }
    }
}
