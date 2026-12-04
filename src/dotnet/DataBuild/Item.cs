using System.Text;
using System.Text.Json;

namespace DataBuild;

/// <summary>
/// One model-agnostic example. Field names must match extract/item.py. Gold is null exactly on D items;
/// GoldScale is TAT-QA's scale field ("", "thousand", "million", "billion" or "percent").
/// </summary>
public sealed record Item(
    string ItemId,
    string Context,
    string Question,
    string? Gold,
    string GoldScale,
    string Variant,
    string Split,
    IReadOnlyDictionary<string, string> Meta);

public static class ItemJsonl
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    /// <summary>Writes UTF-8 without a BOM and "\n" line endings on every platform.</summary>
    public static void Write(string path, IEnumerable<Item> items)
    {
        using var writer = new StreamWriter(path, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
        {
            NewLine = "\n",
        };
        foreach (var item in items)
            writer.WriteLine(JsonSerializer.Serialize(item, Options));
    }

    public static Item Parse(string line) =>
        JsonSerializer.Deserialize<Item>(line, Options)
        ?? throw new InvalidDataException("A JSONL line deserialized to null.");
}
