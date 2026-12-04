using Avalonia.Controls;
using Avalonia.Media;
using HesitationLab.Core;

namespace HesitationLab.App.Rendering;

/// <summary>The formula colours (Core's <see cref="FormulaColors"/>, RRGGBB strings) from the theme resources in App.axaml.</summary>
public static class FormulaPalette
{
    /// <summary>Resolves the colours for <paramref name="control"/>'s active theme variant. UI thread only.</summary>
    public static FormulaColors From(Control control)
    {
        var variant = control.ActualThemeVariant;
        var light = FormulaColors.Light;
        string Get(string key, string fallback)
        {
            if (control.TryFindResource(key, variant, out var value))
            {
                if (value is Color c)
                    return Hex(c);
                if (value is ISolidColorBrush b)
                    return Hex(b.Color);
            }
            return fallback;
        }

        return new FormulaColors(
            Get("Lab.Correct", light.Correct),
            Get("Lab.Abstain", light.Abstain),
            Get("Lab.Wrong", light.Wrong),
            Get("Lab.NonAnswer", light.NonAnswer),
            Get("Lab.Threshold", light.Mean), // the group mean line on the reward axis uses this colour too
            Get("Lab.ItemA", light.Sigma),
            Get("Lab.Muted", light.Eps),
            Get("Lab.Lambda", light.Lambda),
            Get("Lab.Eta", light.Eta),
            Get("Lab.ItemD", light.Pi));
    }

    private static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";
}
