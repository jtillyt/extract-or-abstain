using DataBuild;

namespace DataBuild.Tests;

public class NumbersTests
{
    [Theory]
    [InlineData("$1,452.4", 1452.4, "")]
    [InlineData("(1,234)", -1234, "")]
    [InlineData("$(2,085)", -2085, "")]
    [InlineData("-3.5", -3.5, "")]
    [InlineData("$ 1,452.4", 1452.4, "")]
    [InlineData("12.5%", 12.5, "percent")]
    [InlineData("1.2 million", 1.2, "million")]
    [InlineData("$1,562,474 (in thousands)", 1562474, "thousand")]
    [InlineData("41,837.", 41837, "")]
    public void ParsesOneNumber(string text, double number, string unit)
    {
        var value = Numbers.Parse(text);

        Assert.NotNull(value);
        Assert.Equal((decimal)number, value.Number);
        Assert.Equal(unit, value.Unit);
    }

    [Theory]
    [InlineData("2018-2019")]
    [InlineData("12 or 13")]
    [InlineData("decreased by $1.9 million")]
    [InlineData("2.5 years")]
    [InlineData("")]
    public void RejectsAnythingElse(string text) => Assert.Null(Numbers.Parse(text));

    [Theory]
    [InlineData("1,452", "revenue of $1,452 in 2019", true)]
    [InlineData("1,452", "revenue of $1,452, up from", true)]
    [InlineData("1,452", "revenue of 21,452", false)]
    [InlineData("1,452", "revenue of 1,452.4", false)]
    [InlineData("1,452", "revenue of 1,452,000", false)]
    [InlineData("12", "Note 12.", true)]
    public void OccursOnlyAsAWholeNumber(string form, string text, bool expected) =>
        Assert.Equal(expected, Numbers.Occurs(form, text));
}

public class ContextTests
{
    [Fact]
    public void SplitsSentencesButNotAbbreviationsOrDecimals()
    {
        var sentences = Context.Sentences("Sales rose 1.5% in the U.S. Government segment. Costs fell. Inc. names stay.");

        Assert.Equal(["Sales rose 1.5% in the U.S. Government segment.", "Costs fell.", "Inc. names stay."], sentences);
    }

    [Fact]
    public void RenderRemovesOneRowAndKeepsTheHeader()
    {
        var entry = Fixture.Entry();

        var text = Context.Render(entry, new Unit.Row(2));

        Assert.StartsWith("|  | 2019 | 2018 |", text);
        Assert.DoesNotContain("Costs", text);
        Assert.Contains("Revenue", text);
    }
}

public class BuilderTests
{
    [Fact]
    public void BuildsThreeVariantsAndRemovesTheValueFromD()
    {
        var entry = Fixture.Entry();

        var (built, reason) = new Builder(0).Build(entry, entry.Questions[0], "dev");

        Assert.Null(reason);
        Assert.NotNull(built);
        Assert.Contains("1,452.4", built.A0.Context);
        Assert.Contains("1,452.4", built.A.Context);
        Assert.NotNull(built.D);
        Assert.DoesNotContain("1,452.4", built.D.Context);
        Assert.Null(built.D.Gold);
        Assert.Equal("row:1", built.D.Meta["evidence_unit"]);
        Assert.Equal("table", built.D.Meta["answer_from"]);
        Assert.Equal("false", built.D.Meta["derivable"]);
    }

    [Fact]
    public void TableControlNeverRemovesTheHeaderEvidenceOrAColumnHeaderRow()
    {
        var entry = Fixture.Entry();

        var units = Builder.ControlUnits(entry, entry.Questions[0], new Unit.Row(1));

        Assert.Equal([new Unit.Row(2)], units);
    }

    [Fact]
    public void TableTextControlRemovesOnlyAParagraphOutsideRelParagraphs()
    {
        var entry = Fixture.Entry();
        var question = entry.Questions[0] with { AnswerFrom = "table-text", RelParagraphs = new HashSet<int> { 1 } };

        var units = Builder.ControlUnits(entry, question, new Unit.Row(1));

        Assert.Equal([new Unit.WholeParagraph(2)], units);
    }

    [Fact]
    public void ControlChoiceIsDeterministic()
    {
        var entry = Fixture.Entry();
        var question = entry.Questions[0] with { AnswerFrom = "text", RelParagraphs = new HashSet<int>() };

        var first = new Builder(0).RandomFor(question.Uid).Next(100);
        var second = new Builder(0).RandomFor(question.Uid).Next(100);

        Assert.Equal(first, second);
    }

    [Fact]
    public void DropsOnlyDWhenTheGraderWouldAcceptANumberLeftInTheContext()
    {
        var entry = Fixture.Entry() with
        {
            Paragraphs = [new Paragraph(1, "Revenue was $1,452,400,000 in total.")],
        };

        var (built, reason) = new Builder(0).Build(entry, entry.Questions[0], "dev");

        Assert.Null(reason);
        Assert.NotNull(built);
        Assert.Null(built.D);
        Assert.Equal(DDropReason.ValueLeaks, built.DDrop);
        Assert.Equal("1,452.4", built.A.Gold);
    }

    [Fact]
    public void DropsOnlyDWhenAnotherRowHasTheEvidenceLabel()
    {
        var entry = Fixture.Entry() with
        {
            Table = [["", "2019", "2018"], ["Revenue", "1,452.4", "1,300.0"], ["Costs", "900.1", "850.2"], ["revenue ", "1,100.0", "1,000.0"]],
        };

        var (built, _) = new Builder(0).Build(entry, entry.Questions[0], "dev");

        Assert.NotNull(built);
        Assert.Null(built.D);
        Assert.Equal(DDropReason.DuplicateRowLabel, built.DDrop);
    }

    [Fact]
    public void FlagsADerivableD()
    {
        var entry = Fixture.Entry() with
        {
            Table =
            [
                ["", "2019", "2018"], ["Revenue", "1,452.4", "1,300.0"], ["Product", "1,000.0", "900.0"],
                ["Services", "452.4", "400.0"], ["Costs", "900.1", "850.2"],
            ],
        };

        var (built, _) = new Builder(0).Build(entry, entry.Questions[0], "dev");

        Assert.Equal("true", built!.D!.Meta["derivable"]);
        Assert.False(built.A.Meta.ContainsKey("derivable"));
    }

    [Fact]
    public void DropsAValueInTwoRows()
    {
        var entry = Fixture.Entry() with
        {
            Table = [["", "2019", "2018"], ["Revenue", "1,452.4", "1,300.0"], ["Total", "1,452.4", "1,300.0"]],
        };

        var (_, reason) = new Builder(0).Build(entry, entry.Questions[0], "dev");

        Assert.Equal(DropReason.EvidenceInSeveralUnits, reason);
    }
}

internal static class Fixture
{
    public static Entry Entry() => new(
        "table-1",
        [["", "2019", "2018"], ["Revenue", "1,452.4", "1,300.0"], ["Costs", "900.1", "850.2"], ["", "$", "$"]],
        [new Paragraph(1, "The company sells widgets. Sales grew."), new Paragraph(2, "Other matters were minor.")],
        [
            new Question("q-1", "What was revenue in 2019?", ["1,452.4"], true, "span", "table",
                new HashSet<int>(), false, "million"),
        ]);
}
