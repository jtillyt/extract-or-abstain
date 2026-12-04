using Avalonia;
using HesitationLab.App.Rendering;
using SkiaSharp;

namespace HesitationLab.App.Controls;

/// <summary>
/// Training curves vs step: rates (D abstain, A wrong, A abstain, zero-signal share) on one 0–1 axis and
/// mean reward on its own small chart. Long runs are averaged per pixel column.
/// </summary>
public sealed class TrainingCurves : SkiaControl
{
    public static readonly StyledProperty<CurvesScene?> SceneProperty =
        AvaloniaProperty.Register<TrainingCurves, CurvesScene?>(nameof(Scene));

    static TrainingCurves()
    {
        AffectsRender<TrainingCurves>(SceneProperty);
    }

    public TrainingCurves()
        : base(new Painter())
    {
    }

    public CurvesScene? Scene
    {
        get => GetValue(SceneProperty);
        set => SetValue(SceneProperty, value);
    }

    protected override object? CurrentScene => Scene;

    private enum Series { DAbstain, AWrong, AAbstain, ZeroSignal, MeanReward }

    private sealed class Painter : ISkiaPainter
    {
        private static readonly string[] RateTicks = ["0", ".25", ".5", ".75", "1"];
        private static readonly (Series S, string Name)[] RateSeries =
        [
            (Series.DAbstain, "D abstain"),
            (Series.AWrong, "A wrong"),
            (Series.AAbstain, "A abstain (over-abstention)"),
            (Series.ZeroSignal, "zero-signal share (frac_reward_zero_std)"),
        ];

        private readonly SkiaKit _kit = new();
        private readonly Dictionary<int, string> _stepLabels = [];
        private readonly Dictionary<int, string> _rewardLabels = [];

        public void Paint(SKCanvas canvas, SKRect bounds, in Palette pal, float renderScaling, object? sceneObj)
        {
            _kit.Begin(renderScaling);
            _kit.Fill.Color = pal.Background;
            canvas.DrawRect(bounds, _kit.Fill);
            var scene = sceneObj as CurvesScene;
            var count = scene?.Count ?? 0;

            // Legend across the top.
            var lx = bounds.Left + 10;
            var ly = bounds.Top + 16;
            foreach (var (s, name) in RateSeries)
            {
                SetSeriesStroke(s, pal);
                canvas.DrawLine(lx, ly - 4, lx + 16, ly - 4, _kit.Stroke);
                lx += 20 + _kit.DrawText(canvas, name, lx + 20, ly, _kit.Small, pal.Foreground) + 14;
            }

            var left = bounds.Left + 44;
            var right = bounds.Right - 14;
            var top = bounds.Top + 26;
            var bottom = bounds.Bottom - 22;
            var split = top + (bottom - top) * 0.64f;
            var rates = new SKRect(left, top, right, split - 10);
            var reward = new SKRect(left, split + 8, right, bottom);
            if (rates.Height < 20 || reward.Height < 16 || rates.Width < 40)
                return;

            var maxStep = Math.Max(count == 0 ? 10 : scene!.Points[count - 1].Step, 10);
            var minStep = count == 0 ? 1 : scene!.Points[0].Step;
            if (maxStep <= minStep)
                maxStep = minStep + 1;

            // Rates panel.
            _kit.SetStroke(pal.Grid, _kit.Hairline);
            for (var k = 0; k <= 4; k++)
            {
                var y = rates.Bottom - k / 4f * rates.Height;
                canvas.DrawLine(rates.Left, y, rates.Right, y, _kit.Stroke);
                _kit.DrawText(canvas, RateTicks[k], rates.Left - 6, y + 4, _kit.Small, pal.Muted, TextAlign.Right);
            }
            DrawStepTicks(canvas, rates, reward, minStep, maxStep, pal);
            _kit.SetStroke(pal.Muted, _kit.Hairline);
            canvas.DrawRect(rates, _kit.Stroke);

            // Reward panel, own axis.
            var rLo = -1.0;
            var rHi = 1.0;
            for (var i = 0; i < count; i++)
            {
                var v = scene!.Points[i].MeanReward;
                if (!float.IsNaN(v) && v < rLo)
                    rLo = Math.Floor(v);
            }
            _kit.SetStroke(pal.Grid, _kit.Hairline);
            for (var k = 0; k < 3; k++)
            {
                var v = k == 0 ? rLo : k == 1 ? 0.0 : rHi;
                var y = YOf(reward, v, rLo, rHi);
                canvas.DrawLine(reward.Left, y, reward.Right, y, _kit.Stroke);
                _kit.DrawText(canvas, RewardLabel(v), reward.Left - 6, y + 4, _kit.Small, pal.Muted, TextAlign.Right);
            }
            _kit.SetStroke(pal.Muted, _kit.Hairline);
            canvas.DrawRect(reward, _kit.Stroke);
            _kit.DrawText(canvas, "mean reward", reward.Left + 6, reward.Top + 13, _kit.Small, pal.Muted);

            if (count == 0)
            {
                _kit.DrawText(canvas, "no steps yet: press Step or Run", rates.MidX, rates.MidY, _kit.Font, pal.Muted,
                    TextAlign.Center);
                return;
            }

            foreach (var (s, _) in RateSeries)
                DrawSeries(canvas, scene!, s, rates, minStep, maxStep, 0, 1, pal);
            DrawSeries(canvas, scene!, Series.MeanReward, reward, minStep, maxStep, rLo, rHi, pal);
        }

