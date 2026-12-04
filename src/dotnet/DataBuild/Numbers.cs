using System.Globalization;
using System.Text.RegularExpressions;

namespace DataBuild;

/// <summary>A number with its unit: "", "percent", "thousand", "million" or "billion".</summary>
public sealed record ParsedValue(decimal Number, string Unit, string Digits);

/// <summary>
/// The value grammar shared with extract/grader.py. The grader's self-check (every gold answer must
/// grade correct) fails if the two drift apart. Matching lives in Grader.cs.
/// </summary>
public static partial class Numbers
{
    private const string Num = @"(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?";

    [GeneratedRegex(
        @"^\s*(?<neg1>-)?\s*\$?\s*(?<neg2>-)?\s*(?:\(\s*\$?\s*(?<paren>" + Num + @")\s*\)|(?<num>" + Num + @"))\s*" +
        @"(?<unit>%|percent|thousands?|millions?|billions?|\(\s*in\s+(?:thousands|millions|billions)\s*\))?\s*\.?\s*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Value();

    public static readonly IReadOnlyDictionary<string, decimal> Multipliers = new Dictionary<string, decimal>
    {
        [""] = 1m,
        ["percent"] = 1m,
        ["thousand"] = 1_000m,
        ["million"] = 1_000_000m,
        ["billion"] = 1_000_000_000m,
    };

    /// <summary>Parses text that is exactly one number, or returns null.</summary>
    public static ParsedValue? Parse(string text)
    {
        var match = Value().Match(text);
        if (!match.Success)
            return null;
        var digits = match.Groups["paren"].Success ? match.Groups["paren"].Value : match.Groups["num"].Value;
        var number = decimal.Parse(digits.Replace(",", ""), CultureInfo.InvariantCulture);
        var negative = match.Groups["paren"].Success || match.Groups["neg1"].Success || match.Groups["neg2"].Success;
        return new ParsedValue(negative ? -number : number, NormalizeUnit(match.Groups["unit"].Value), digits);
    }

    private static string NormalizeUnit(string raw)
    {
        var unit = raw.ToLowerInvariant().Trim('(', ')', ' ');
        if (unit == "%")
            return "percent";
        if (unit.StartsWith("in "))
            unit = unit[3..].Trim();
        return unit.TrimEnd('s');
    }

    /// <summary>The forms used to find the evidence: the digits as written, without and with commas.</summary>
    public static IReadOnlyList<string> LocationForms(ParsedValue value) =>
        new[] { value.Digits, Plain(Math.Abs(value.Number)), Commas(Math.Abs(value.Number)) }.Distinct().ToList();

    /// <summary>True if form occurs in text as a whole number, not as part of a longer one.</summary>
    public static bool Occurs(string form, string text) =>
        Regex.IsMatch(text, @"(?<!\d)(?<!\d[.,])" + Regex.Escape(form) + @"(?!\d)(?![.,]\d)");

    public static bool AnyOccurs(IEnumerable<string> forms, string text) => forms.Any(form => Occurs(form, text));

    private static decimal Normalize(decimal value) => value / 1.000000000000000000000000000000000m;

    private static string Plain(decimal value) => Normalize(value).ToString(CultureInfo.InvariantCulture);

    private static string Commas(decimal value)
    {
        var plain = Plain(value);
        var dot = plain.IndexOf('.');
        var integer = dot < 0 ? plain : plain[..dot];
        var grouped = long.Parse(integer, CultureInfo.InvariantCulture).ToString("#,0", CultureInfo.InvariantCulture);
        return dot < 0 ? grouped : grouped + plain[dot..];
    }
}
