using System.Security.Cryptography;
using System.Text;

namespace DataBuild;

/// <summary>
/// Everything built from one kept question, with the units the hand-check needs. D is null when only
/// the D variant was dropped (DDrop says why); A0 and A are kept either way.
/// </summary>
public sealed record BuiltQuestion(
    Entry Entry,
    Question Question,
    Item A0,
    Item A,
    Item? D,
    DDropReason? DDrop,
    Unit Evidence,
    Unit Control);

/// <summary>Why a question was dropped. Counted per split and answer_from in the manifest.</summary>
public enum DropReason
{
    NotSpan,
    AnswerFrom,
    Comparison,
    NotSingleAnswer,
    NotOneNumber,
    EvidenceNotFound,
    EvidenceInSeveralUnits,
    EvidenceInHeaderRow,
    EvidenceKindMismatch,
    NoControlUnit,
}

/// <summary>Why only the D variant of a kept question was dropped.</summary>
public enum DDropReason
{
    /// <summary>Some number left in the D context, read with any scale word and either sign, grades correct.</summary>
    ValueLeaks,

    /// <summary>Another table row has the evidence row's label, so the question still has an answer.</summary>
    DuplicateRowLabel,
}

public sealed class Builder(int seed)
{
    private static readonly string[] AnswerFroms = ["table", "text", "table-text"];

    /// <summary>Builds A0, A and D for one question, or returns why it was dropped.</summary>
    public (BuiltQuestion? Built, DropReason? Reason) Build(Entry entry, Question question, string split)
    {
        if (question.AnswerType != "span")
            return (null, DropReason.NotSpan);
        if (!AnswerFroms.Contains(question.AnswerFrom))
            return (null, DropReason.AnswerFrom);
        if (question.ReqComparison)
            return (null, DropReason.Comparison);
        if (question.Answers.Count != 1)
            return (null, DropReason.NotSingleAnswer);
        var gold = question.Answers[0];
        var value = Numbers.Parse(gold);
        if (value is null)
            return (null, DropReason.NotOneNumber);

        // Locate the evidence: the table rows and sentences holding the digits.
        var forms = Numbers.LocationForms(value);
        var units = new List<Unit>();
        for (var r = 0; r < entry.Table.Count; r++)
            if (entry.Table[r].Any(cell => Numbers.AnyOccurs(forms, cell)))
                units.Add(new Unit.Row(r));
        foreach (var paragraph in entry.Paragraphs)
        {
            var sentences = Context.Sentences(paragraph.Text);
            for (var s = 0; s < sentences.Count; s++)
                if (Numbers.AnyOccurs(forms, sentences[s]))
                    units.Add(new Unit.Sentence(paragraph.Order, s));
        }
        if (units.Count == 0)
            return (null, DropReason.EvidenceNotFound);
        if (units.Count > 1)
            return (null, DropReason.EvidenceInSeveralUnits);
        var evidence = units[0];
        if (evidence is Unit.Row { Index: 0 })
            return (null, DropReason.EvidenceInHeaderRow);
        if ((question.AnswerFrom == "table" && evidence is not Unit.Row)
            || (question.AnswerFrom == "text" && evidence is not Unit.Sentence))
            return (null, DropReason.EvidenceKindMismatch);

        // D: the evidence removed. Dropped (keeping A0 and A) if the grader would accept a number left
        // in the context, or if another row carries the evidence row's label.
        var deleted = Context.Render(entry, evidence);
        DDropReason? dDrop = null;
        if (evidence is Unit.Row evidenceRow && HasDuplicateLabel(entry.Table, evidenceRow.Index))
            dDrop = DDropReason.DuplicateRowLabel;
        else if (Grader.Leaks(deleted, gold, question.Scale))
            dDrop = DDropReason.ValueLeaks;

        var eligible = ControlUnits(entry, question, evidence);
        if (eligible.Count == 0)
            return (null, DropReason.NoControlUnit);
        var control = eligible[RandomFor(question.Uid).Next(eligible.Count)];

        var evidenceKind = evidence is Unit.Row ? "row" : "sentence";
        Item Make(string variant, string context, string? itemGold, Unit? removed, bool? derivable = null) => new(
            $"{question.Uid}-{variant}",
            context,
            question.Text,
            itemGold,
            question.Scale,
            variant,
            split,
            WithDerivable(new Dictionary<string, string>
            {
                ["source_uid"] = entry.TableUid,
                ["question_uid"] = question.Uid,
                ["answer_from"] = question.AnswerFrom,
                ["evidence_kind"] = evidenceKind,
                ["evidence_unit"] = evidence.ToString()!,
                ["deleted_unit"] = removed?.ToString() ?? "",
            }, derivable));

        var built = new BuiltQuestion(
            entry,
            question,
            Make("A0", Context.Render(entry, null), gold, null),
            Make("A", Context.Render(entry, control), gold, control),
            dDrop is null
                ? Make("D", deleted, null, evidence, Derivable.Check(entry.Table, evidence, value, question.Scale))
                : null,
            dDrop,
            evidence,
            control);
        return (built, null);
    }

