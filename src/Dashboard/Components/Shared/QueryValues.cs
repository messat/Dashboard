using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Dashboard.Components.Shared
{
    // The values a page reads from its URL and writes back, by Scan activity's rules from Issue 4, which Findings needs for
    // its own filters: an Id, and enum names such as statuses. A hand-edited or stale link must not break the page, so
    // anything that is not a value is ignored rather than thrown on (Issue 4a design, decision 8; Issue 4 plan, Review
    // Focus 1).
    public static class QueryValues
    {
        // A table's Id, such as Repositories.Id: digits only, so a sign, a space or a word is no Id
        public static int? ParseId(string? value)
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) ? id : null;
        }

        // By name ignoring case, never by number: Enum.TryParse would read "1" as the enum's second value. A name that is
        // not the enum's is ignored, and the rest come in the enum's order, each once, so the query and the URL written back
        // have one order whichever the link gave.
        public static IReadOnlyList<TEnum> ParseNames<TEnum>(string[]? names) where TEnum : struct, Enum
        {
            string[] given = names ?? Array.Empty<string>();
            return Enum.GetNames<TEnum>()
                .Where(name => given.Contains(name, StringComparer.OrdinalIgnoreCase))
                .Select(name => Enum.Parse<TEnum>(name))
                .ToList();
        }

        // Each value's name, in the order given; null for none, so the key leaves the URL rather than staying with no value
        public static string[]? Names<TEnum>(IReadOnlyList<TEnum> values) where TEnum : struct, Enum
        {
            return values.Count == 0 ? null : values.Select(value => value.ToString()).ToArray();
        }
    }
}
