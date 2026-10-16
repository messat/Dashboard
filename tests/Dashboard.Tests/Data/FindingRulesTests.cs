using System.Collections.Generic;
using System.Linq;
using Dashboard.Data;
using NUnit.Framework;

namespace Dashboard.Tests.Data
{
    // The dashboard's own catalog of RepoScanner's 15 rules, and the name a finding is shown under (Issue 5 design,
    // decisions 13 and 14)
    [TestFixture]
    public class FindingRulesTests
    {
        // Each rule's id and title: a secret rule's title is the scanner's own message (decision 13)
        private static readonly (string Id, string Title)[] Titles =
        {
            ("SEC001", "Private key"),
            ("SEC002", "Azure Storage or Service Bus key"),
            ("SEC003", "Password in a connection string"),
            ("SEC004", "Credentials in a URL"),
            ("SEC005", "Entra ID client secret"),
            ("SEC006", "NuGet API key"),
            ("SEC007", "Password, secret or key in a named setting"),
            ("PKG001", "Vulnerable package"),
            ("PKG002", "Deprecated package"),
            ("CP001", "SQL built from strings"),
            ("CP002", "Unsafe deserialisation"),
            ("CP003", "Certificate validation switched off"),
            ("CP004", "Weak algorithm"),
            ("CP005", "Any website allowed by CORS"),
            ("CP006", "Empty catch block")
        };

