using System.Globalization;
using System.Text.RegularExpressions;

namespace DataBuild;

/// <summary>
/// A port of the value matching in extract/grader.py, used by the D leak check. Both run the cases in
/// src/python/tests/grader_cases.json, and extract.selfcheck re-runs the leak check in Python on the built data.
/// See grader.py for the rules.
/// </summary>
public static partial class Grader
{
    public static readonly string[] Units = ["", "percent", "thousand", "million", "billion"];

    [GeneratedRegex(@"\d[\d,]*(?:\.\d+)?")]
    private static partial Regex DigitRun();

    [GeneratedRegex(@"^(?:\d{1,3}(?:,\d{3})+|\d+)(?:\.\d+)?$")]
    private static partial Regex WellFormed();

    /// <summary>"correct" or "wrong", with the matching rule and whether a missing sign was ignored.</summary>
    public sealed record Grade(bool Correct, string? Rule, string? Error, bool SignIgnored);

    public static Grade GradeValue(ParsedValue predicted, ParsedValue gold, string goldScale)
    {
        var goldUnit = UnitOf(gold, goldScale);
        var goldMagnitude = Math.Abs(gold.Number) * Numbers.Multipliers[goldUnit];
        var goldStep = Step(gold.Digits, goldUnit);
        (string Unit, string Rule)[] readings = predicted.Unit != ""
            ? [(predicted.Unit, "explicit_scale")]
            : [(goldUnit, "bare_span"), ("", "bare_magnitude")];
        foreach (var (unit, rule) in readings)
        {
            if ((unit == "percent") != (goldUnit == "percent"))
                continue;
            var magnitude = Math.Abs(predicted.Number) * Numbers.Multipliers[unit];
            var step = Step(predicted.Digits, unit);
            string? matched = null;
            if (magnitude == goldMagnitude)
                matched = rule;
            else if (step < goldStep && RoundsTo(magnitude, goldStep, goldMagnitude))
                matched = "rounding";
            else if (step > goldStep
                     && predicted.Unit != ""
                     && predicted.Unit != goldUnit
                     && SignificantDigits(predicted.Digits) >= 3
                     && RoundsTo(goldMagnitude, step, magnitude))
                matched = "rounding";
            if (matched is null)
                continue;
            if (predicted.Number < 0 && gold.Number > 0)
                return new Grade(false, null, "sign", false);
            return new Grade(true, matched, null, gold.Number < 0 && predicted.Number > 0);
        }
        return new Grade(false, null, SameDigits(predicted, gold, goldUnit) ? "scale" : "value", false);
    }

    /// <summary>Every number written in text; a malformed run such as "11,54" yields its comma-separated pieces.</summary>
    public static IReadOnlyList<string> ContextNumbers(string text)
    {
        var numbers = new List<string>();
        foreach (Match match in DigitRun().Matches(text))
        {
            var run = match.Value.TrimEnd(',');
            if (WellFormed().IsMatch(run))
                numbers.Add(run);
            else
                numbers.AddRange(run.Split(',', StringSplitOptions.RemoveEmptyEntries));
        }
        return numbers;
    }

    /// <summary>True if any number in context, read with any scale word and either sign, grades correct.</summary>
    public static bool Leaks(string context, string gold, string goldScale)
    {
        var goldValue = Numbers.Parse(gold) ?? throw new ArgumentException($"gold does not parse: {gold}");
        foreach (var digits in ContextNumbers(context).Distinct())
        {
            var number = decimal.Parse(digits.Replace(",", ""), CultureInfo.InvariantCulture);
            foreach (var unit in Units)
            foreach (var signed in new[] { number, -number })
                if (GradeValue(new ParsedValue(signed, unit, digits), goldValue, goldScale).Correct)
                    return true;
        }
        return false;
    }

    public static string UnitOf(ParsedValue gold, string goldScale)
    {
        var unit = gold.Unit != "" ? gold.Unit : goldScale;
        return Numbers.Multipliers.ContainsKey(unit) ? unit : "";
    }

    /// <summary>The value of one unit in the last written digit: 0.1 million for "1,562.5" in millions.</summary>
    public static decimal Step(string digits, string unit)
    {
        var dot = digits.IndexOf('.');
        var places = dot < 0 ? 0 : digits.Length - dot - 1;
        var step = 1m;
        for (var i = 0; i < places; i++)
            step /= 10m;
        return step * Numbers.Multipliers[unit];
    }

    private static bool RoundsTo(decimal value, decimal step, decimal target) =>
        Math.Round(value / step, MidpointRounding.AwayFromZero) * step == target
        || Math.Round(value / step, MidpointRounding.ToEven) * step == target;

    private static bool SameDigits(ParsedValue predicted, ParsedValue gold, string goldUnit)
    {
        var p = Math.Abs(predicted.Number);
        return p == Math.Abs(gold.Number) || p == Math.Abs(gold.Number) * Numbers.Multipliers[goldUnit];
    }

    private static int SignificantDigits(string digits) => digits.Replace(",", "").Replace(".", "").TrimStart('0').Length;
}
