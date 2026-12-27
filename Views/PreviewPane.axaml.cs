using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using JediEdit.ViewModels;
using JediEdit.Services.Preview;

namespace JediEdit.Views;

/// <summary>Shows an effect, a material or a message. The Preview tab and the separate window both use it.</summary>
public partial class PreviewPane : UserControl
{
    public static readonly StyledProperty<PreviewContent?> PreviewProperty =
        AvaloniaProperty.Register<PreviewPane, PreviewContent?>(nameof(Preview));
    public static readonly StyledProperty<bool> CompactProperty =
        AvaloniaProperty.Register<PreviewPane, bool>(nameof(Compact));

    /// <summary>Null keeps the last picture, because nothing replaces it.</summary>
    public PreviewContent? Preview { get => GetValue(PreviewProperty); set => SetValue(PreviewProperty, value); }

    /// <summary>Starts with the list of primitives closed.</summary>
    public bool Compact { get => GetValue(CompactProperty); set => SetValue(CompactProperty, value); }

    public Task Loading { get; private set; } = Task.CompletedTask;

    internal void RefreshEffect(EffectPreview effect) => Loading = Effects.SetEffectAsync(effect);

    public PreviewPane() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == CompactProperty) Effects.ShowPrimitives = !Compact;
        if (change.Property != PreviewProperty || Preview is not { } preview) return;
        Effects.IsVisible = preview.Effect != null;
        Materials.IsVisible = preview.Material != null;
        Message.IsVisible = preview.Effect == null && preview.Material == null;
        Message.Text = preview.Message;
        if (preview.Effect is { } effect) Loading = Effects.SetEffectAsync(effect);
        else if (preview.Material is { } material) Loading = Materials.SetPreviewAsync(material);
    }

    public void FocusView()
    {
        if (Effects.IsVisible) Effects.FocusView();
        else if (Materials.IsVisible) Materials.FocusView();
    }

    public void CancelLoading()
    {
        Effects.CancelLoading();
        Materials.CancelLoading();
    }
}
