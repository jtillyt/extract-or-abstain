using System.Globalization;
using System.Text.RegularExpressions;

namespace DatasetExplorer.Data;

public static partial class Text
{
    // Copied from src/dotnet/DataBuild/Context.cs so sentence:P.S units line up with the build.
    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z0-9$(""“'])")]
    private static partial Regex SentenceBreak();

    private static readonly string[] Abbreviations =
    [
        "U.S.", "U.K.", "Inc.", "Co.", "Corp.", "Ltd.", "No.", "Nos.", "Mr.", "Ms.", "Mrs.", "Dr.", "St.", "vs.",
        "e.g.", "i.e.", "approx.", "Jan.", "Feb.", "Mar.", "Apr.", "Jun.", "Jul.", "Aug.", "Sep.", "Sept.", "Oct.",
        "Nov.", "Dec.", "Ref.", "Fig.", "Art.", "S.A.", "N.V.", "L.P.", "p.l.c.", "plc.",
    ];

    public static IReadOnlyList<string> Sentences(string text)
    {
        var pieces = SentenceBreak().Split(text.Trim());
        var sentences = new List<string>();
        foreach (var piece in pieces)
        {
            if (sentences.Count > 0 && EndsWithAbbreviation(sentences[^1]))
                sentences[^1] += " " + piece;
            else
                sentences.Add(piece);
        }
        return sentences;
    }

    private static bool EndsWithAbbreviation(string sentence)
    {
        var lastWord = sentence[(sentence.LastIndexOf(' ') + 1)..];
        return Abbreviations.Any(a => lastWord.EndsWith(a, StringComparison.Ordinal))
            || Regex.IsMatch(lastWord, @"^(?:[A-Z]\.)+$");
    }

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?")]
    private static partial Regex NumberCore();

    /// <summary>A regex matching the gold's number as written, without commas and with commas; null if the gold has no number.</summary>
    public static Regex? GoldPattern(string? gold)
    {
        if (string.IsNullOrWhiteSpace(gold))
            return null;
        var match = NumberCore().Match(gold);
        if (!match.Success)
            return null;
        var core = match.Value.TrimEnd(',');
        var bare = core.Replace(",", "");
        var forms = new HashSet<string> { core, bare };
        var dot = bare.IndexOf('.');
        var intPart = dot < 0 ? bare : bare[..dot];
        if (long.TryParse(intPart, NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            forms.Add(n.ToString("N0", CultureInfo.InvariantCulture) + (dot < 0 ? "" : bare[dot..]));
        var alternation = string.Join("|", forms.OrderByDescending(f => f.Length).Select(Regex.Escape));
        return new Regex($@"(?<!\d)(?<!\d[.,])(?:{alternation})(?!\d)(?![.,]\d)");
    }

    /// <summary>Splits text into segments, flagging the ones the gold pattern matches.</summary>
    public static IEnumerable<(string Segment, bool IsGold)> SplitGold(string text, Regex? pattern)
    {
        if (pattern is null)
        {
            yield return (text, false);
            yield break;
        }
        var last = 0;
        foreach (Match m in pattern.Matches(text))
        {
            if (m.Index > last)
                yield return (text[last..m.Index], false);
            yield return (m.Value, true);
            last = m.Index + m.Length;
        }
        if (last < text.Length)
            yield return (text[last..], false);
    }
}
