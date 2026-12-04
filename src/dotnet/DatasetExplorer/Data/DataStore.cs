using System.Text.Json;

namespace DatasetExplorer.Data;

/// <summary>Loads the raw TAT-QA JSON and the built JSONL from the repository's data/raw and data/processed.</summary>
public sealed class DataStore
{
    public static readonly string DataRoot = Path.Combine(RepoPaths.Root, "data");
    public static readonly string RawDir = Path.Combine(DataRoot, "raw");
    public static readonly string BuiltDir = Path.Combine(DataRoot, "processed");

    public static readonly string[] RawSplits = ["train", "dev", "test_gold", "test"];
    public static readonly string[] BuiltSources = ["train", "dev", "test", "handcheck_A", "handcheck_D"];

    public Dictionary<string, List<RawDoc>> DocsBySplit { get; } = [];
    public Dictionary<string, RawDoc> DocsByUid { get; } = [];
    public Dictionary<string, RawQuestion> QuestionsByUid { get; } = [];
    public Dictionary<string, List<BuiltItem>> BuiltBySource { get; } = [];
    /// <summary>Items of the train/dev/test JSONL (not hand-check) keyed by question uid.</summary>
    public Dictionary<string, List<BuiltItem>> BuiltByQuestionUid { get; } = [];
    public string? ManifestJson { get; private set; }
    public List<string> Warnings { get; } = [];

    public static DataStore Load()
    {
        var store = new DataStore();
        foreach (var split in RawSplits)
        {
            var path = Path.Combine(RawDir, $"tatqa_dataset_{split}.json");
            if (!File.Exists(path))
            {
                store.Warnings.Add($"missing {path}");
                store.DocsBySplit[split] = [];
                continue;
            }
            store.DocsBySplit[split] = LoadRaw(path, split);
            foreach (var doc in store.DocsBySplit[split])
            {
                store.DocsByUid.TryAdd(doc.Uid, doc);
                foreach (var q in doc.Questions)
                    store.QuestionsByUid.TryAdd(q.Uid, q);
            }
        }

        foreach (var source in BuiltSources)
        {
            var path = Path.Combine(BuiltDir, source + ".jsonl");
            if (!File.Exists(path))
            {
                store.Warnings.Add($"missing {path}");
                store.BuiltBySource[source] = [];
                continue;
            }
            var items = File.ReadLines(path).Where(l => l.Length > 0).Select(l => ParseBuilt(l, source)).ToList();
            foreach (var item in items)
            {
                if (store.QuestionsByUid.TryGetValue(item.QuestionUid, out var raw))
                {
                    item.Raw = raw;
                    item.SourceUid ??= raw.Doc.Uid;
                }
                if (!source.StartsWith("handcheck"))
                {
                    if (!store.BuiltByQuestionUid.TryGetValue(item.QuestionUid, out var list))
                        store.BuiltByQuestionUid[item.QuestionUid] = list = [];
                    list.Add(item);
                }
            }
            store.BuiltBySource[source] = items;
        }

        foreach (var doc in store.DocsBySplit.Values.SelectMany(d => d))
            doc.KeptCount = doc.Questions.Count(q => store.BuiltByQuestionUid.ContainsKey(q.Uid));

        var manifest = Path.Combine(BuiltDir, "manifest.json");
        if (File.Exists(manifest))
            store.ManifestJson = File.ReadAllText(manifest);
        return store;
    }

