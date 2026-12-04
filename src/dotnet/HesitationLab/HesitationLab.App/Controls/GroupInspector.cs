using Avalonia;
using HesitationLab.App.Rendering;
using HesitationLab.Core;
using SkiaSharp;

namespace HesitationLab.App.Controls;

/// <summary>
/// The selected item's last-step group: one chip per sample (outcome shape and colour, reward, advantage),
/// the rewards on a number line with the group mean marked, mean / std / divisor, and, for a two-reward
/// group under Group scaling, the λ = 1 vs λ = 3 callout.
/// </summary>
public sealed class GroupInspector : SkiaControl
{
    public static readonly StyledProperty<GroupScene?> SceneProperty =
        AvaloniaProperty.Register<GroupInspector, GroupScene?>(nameof(Scene));

    static GroupInspector()
    {
        AffectsRender<GroupInspector>(SceneProperty);
        AffectsMeasure<GroupInspector>(SceneProperty);
    }

    public GroupInspector()
        : base(new Painter())
    {
    }

    public GroupScene? Scene
    {
        get => GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    protected override object? CurrentScene => Scene;

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 520 : availableSize.Width;
        var layout = Layout.Of(Scene, (float)width);
        return new Size(width, layout.TotalHeight);
    }

    /// <summary>Vertical layout shared by measure (UI thread) and paint (render thread).</summary>
    internal readonly record struct Layout(
        float ChipW,
        float ChipH,
        int PerRow,
        float ChipsTop,
        float LineTop,
        float StatsTop,
        float CalloutTop,
        float CalloutHeight,
        float TotalHeight)
    {
        public const float Pad = 10f;
        public const float Gap = 6f;
        public const float LineHeight = 74f;

        public static Layout Of(GroupScene? scene, float width)
        {
            var group = scene?.Group;
            if (scene is null || group is null)
                return new Layout(0, 0, 1, 30, 30, 30, 30, 0, scene?.Message is null ? 60 : 72);

            var n = group.Samples.Length;
            var usable = width - 2 * Pad + Gap;
            // One row if the chips fit at 50 DIP or more (G = 8 normally does); otherwise wrap at a fixed size.
            float chipW = Math.Min(62f, usable / n - Gap), chipH = 60;
            var perRow = n;
            if (chipW < 50)
            {
                (chipW, chipH) = (n > 16 ? 48 : 58, n > 16 ? 50 : 60);
                perRow = Math.Max(1, (int)(usable / (chipW + Gap)));
            }
            if (chipH == 60 && chipW < 58)
                chipH = 56;
            var rows = (n + perRow - 1) / perRow;
            var chipsTop = 30f;
            var lineTop = chipsTop + rows * (chipH + Gap) + 6;
            var statsTop = lineTop + LineHeight;
            var calloutTop = statsTop + 40;
            var calloutHeight = scene.Callout is null ? 0 : 22 + 16 * (scene.Callout.Rows.Count + 1) + 10 + 15 * scene.Callout.WhyLines.Count + 8;
            var total = calloutTop + calloutHeight + (calloutHeight > 0 ? 10 : 0);
            return new Layout(chipW, chipH, perRow, chipsTop, lineTop, statsTop, calloutTop, calloutHeight, total);
        }
    }

    private sealed class Painter : ISkiaPainter
    {
        private readonly SkiaKit _kit = new();
        private readonly string[] _countLabels = Enumerable.Range(0, 33).Select(i => $"×{i}").ToArray();
        private readonly int[] _counts = new int[4];

