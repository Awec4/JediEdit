using System;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using JediEdit.ViewModels;

namespace JediEdit.Views;

/// <summary>Draws the visible part of a waveform. Drag or hold Shift to select and use the wheel to zoom.</summary>
public sealed class WaveformView : Control
{
    private static readonly IBrush Outline = Brushes.SteelBlue, Axis = Brushes.SlateGray, Position = Brushes.Gold;
    private static readonly IBrush Selected = new SolidColorBrush(Colors.Gold, 0.3);
    private SoundWaveformViewModel? _model;
    private long? _dragFrom;
    private double _playhead;

    public WaveformView()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    internal SoundPlayerViewModel? Player
    {
        get;
        set
        {
            field?.PropertyChanged -= OnPlayerChanged;
            field = value;
            field?.PropertyChanged += OnPlayerChanged;
        }
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _model?.PropertyChanged -= OnModelChanged;
        _model = DataContext as SoundWaveformViewModel;
        _model?.PropertyChanged += OnModelChanged;
        InvalidateVisual();
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => InvalidateVisual();

    private void OnPlayerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SoundPlayerViewModel.Position) || Player!.Position == _playhead) return;
        _playhead = Player.Position;
        InvalidateVisual();
    }

    private long FrameAt(double x) => (long)Math.Round(_model!.ViewStart + Math.Clamp(x / Bounds.Width, 0, 1) * _model.ViewFrames);

    public override void Render(DrawingContext context)
    {
        var size = Bounds.Size;
        // Without a background the pointer would fall through between the lines.
        context.FillRectangle(Brushes.Transparent, new Rect(size));
        if (_model?.Waveform is not { } waveform || size.Width <= 0) return;
        double middle = size.Height / 2, perPixel = _model.ViewFrames / size.Width, start = _model.ViewStart;
        double X(double frame) => (frame - start) / perPixel;
        if (_model.HasSelection)
        {
            double left = Math.Max(0, X(_model.SelectionStart)), right = Math.Min(size.Width, X(_model.SelectionEnd));
            if (right > left) context.FillRectangle(Selected, new Rect(left, 0, right - left, size.Height));
        }
        context.FillRectangle(Axis, new Rect(0, middle, size.Width, 1));
        for (int x = 0; x < size.Width; x++)
        {
            long first = (long)(start + x * perPixel);
            if (first >= waveform.Frames) break;
            var (low, high) = waveform.Range(first, Math.Max(first + 1, (long)(start + (x + 1) * perPixel)));
            // Lossy files can exceed full scale.
            double top = middle * (1 - Math.Clamp(high, -1f, 1f)), bottom = middle * (1 - Math.Clamp(low, -1f, 1f));
            context.FillRectangle(Outline, new Rect(x, top, 1, Math.Max(1, bottom - top)));
        }
        context.FillRectangle(Position, new Rect(Math.Min(X(_model.Cursor), size.Width - 2), 0, 2, size.Height));
        if (_playhead > 0)
            context.FillRectangle(Brushes.OrangeRed, new Rect(X(_playhead * waveform.Measurement.Rate), 0, 1, size.Height));
        if (IsFocused) context.DrawRectangle(new Pen(Outline, 2), new Rect(size).Deflate(1));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (_model is not { HasWaveform: true } model || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Focus();
        long frame = FrameAt(e.GetPosition(this).X);
        bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        _dragFrom = !extend ? frame : model.Cursor == model.SelectionEnd ? model.SelectionStart : model.SelectionEnd;
        model.Select(_dragFrom.Value, frame);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragFrom is { } from) _model?.Select(from, FrameAt(e.GetPosition(this).X));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragFrom = null;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        _dragFrom = null;
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (_model is not { HasWaveform: true } model) return;
        if (e.Delta.Y != 0) model.Zoom(e.Delta.Y > 0 ? 0.8 : 1.25, FrameAt(e.GetPosition(this).X));
        else model.ViewStart -= e.Delta.X * model.ViewFrames / 10;
        e.Handled = true;
    }

    protected override void OnGotFocus(FocusChangedEventArgs e)
    {
        base.OnGotFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostFocus(FocusChangedEventArgs e)
    {
        base.OnLostFocus(e);
        InvalidateVisual();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (_model is not { HasWaveform: true } model) return;
        bool extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        long step = Math.Max(1, model.ViewFrames / 100);
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Left: model.MoveCursor(model.Cursor - step, extend); break;
            case Key.Right: model.MoveCursor(model.Cursor + step, extend); break;
            case Key.PageUp: model.MoveCursor(model.Cursor - model.ViewFrames, extend); break;
            case Key.PageDown: model.MoveCursor(model.Cursor + model.ViewFrames, extend); break;
            case Key.Home: model.MoveCursor(0, extend); break;
            case Key.End: model.MoveCursor(model.Frames, extend); break;
            case Key.Add or Key.OemPlus: model.ZoomIn(); break;
            case Key.Subtract or Key.OemMinus: model.ZoomOut(); break;
            case Key.A when e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta: model.Select(0, model.Frames); break;
            // Without a selection Escape closes the window.
            case Key.Escape when model.HasSelection: model.Select(model.Cursor, model.Cursor); break;
            default: e.Handled = false; break;
        }
    }
}
