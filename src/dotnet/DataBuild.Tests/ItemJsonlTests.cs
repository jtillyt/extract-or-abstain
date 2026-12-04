using DataBuild;

namespace DataBuild.Tests;

public class ItemJsonlTests
{
    private static readonly Dictionary<string, string> Meta = new() { ["scale"] = "million" };

    private static string WriteToTempFile(params Item[] items)
    {
        var path = Path.GetTempFileName();
        ItemJsonl.Write(path, items);
        return path;
    }

    [Fact]
    public void WritesSnakeCaseFieldsAndNullGold()
    {
        var path = WriteToTempFile(new Item("id-1", "ctx", "q", null, "million", "D", "dev", Meta));

        var line = File.ReadAllText(path);

        Assert.Contains("\"item_id\":\"id-1\"", line);
        Assert.Contains("\"gold\":null", line);
        File.Delete(path);
    }

    [Fact]
    public void WritesLfLineEndingsWithoutBom()
    {
        var path = WriteToTempFile(
            new Item("id-1", "line one\nline two", "q", "1", "", "A0", "dev", Meta),
            new Item("id-2", "ctx", "q", "2", "", "A", "dev", Meta));

        var bytes = File.ReadAllBytes(path);

        Assert.DoesNotContain((byte)'\r', bytes);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal(2, bytes.Count(b => b == (byte)'\n'));
        File.Delete(path);
    }

    [Fact]
    public void RoundTripsAnItem()
    {
        var original = new Item("id-1", "ctx", "q", "1,452.4", "million", "A0", "train", Meta);
        var path = WriteToTempFile(original);

        var parsed = ItemJsonl.Parse(File.ReadAllLines(path).Single());

        Assert.Equal(original.ItemId, parsed.ItemId);
        Assert.Equal(original.Gold, parsed.Gold);
        Assert.Equal("million", parsed.GoldScale);
        Assert.Equal("train", parsed.Split);
        Assert.Equal("million", parsed.Meta["scale"]);
        File.Delete(path);
    }
}
