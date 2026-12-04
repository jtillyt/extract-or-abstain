using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using HesitationLab.App.Rendering;
using HesitationLab.App.ViewModels;

namespace HesitationLab.App;

public partial class MainWindow : Window
{
    private const double MinZoom = 0.5;
    private const double MaxZoom = 3.0;
    private const double ZoomStep = 0.1;

    private readonly DispatcherTimer _zoomBadgeTimer = new() { Interval = TimeSpan.FromMilliseconds(1200) };
    private double _zoom = 1.0;

    public MainWindow()
    {
        InitializeComponent();
        Opened += (_, _) => FitDefaultSize();
        // The inspector's LaTeX carries its colours inline, so hand the view model the theme's colours
        // whenever the theme (or the view model) changes; it rebuilds the formula strings.
        ActualThemeVariantChanged += (_, _) => PushFormulaColors();
        DataContextChanged += (_, _) => PushFormulaColors();

        // Zoom: tunnel handlers see Ctrl + wheel / keys before a ScrollViewer, slider or combo box does.
        AddHandler(PointerWheelChangedEvent, OnZoomWheel, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyDownEvent, OnZoomKey, RoutingStrategies.Tunnel, handledEventsToo: true);
        _zoomBadgeTimer.Tick += (_, _) =>
        {
            _zoomBadgeTimer.Stop();
            ZoomBadge.IsVisible = false;
        };
    }

    private async void OnCopyExport(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.BuildExport() is not { } json)
            return;
        if (Clipboard is not { } clipboard)
        {
            vm.ExportStatus = "No clipboard available.";
            return;
        }
        try
        {
            await clipboard.SetTextAsync(json);
            var lines = json.Count(c => c == '\n') + 1;
            vm.ExportStatus = string.Create(CultureInfo.InvariantCulture,
                $"Copied at {DateTime.Now:HH:mm:ss} ({lines} lines, {json.Length:N0} characters).");
        }
        catch (Exception ex)
        {
            vm.ExportStatus = "Copy failed: " + ex.Message;
        }
    }

    private async void OnCopyGroupMarkdown(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainViewModel vm)
            return;
        if (vm.BuildGroupMarkdown() is not { } markdown)
        {
            vm.GroupCopyStatus = "Nothing to copy: this item was not in the last step.";
            return;
        }
        if (Clipboard is not { } clipboard)
        {
            vm.GroupCopyStatus = "No clipboard available.";
            return;
        }
        try
        {
            await clipboard.SetTextAsync(markdown);
            vm.GroupCopyStatus = string.Create(CultureInfo.InvariantCulture, $"Copied {DateTime.Now:HH:mm:ss}");
        }
        catch (Exception ex)
        {
            vm.GroupCopyStatus = "Copy failed: " + ex.Message;
        }
    }

    /// <summary>James's working size (Nov 15); the panel defaults in MainWindow.axaml were measured at it.</summary>
    private const double PreferredWidth = 2771;
    private const double PreferredHeight = 1611;

    /// <summary>Opens at the preferred size, shrunk to 95 % of the screen's working area when that is smaller.</summary>
    private void FitDefaultSize()
    {
        var screen = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen is null)
            return;
        var area = screen.WorkingArea.Size.ToSize(screen.Scaling);
        Width = Math.Min(PreferredWidth, area.Width * 0.95);
        Height = Math.Min(PreferredHeight, area.Height * 0.95);
        var x = screen.WorkingArea.X + (int)((screen.WorkingArea.Width - Width * screen.Scaling) / 2);
        var y = screen.WorkingArea.Y + (int)((screen.WorkingArea.Height - Height * screen.Scaling) / 2);
        Position = new Avalonia.PixelPoint(x, y);
    }

    private void PushFormulaColors()
    {
        if (DataContext is MainViewModel vm)
            vm.FormulaColorSet = FormulaPalette.From(this);
    }

    private void OnZoomWheel(object? sender, PointerWheelEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Control) == 0 || e.Delta.Y == 0)
            return;
        // Handled, so the ScrollViewer under the pointer does not scroll as well.
        e.Handled = true;
        SetZoom(_zoom + Math.Sign(e.Delta.Y) * ZoomStep);
    }

    private void OnZoomKey(object? sender, KeyEventArgs e)
    {
        if ((e.KeyModifiers & KeyModifiers.Control) == 0)
            return;
        switch (e.Key)
        {
            case Key.OemPlus: // "=" / "+" on the main keyboard
            case Key.Add:
                SetZoom(_zoom + ZoomStep);
                break;
            case Key.OemMinus:
            case Key.Subtract:
                SetZoom(_zoom - ZoomStep);
                break;
            case Key.D0:
            case Key.NumPad0:
                SetZoom(1.0);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// <summary>Sets the zoom in 10 % steps within 50–300 % and shows it briefly.</summary>
    public void SetZoom(double zoom)
    {
        _zoom = Math.Clamp(Math.Round(zoom / ZoomStep) * ZoomStep, MinZoom, MaxZoom);
        ZoomHost.LayoutTransform = new ScaleTransform(_zoom, _zoom);
        ZoomText.Text = string.Create(CultureInfo.InvariantCulture, $"Zoom {_zoom * 100:0}%");
        ZoomBadge.IsVisible = true;
        _zoomBadgeTimer.Stop();
        _zoomBadgeTimer.Start();
    }
}
