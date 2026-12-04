using System.Text.Json;

namespace DataBuild;

public sealed record Paragraph(int Order, string Text);

public sealed record Question(
    string Uid,
    string Text,
    IReadOnlyList<string> Answers,
    bool AnswerIsList,
    string AnswerType,
    string AnswerFrom,
    IReadOnlySet<int> RelParagraphs,
    bool ReqComparison,
    string Scale);

/// <summary>One TAT-QA document: a table, its paragraphs (sorted by order) and its questions.</summary>
public sealed record Entry(
    string TableUid,
    IReadOnlyList<IReadOnlyList<string>> Table,
    IReadOnlyList<Paragraph> Paragraphs,
    IReadOnlyList<Question> Questions);

public static class Tatqa
{
    public static IReadOnlyList<Entry> Load(string path)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        return document.RootElement.EnumerateArray().Select(ReadEntry).ToList();
    }

    private static Entry ReadEntry(JsonElement entry)
    {
        var table = entry.GetProperty("table");
        var rows = table.GetProperty("table").EnumerateArray()
            .Select(row => (IReadOnlyList<string>)row.EnumerateArray().Select(cell => cell.GetString() ?? "").ToList())
            .ToList();
        var paragraphs = entry.GetProperty("paragraphs").EnumerateArray()
            .Select(p => new Paragraph(p.GetProperty("order").GetInt32(), p.GetProperty("text").GetString() ?? ""))
            .OrderBy(p => p.Order)
            .ToList();
        var questions = entry.GetProperty("questions").EnumerateArray().Select(ReadQuestion).ToList();
        return new Entry(table.GetProperty("uid").GetString()!, rows, paragraphs, questions);
    }

    private static Question ReadQuestion(JsonElement q)
    {
        var answer = q.GetProperty("answer");
        var isList = answer.ValueKind == JsonValueKind.Array;
        var answers = isList ? answer.EnumerateArray().Select(AsText).ToList() : [AsText(answer)];
        var rel = q.TryGetProperty("rel_paragraphs", out var relElement)
            ? relElement.EnumerateArray().Select(r => int.Parse(AsText(r))).ToHashSet()
            : [];
        return new Question(
            q.GetProperty("uid").GetString()!,
            q.GetProperty("question").GetString()!,
            answers,
            isList,
            q.GetProperty("answer_type").GetString()!,
            q.GetProperty("answer_from").GetString()!,
            rel,
            q.TryGetProperty("req_comparison", out var cmp) && cmp.ValueKind == JsonValueKind.True,
            q.TryGetProperty("scale", out var scale) ? scale.GetString() ?? "" : "");
    }

    private static string AsText(JsonElement element) =>
        element.ValueKind == JsonValueKind.String ? element.GetString()! : element.GetRawText();
}
