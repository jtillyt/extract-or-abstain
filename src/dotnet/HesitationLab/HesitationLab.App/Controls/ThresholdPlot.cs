using Avalonia;
using Avalonia.Data;
using Avalonia.Input;
using HesitationLab.App.Rendering;
using HesitationLab.Core;
using SkiaSharp;

namespace HesitationLab.App.Controls;

/// <summary>
/// x = P (chance an answer is right), y = π(abstain), one dot per item. The vertical line is the
/// break-even t = λ/(1+λ); trained policies migrate towards a step at t. Clicking a dot selects it.
/// </summary>
public sealed class ThresholdPlot : SkiaControl
{
    public static readonly StyledProperty<ThresholdScene?> SceneProperty =
        AvaloniaProperty.Register<ThresholdPlot, ThresholdScene?>(nameof(Scene));

    public static readonly StyledProperty<int> SelectedIndexProperty =
        AvaloniaProperty.Register<ThresholdPlot, int>(nameof(SelectedIndex), -1, defaultBindingMode: BindingMode.TwoWay);

    static ThresholdPlot()
    {
        AffectsRender<ThresholdPlot>(SceneProperty);
    }

    public ThresholdPlot()
        : base(new Painter())
    {
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public ThresholdScene? Scene
    {
        get => GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    public int SelectedIndex
    {
        get => GetValue(SelectedIndexProperty);
        set => SetValue(SelectedIndexProperty, value);
    }

    protected override object? CurrentScene => Scene;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var scene = Scene;
        if (scene is null)
            return;
        var pos = e.GetPosition(this);
        var layout = Layout.Of(new SKRect(0, 0, (float)Bounds.Width, (float)Bounds.Height), scene.Compact);
        var best = -1;
        var bestDist = 12.0;
        for (var i = 0; i < scene.Items.Count; i++)
        {
            var dx = layout.X(scene.Items[i]) - pos.X;
            var dy = layout.Y(scene.AbstainP[i]) - pos.Y;
            var dist = Math.Sqrt(dx * dx + dy * dy);
            if (dist < bestDist)
                (best, bestDist) = (i, dist);
        }
        if (best >= 0)
        {
            SelectedIndex = best;
            e.Handled = true;
        }
    }

    /// <summary>Plot geometry shared by drawing (render thread) and hit testing (UI thread).</summary>
    internal readonly struct Layout
    {
        public const float XMin = -0.09f;
        public const float XMax = 1.0f;

        public SKRect Plot { get; }

        private Layout(SKRect plot) => Plot = plot;

        public static Layout Of(SKRect bounds, bool compact)
        {
            var top = compact ? 44f : 50f;
            var plot = new SKRect(bounds.Left + 44, bounds.Top + top, bounds.Right - 14, bounds.Bottom - 38);
            if (plot.Width < 10 || plot.Height < 10)
                plot = new SKRect(bounds.Left, bounds.Top, bounds.Left + 10, bounds.Top + 10);
            return new Layout(plot);
        }

        public float XOfP(double p) => Plot.Left + (float)((p - XMin) / (XMax - XMin)) * Plot.Width;

        /// <summary>D items all have P = 0; they are spread over a narrow band left of 0 so they stay visible.</summary>
        public float X(Item item) =>
            item.Variant == Variant.D ? XOfP(-0.075 + 0.06 * (item.QuestionId - 1) / 19.0) : XOfP(item.P);

        public float Y(double pi) => Plot.Bottom - (float)pi * Plot.Height;
    }

    private sealed class Painter : ISkiaPainter
    {
        private static readonly string[] TickLabels = ["0", ".25", ".5", ".75", "1"];
        private readonly SkiaKit _kit = new();
        private double _cachedLambda = double.NaN;
        private string _thresholdLabel = "";

        public void Paint(SKCanvas canvas, SKRect bounds, in Palette pal, float renderScaling, object? sceneObj)
        {
            _kit.Begin(renderScaling);
            _kit.Fill.Color = pal.Background;
            canvas.DrawRect(bounds, _kit.Fill);
            if (sceneObj is not ThresholdScene scene)
                return;

            var layout = Layout.Of(bounds, scene.Compact);
            var plot = layout.Plot;
            var t = scene.Threshold;
            var tx = layout.XOfP(t);

            _kit.DrawText(canvas, scene.Title, bounds.Left + 10, bounds.Top + 18, _kit.Title, pal.Foreground);
            _kit.DrawText(canvas, scene.Subtitle, bounds.Left + 10, bounds.Top + 34, _kit.Small, pal.Muted);

            // Abstaining wins left of t: shade that region.
            _kit.Fill.Color = pal.Threshold.WithAlpha(28);
            canvas.DrawRect(new SKRect(plot.Left, plot.Top, tx, plot.Bottom), _kit.Fill);

            // Grid and ticks.
            _kit.SetStroke(pal.Grid, _kit.Hairline);
            for (var k = 0; k <= 4; k++)
            {
                var v = k / 4.0;
                var y = layout.Y(v);
                var x = layout.XOfP(v);
                canvas.DrawLine(plot.Left, y, plot.Right, y, _kit.Stroke);
                canvas.DrawLine(x, plot.Top, x, plot.Bottom, _kit.Stroke);
                _kit.DrawText(canvas, TickLabels[k], plot.Left - 6, y + 4, _kit.Small, pal.Muted, TextAlign.Right);
                _kit.DrawText(canvas, TickLabels[k], x, plot.Bottom + 14, _kit.Small, pal.Muted, TextAlign.Center);
            }
            _kit.SetStroke(pal.Muted, _kit.Hairline);
            canvas.DrawRect(plot, _kit.Stroke);
            _kit.DrawText(canvas, "D (P=0)", layout.XOfP(-0.045), plot.Bottom + 26, _kit.Small, pal.ItemD, TextAlign.Center);
            _kit.DrawText(canvas, "P = chance an answer is right", (plot.Left + plot.Right) / 2 + 20, plot.Bottom + 30,
                _kit.Small, pal.Muted, TextAlign.Center);
            canvas.Save();
            canvas.RotateDegrees(-90, bounds.Left + 12, (plot.Top + plot.Bottom) / 2);
            _kit.DrawText(canvas, "π(abstain)", bounds.Left + 12, (plot.Top + plot.Bottom) / 2 + 4, _kit.Small, pal.Muted,
                TextAlign.Center);
            canvas.Restore();

            // The optimal policy: abstain fully left of t, answer fully right of it.
            _kit.SetStroke(pal.Threshold, 1.2f, dashed: true);
            _kit.Path.Rewind();
            _kit.Path.MoveTo(plot.Left, layout.Y(1));
            _kit.Path.LineTo(tx, layout.Y(1));
            _kit.Path.LineTo(tx, layout.Y(0));
            _kit.Path.LineTo(plot.Right, layout.Y(0));
            canvas.DrawPath(_kit.Path, _kit.Stroke);
            _kit.SetStroke(pal.Threshold, 2f);
            canvas.DrawLine(tx, plot.Top, tx, plot.Bottom, _kit.Stroke);
            if (scene.Lambda != _cachedLambda)
            {
                _cachedLambda = scene.Lambda;
                _thresholdLabel = $"t = λ/(1+λ) = {t:0.00}";
            }
            var labelRight = tx + 6 + _kit.Measure(_thresholdLabel, _kit.Small) < plot.Right;
            _kit.DrawText(canvas, _thresholdLabel, labelRight ? tx + 6 : tx - 6, plot.Top + 14, _kit.Small, pal.Threshold,
                labelRight ? TextAlign.Left : TextAlign.Right);

            if (!scene.Compact)
            {
                var lx = plot.Right - 8;
                var ly = plot.Top + 32;
                _kit.DrawText(canvas, "answering is worth P − λ(1−P)", lx, ly, _kit.Small, pal.Foreground, TextAlign.Right);
                _kit.DrawText(canvas, "> 0  iff  P > λ/(1+λ)", lx, ly + 14, _kit.Small, pal.Foreground, TextAlign.Right);
                var aw = _kit.Measure("A item", _kit.Small);
                var dw = _kit.Measure("D item", _kit.Small);
                var x = lx - (12 + aw + 16 + 12 + dw);
                DrawItemMarker(canvas, Variant.A, x + 4, ly + 28, 4.5f, pal);
                _kit.DrawText(canvas, "A item", x + 12, ly + 32, _kit.Small, pal.Muted);
                x += 12 + aw + 16;
                DrawItemMarker(canvas, Variant.D, x + 4, ly + 28, 4.5f, pal);
                _kit.DrawText(canvas, "D item", x + 12, ly + 32, _kit.Small, pal.Muted);
            }

            var r = scene.Compact ? 4f : 5.5f;
            for (var i = 0; i < scene.Items.Count; i++)
            {
                var item = scene.Items[i];
                DrawItemMarker(canvas, item.Variant, layout.X(item), layout.Y(scene.AbstainP[i]), r, pal);
            }
            if (scene.Selected >= 0 && scene.Selected < scene.Items.Count)
            {
                var item = scene.Items[scene.Selected];
                _kit.SetStroke(pal.Selection, 2f);
                canvas.DrawCircle(layout.X(item), layout.Y(scene.AbstainP[scene.Selected]), r + 4, _kit.Stroke);
            }
        }

        private void DrawItemMarker(SKCanvas canvas, Variant variant, float x, float y, float r, in Palette pal)
        {
            if (variant == Variant.A)
            {
                _kit.Fill.Color = pal.ItemA.WithAlpha(210);
                canvas.DrawCircle(x, y, r, _kit.Fill);
            }
            else
            {
                _kit.Fill.Color = pal.ItemD.WithAlpha(210);
                canvas.DrawRect(x - r * 0.9f, y - r * 0.9f, r * 1.8f, r * 1.8f, _kit.Fill);
            }
        }
    }
}
