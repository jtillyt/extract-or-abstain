using Avalonia.Controls;
using Avalonia.Media;
using SkiaSharp;

namespace HesitationLab.App.Rendering;

/// <summary>Plot colours resolved from the theme resources (App.axaml) for the control's active variant.</summary>
public readonly record struct Palette(
    SKColor Background,
    SKColor Foreground,
    SKColor Muted,
    SKColor Grid,
    SKColor Correct,
    SKColor Abstain,
    SKColor Wrong,
    SKColor NonAnswer,
    SKColor ItemA,
    SKColor ItemD,
    SKColor Threshold,
    SKColor Selection,
    SKColor Callout,
    SKColor Series5)
{
    /// <summary>Called on the UI thread from Render, so the render thread only sees plain values.</summary>
    public static Palette From(Control control)
    {
        var variant = control.ActualThemeVariant;
        SKColor Get(string key, uint fallback)
        {
            if (control.TryFindResource(key, variant, out var value))
            {
                if (value is Color c)
                    return new SKColor(c.R, c.G, c.B, c.A);
                if (value is ISolidColorBrush b)
                    return new SKColor(b.Color.R, b.Color.G, b.Color.B, b.Color.A);
            }
            return new SKColor(fallback);
        }

        return new Palette(
            Get("Lab.PlotBackground", 0xFFFFFFFF),
            Get("Lab.Foreground", 0xFF1B1F24),
            Get("Lab.Muted", 0xFF6A737D),
            Get("Lab.Grid", 0xFFE3E6EA),
            Get("Lab.Correct", 0xFF1A7F37),
            Get("Lab.Abstain", 0xFF0969DA),
            Get("Lab.Wrong", 0xFFCF222E),
            Get("Lab.NonAnswer", 0xFFBC4C00),
            Get("Lab.ItemA", 0xFF8250DF),
            Get("Lab.ItemD", 0xFF0F7B6C),
            Get("Lab.Threshold", 0xFFBF8700),
            Get("Lab.Selection", 0xFF1B1F24),
            Get("Lab.Callout", 0xFFFFF8C5),
            Get("Lab.Series5", 0xFF6A737D));
    }
}