        public void Paint(SKCanvas canvas, SKRect bounds, in Palette pal, float renderScaling, object? sceneObj)
        {
            _kit.Begin(renderScaling);
            _kit.Fill.Color = pal.Background;
            canvas.DrawRect(bounds, _kit.Fill);
            if (sceneObj is not GroupScene scene)
                return;

            var pad = Layout.Pad;
            _kit.DrawText(canvas, scene.Header, pad, 20, _kit.Title, pal.Foreground);
            var group = scene.Group;
            if (group is null)
            {
                if (scene.Message is not null)
                    _kit.DrawText(canvas, scene.Message, pad, 46, _kit.Font, pal.Muted);
                return;
            }

            var layout = Layout.Of(scene, bounds.Width);
            DrawChips(canvas, scene, group, layout, pal);
            DrawNumberLine(canvas, scene, group, layout, bounds, pal);

            _kit.DrawText(canvas, scene.StatsLine, pad, layout.StatsTop + 12, _kit.Mono, pal.Foreground);
            _kit.DrawText(canvas, scene.FormulaLine, pad, layout.StatsTop + 30, _kit.Mono, pal.Muted);

            if (scene.Callout is { } callout)
                DrawCallout(canvas, callout, layout, bounds, pal);
        }

        private void DrawChips(SKCanvas canvas, GroupScene scene, GroupResult group, Layout layout, in Palette pal)
        {
            var compact = layout.ChipH <= 50;
            var labelFont = layout.ChipW < 56 ? _kit.Small : _kit.Font;
            for (var i = 0; i < group.Samples.Length; i++)
            {
                var s = group.Samples[i];
                var col = i % layout.PerRow;
                var row = i / layout.PerRow;
                var x = Layout.Pad + col * (layout.ChipW + Layout.Gap);
                var y = layout.ChipsTop + row * (layout.ChipH + Layout.Gap);
                var rect = new SKRect(x, y, x + layout.ChipW, y + layout.ChipH);
                _kit.Fill.Color = pal.Grid.WithAlpha(150);
                canvas.DrawRoundRect(rect, 6, 6, _kit.Fill);
                _kit.SetStroke(_kit.OutcomeColor(s.Outcome, pal), 1.2f);
                canvas.DrawRoundRect(rect, 6, 6, _kit.Stroke);

                var cx = rect.MidX;
                _kit.DrawOutcome(canvas, s.Outcome, cx, y + (compact ? 11 : 13), compact ? 6.5f : 8f, pal);
                _kit.DrawText(canvas, scene.RewardLabels[i], cx, y + (compact ? 31 : 37), labelFont, pal.Foreground,
                    TextAlign.Center);
                var advColor = s.Advantage > 1e-9 ? pal.Correct : s.Advantage < -1e-9 ? pal.Wrong : pal.Muted;
                _kit.DrawText(canvas, scene.AdvantageLabels[i], cx, y + (compact ? 44 : 53), labelFont, advColor,
                    TextAlign.Center);
            }
        }

        private void DrawNumberLine(SKCanvas canvas, GroupScene scene, GroupResult group, Layout layout, SKRect bounds,
            in Palette pal)
        {
            var lo = Math.Min(-scene.Lambda, 0.0);
            const double hi = 1.0;
            var span = hi - lo;
            lo -= span * 0.08;
            var hiP = hi + span * 0.08;
            var left = Layout.Pad + 20;
            var right = bounds.Width - Layout.Pad - 20;
            float X(double r) => left + (float)((r - lo) / (hiP - lo)) * (right - left);
            var axisY = layout.LineTop + 48;

            _kit.SetStroke(pal.Muted, 1f);
            canvas.DrawLine(left, axisY, right, axisY, _kit.Stroke);
            _kit.DrawText(canvas, "reward", left - 14, layout.LineTop + 10, _kit.Small, pal.Muted);

            // Tick marks at the three possible rewards.
            DrawTick(canvas, X(1), axisY, "+1", pal);
            DrawTick(canvas, X(0), axisY, "0", pal);
            if (scene.Lambda > 0)
                DrawTick(canvas, X(-scene.Lambda), axisY, scene.Lambda == 1 ? "−λ = −1" : $"−λ = −{scene.Lambda:0.#}", pal);

            // One glyph per outcome with a count, stacked above the axis at its reward.
            Array.Clear(_counts);
            foreach (var s in group.Samples)
                _counts[(int)s.Outcome]++;
            var wrongStack = 0;
            for (var o = 0; o < 4; o++)
            {
                if (_counts[o] == 0)
                    continue;
                var outcome = (Outcome)o;
                var reward = Rewards.Of(outcome, scene.Lambda);
                var stack = outcome == Outcome.NonAnswer ? wrongStack : 0;
                if (outcome == Outcome.WrongValue)
                    wrongStack = 1;
                var gx = X(reward);
                var gy = axisY - 14 - stack * 18;
                // At λ = 0 wrong and abstain share reward 0: offset them so both are visible.
                if (scene.Lambda == 0 && outcome.IsWrong())
                    gy -= 18 * (1 + stack);
                _kit.DrawOutcome(canvas, outcome, gx, gy, 6.5f, pal);
                _kit.DrawText(canvas, _countLabels[Math.Min(_counts[o], 32)], gx + 10, gy + 4, _kit.Small, pal.Foreground);
            }

            // The group mean: advantages are each sample's distance from it, divided by div.
            var mx = X(group.Mean);
            _kit.SetStroke(pal.Threshold, 2f);
            canvas.DrawLine(mx, layout.LineTop + 4, mx, axisY + 6, _kit.Stroke);
            var meanRight = mx + 4 + _kit.Measure(scene.MeanLabel, _kit.Small) < right;
            _kit.DrawText(canvas, scene.MeanLabel, meanRight ? mx + 4 : mx - 4, layout.LineTop + 12, _kit.Small,
                pal.Threshold, meanRight ? TextAlign.Left : TextAlign.Right);
        }

