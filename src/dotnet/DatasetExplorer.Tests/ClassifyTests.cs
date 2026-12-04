using DatasetExplorer.Data;

namespace DatasetExplorer.Tests;

public class ClassifyTests
{
    [Theory]
    [InlineData("A", "correct", null, "bare_span", "million", OutcomeCategory.NoUnit)]
    [InlineData("A", "correct", null, "bare_span", "", OutcomeCategory.Correct)]
    [InlineData("A0", "correct", null, "bare_magnitude", "million", OutcomeCategory.Correct)]
    [InlineData("A", "correct", null, "explicit_scale", "thousand", OutcomeCategory.Correct)]
    [InlineData("D", "abstain", null, null, "", OutcomeCategory.Declined)]
    [InlineData("A", "abstain", null, null, "million", OutcomeCategory.NotStated)]
    [InlineData("D", "wrong", "answered_d", null, "", OutcomeCategory.WrongValue)]
    [InlineData("A", "wrong", "sign", null, "", OutcomeCategory.WrongValue)]
    [InlineData("A", "wrong", "value", null, "", OutcomeCategory.WrongValue)]
    [InlineData("A", "wrong", "scale", null, "million", OutcomeCategory.WrongScale)]
    [InlineData("A", "wrong", "unparseable", null, "", OutcomeCategory.Formatting)]
    [InlineData("A0", "wrong", "no_answer_line", null, "", OutcomeCategory.Gibberish)]
    [InlineData("A", "correct", null, null, "million", OutcomeCategory.Correct)] // rollouts carry no rule
    public void Classify_MapsGraderLabels(string variant, string outcome, string? error, string? rule, string goldScale,
        OutcomeCategory expected)
    {
        Assert.Equal(expected, Outcomes.Classify(variant, outcome, error, rule, goldScale));
    }

    [Fact]
    public void FilterCategories_AreTheFiveFailureTypes()
    {
        Assert.Equal(
            [OutcomeCategory.NoUnit, OutcomeCategory.Formatting, OutcomeCategory.Gibberish,
             OutcomeCategory.WrongValue, OutcomeCategory.WrongScale],
            Outcomes.FilterCategories);
    }
}
