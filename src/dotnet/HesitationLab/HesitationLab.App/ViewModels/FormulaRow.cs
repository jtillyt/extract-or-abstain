using Avalonia;
using HesitationLab.Core;

namespace HesitationLab.App.ViewModels;

/// <summary>
/// One LaTeX line of the inspector's formulas. A pair becomes its symbolic row (with the title) followed by one
/// row per numbers line, so the view needs a single flat ItemsControl.
/// </summary>
public sealed record FormulaRow(string Title, string Latex, bool IsNumeric, bool IsFirst = false)
{
    /// <summary>Gap above each section title after the first: about four times the old 11 px title text.</summary>
    public const double SectionGap = 44;

    public bool HasTitle => Title.Length > 0;

    public Thickness TitleMargin => new(0, IsFirst ? 10 : SectionGap, 0, 2);

    public static IReadOnlyList<FormulaRow> From(IReadOnlyList<FormulaPair> pairs)
    {
        var rows = new List<FormulaRow>();
        foreach (var p in pairs)
        {
            rows.Add(new FormulaRow(p.Title, p.Symbolic, false, rows.Count == 0));
            foreach (var line in p.Numeric)
                rows.Add(new FormulaRow("", line, true));
        }
        return rows;
    }
}