        private void DrawStepTicks(SKCanvas canvas, SKRect rates, SKRect reward, int minStep, int maxStep, in Palette pal)
        {
            var span = maxStep - minStep;
            var raw = span / 6.0;
            var mag = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(raw, 1))));
            var step = (int)(raw / mag < 2 ? 2 * mag : raw / mag < 5 ? 5 * mag : 10 * mag);
            step = Math.Max(step, 1);
            var first = (minStep + step - 1) / step * step;
            for (var s = first; s <= maxStep; s += step)
            {
                var x = rates.Left + (float)(s - minStep) / span * rates.Width;
                _kit.SetStroke(pal.Grid, _kit.Hairline);
                canvas.DrawLine(x, rates.Top, x, rates.Bottom, _kit.Stroke);
                canvas.DrawLine(x, reward.Top, x, reward.Bottom, _kit.Stroke);
                if (!_stepLabels.TryGetValue(s, out var label))
                    _stepLabels[s] = label = s.ToString(System.Globalization.CultureInfo.InvariantCulture);
                _kit.DrawText(canvas, label, x, reward.Bottom + 14, _kit.Small, pal.Muted, TextAlign.Center);
            }
            _kit.DrawText(canvas, "step", reward.Left - 6, reward.Bottom + 14, _kit.Small, pal.Muted, TextAlign.Right);
        }

        private string RewardLabel(double v)
        {
            var key = (int)Math.Round(v);
            if (!_rewardLabels.TryGetValue(key, out var label))
                _rewardLabels[key] = label = key > 0 ? $"+{key}" : key.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return label;
        }

        private static float YOf(SKRect r, double v, double lo, double hi) =>
            r.Bottom - (float)((v - lo) / (hi - lo)) * r.Height;

        private void SetSeriesStroke(Series s, in Palette pal)
        {
            switch (s)
            {
                case Series.DAbstain:
                    _kit.SetStroke(pal.ItemD, 1.8f);
                    break;
                case Series.AWrong:
                    _kit.SetStroke(pal.Wrong, 1.8f);
                    break;
                case Series.AAbstain:
                    _kit.SetStroke(pal.Abstain, 1.8f);
                    break;
                case Series.ZeroSignal:
                    _kit.SetStroke(pal.Series5, 1.4f, dashed: true);
                    break;
                default:
                    _kit.SetStroke(pal.Foreground, 1.6f);
                    break;
            }
        }

        private static float Value(in StepPoint p, Series s) => s switch
        {
            Series.DAbstain => p.DAbstain,
            Series.AWrong => p.AWrong,
            Series.AAbstain => p.AAbstain,
            Series.ZeroSignal => p.ZeroSignal,
            _ => p.MeanReward,
        };

        /// <summary>One polyline, averaging the points that fall in each pixel column; NaN-only columns break it.</summary>
        private void DrawSeries(SKCanvas canvas, CurvesScene scene, Series s, SKRect r, int minStep, int maxStep,
            double lo, double hi, in Palette pal)
        {
            SetSeriesStroke(s, pal);
            var path = _kit.Path;
            path.Rewind();
            var span = (float)(maxStep - minStep);
            var columns = Math.Max(1, (int)r.Width);
            var penDown = false;
            var i = 0;
            var count = scene.Count;
            for (var c = 0; c <= columns && i < count; c++)
            {
                var colEnd = minStep + (c + 1) / (float)columns * span;
                double sum = 0;
                var n = 0;
                var seen = 0;
                float lastStep = 0;
                while (i < count && (scene.Points[i].Step <= colEnd || c == columns))
                {
                    seen++;
                    var v = Value(scene.Points[i], s);
                    if (!float.IsNaN(v))
                    {
                        sum += v;
                        n++;
                        lastStep = scene.Points[i].Step;
                    }
                    i++;
                }
                if (n == 0)
                {
                    // An empty column (fewer steps than pixels) keeps the line going; only NaN steps break it.
                    if (seen > 0)
                        penDown = false;
                    continue;
                }
                var x = count < columns ? r.Left + (lastStep - minStep) / span * r.Width : r.Left + c;
                var y = YOf(r, sum / n, lo, hi);
                if (penDown)
                    path.LineTo(x, y);
                else
                    path.MoveTo(x, y);
                penDown = true;
            }
            canvas.DrawPath(path, _kit.Stroke);
        }
    }
}
