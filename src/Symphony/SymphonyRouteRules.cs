using System.Globalization;
using System.Text;

namespace Symphony.Language;

/// <summary>Bounded, deterministic routing decisions. Never executes an agent or tool.</summary>
public static class SymphonyRouteRules
{
    private const int MaxRules = 128;
    private const int MaxTextBytes = 65_536;
    public sealed record Rule(string Primary, string? Secondary, string[] Terms, string[] SecondaryTerms, int Line);
    public sealed record Resolution(string? Primary, string? Secondary, int? MatchedLine);

    public static IReadOnlyList<Rule> Parse(IReadOnlyList<SymphonySourceLine> body)
    {
        var rules = new List<Rule>();
        bool fallback = false;
        foreach (var line in body.Where(l => l.Tokens[0] == "route"))
        {
            if (!string.Equals(line.Stave, "routing", StringComparison.OrdinalIgnoreCase) ||
                line.Tokens.Count != 5 || fallback || rules.Count >= MaxRules)
                throw Invalid(line, "route requires a routing stave, four operands, and a final-only fallback");
            var primary = line.Tokens[1];
            var secondary = line.Tokens[2] == "-" ? null : line.Tokens[2];
            if (!IsRole(primary) || (secondary is not null && !IsRole(secondary)))
                throw Invalid(line, "route roles must be identifiers");
            var terms = Terms(line.Tokens[3], true, false, line);
            var secondaryTerms = Terms(line.Tokens[4], true, true, line);
            if ((secondary is null) != (secondaryTerms.Length == 0))
                throw Invalid(line, "a secondary role and matching terms must be declared together");
            fallback = terms.Length == 1 && terms[0] == "*";
            rules.Add(new Rule(primary, secondary, terms, secondaryTerms, line.Line));
        }
        return rules.AsReadOnly();
    }

    public static Resolution Resolve(IReadOnlyList<Rule> rules, string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxTextBytes)
            throw new FormatException("Routing text exceeds its size bound.");
        var normal = Normalize(text);
        foreach (var rule in rules)
        {
            if (!Matches(rule.Terms, normal)) continue;
            return new Resolution(rule.Primary,
                rule.Secondary is not null && Matches(rule.SecondaryTerms, normal) ? rule.Secondary : null,
                rule.Line);
        }
        return new Resolution(null, null, null);
    }

    private static bool IsRole(string role) => role.Length is > 0 and <= 64 &&
        role.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
        char.IsAsciiLetter(role[0]);

    private static string[] Terms(string raw, bool allowWildcard, bool allowEmpty, SymphonySourceLine line)
    {
        if (raw == "-" && allowEmpty) return [];
        if (raw == "*" && allowWildcard) return ["*"];
        var parts = raw.Split(',');
        if (parts.Length > 64 || parts.Any(p => p.Length is < 1 or > 64 ||
            !p.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-')))
            throw Invalid(line, "route terms must be comma-separated identifiers, * or - where allowed");
        var result = parts.Select(Normalize).ToArray();
        if (result.Any(string.IsNullOrWhiteSpace) || result.Distinct(StringComparer.Ordinal).Count() != result.Length)
            throw Invalid(line, "route terms are empty or duplicated");
        return result;
    }

    private static bool Matches(IEnumerable<string> terms, string text) =>
        terms.Any(term => term == "*" || text.Contains(term, StringComparison.Ordinal));

    private static string Normalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;
        foreach (var character in value.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            var c = character is 'ł' or 'Ł' ? 'l' : char.ToLowerInvariant(character);
            if (char.IsWhiteSpace(c) || c is '_' or '-')
            {
                pendingSpace = builder.Length != 0;
                continue;
            }
            if (pendingSpace) builder.Append(' ');
            builder.Append(c);
            pendingSpace = false;
        }
        return builder.ToString();
    }

    private static FormatException Invalid(SymphonySourceLine line, string message) =>
        new($"Symphony line {line.Line}: {message}.");
}