    private static List<RawDoc> LoadRaw(string path, string split)
    {
        using var json = JsonDocument.Parse(File.ReadAllBytes(path));
        var docs = new List<RawDoc>();
        foreach (var e in json.RootElement.EnumerateArray())
        {
            var table = e.GetProperty("table");
            var doc = new RawDoc
            {
                Split = split,
                Uid = Str(table.GetProperty("uid")),
                Table = table.GetProperty("table").EnumerateArray()
                    .Select(r => (IReadOnlyList<string>)r.EnumerateArray().Select(Str).ToList()).ToList(),
                Paragraphs = e.GetProperty("paragraphs").EnumerateArray()
                    .Select(p => new RawParagraph(Str(p.GetProperty("uid")), Int(p.GetProperty("order")), Str(p.GetProperty("text"))))
                    .OrderBy(p => p.Order).ToList(),
            };
            if (e.TryGetProperty("questions", out var questions))
            {
                foreach (var q in questions.EnumerateArray())
                {
                    string? answer = null, first = null;
                    if (q.TryGetProperty("answer", out var a))
                    {
                        if (a.ValueKind == JsonValueKind.Array)
                        {
                            var parts = a.EnumerateArray().Select(Str).ToList();
                            answer = string.Join("  |  ", parts);
                            first = parts.FirstOrDefault();
                        }
                        else
                        {
                            answer = first = Str(a);
                        }
                    }
                    doc.Questions.Add(new RawQuestion
                    {
                        Uid = Str(q.GetProperty("uid")),
                        Order = q.TryGetProperty("order", out var o) ? Int(o) : 0,
                        Question = Str(q.GetProperty("question")),
                        Answer = answer,
                        FirstAnswer = first,
                        Derivation = Opt(q, "derivation"),
                        AnswerType = Opt(q, "answer_type"),
                        AnswerFrom = Opt(q, "answer_from"),
                        RelParagraphs = OptList(q, "rel_paragraphs"),
                        ReqComparison = q.TryGetProperty("req_comparison", out var rc) && rc.ValueKind is JsonValueKind.True or JsonValueKind.False
                            ? rc.GetBoolean() : null,
                        Scale = Opt(q, "scale"),
                        Facts = OptList(q, "facts"),
                        Doc = doc,
                    });
                }
            }
            docs.Add(doc);
        }
        return docs;
    }

    private static BuiltItem ParseBuilt(string line, string source)
    {
        using var json = JsonDocument.Parse(line);
        var e = json.RootElement;
        var itemId = Str(e.GetProperty("item_id"));
        var dash = itemId.LastIndexOf('-');
        var meta = new Dictionary<string, string>();
        if (e.TryGetProperty("meta", out var m) && m.ValueKind == JsonValueKind.Object)
            foreach (var p in m.EnumerateObject())
                meta[p.Name] = Str(p.Value);

        string Field(string name) => meta.TryGetValue(name, out var v) ? v : Opt(e, name) ?? "";

        var evidenceUnit = Field("evidence_unit");
        var evidenceKind = Field("evidence_kind");
        if (evidenceKind.Length == 0 && evidenceUnit.Length > 0)
            evidenceKind = evidenceUnit.StartsWith("row") ? "row" : "sentence";

        return new BuiltItem
        {
            ItemId = itemId,
            Context = Str(e.GetProperty("context")),
            Question = Str(e.GetProperty("question")),
            Gold = e.TryGetProperty("gold", out var g) && g.ValueKind != JsonValueKind.Null ? Str(g) : null,
            GoldScale = Opt(e, "gold_scale") ?? "",
            Variant = Opt(e, "variant") ?? itemId[(dash + 1)..],
            Source = source,
            Split = Opt(e, "split"),
            QuestionUid = meta.TryGetValue("question_uid", out var qu) ? qu : itemId[..dash],
            SourceUid = meta.TryGetValue("source_uid", out var su) ? su : null,
            AnswerFrom = Field("answer_from"),
            EvidenceKind = evidenceKind,
            EvidenceUnit = evidenceUnit,
            DeletedUnit = Field("deleted_unit"),
            Derivable = Field("derivable"),
            EvidenceText = Opt(e, "evidence_text"),
            DeletedText = Opt(e, "deleted_text"),
            RelParagraphsField = Opt(e, "rel_paragraphs"),
            Meta = meta,
        };
    }

    private static string Str(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.String => e.GetString() ?? "",
        JsonValueKind.Null => "",
        _ => e.GetRawText(),
    };

    private static int Int(JsonElement e) =>
        e.ValueKind == JsonValueKind.Number ? e.GetInt32() : int.TryParse(e.GetString(), out var i) ? i : 0;

    private static string? Opt(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? Str(v) : null;

    private static IReadOnlyList<string> OptList(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array
            ? v.EnumerateArray().Select(Str).ToList()
            : [];
}
