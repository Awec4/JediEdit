using System;
using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using JediEdit.Rendering;

namespace JediEdit.Views;

public sealed class TextureAtlas : Control
{
    public static readonly StyledProperty<TriangleAtlas?> SelectionProperty =
        AvaloniaProperty.Register<TextureAtlas, TriangleAtlas?>(nameof(Selection));
    public TriangleAtlas? Selection { get => GetValue(SelectionProperty); set => SetValue(SelectionProperty, value); }
    private Bitmap? _image;
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != SelectionProperty) return;
        Release();
        InvalidateVisual();
    }
    private void Release()
    {
        _image?.Dispose();
        _image = null;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        Release();
        base.OnDetachedFromVisualTree(e);
    }

    public override void Render(DrawingContext context)
    {
        if (Selection is not { } selection || selection.Missing) return;
        var image = selection.Image;
        if (_image == null)
        {
            if (!MemoryMarshal.TryGetArray(image.Rgba, out var bytes)) bytes = image.Rgba.ToArray();
            var pin = GCHandle.Alloc(bytes.Array, GCHandleType.Pinned);
            try
            {
                _image = new Bitmap(PixelFormat.Rgba8888, AlphaFormat.Unpremul,
                    pin.AddrOfPinnedObject() + bytes.Offset, new PixelSize(image.Width, image.Height), new(96, 96), image.Width * 4);
            }
            finally { pin.Free(); }
        }
        double scale = Math.Min(Bounds.Width / image.Width, Bounds.Height / image.Height);
        var size = new Size(image.Width * scale, image.Height * scale);
        var box = new Rect(Bounds.Size).CenterRect(new Rect(size));
        context.DrawImage(_image, box);
        Point PointAt(Vector2 uv) => new(box.X + uv.X * size.Width, box.Y + uv.Y * size.Height);
        IBrush[] colours = [Brushes.OrangeRed, Brushes.LawnGreen, Brushes.DeepSkyBlue];
        for (int i = 0; i < 3; i++)
        {
            var a = PointAt(selection.Corners[i]);
            var b = PointAt(selection.Corners[(i + 1) % 3]);
            context.DrawLine(new Pen(Brushes.Black, 4), a, b);
            context.DrawLine(new Pen(colours[i], 2), a, b);
            context.DrawEllipse(colours[i], new Pen(Brushes.Black), a, 5, 5);
        }
    }
}