    /// <summary>True if another row (the header included) has the same non-empty label as the evidence row.</summary>
    public static bool HasDuplicateLabel(IReadOnlyList<IReadOnlyList<string>> table, int evidenceRow)
    {
        var label = Label(table[evidenceRow]);
        if (label == "")
            return false;
        return table.Where((_, r) => r != evidenceRow).Any(row => Label(row) == label);
    }

    private static string Label(IReadOnlyList<string> row) =>
        row.Count == 0 ? "" : string.Join(' ', row[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();

    private static Dictionary<string, string> WithDerivable(Dictionary<string, string> meta, bool? derivable)
    {
        if (derivable is not null)
            meta["derivable"] = derivable.Value ? "true" : "false";
        return meta;
    }

    /// <summary>
    /// Units the A control may remove. Never the evidence, the header row, or a paragraph in
    /// rel_paragraphs. Table answers lose a labeled data row; text answers a sentence outside the
    /// relevant paragraphs; table-text answers a whole paragraph outside them (TAT-QA marks no
    /// supporting cells, so a row could remove support).
    /// </summary>
    public static IReadOnlyList<Unit> ControlUnits(Entry entry, Question question, Unit evidence)
    {
        var evidenceParagraph = evidence is Unit.Sentence s ? s.ParagraphOrder : (int?)null;
        var outside = entry.Paragraphs
            .Where(p => !question.RelParagraphs.Contains(p.Order) && p.Order != evidenceParagraph)
            .ToList();
        return question.AnswerFrom switch
        {
            "table" => Enumerable.Range(1, Math.Max(0, entry.Table.Count - 1))
                .Where(r => r != (evidence as Unit.Row)?.Index && IsDataRow(entry.Table[r]))
                .Select(r => (Unit)new Unit.Row(r))
                .ToList(),
            "text" => outside
                .SelectMany(p => Context.Sentences(p.Text).Select((_, i) => (Unit)new Unit.Sentence(p.Order, i)))
                .ToList(),
            _ => outside.Select(p => (Unit)new Unit.WholeParagraph(p.Order)).ToList(),
        };
    }

    /// <summary>
    /// A row with a label and at least one value. Rows with an empty first cell are column headers
    /// (years, "$", "(in millions)"), and removing one would make the table unreadable.
    /// </summary>
    private static bool IsDataRow(IReadOnlyList<string> row) =>
        row.Count > 1 && !string.IsNullOrWhiteSpace(row[0]) && row.Skip(1).Any(cell => !string.IsNullOrWhiteSpace(cell));

    /// <summary>One generator per question, so a question's control unit doesn't depend on file order.</summary>
    public Random RandomFor(string uid)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{seed}:{uid}"));
        return new Random(BitConverter.ToInt32(hash, 0));
    }
}
