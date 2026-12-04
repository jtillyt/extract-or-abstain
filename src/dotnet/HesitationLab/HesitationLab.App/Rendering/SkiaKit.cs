using HesitationLab.Core;
using SkiaSharp;

namespace HesitationLab.App.Rendering;

public enum TextAlign { Left, Center, Right }

/// <summary>
/// Cached Skia objects for one painter (render thread only): fill / stroke / text paints, fonts and a
/// scratch path. Colours and widths are set per use; nothing here is allocated per frame.
/// </summary>
public sealed class SkiaKit
{
    private static readonly SKTypeface Typeface =
        SKTypeface.FromFamilyName("Segoe UI") ?? SKTypeface.Default;

    private static readonly SKTypeface MonoTypeface =
        SKTypeface.FromFamilyName("Cascadia Mono") ?? SKTypeface.FromFamilyName("Consolas") ?? SKTypeface.Default;

    public SKPaint Fill { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKPaint Stroke { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };

    public SKPaint Text { get; } = new() { IsAntialias = true, Style = SKPaintStyle.Fill };

    public SKFont Font { get; } = new(Typeface, 12f) { Subpixel = true, Edging = SKFontEdging.Antialias };

    public SKFont Small { get; } = new(Typeface, 10.5f) { Subpixel = true, Edging = SKFontEdging.Antialias };

    public SKFont Title { get; } = new(SKTypeface.FromFamilyName(Typeface.FamilyName, SKFontStyle.Bold) ?? Typeface, 13f)
    {
        Subpixel = true,
        Edging = SKFontEdging.Antialias,
    };

    public SKFont Mono { get; } = new(MonoTypeface, 11f) { Subpixel = true, Edging = SKFontEdging.Antialias };

    public SKPath Path { get; } = new();

    public SKPathEffect Dash { get; } = SKPathEffect.CreateDash([5f, 4f], 0);

    /// <summary>Width of one device pixel in DIPs (the canvas is already scaled by the render scaling).</summary>
    public float Hairline { get; private set; } = 1f;

    public void Begin(float renderScaling) => Hairline = 1f / Math.Max(renderScaling, 0.5f);

    public void SetStroke(SKColor color, float width, bool dashed = false)
    {
        Stroke.Color = color;
        Stroke.StrokeWidth = width;
        Stroke.PathEffect = dashed ? Dash : null;
    }

    public float Measure(string text, SKFont font)
    {
        if (text.Length == 0)
            return 0;
        var count = font.CountGlyphs(text);
        Span<ushort> glyphs = count <= 256 ? stackalloc ushort[count] : new ushort[count];
        font.GetGlyphs(text, glyphs);
        return font.MeasureText(glyphs, Text);
    }

    /// <summary>Draws text with its baseline at y.</summary>
    public float DrawText(SKCanvas canvas, string text, float x, float y, SKFont font, SKColor color,
        TextAlign align = TextAlign.Left)
    {
        var width = Measure(text, font);
        if (align == TextAlign.Center)
            x -= width / 2;
        else if (align == TextAlign.Right)
            x -= width;
        Text.Color = color;
        canvas.DrawText(text, x, y, font, Text);
        return width;
    }

    /// <summary>Outcome glyph: correct ●, abstain ○, wrong ✕, non-answer ▲ (shape and colour both differ).</summary>
    public void DrawOutcome(SKCanvas canvas, Outcome outcome, float cx, float cy, float r, in Palette palette)
    {
        switch (outcome)
        {
            case Outcome.Correct:
                Fill.Color = palette.Correct;
                canvas.DrawCircle(cx, cy, r, Fill);
                break;
            case Outcome.Abstain:
                SetStroke(palette.Abstain, Math.Max(1.6f, r * 0.28f));
                canvas.DrawCircle(cx, cy, r * 0.86f, Stroke);
                break;
            case Outcome.WrongValue:
                SetStroke(palette.Wrong, Math.Max(1.8f, r * 0.32f));
                var d = r * 0.8f;
                canvas.DrawLine(cx - d, cy - d, cx + d, cy + d, Stroke);
                canvas.DrawLine(cx - d, cy + d, cx + d, cy - d, Stroke);
                break;
            default:
                Fill.Color = palette.NonAnswer;
                Path.Rewind();
                Path.MoveTo(cx, cy - r);
                Path.LineTo(cx + r * 0.95f, cy + r * 0.75f);
                Path.LineTo(cx - r * 0.95f, cy + r * 0.75f);
                Path.Close();
                canvas.DrawPath(Path, Fill);
                break;
        }
    }

    public SKColor OutcomeColor(Outcome outcome, in Palette palette) => outcome switch
    {
        Outcome.Correct => palette.Correct,
        Outcome.Abstain => palette.Abstain,
        Outcome.WrongValue => palette.Wrong,
        _ => palette.NonAnswer,
    };
}
