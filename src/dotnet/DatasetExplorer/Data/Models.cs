using Avalonia.Media;

namespace DatasetExplorer.Data;

public sealed record RawParagraph(string Uid, int Order, string Text);

/// <summary>One TAT-QA question. Answer fields are null for the unlabeled raw test file.</summary>
public sealed class RawQuestion
{
    public required string Uid { get; init; }
    public int Order { get; init; }
    public required string Question { get; init; }
    public string? Answer { get; init; }
    public string? FirstAnswer { get; init; }
    public string? Derivation { get; init; }
    public string? AnswerType { get; init; }
    public string? AnswerFrom { get; init; }
    public IReadOnlyList<string> RelParagraphs { get; init; } = [];
    public bool? ReqComparison { get; init; }
    public string? Scale { get; init; }
    public IReadOnlyList<string> Facts { get; init; } = [];
    public RawDoc Doc { get; set; } = null!;
}

/// <summary>One TAT-QA entry: a table, its paragraphs and the questions asked about them.</summary>
public sealed class RawDoc
{
    public required string Split { get; init; }
    public required string Uid { get; init; }
    public required IReadOnlyList<IReadOnlyList<string>> Table { get; init; }
    public required IReadOnlyList<RawParagraph> Paragraphs { get; init; }
    public List<RawQuestion> Questions { get; } = [];

    /// <summary>Questions of this doc that made it into a built split.</summary>
    public int KeptCount { get; set; }

    public string Title
    {
        get
        {
            var label = Table.SelectMany(r => r).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
                        ?? Paragraphs.FirstOrDefault()?.Text ?? Uid;
            label = label.Trim();
            return label.Length > 90 ? label[..90] + "…" : label;
        }
    }

    public string Subtitle =>
        $"{Table.Count} rows · {Paragraphs.Count} ¶ · {Questions.Count} q · {KeptCount} kept · {Uid[..Math.Min(8, Uid.Length)]}";
}

/// <summary>A unit reference from the build: row:N (0-based raw table row), sentence:P.S (paragraph order, 0-based sentence) or paragraph:P.</summary>
public sealed record UnitRef(string Kind, int A, int B)
{
    public static UnitRef? Parse(string? s)
    {
        if (string.IsNullOrWhiteSpace(s))
            return null;
        var colon = s.IndexOf(':');
        if (colon < 0)
            return null;
        var kind = s[..colon];
        var rest = s[(colon + 1)..];
        if (kind == "sentence")
        {
            var parts = rest.Split('.');
            return new UnitRef(kind, int.Parse(parts[0]), int.Parse(parts[1]));
        }
        return new UnitRef(kind, int.Parse(rest), 0);
    }

    public bool IsRow(int r) => Kind == "row" && A == r;
    public bool IsParagraph(int order) => Kind == "paragraph" && A == order;
    public bool IsSentence(int order, int s) => Kind == "sentence" && A == order && B == s;
}

/// <summary>One built item, from a split JSONL or a hand-check file.</summary>
public sealed class BuiltItem
{
    public required string ItemId { get; init; }
    public required string Context { get; init; }
    public required string Question { get; init; }
    public string? Gold { get; init; }
    public string GoldScale { get; init; } = "";
    public required string Variant { get; init; }
    /// <summary>The file it came from: train, dev, test, handcheck_A or handcheck_D.</summary>
    public required string Source { get; init; }
    public string? Split { get; init; }
    public required string QuestionUid { get; init; }
    public string? SourceUid { get; set; }
    public string AnswerFrom { get; init; } = "";
    public string EvidenceKind { get; init; } = "";
    public string EvidenceUnit { get; init; } = "";
    public string DeletedUnit { get; init; } = "";
    public string Derivable { get; init; } = "";
    public string? EvidenceText { get; init; }
    public string? DeletedText { get; init; }
    public string? RelParagraphsField { get; init; }
    public IReadOnlyDictionary<string, string> Meta { get; init; } = new Dictionary<string, string>();

    public RawQuestion? Raw { get; set; }

    public IBrush VariantBrush => Variant switch
    {
        "A0" => Brushes.SteelBlue,
        "A" => Brushes.SeaGreen,
        "D" => Brushes.IndianRed,
        _ => Brushes.Gray,
    };

    public string Subtitle
    {
        get
        {
            var gold = Gold is null ? "abstain" : Gold + (GoldScale.Length > 0 ? " " + GoldScale : "");
            var derivable = Derivable.Length > 0 ? $" · deriv={Derivable}" : "";
            return $"{AnswerFrom} · {EvidenceKind} · {gold}{derivable}";
        }
    }
}
