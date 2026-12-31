using System;
using System.IO;
using System.Numerics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

public sealed partial class PreviewViewport
{
    private readonly Image _before = new() { IsHitTestVisible = false, Stretch = Stretch.Fill };
    private readonly Border _divider = new()
    {
        Width = 14, Background = Brushes.Transparent, Focusable = true,
        HorizontalAlignment = HorizontalAlignment.Left,
        Child = new Border { Width = 2, Background = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center }
    };
    private readonly TextBlock _caption = new()
    {
        Foreground = Brushes.White, Background = Brushes.Black, Padding = new Thickness(6, 3),
        VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Center,
        IsHitTestVisible = false, TextWrapping = TextWrapping.Wrap
    };
    private readonly record struct ReferenceView(PixelSize Size, Matrix4x4 Camera, Matrix4x4 Transform,
        TimeSpan Time, Md3Sample Pose, Md3Sample Split, Vector3 Light, int Seed);
    private ReferenceView? _reference;
    private int _requestId;
    private double _fraction = .5;
    private Size _limits;
    internal bool Comparing => _reference != null;
    internal int Seed { get; set; }
    internal bool Mismatch => _reference != null && _reference != CurrentView();
    internal event Action? ComparisonChanged;

    private ReferenceView CurrentView() => new(OpenGlPreviewSurface.CaptureSize(Bounds.Size,
        TopLevel.GetTopLevel(this)?.RenderScaling ?? 1), _session.Camera.ViewProjection(1), _session.ModelTransform,
        _session.SampleTime, Timeline.Sample, Secondary.Sample, _session.Light, Seed);

    private void ConfigureDivider()
    {
        AutomationProperties.SetName(_divider, "Before and after divider");
        _divider.Cursor = new Cursor(StandardCursorType.SizeWestEast);
        _divider.PointerPressed += (_, e) =>
        {
            _divider.Focus();
            e.Pointer.Capture(_divider);
            e.Handled = true;
        };
        _divider.PointerMoved += (_, e) =>
        {
            if (e.Pointer.Captured == _divider) Divide(e.GetPosition(this).X / Math.Max(1, Bounds.Width));
        };
        _divider.PointerReleased += (_, e) => e.Pointer.Capture(null);
        _divider.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Left or Key.Right)) return;
            Divide(_fraction + (e.Key == Key.Right ? .05 : -.05));
            e.Handled = true;
        };
        SizeChanged += (_, _) => UpdateReference();
        UpdateReference();
    }

    internal void Divide(double fraction)
    {
        _fraction = Math.Clamp(fraction, 0, 1);
        UpdateReference();
    }

    private void UpdateReference()
    {
        _before.IsVisible = _divider.IsVisible = _caption.IsVisible = Comparing;
        if (!Comparing) return;
        double width = Bounds.Width * _fraction;
        _before.Clip = new RectangleGeometry(new Rect(0, 0, width, Bounds.Height));
        _divider.Margin = new Thickness(width - 7, 0, 0, 0);
        _caption.Text = Mismatch ? "View changed · Capture again to match" : "Before   |   Live";
    }

    private (int Id, Task? Work) _freezing;
    private bool _samplingReference;

    internal Task FreezeReferenceAsync(Func<Task<byte[]>>? capture = null)
    {
        if (_freezing.Id == _requestId && _freezing.Work is { IsCompleted: false } current) return current;
        int id = ++_requestId;
        var work = CaptureReferenceAsync(id, _freezing.Work, capture);
        _freezing = (id, work);
        return work;
    }

    private async Task CaptureReferenceAsync(int id, Task? previousCapture, Func<Task<byte[]>>? capture)
    {
        HoldView(true);
        try
        {
            // Clear invalidates the old image, but the GL surface can only service one capture at a time.
            if (previousCapture is { IsCompleted: false }) await previousCapture;
            if (id != _requestId) return;
            var view = CurrentView();
            var data = await (capture?.Invoke() ?? _surface.CaptureAsync(transparent: false));
            if (id != _requestId) return;
            using var stream = new MemoryStream(data);
            var previous = _before.Source as Bitmap;
            _before.Source = new Bitmap(stream);
            previous?.Dispose();
            _reference = view;
            Divide(.5);
        }
        catch (Exception ex)
        {
            if (id != _requestId) return;
            if (!Comparing) HoldView(false);
            if (TopLevel.GetTopLevel(this) is not Window { IsVisible: true } owner) return;
            try
            {
                await new ConfirmDialog { Title = "Reference capture failed", Message = ex.Message, IsNotice = true }.ShowDialog(owner);
            }
            catch (InvalidOperationException) when (!owner.IsVisible || TopLevel.GetTopLevel(this) != owner) { }
        }
    }

    internal void ClearReference()
    {
        _requestId++;
        var image = _before.Source as Bitmap;
        _before.Source = null;
        image?.Dispose();
        _reference = null;
        if (HoldingReference) HoldView(false);
        UpdateReference();
    }

    public static readonly DirectProperty<PreviewViewport, bool> HoldingReferenceProperty =
        AvaloniaProperty.RegisterDirect<PreviewViewport, bool>(nameof(HoldingReference), view => view.HoldingReference);
    private bool _holdingReference;
    public bool HoldingReference => _holdingReference;
    private void HoldView(bool hold)
    {
        if (hold && !HoldingReference)
        {
            // A warning can disappear during an edit and give the preview more room.
            // Keep the captured size unless the host becomes too small for it.
            _limits = new(MaxWidth, MaxHeight);
            MaxWidth = Bounds.Width;
            MaxHeight = Bounds.Height;
        }
        if (!hold)
        {
            MaxWidth = _limits.Width;
            MaxHeight = _limits.Height;
            _session.SetLight(LightYaw, LightPitch);
        }
        SetAndRaise(HoldingReferenceProperty, ref _holdingReference, hold);
        Playback.Hold(hold);
        Timeline.Hold(hold);
        Secondary.Hold(hold);
        _effects.Hold(hold);
        if (hold && Model != null)
        {
            _session.SetSample(Playback.Position, Matrix4x4.Identity);
            if (Model.CanPlay || !Model.Items.IsEmpty) RefreshTimeline();
            else SampleEffects();
        }
        UpdateAnimation();
        _samplingReference = hold;
        try { ComparisonChanged?.Invoke(); }
        finally { _samplingReference = false; }
    }
}
