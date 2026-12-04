namespace DatasetExplorer.Data;

/// <summary>`dotnet run -- --check`: confirms the explorer's unit lookup reproduces the hand-check evidence/deleted text.</summary>
public static class SelfCheck
{
    public static int Run()
    {
        var store = DataStore.Load();
        foreach (var w in store.Warnings)
            Console.WriteLine("WARN " + w);
        int ok = 0, bad = 0, unlinked = 0;
        foreach (var item in store.BuiltBySource.Where(kv => kv.Key.StartsWith("handcheck")).SelectMany(kv => kv.Value))
        {
            if (item.Raw is null)
            {
                unlinked++;
                continue;
            }
            foreach (var (unit, expected) in new[] { (item.EvidenceUnit, item.EvidenceText), (item.DeletedUnit, item.DeletedText) })
            {
                var u = UnitRef.Parse(unit);
                if (u is null || expected is null)
                    continue;
                var actual = TextOf(item.Raw.Doc, u);
                if (actual == expected)
                {
                    ok++;
                }
                else
                {
                    bad++;
                    Console.WriteLine($"MISMATCH {item.ItemId} {unit}\n  expected: {expected}\n  actual:   {actual}");
                }
            }
        }
        var allBuilt = store.BuiltBySource.Where(kv => !kv.Key.StartsWith("handcheck")).SelectMany(kv => kv.Value).ToList();
        Console.WriteLine($"units ok={ok} bad={bad} unlinked handcheck={unlinked}; built items without raw question: {allBuilt.Count(i => i.Raw is null)} of {allBuilt.Count}");
        return bad == 0 && unlinked == 0 ? 0 : 1;
    }

    private static string TextOf(RawDoc doc, UnitRef u) => u.Kind switch
    {
        "row" => "| " + string.Join(" | ", doc.Table[u.A].Select(c => c.Replace("\n", " ").Replace("|", @"\|"))) + " |",
        "sentence" => Text.Sentences(doc.Paragraphs.Single(p => p.Order == u.A).Text)[u.B],
        _ => doc.Paragraphs.Single(p => p.Order == u.A).Text,
    };
}
