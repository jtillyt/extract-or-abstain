using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DataBuild;

// usage:
//   DataBuild --smoke <output.jsonl>                    one item of each kind, for the schema test
//   DataBuild --build <raw dir> <out dir> [--seed N]    the frozen data set
if (args.Length == 2 && args[0] == "--smoke")
{
    var meta = new Dictionary<string, string> { ["source"] = "smoke" };
    ItemJsonl.Write(args[1],
    [
        new Item("smoke-a0", "| Year | Revenue |\n|---|---|\n| 2019 | 1,452.4 |", "What was revenue in 2019?", "1,452.4", "million", "A0", "dev", meta),
        new Item("smoke-d", "| Year | Revenue |\n|---|---|", "What was revenue in 2019?", null, "million", "D", "dev", meta),
    ]);
    Console.WriteLine($"wrote {args[1]}");
    return 0;
}
if (args.Length is 3 or 5 && args[0] == "--build")
{
    var seed = args.Length == 5 && args[3] == "--seed" ? int.Parse(args[4]) : 0;
    return Build.Run(args[1], args[2], seed);
}
Console.Error.WriteLine("usage: DataBuild --smoke <output.jsonl> | --build <raw dir> <out dir> [--seed N]");
return 2;

internal static class Build
{
    private static readonly (string Split, string File)[] Splits =
    [
        ("train", "tatqa_dataset_train.json"),
        ("dev", "tatqa_dataset_dev.json"),
        ("test", "tatqa_dataset_test_gold.json"),
    ];

    private const int PromptsPerStep = 32;

