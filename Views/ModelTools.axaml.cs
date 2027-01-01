using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using JediEdit.ViewModels;
using SkiaSharp;

namespace JediEdit.Views;

public partial class ModelTools : UserControl
{
    public ModelTools() => InitializeComponent();

    public static readonly StyledProperty<PreviewViewport?> ViewportProperty =
        AvaloniaProperty.Register<ModelTools, PreviewViewport?>(nameof(Viewport));
    public PreviewViewport? Viewport { get => GetValue(ViewportProperty); set => SetValue(ViewportProperty, value); }

    private async Task RunAsync(Func<Window, PreviewViewport, Task> action)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner || Viewport == null) return;
        try { await action(owner, Viewport); }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            await new ConfirmDialog { Title = "Player tools", Message = ex.Message, IsNotice = true }.ShowDialog(owner);
        }
    }

    internal static Task PublishAsync(string path, string extension, byte[] bytes, Func<Task<bool>> confirm) =>
        PublishAsync(path, extension, confirm, replace =>
            SaveService.WriteAtomically(path, replace, temp => File.WriteAllBytes(temp, bytes)));

    internal static async Task PublishAsync(string path, string extension, Func<Task<bool>> confirm, Action<bool> write)
    {
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) throw new IOException($"Choose a {extension} file.");
        bool replace = File.Exists(path);
        if (replace && !await confirm()) return;
        await Task.Run(() => write(replace));
    }

    private static Task<bool> ConfirmReplaceAsync(Window owner, string path) => new ConfirmDialog
        { Title = "Replace file", Message = $"Replace {path}?", Action = "Replace", IsDestructive = true }.ShowDialog<bool>(owner);

    private static async Task SaveAsync(Window owner, string name, byte[] bytes)
    {
        string extension = Path.GetExtension(name);
        var file = await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = name, DefaultExtension = extension[1..], ShowOverwritePrompt = false,
            FileTypeChoices = [new(extension) { Patterns = ["*" + extension] }]
        });
        if (file == null) return;
        string path = file.TryGetLocalPath() ?? throw new IOException("Choose a local file.");
        await PublishAsync(path, extension, bytes, () => ConfirmReplaceAsync(owner, path));
    }

    private async void SaveUvPng(object? sender, RoutedEventArgs e) => await SaveUv(false);
    private async void SaveUvSvg(object? sender, RoutedEventArgs e) => await SaveUv(true);
    private Task SaveUv(bool svg) => RunAsync(async (owner, view) =>
    {
        if (view.SelectedNode is not { Kind: ModelPart.Surface } node || view.Model is not { } scene)
            throw new InvalidDataException("Select a surface in the model tree.");
        var layout = UvLayout.Select(scene, node.Index, view.Playback.Position);
        var bytes = await Task.Run(() => layout.Export(scene.Vertices, svg));
        if (view.Model == scene) await SaveAsync(owner, $"uv_{node.Index}." + (svg ? "svg" : "png"), bytes);
    });

    private async void ExtractClip(object? sender, RoutedEventArgs e) => await RunAsync(async (owner, _) =>
    {
        if (DataContext is not ModelPreviewViewModel model || model.CurrentComparison() is not { } selected)
            throw new InvalidDataException("Select a secondary animation.");
        var file = await owner.StorageProvider.SaveFilePickerAsync(new()
        {
            SuggestedFileName = "clip.gla", DefaultExtension = "gla", ShowOverwritePrompt = false,
            FileTypeChoices = [new("GLA") { Patterns = ["*.gla"] }]
        });
        if (file == null || model.CurrentComparison() != selected) return;
        string path = file.TryGetLocalPath() ?? throw new IOException("Choose a local file.");
        await PublishAsync(path, ".gla", () => ConfirmReplaceAsync(owner, path),
            replace => GlaReader.Extract(selected.Rig, selected.Clip, path, replace));
    });

    private async void ExportGlb(object? sender, RoutedEventArgs e) => await RunAsync(async (owner, view) =>
    {
        var scene = view.Model ?? throw new InvalidDataException("Select a GLM.");
        var result = await Task.Run(() => GlbExport.Create(scene));
        if (!ReferenceEquals(scene, view.Model)) return;
        if (result.Notes.Length > 0 && !await ReviewNotesAsync(owner, result.Notes)) return;
        await SaveAsync(owner, "model.glb", result.Bytes);
    });

    private static Task<bool> ReviewNotesAsync(Window owner, string[] notes)
    {
        var dialog = new Window { Title = "GLB export notes", Width = 520, Height = 360, MinHeight = 200, MinWidth = 300 };
        var proceed = new Button { Content = "Continue", IsDefault = true };
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        proceed.Click += (_, _) => dialog.Close(true);
        cancel.Click += (_, _) => dialog.Close(false);
        var actions = new WrapPanel { ItemSpacing = 8, Margin = new Thickness(0, 10, 0, 0), Children = { proceed, cancel } };
        DockPanel.SetDock(actions, Dock.Bottom);
        dialog.Content = new DockPanel { Margin = new Thickness(12), Children =
        {
            actions, new ScrollViewer { Content = new SelectableTextBlock
                { Text = string.Join(Environment.NewLine, notes), TextWrapping = Avalonia.Media.TextWrapping.Wrap } }
        }};
        return dialog.ShowDialog<bool>(owner);
    }

    private async void InspectGlb(object? sender, RoutedEventArgs e) => await RunAsync(async (owner, _) =>
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new() { Title = "Inspect embedded GLB",
            FileTypeFilter = [new("Binary glTF") { Patterns = ["*.glb"] }] });
        if (files.Count == 0) return;
        using var stream = await files[0].OpenReadAsync();
        var glb = await Task.Run(() => GlbInspection.Read(FileService.ReadBounded(stream, "GLB", GlbInspection.MaxBytes)));
        var view = new PreviewViewport { Model = PlayerImages.Inspect(glb), Focusable = true, MinHeight = 120 };
        AutomationProperties.SetName(view, "Embedded mesh preview");
        var vertex = new NumericUpDown { Minimum = 0, Maximum = glb.Vertices.Length - 1, Value = 0, Increment = 1, FormatString = "0" };
        AutomationProperties.SetName(vertex, "Source vertex");
        var details = new SelectableTextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        void Show()
        {
            int index = (int)(vertex.Value ?? 0);
            var v = glb.Vertices[index];
            var material = glb.Parts.Last(p => p.FirstVertex <= index).Material;
            details.Text = $"{material.Name} · RGBA {material.Factor} · " +
                (material.Image is { } image ? $"{image.Width} × {image.Height}" : "no image") + "\n" +
                $"Source {v.Position} m · UV {v.UV} · posed {v.Pose(glb.Joints)} m\n" +
                string.Join(" · ", Enumerable.Range(0, 4).Where(i => v.Weights[i] > 0)
                    .Select(i => $"#{v.Joints[i]} {glb.Joints[v.Joints[i]].Name} {v.Weights[i]:P2}"));
        }
        vertex.ValueChanged += (_, _) => Show();
        Show();
        var info = new StackPanel { Spacing = 5, Children =
        {
            new TextBlock { TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                Text = $"{glb.Vertices.Length} vertices · {glb.Indices.Length / 3} triangles · {glb.Joints.Length} joints · {glb.Seams} seam positions\n" +
                    $"{glb.Parts.Length} primitives · " +
                    $"Omitted channels · {string.Join(", ", glb.Omitted.DefaultIfEmpty("none"))}" },
            vertex, details
        }};
        DockPanel.SetDock(info, Dock.Bottom);
        var dialog = new Window { Title = "GLB inspection", Width = 680, Height = 620, MinWidth = 380, MinHeight = 440,
            Content = new DockPanel { Margin = new Thickness(12), Children = { info, view } } };
        await dialog.ShowDialog(owner);
    });

    private async void Portrait(object? sender, RoutedEventArgs e) => await RunAsync(async (owner, view) =>
    {
        if (view.Model is not { } scene || DataContext is not ModelPreviewViewModel vm ||
            vm.Bypass || vm.HeatBone >= 0 || vm.Checker != null || vm.WhiteTextures || vm.GlowMode == (int)GlowDisplay.Mask)
            throw new InvalidDataException("Restore the textured model before cropping a portrait.");
        string name = PlayerImages.PortraitName(scene);
        var png = await view.CaptureAsync(false);
        if (!ReferenceEquals(view.Model, scene)) return;
        using var image = SKBitmap.Decode(png) ?? throw new InvalidDataException("Cannot decode the current frame.");
        var dialog = new Window { Title = name, Width = 380, Height = 540, MinWidth = 320, MinHeight = 480 };
        var preview = new Image { Width = 256, Height = 256 };
        var panel = new StackPanel { Spacing = 4, Margin = new Thickness(12), Children = { preview } };
        Slider Add(string label, double value)
        {
            var slider = new Slider { Maximum = 100, Value = value };
            AutomationProperties.SetName(slider, label);
            panel.Children.Add(new TextBlock { Text = label });
            panel.Children.Add(slider);
            return slider;
        }
        var x = Add("Horizontal crop", 50);
        var y = Add("Vertical crop", 12);
        var size = Add("Square size", 40);
        size.Minimum = 5;
        void Refresh()
        {
            png = PlayerImages.Crop(image, x.Value / 100, y.Value / 100, size.Value / 100);
            var old = preview.Source as Bitmap;
            preview.Source = new Bitmap(new MemoryStream(png));
            old?.Dispose();
        }
        Refresh();
        foreach (var slider in new[] { x, y, size }) slider.ValueChanged += (_, _) => Refresh();
        var export = new Button { Content = "Save 256 × 256 PNG…", IsDefault = true };
        export.Click += (_, _) => dialog.Close(true);
        var cancel = new Button { Content = "Cancel", IsCancel = true };
        cancel.Click += (_, _) => dialog.Close(false);
        panel.Children.Add(new WrapPanel { ItemSpacing = 8, Children = { export, cancel } });
        dialog.Content = new ScrollViewer { Content = panel };
        try { if (await dialog.ShowDialog<bool>(owner)) await SaveAsync(owner, name, png); }
        finally { (preview.Source as Bitmap)?.Dispose(); }
    });
}
