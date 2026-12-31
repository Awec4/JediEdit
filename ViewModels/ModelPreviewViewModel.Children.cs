using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private Attachment? _quick;
    private Attachment QuickItem => (_quick ?? new Attachment(-1, 0, "", EquipmentPath))
        with { Target = LeftHand ? "Left hand" : "Right hand" };
    private GameEntry[] _sabers = [];
    private string _saber = "";
    public string[] SaberNames => _sabers.Select(SaberLabel).ToArray();
    private static string SaberLabel(GameEntry e) => $"{e.DisplayName} · {e.File.EntryPath} #{e.BlockIndex + 1}";
    public string Saber { get => _saber; set => this.RaiseAndSetIfChanged(ref _saber, value ?? ""); }
    private void RefreshSabers()
    {
        _sabers = _profile?.Files.Where(f => f.Extension == ".sab")
            .SelectMany(f => GameEntry.ForBlocks(f, false)).ToArray() ?? [];
        DuplicateResolver.ResolvePaths(_sabers);
        _sabers = _sabers.Where(e => !e.IsShadowed).OrderBy(e => e.DisplayName).ToArray();
        this.RaisePropertyChanged(nameof(SaberNames));
        Saber = "";
    }

    public void EquipSaber()
    {
        if (_sabers.FirstOrDefault(e => SaberLabel(e) == Saber) is not { } entry) return;
        var hilt = ReadReferences(entry, false, out var blades).FirstOrDefault();
        if (hilt == null) return;
        ItemPath = hilt.Path;
        MountItem(blades, ResolveSkin(hilt));
    }

    public bool HasItem => SelectedAttachment != null;
    public bool HasBlades => SelectedAttachment?.Blades.IsEmpty == false;
    public string[] ItemClips => Preview?.Items.FirstOrDefault(i => i.Id == SelectedAttachment?.Id)?
        .Child.Clips.Select(c => c.Name).ToArray() ?? [];
    public string[] ItemSkins => [SkinResolver.Automatic, SkinResolver.Embedded, .. _skinPaths];
    public string ItemSkin { get => SelectedAttachment?.Skin ?? ""; set { if (!string.IsNullOrWhiteSpace(value)) ChangeItem(i => i with { Skin = value }); } }
    public string ItemClip { get => SelectedAttachment?.Clip ?? ""; set => ChangeItem(i => i with { Clip = value ?? "", Frame = 0 }); }
    public int ItemFrame { get => SelectedAttachment?.Frame ?? 0; set => ChangeItem(i => i with { Frame = value, Playing = false }); }
    public bool PlayItem { get => SelectedAttachment?.Playing ?? false; set => ChangeItem(i => i with { Playing = value }); }
    public bool Ignited { get => SelectedAttachment?.Ignited ?? false; set => ChangeItem(i => i with { Ignited = value }); }
    public bool FloorContacts { get => SelectedAttachment?.FloorContacts ?? false; set => ChangeItem(i => i with { FloorContacts = value }); }
    public string ContactEffect
    {
        get => SelectedAttachment?.ContactEffect ?? "";
        set { if (!string.IsNullOrWhiteSpace(value)) ChangeItem(i => i with { ContactEffect = value.Trim() }); }
    }
    public double BladeLength { get => (SelectedAttachment?.Length ?? 1) * 100; set => ChangeItem(i => i with { Length = (float)Math.Clamp(value / 100, 0, 3) }, debounce: true); }
    public string[] BladePresets { get; } = ["Definition", "Red", "Green", "Blue", "Purple", "White", "Custom"];
    private static readonly Vector3?[] BladeColours = [null, Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, new(.65f, 0, 1), Vector3.One];
    public int BladePreset
    {
        get
        {
            int index = Array.IndexOf(BladeColours, SelectedAttachment?.Colour);
            return index < 0 ? BladeColours.Length : index;
        }
        set { if ((uint)value < BladeColours.Length) ChangeItem(i => i with { Colour = BladeColours[value] }); }
    }

    private Vector3 BladeRgb => SelectedAttachment?.Colour ?? SelectedAttachment?.Blades.FirstOrDefault().Color ?? default;
    private void Channel(int index, double value)
    {
        var rgb = BladeRgb;
        rgb[index] = (float)Math.Clamp(value / 255, 0, 1);
        ChangeItem(i => i with { Colour = rgb }, debounce: true);
    }
    public double BladeRed { get => BladeRgb.X * 255; set => Channel(0, value); }
    public double BladeGreen { get => BladeRgb.Y * 255; set => Channel(1, value); }
    public double BladeBlue { get => BladeRgb.Z * 255; set => Channel(2, value); }
    public void ResetBlades() => ChangeItem(i => i with
        { Colour = null, Length = 1, Ignited = true, FloorContacts = true, ContactEffect = "saber/saber_cut.efx" });

    private CancellationTokenSource? _bladeDelay;
    private async Task ReloadBladesAsync()
    {
        _bladeDelay?.Cancel();
        using var delay = new CancellationTokenSource();
        _bladeDelay = delay;
        try
        {
            await Task.Delay(120, delay.Token);
            if (!ReferenceEquals(_bladeDelay, delay)) return;
            _bladeDelay = null;
            await LoadAsync(true);
        }
        catch (OperationCanceledException) when (delay.IsCancellationRequested) { }
    }

    private void ChangeItem(Func<Attachment, Attachment> change, bool debounce = false)
    {
        if (SelectedAttachment is not { } old || _refreshingItem) return;
        var next = change(old);
        if (next == old) return;
        if (QuickSelected) _quick = next;
        else Attachments = Attachments.SetItem(ItemIndex - 1, next);
        RefreshItemSettings();
        Loading = debounce ? ReloadBladesAsync() : LoadAsync(true);
    }

    private bool _refreshingItem;
    private void RefreshItemSettings()
    {
        _refreshingItem = true;
        try
        {
            foreach (var property in new[] { nameof(HasItem), nameof(HasBlades), nameof(ItemSkin), nameof(ItemClip),
                nameof(ItemFrame), nameof(PlayItem), nameof(Ignited), nameof(FloorContacts), nameof(ContactEffect), nameof(BladeLength), nameof(BladePreset),
                nameof(BladeRed), nameof(BladeGreen), nameof(BladeBlue), nameof(ItemClips), nameof(ItemSkins) })
                this.RaisePropertyChanged(property);
        }
        finally { _refreshingItem = false; }
    }
}