    private static readonly JsonSerializerOptions Pretty = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    public static int Run(string rawDir, string outDir, int seed)
    {
        Directory.CreateDirectory(outDir);
        var builder = new Builder(seed);
        var counts = new SortedDictionary<string, object>();
        var hashes = new SortedDictionary<string, string>();
        List<BuiltQuestion> devBuilt = [];
        var trainSteps = 0;

        foreach (var (split, file) in Splits)
        {
            var built = new List<BuiltQuestion>();
            var drops = new SortedDictionary<string, SortedDictionary<string, int>>();
            foreach (var entry in Tatqa.Load(Path.Combine(rawDir, file)))
            foreach (var question in entry.Questions)
            {
                var (result, reason) = builder.Build(entry, question, split);
                if (result is not null)
                {
                    built.Add(result);
                    continue;
                }
                var byFrom = drops.TryGetValue(reason!.Value.ToString(), out var d) ? d : drops[reason.Value.ToString()] = new();
                byFrom[question.AnswerFrom] = byFrom.GetValueOrDefault(question.AnswerFrom) + 1;
            }

            // Train holds A and D only. Dev and test hold all three variants. A question whose D was
            // dropped keeps its A0 and A, so A outnumbers D.
            var items = built.SelectMany(b => (split == "train" ? new[] { b.A, b.D } : new[] { b.A0, b.A, b.D })
                .OfType<Item>()).ToList();
            var withD = built.Where(b => b.D is not null).ToList();
            var name = $"{split}.jsonl";
            ItemJsonl.Write(Path.Combine(outDir, name), items);
            hashes[name] = Sha256(Path.Combine(outDir, name));
            counts[split] = new SortedDictionary<string, object>
            {
                ["kept_questions"] = built.Count,
                ["kept_by_answer_from"] = new SortedDictionary<string, int>(
                    built.GroupBy(b => b.Question.AnswerFrom).ToDictionary(g => g.Key, g => g.Count())),
                ["kept_by_evidence_kind"] = new SortedDictionary<string, int>(
                    built.GroupBy(b => b.A.Meta["evidence_kind"]).ToDictionary(g => g.Key, g => g.Count())),
                ["items"] = items.Count,
                ["items_by_variant"] = new SortedDictionary<string, int>(
                    items.GroupBy(i => i.Variant).ToDictionary(g => g.Key, g => g.Count())),
                ["drops"] = drops,
                ["d_drops"] = new SortedDictionary<string, SortedDictionary<string, int>>(
                    built.Where(b => b.DDrop is not null).GroupBy(b => b.DDrop!.Value.ToString()).ToDictionary(
                        g => g.Key,
                        g => new SortedDictionary<string, int>(
                            g.GroupBy(b => b.Question.AnswerFrom).ToDictionary(x => x.Key, x => x.Count())))),
                ["d_derivable"] = new SortedDictionary<string, int>(
                    withD.GroupBy(b => b.D!.Meta["derivable"]).ToDictionary(g => g.Key, g => g.Count())),
            };
            if (split == "train")
                trainSteps = (items.Count + PromptsPerStep - 1) / PromptsPerStep;
            if (split == "dev")
                devBuilt = built;
            Console.WriteLine($"{split}: kept {built.Count} questions ({withD.Count} with D), {items.Count} items");
        }

        WriteHandcheck(Path.Combine(outDir, "handcheck_D.jsonl"), devBuilt, builder, deletion: true);
        WriteHandcheck(Path.Combine(outDir, "handcheck_A.jsonl"), devBuilt, builder, deletion: false);

        var manifest = new SortedDictionary<string, object>
        {
            ["seed"] = seed,
            ["tatqa_commit"] = TatqaCommit(rawDir),
            ["dotnet_version"] = Environment.Version.ToString(),
            ["counts"] = counts,
            ["sha256"] = hashes,
            ["train_steps_per_epoch"] = trainSteps,
        };
        File.WriteAllText(Path.Combine(outDir, "manifest.json"),
            JsonSerializer.Serialize(manifest, Pretty).Replace("\r\n", "\n") + "\n",
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        Console.WriteLine($"wrote {outDir}");
        return 0;
    }

    /// <summary>
    /// 20 random dev questions, at least 7 of them table-text, with the deleted text shown. The D file
    /// draws only from questions whose D was kept.
    /// </summary>
    private static void WriteHandcheck(string path, List<BuiltQuestion> dev, Builder builder, bool deletion)
    {
        var rng = builder.RandomFor(deletion ? "handcheck-D" : "handcheck-A");
        if (deletion)
            dev = dev.Where(b => b.D is not null).ToList();
        var tableText = dev.Where(b => b.Question.AnswerFrom == "table-text").OrderBy(_ => rng.Next()).Take(7).ToList();
        var rest = dev.Except(tableText).OrderBy(_ => rng.Next()).Take(20 - tableText.Count);
        var picked = tableText.Concat(rest).OrderBy(b => b.Question.Uid, StringComparer.Ordinal);

        using var writer = new StreamWriter(path, false, new UTF8Encoding(false)) { NewLine = "\n" };
        foreach (var b in picked)
        {
            var item = deletion ? b.D! : b.A;
            var unit = deletion ? b.Evidence : b.Control;
            var record = new SortedDictionary<string, string?>
            {
                ["item_id"] = item.ItemId,
                ["answer_from"] = b.Question.AnswerFrom,
                ["question"] = b.Question.Text,
                ["gold"] = b.Question.Answers[0],
                ["gold_scale"] = b.Question.Scale,
                ["rel_paragraphs"] = string.Join(",", b.Question.RelParagraphs.Order()),
                ["evidence_unit"] = b.Evidence.ToString(),
                ["evidence_text"] = Context.TextOf(b.Entry, b.Evidence),
                ["deleted_unit"] = unit.ToString(),
                ["deleted_text"] = Context.TextOf(b.Entry, unit),
                ["context"] = item.Context,
            };
            if (deletion)
                record["derivable"] = item.Meta["derivable"];
            writer.WriteLine(JsonSerializer.Serialize(record));
        }
    }

    private static string TatqaCommit(string rawDir)
    {
        var source = Path.Combine(rawDir, "SOURCE.md");
        if (!File.Exists(source))
            return "unknown";
        var match = Regex.Match(File.ReadAllText(source), @"Commit:\s*([0-9a-f]{40})");
        return match.Success ? match.Groups[1].Value : "unknown";
    }

    private static string Sha256(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
}
