using System.Text.RegularExpressions;

namespace DataBuild;

/// <summary>A unit that can be deleted: one table row, one sentence, or one whole paragraph.</summary>
public abstract record Unit
{
    public sealed record Row(int Index) : Unit
    {
        public override string ToString() => $"row:{Index}";
    }

    public sealed record Sentence(int ParagraphOrder, int Index) : Unit
    {
        public override string ToString() => $"sentence:{ParagraphOrder}.{Index}";
    }

    public sealed record WholeParagraph(int Order) : Unit
    {
        public override string ToString() => $"paragraph:{Order}";
    }
}

/// <summary>Sentence splitting and the one fixed context template: the table as markdown, then the paragraphs.</summary>
public static partial class Context
{
    // A sentence ends at . ! or ? followed by space and a capital, digit, $, quote or bracket.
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
            || Regex.IsMatch(lastWord, @"^(?:[A-Z]\.)+$"); // initials such as "J." or "A.B."
    }

    /// <summary>Renders the entry with at most one unit removed. Untouched paragraphs keep their original text.</summary>
    public static string Render(Entry entry, Unit? removed)
    {
        var lines = new List<string>();
        var table = entry.Table;
        if (table.Count > 0)
        {
            lines.Add(RowLine(table[0]));
            lines.Add("|" + string.Concat(Enumerable.Repeat("---|", table[0].Count)));
            for (var i = 1; i < table.Count; i++)
                if (removed is not Unit.Row row || row.Index != i)
                    lines.Add(RowLine(table[i]));
        }

        var paragraphs = new List<string>();
        foreach (var paragraph in entry.Paragraphs)
        {
            switch (removed)
            {
                case Unit.WholeParagraph p when p.Order == paragraph.Order:
                    continue;
                case Unit.Sentence s when s.ParagraphOrder == paragraph.Order:
                    var kept = Sentences(paragraph.Text).Where((_, i) => i != s.Index).ToList();
                    if (kept.Count > 0)
                        paragraphs.Add(string.Join(" ", kept));
                    break;
                default:
                    paragraphs.Add(paragraph.Text);
                    break;
            }
        }
        return string.Join("\n", lines) + "\n\n" + string.Join("\n\n", paragraphs);
    }

    /// <summary>The text a unit removes, for the hand-check files.</summary>
    public static string TextOf(Entry entry, Unit unit) => unit switch
    {
        Unit.Row r => RowLine(entry.Table[r.Index]),
        Unit.Sentence s => Sentences(entry.Paragraphs.Single(p => p.Order == s.ParagraphOrder).Text)[s.Index],
        Unit.WholeParagraph p => entry.Paragraphs.Single(x => x.Order == p.Order).Text,
        _ => throw new ArgumentOutOfRangeException(nameof(unit)),
    };

    private static string RowLine(IReadOnlyList<string> row) =>
        "| " + string.Join(" | ", row.Select(cell => cell.Replace("\n", " ").Replace("|", "\\|"))) + " |";
}
