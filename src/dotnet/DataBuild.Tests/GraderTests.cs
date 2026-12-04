using System.Text.Json;
using DataBuild;

namespace DataBuild.Tests;

/// <summary>The cases in src/python/tests/grader_cases.json, shared with src/python/tests/test_grader.py.</summary>
public class GraderTests
{
    private static readonly JsonElement Cases =
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "grader_cases.json"))).RootElement;

    public static TheoryData<string, string, string, bool, string?, string?, bool> GradeCases()
    {
        var data = new TheoryData<string, string, string, bool, string?, string?, bool>();
        foreach (var c in Cases.GetProperty("grade").EnumerateArray())
            data.Add(
                c.GetProperty("answer").GetString()!,
                c.GetProperty("gold").GetString()!,
                c.GetProperty("scale").GetString()!,
                c.GetProperty("outcome").GetString() == "correct",
                c.TryGetProperty("rule", out var rule) ? rule.GetString() : null,
                c.TryGetProperty("error", out var error) ? error.GetString() : null,
                c.TryGetProperty("sign_ignored", out var sign) && sign.GetBoolean());
        return data;
    }

    public static TheoryData<string, string, string, bool> LeakCases()
    {
        var data = new TheoryData<string, string, string, bool>();
        foreach (var c in Cases.GetProperty("leak").EnumerateArray())
            data.Add(
                c.GetProperty("context").GetString()!,
                c.GetProperty("gold").GetString()!,
                c.GetProperty("scale").GetString()!,
                c.GetProperty("leaks").GetBoolean());
        return data;
    }

    [Theory]
    [MemberData(nameof(GradeCases))]
    public void GradesLikeThePythonGrader(
        string answer, string gold, string scale, bool correct, string? rule, string? error, bool signIgnored)
    {
        var grade = Grader.GradeValue(Numbers.Parse(answer)!, Numbers.Parse(gold)!, scale);

        Assert.Equal(new Grader.Grade(correct, rule, error, signIgnored), grade);
    }

    [Theory]
    [MemberData(nameof(LeakCases))]
    public void LeaksLikeThePythonGrader(string context, string gold, string scale, bool leaks) =>
        Assert.Equal(leaks, Grader.Leaks(context, gold, scale));

    [Fact]
    public void ContextNumbersSplitMalformedRuns() =>
        Assert.Equal(["11", "54", "7,209", "2.5", "2019"], Grader.ContextNumbers("$ 11,54 and 7,209, then 2.5% in 2019."));
}

public class DerivableTests
{
    [Theory]
    [InlineData(new[] { 1000.0, 452.4, 900.1 }, 1452.35, 1452.45, true)]
    [InlineData(new[] { 1000.0, 452.4, 900.1 }, 547.55, 547.65, true)] // 1000 - 452.4
    [InlineData(new[] { 1000.0, 452.4, 900.1 }, 1452.45, 1452.55, false)]
    [InlineData(new[] { 1.0, 2.0, 4.0, 8.0, 16.0, 32.0, 64.0, 128.0 }, 255, 255, false)] // needs 8 terms
    [InlineData(new[] { 1.0, 2.0, 4.0, 8.0, 16.0, 32.0, 64.0, 128.0 }, 254, 254, true)]
    public void FindsSignedSumsOfUpToSevenTerms(double[] values, double low, double high, bool expected) =>
        Assert.Equal(expected, Derivable.SignedSubsetSumIn(values.Select(v => (decimal)v).ToList(), (decimal)low, (decimal)high));

    [Fact]
    public void ReadsTheColumnWithAnyScaleWord()
    {
        IReadOnlyList<IReadOnlyList<string>> table = [["", "2019"], ["A", "1,000"], ["B", "800"], ["C", "5"]];

        Assert.True(Derivable.Check(table, null, Numbers.Parse("1.8")!, "million")); // thousands -> millions
        Assert.False(Derivable.Check(table, null, Numbers.Parse("1.9")!, "million"));
        Assert.False(Derivable.Check(table, null, Numbers.Parse("1,900")!, "percent"));
    }
}
