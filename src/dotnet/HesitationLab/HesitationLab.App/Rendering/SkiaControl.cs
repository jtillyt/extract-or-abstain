using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace HesitationLab.App.Rendering;

/// <summary>
/// Paints with SkiaSharp on the render thread. Gets only the immutable scene and plain palette values;
/// owns its SKPaint / SKFont / SKPath objects, which are reused every frame.
/// </summary>
public interface ISkiaPainter
{
    void Paint(SKCanvas canvas, SKRect bounds, in Palette palette, float renderScaling, object? scene);
}

/// <summary>
/// Base for the custom-drawn views. Render (UI thread) snapshots the scene and theme colours and submits
/// an ICustomDrawOperation; the operation leases the Skia canvas through ISkiaSharpApiLeaseFeature on the
/// render thread. If the lease feature is missing, the control falls back to plain DrawingContext text.
/// </summary>
public abstract class SkiaControl : Control
{
    private readonly ISkiaPainter _painter;
    private volatile bool _skiaUnavailable;
    private Palette _palette;
    private bool _paletteValid;

    protected SkiaControl(ISkiaPainter painter)
    {
        _painter = painter;
        ClipToBounds = true;
        ActualThemeVariantChanged += (_, _) =>
        {
            _paletteValid = false;
            InvalidateVisual();
        };
    }

    /// <summary>The immutable data to draw; set by subclasses from their styled properties.</summary>
    protected abstract object? CurrentScene { get; }

    protected Palette CurrentPalette
    {
        get
        {
            if (!_paletteValid)
            {
                _palette = Palette.From(this);
                _paletteValid = true;
            }
            return _palette;
        }
    }

    public override void Render(DrawingContext context)
    {
        var rect = new Rect(Bounds.Size);
        // A transparent fill makes the whole control hit-testable for pointer events.
        context.FillRectangle(Brushes.Transparent, rect);
        if (_skiaUnavailable)
        {
            var text = new FormattedText("Skia unavailable", System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Typeface.Default, 14, Brushes.Gray);
            context.DrawText(text, new Point(8, 8));
            return;
        }
        var scaling = (float)(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0);
        context.Custom(new DrawOperation(this, rect, CurrentPalette, scaling, CurrentScene));
    }

    private void MarkSkiaUnavailable()
    {
        if (_skiaUnavailable)
            return;
        _skiaUnavailable = true;
        Dispatcher.UIThread.Post(InvalidateVisual);
    }

    private sealed class DrawOperation(SkiaControl owner, Rect bounds, Palette palette, float scaling, object? scene)
        : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => bounds.Contains(p);

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            var leaseFeature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (leaseFeature is null)
            {
                owner.MarkSkiaUnavailable();
                return;
            }
            using var lease = leaseFeature.Lease();
            var canvas = lease.SkCanvas;
            var skBounds = new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height);
            var save = canvas.Save();
            canvas.ClipRect(skBounds);
            owner._painter.Paint(canvas, skBounds, palette, scaling, scene);
            canvas.RestoreToCount(save);
        }
    }
}