        [Test]
        public void All_HasEachRuleWithTextForEach()
        {
            IReadOnlyList<FindingRule> rules = FindingRules.All;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rules.Select(rule => rule.Id), Is.EqualTo(Titles.Select(title => title.Id)));
                Assert.That(rules.Select(rule => rule.Title), Is.EqualTo(Titles.Select(title => title.Title)));
                Assert.That(rules.Where(rule => string.IsNullOrWhiteSpace(rule.WhyItMatters)).Select(rule => rule.Id), Is.Empty);
                Assert.That(rules.Where(rule => string.IsNullOrWhiteSpace(rule.HowToFix)).Select(rule => rule.Id), Is.Empty);
            }
        }

        // The text rules for everything the dashboard writes: no em dash, and one to three sentences each
        [Test]
        public void All_TextHasNoEmDashAndIsOneToThreeSentences()
        {
            // U+2014, written as its number so this file holds no em dash itself
            const char emDash = (char)0x2014;
            List<string> withEmDash = new List<string>();
            List<string> wrongLength = new List<string>();

            foreach (FindingRule rule in FindingRules.All)
            {
                foreach (string text in new[] { rule.Title, rule.WhyItMatters!, rule.HowToFix! })
                {
                    if (text.Contains(emDash))
                    {
                        withEmDash.Add(rule.Id);
                    }
                }

                foreach (string text in new[] { rule.WhyItMatters!, rule.HowToFix! })
                {
                    int sentences = CountSentences(text);
                    if (sentences < 1 || sentences > 3 || !text.EndsWith('.'))
                    {
                        wrongLength.Add(rule.Id + ": " + text);
                    }
                }
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(withEmDash, Is.Empty);
                Assert.That(wrongLength, Is.Empty);
            }
        }

        [Test]
        public void For_AKnownRule_GivesItsEntry()
        {
            FindingRule rule = FindingRules.For("CP006");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rule.Id, Is.EqualTo("CP006"));
                Assert.That(rule.Title, Is.EqualTo("Empty catch block"));
                Assert.That(rule.WhyItMatters, Is.Not.Null.And.Not.Empty);
                Assert.That(rule.HowToFix, Is.Not.Null.And.Not.Empty);
            }
        }

        // A rule added to the scanner later shows its id and has no Why or How sections, never an error (decision 13)
        [Test]
        public void For_AnUnknownRule_IsItsOwnId()
        {
            FindingRule rule = FindingRules.For("CP099");

            Assert.That(rule, Is.EqualTo(new FindingRule("CP099", "CP099", null, null)));
        }

        // The id is the scanner's own, so a differently cased one is not a known rule
        [Test]
        public void For_AnIdInAnotherCase_IsUnknown()
        {
            Assert.That(FindingRules.For("cp006").Title, Is.EqualTo("cp006"));
        }

        [Test]
        public void IdsWhoseTitleContains_IgnoresCase()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(FindingRules.IdsWhoseTitleContains("catch"), Is.EqualTo(new[] { "CP006" }));
                Assert.That(FindingRules.IdsWhoseTitleContains("CATCH"), Is.EqualTo(new[] { "CP006" }));
                Assert.That(FindingRules.IdsWhoseTitleContains("Empty Catch"), Is.EqualTo(new[] { "CP006" }));
            }
        }

        // Every rule whose title holds the text, in the catalog's order
        [Test]
        public void IdsWhoseTitleContains_GivesEveryMatchInCatalogOrder()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(FindingRules.IdsWhoseTitleContains("package"), Is.EqualTo(new[] { "PKG001", "PKG002" }));
                Assert.That(FindingRules.IdsWhoseTitleContains("key"), Is.EqualTo(new[] { "SEC001", "SEC002", "SEC006", "SEC007" }));
                Assert.That(FindingRules.IdsWhoseTitleContains("no such rule"), Is.Empty);
            }
        }

        // The rule's title is the rule's, not its id: searching "CP006" finds nothing here, and the page finds the id in
        // the text columns instead
        [Test]
        public void IdsWhoseTitleContains_LooksAtTitlesNotIds()
        {
            Assert.That(FindingRules.IdsWhoseTitleContains("CP006"), Is.Empty);
        }

        [TestCase(ScannerType.CodePattern, "CP006", null, null, null, "Empty catch block")]
        [TestCase(ScannerType.Secret, "SEC001", null, null, null, "Private key")]
        [TestCase(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w", "System.Text.Json 8.0.3 · GHSA-hh2w-p6rv-4g7w")]
        [TestCase(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", "https://example.com/advisories/12345", "System.Text.Json 8.0.3 · Vulnerable package")]
        [TestCase(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", null, "System.Text.Json 8.0.3 · Vulnerable package")]
        [TestCase(ScannerType.Package, "PKG002", "Microsoft.Identity.Client", "4.59.0", "https://www.nuget.org/packages/microsoft.identity.client/4.59.0", "Microsoft.Identity.Client 4.59.0 · Deprecated package")]
        public void Names_ForEachKind(ScannerType type, string ruleId, string? packageName, string? packageVersion, string? advisoryUrl, string expected)
        {
            FindingName name = FindingNames.For(type, ruleId, packageName, packageVersion, advisoryUrl);

            Assert.That(name.ToString(), Is.EqualTo(expected));
        }

        // The part before the dot and the part after it are separate, so a page can mute the second (decision 14)
        [Test]
        public void Names_ForAPackage_SplitsMainFromDetail()
        {
            FindingName name = FindingNames.For(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", "https://github.com/advisories/GHSA-hh2w-p6rv-4g7w");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(name.Main, Is.EqualTo("System.Text.Json 8.0.3"));
                Assert.That(name.Detail, Is.EqualTo("GHSA-hh2w-p6rv-4g7w"));
            }
        }

        [Test]
        public void Names_ForANonPackage_HasNoDetail()
        {
            FindingName name = FindingNames.For(ScannerType.CodePattern, "CP001", null, null, null);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(name.Main, Is.EqualTo("SQL built from strings"));
                Assert.That(name.Detail, Is.Null);
            }
        }

        // The advisory's ID is the last part of its address, whether or not the address ends in a slash
        [TestCase("https://github.com/advisories/GHSA-hh2w-p6rv-4g7w/")]
        [TestCase("https://github.com/advisories/GHSA-hh2w-p6rv-4g7w?ref=nuget")]
        public void Names_ForAnAdvisoryAddressWithATrailingPart_StillFindsTheId(string advisoryUrl)
        {
            FindingName name = FindingNames.For(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", advisoryUrl);

            Assert.That(name.Detail, Is.EqualTo("GHSA-hh2w-p6rv-4g7w"));
        }

        // Only an advisory whose ID starts GHSA- is named by it (decision 14)
        [Test]
        public void Names_ForAnAdvisoryWhoseIdIsNotGhsa_UsesTheRuleTitle()
        {
            FindingName name = FindingNames.For(ScannerType.Package, "PKG001", "System.Text.Json", "8.0.3", "https://github.com/advisories/CVE-2024-30105");

            Assert.That(name.Detail, Is.EqualTo("Vulnerable package"));
        }

        // A rule the catalog does not know is named by its id, and a package finding of one still has its package
        [Test]
        public void Names_ForAnUnknownRule_UseTheId()
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(FindingNames.For(ScannerType.CodePattern, "CP099", null, null, null).ToString(), Is.EqualTo("CP099"));
                Assert.That(FindingNames.For(ScannerType.Package, "PKG099", "Some.Package", "1.0.0", null).ToString(), Is.EqualTo("Some.Package 1.0.0 · PKG099"));
            }
        }

        // A package finding with no package name falls back to the rule's title rather than a name starting with a space
        [Test]
        public void Names_ForAPackageFindingWithNoPackageName_UseTheRuleTitle()
        {
            Assert.That(FindingNames.For(ScannerType.Package, "PKG001", null, null, null).ToString(), Is.EqualTo("Vulnerable package"));
        }

        // One sentence ends at a full stop that is the last character or is followed by a space, so System.Text.Json is
        // not three
        private static int CountSentences(string text)
        {
            int sentences = 0;
            for (int index = 0; index < text.Length; index++)
            {
                if (text[index] == '.' && (index == text.Length - 1 || text[index + 1] == ' '))
                {
                    sentences++;
                }
            }

            return sentences;
        }
    }
}