        private void DrawTick(SKCanvas canvas, float x, float axisY, string label, in Palette pal)
        {
            _kit.SetStroke(pal.Muted, 1f);
            canvas.DrawLine(x, axisY - 4, x, axisY + 4, _kit.Stroke);
            _kit.DrawText(canvas, label, x, axisY + 18, _kit.Small, pal.Muted, TextAlign.Center);
        }

        private void DrawCallout(SKCanvas canvas, CalloutScene callout, Layout layout, SKRect bounds, in Palette pal)
        {
            var rect = new SKRect(Layout.Pad, layout.CalloutTop, bounds.Width - Layout.Pad,
                layout.CalloutTop + layout.CalloutHeight);
            _kit.Fill.Color = pal.Callout;
            canvas.DrawRoundRect(rect, 6, 6, _kit.Fill);
            _kit.SetStroke(pal.Threshold, 1f);
            canvas.DrawRoundRect(rect, 6, 6, _kit.Stroke);

            var x = rect.Left + 10;
            var y = rect.Top + 18;
            _kit.DrawText(canvas, callout.Heading, x, y, _kit.Title, pal.Foreground);
            y += 18;
            // Right-aligned number columns: A at λ = 1, A at λ = 3, and the change.
            var c3 = Math.Min(rect.Right - 12, x + 520); // keep the numbers near their labels in a wide window
            var c2 = c3 - 82;
            var c1 = c2 - 82;
            _kit.DrawText(canvas, "outcome (reward λ=1 / λ=3) × samples", x, y, _kit.Small, pal.Muted);
            _kit.DrawText(canvas, "A at λ = 1", c1, y, _kit.Small, pal.Muted, TextAlign.Right);
            _kit.DrawText(canvas, "A at λ = 3", c2, y, _kit.Small, pal.Muted, TextAlign.Right);
            _kit.DrawText(canvas, "change", c3, y, _kit.Small, pal.Muted, TextAlign.Right);
            foreach (var row in callout.Rows)
            {
                y += 16;
                _kit.DrawText(canvas, row.Label, x, y, _kit.Font, pal.Foreground);
                _kit.DrawText(canvas, row.At1, c1, y, _kit.Mono, pal.Foreground, TextAlign.Right);
                _kit.DrawText(canvas, row.At3, c2, y, _kit.Mono, pal.Foreground, TextAlign.Right);
                _kit.DrawText(canvas, row.Diff, c3, y, _kit.Mono, pal.Foreground, TextAlign.Right);
            }
            y += 10;
            foreach (var line in callout.WhyLines)
            {
                y += 15;
                _kit.DrawText(canvas, line, x, y, _kit.Small, pal.Foreground);
            }
        }
    }
}
