using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using JediEdit.Models.Game;
using JediEdit.Models.Preview;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed record DamageLegendItem(string Label, IBrush Color, string Surfaces);

public sealed partial class ModelPreviewViewModel : ReactiveObject
{
    private readonly Func<GameProfile, string, CancellationToken, Task<ModelPreviewScene>>? _load;
    private CancellationTokenSource? _pending;
    private GameProfile? _profile;
    private GameEntry? _entry;
    private bool _active;
    private string _path = "";
    private string _status = "";
    private string[] _paths = [];
    private ModelPreviewScene? _preview;

    public ModelPreviewViewModel(Func<GameProfile, string, CancellationToken, Task<ModelPreviewScene>>? load = null)
    {
        _load = load;
    }

    // The loaded model before its materials, so another renderer can prepare them without reloading it.
    private ModelPreviewScene? _scene;
    private GameRenderer _target;
    public GameRenderer Target
    {
        get => _target;
        set
        {
            if (value == _target) return;
            this.RaiseAndSetIfChanged(ref _target, value);
            if (_scene != null && Preview != null) Loading = LoadMaterialsAsync(_scene);
            else if (_pending != null) Loading = LoadAsync(preservePose: true);
        }
    }

    private int _poseIndex;
    private decimal _frame;
    private bool _showTags = true, _showMuzzles = true, _showDamage = true;
    public bool ShowTags { get => _showTags; set => this.RaiseAndSetIfChanged(ref _showTags, value); }
    public bool ShowMuzzles { get => _showMuzzles; set => this.RaiseAndSetIfChanged(ref _showMuzzles, value); }
    public bool ShowDamage { get => _showDamage; set => this.RaiseAndSetIfChanged(ref _showDamage, value); }
    public string[] PoseChoices { get; } = ["Flight", "Rest", "Bind pose", "GLA frame"];
    public bool CustomFrame => PoseIndex == 3;
    public decimal LastFrame => Math.Max(0, (Preview?.FrameCount ?? 0) - 1);
    public int PoseIndex
    {
        get => _poseIndex;
        set
        {
            if (value < 0 || value == _poseIndex) return;
            this.RaiseAndSetIfChanged(ref _poseIndex, value);
            this.RaisePropertyChanged(nameof(CustomFrame));
            if (Preview?.IsVehicle == true) Loading = LoadAsync(true);
        }
    }

    public decimal Frame
    {
        get => _frame;
        set
        {
            value = Math.Clamp(decimal.Truncate(value), 0, LastFrame);
            if (value == _frame) return;
            this.RaiseAndSetIfChanged(ref _frame, value);
            if (CustomFrame && Preview?.IsVehicle == true) Loading = LoadAsync(true);
        }
    }

    private static ModelPreviewScene Load(GameProfile profile, string path, string skinPath, bool vehicle,
        int selection, ImmutableArray<SaberBlade> blades, CancellationToken token)
    {
        var resolver = new AssetResolver(profile);
        var bytes = resolver.ReadBytes(path, cancellation: token);
        var skin = SkinResolver.Load(resolver, path, skinPath, token);
        if (!path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
            return ModelPreviewScene.Create(Md3Reader.Read(bytes, token), token, skin, blades);
        var mesh = GlmReader.Read(bytes, token);
        if (!vehicle && !VehiclePose.HasExhaust(mesh))
        {
            GlaAnimation gla;
            try
            {
                gla = resolver.ResolveGla(mesh, token);
                gla.ValidatePlayback(token);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                or UnauthorizedAccessException or NotSupportedException or OverflowException)
            {
                return ModelPreviewScene.Create(mesh, token, skin, warning: $"Using bind pose. {ex.Message}", blades: blades);
            }
            return ModelPreviewScene.Create(mesh, token, skin, gla, blades: blades) with
            {
                Clips = AnimationClip.Load(resolver, mesh.GlaPath, gla.FrameCount, token)
            };
        }
        var pose = VehiclePose.Load(resolver, mesh, selection, token);
        return ModelPreviewScene.CreateVehicle(mesh, pose, token, skin: skin);
    }

    public Task<VehicleModelEdit> OpenEditorAsync()
    {
        if (_profile == null || Preview?.IsVehicle != true || !Loading.IsCompleted)
            throw new InvalidOperationException("Wait for the vehicle preview to finish loading.");
        var profile = _profile;
        string path = Path;
        int selection = CustomFrame ? 3 + (int)Frame : PoseIndex;
        return Task.Run(() => new VehicleModelEdit(profile, path, selection));
    }

    public bool Active
    {
        get => _active;
        set
        {
            if (_active == value) return;
            this.RaiseAndSetIfChanged(ref _active, value);
            Refresh();
        }
    }

    public string Path
    {
        get => _path;
        set
        {
            value ??= "";
            if (_path == value) return;
            this.RaiseAndSetIfChanged(ref _path, value);
            this.RaiseAndSetIfChanged(ref _equipmentPath, "", nameof(EquipmentPath));
            ResetSkin();
            Loading = LoadAsync();
        }
    }

    private string _equipmentPath = "";
    private bool _leftHand;
    public string EquipmentPath
    {
        get => _equipmentPath;
        set
        {
            value ??= "";
            if (value == _equipmentPath) return;
            bool reload = AssetIndex.IsPreviewModel(_equipmentPath) || AssetIndex.IsPreviewModel(value);
            this.RaiseAndSetIfChanged(ref _equipmentPath, value);
            if (reload) Loading = LoadAsync(preservePose: true);
        }
    }

    public bool LeftHand
    {
        get => _leftHand;
        set
        {
            if (_leftHand == value) return;
            this.RaiseAndSetIfChanged(ref _leftHand, value);
            if (AssetIndex.IsPreviewModel(EquipmentPath)) Loading = LoadAsync(preservePose: true);
        }
    }

    public void DetachEquipment() => EquipmentPath = "";

    private string _skin = SkinResolver.Automatic;
    private string[] _skinPaths = [];
    private string[] _skins = [SkinResolver.Automatic, SkinResolver.Embedded];
    public string[] Skins { get => _skins; private set => this.RaiseAndSetIfChanged(ref _skins, value); }
    public string Skin
    {
        get => _skin;
        set
        {
            if (string.IsNullOrEmpty(value) || value == _skin) return;
            this.RaiseAndSetIfChanged(ref _skin, value);
            Loading = LoadAsync(preservePose: true);
        }
    }

    private void ResetSkin()
    {
        var selected = ReferenceSkin();
        if (!AssetIndex.IsPreviewModel(Path))
        {
            this.RaiseAndSetIfChanged(ref _skin, selected, nameof(Skin));
            return;
        }
        string normalized = Path.Replace('\\', '/');
        string directory = normalized[..(normalized.LastIndexOf('/') + 1)];
        Skins = [SkinResolver.Automatic, SkinResolver.Embedded,
            .. (selected == SkinResolver.Automatic ? Array.Empty<string>() : new[] { selected }),
            .. _skinPaths.Where(p => !p.Equals(selected, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => p.StartsWith(directory, StringComparison.OrdinalIgnoreCase))];
        // Avalonia clears SelectedItem if it arrives before the new item list.
        _skin = selected;
        this.RaisePropertyChanged(nameof(Skin));
    }

    public AssetCategorySource? ModelCategories { get; private set; }
    public AssetCategorySource? EffectCategories { get; private set; }
    public string[] Paths { get => _paths; private set => this.RaiseAndSetIfChanged(ref _paths, value); }
    public string Status { get => _status; private set => this.RaiseAndSetIfChanged(ref _status, value); }
    public ModelPreviewScene? Preview
    {
        get => _preview;
        private set
        {
            this.RaiseAndSetIfChanged(ref _preview, value);
            this.RaisePropertyChanged(nameof(Legend));
            this.RaisePropertyChanged(nameof(LastFrame));
        }
    }

    public DamageLegendItem[] Legend => Preview?.Regions.Select(group =>
    {
        var tint = ModelPreviewScene.Tint(group.Region);
        var color = Color.FromRgb((byte)(255 * tint.X), (byte)(255 * tint.Y), (byte)(255 * tint.Z));
        return new DamageLegendItem(group.Region.ToString(), new SolidColorBrush(color),
            group.Names.Length == 0 ? "No visible surfaces" : group.Names);
    }).ToArray() ?? [];
    public Task Loading { get; private set; } = Task.CompletedTask;

    public void SetContext(GameProfile? profile, GameEntry? entry, bool assetsChanged = false, bool? active = null)
    {
        bool isActive = active ?? _active;
        bool activeChanged = isActive != _active;
        if (activeChanged) this.RaiseAndSetIfChanged(ref _active, isActive, nameof(Active));
        bool changed = !ReferenceEquals(profile, _profile);
        bool entryChanged = !ReferenceEquals(entry, _entry);
        bool sameDefinition = entry != null && entry.File == _entry?.File &&
            entry.BlockIndex == _entry.BlockIndex && entry.BlockPath == _entry.BlockPath;
        if (!changed && !assetsChanged && !entryChanged && !activeChanged) return;
        _profile = profile;
        _entry = entry;
        if (changed || assetsChanged)
        {
            ModelCategories = AssetCategorySource.For(profile?.Assets, "modelPath");
            EffectCategories = AssetCategorySource.For(profile?.Assets, "effect");
            this.RaisePropertyChanged(nameof(ModelCategories));
            this.RaisePropertyChanged(nameof(EffectCategories));
            ResetEffects(changed);
            Paths = [];
            _skinPaths = [];
            Skins = [SkinResolver.Automatic, SkinResolver.Embedded];
        }
        if (changed || (entryChanged && !sameDefinition))
        {
            _choices = [];
            _reference = null;
            this.RaisePropertyChanged(nameof(Variants));
            this.RaisePropertyChanged(nameof(HasVariants));
            this.RaisePropertyChanged(nameof(Variant));
            Path = "";
        }
        // During row selection the editors still belong to the previous row.
        if (Active) Refresh(readEditors: !entryChanged && !changed);
        else if (activeChanged) Loading = LoadAsync();
    }

    private void Refresh(bool readEditors = true)
    {
        if (Active && _profile != null)
        {
            if (Paths.Length == 0)
            {
                Paths = _profile.Assets.GetModelPaths();
                _skinPaths = _profile.Assets.GetSkinPaths();
                ResetSkin();
            }
            UpdateReferences(readEditors);
        }
        Loading = LoadAsync();
    }

    private async Task LoadMaterialsAsync(ModelPreviewScene scene)
    {
        _pending?.Cancel();
        using var request = new CancellationTokenSource();
        _pending = request;
        try
        {
            var result = await ModelMaterialResolver.PrepareAsync(scene, _profile!, request.Token, Target);
            request.Token.ThrowIfCancellationRequested();
            result = await PrepareEffectsAsync(result, _profile!, Target, request.Token);
            if (request.IsCancellationRequested) return;
            Status = result.Summary;
            Preview = result;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            if (!request.IsCancellationRequested) Status = $"Cannot load {Target} materials. {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(request, _pending)) _pending = null;
        }
    }

    private async Task LoadAsync(bool preservePose = false)
    {
        _pending?.Cancel();
        _pending = null;
        _scene = null;
        if (!preservePose)
        {
            Preview = null;
            PoseIndex = 0;
            Frame = 0;
        }
        Status = _profile == null ? "Open a profile to preview models." : "Select an MD3 or GLM or enter its game path.";
        if (!Active || _profile == null || !AssetIndex.IsPreviewModel(Path)) return;

        using var request = new CancellationTokenSource();
        _pending = request;
        Status = "Loading model…";
        try
        {
            var profile = _profile;
            var path = Path;
            var skin = Skin;
            var equipment = EquipmentPath;
            var blades = path == _reference?.Path ? _blades : [];
            bool left = LeftHand;
            bool vehicle = _entry?.Extension == ".veh" && string.Equals(path, _reference?.Path, StringComparison.OrdinalIgnoreCase);
            int selection = CustomFrame ? 3 + (int)Frame : PoseIndex;
            ModelPreviewScene? scene = null;
            var target = Target;
            var result = _load != null ? await _load(profile, path, request.Token)
                : await Task.Run(() => Load(profile, path, skin, vehicle, selection, blades, request.Token), request.Token);
            if (_load == null && !result.IsVehicle && AssetIndex.IsPreviewModel(equipment))
            {
                try
                {
                    var combined = await Task.Run(() => result.Attach(new AssetResolver(profile), equipment, left,
                        request.Token), request.Token);
                    result = await ModelMaterialResolver.PrepareAsync(combined, profile, request.Token, target);
                    scene = combined;
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                    or UnauthorizedAccessException or NotSupportedException or OverflowException)
                {
                    string warning = $"Cannot attach {equipment}. {ex.Message}";
                    result = result with { Warnings = (warning + Environment.NewLine + result.Warnings).Trim() };
                    scene = result;
                    result = await ModelMaterialResolver.PrepareAsync(result, profile, request.Token, target);
                }
            }
            else if (_load == null)
            {
                scene = result;
                result = await ModelMaterialResolver.PrepareAsync(result, profile, request.Token, target);
            }
            if (request.IsCancellationRequested) return;
            result = await PrepareEffectsAsync(result, profile, target, request.Token);
            if (request.IsCancellationRequested) return;
            _scene = scene == null ? null : scene with { ModelPath = path };
            Status = result.Summary;
            Preview = result with { ModelPath = path };
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            if (!request.IsCancellationRequested)
            {
                Preview = null;
                Status = $"Cannot preview {Path}. {ex.Message}";
            }
        }
        finally
        {
            if (ReferenceEquals(request, _pending)) _pending = null;
        }
    }
}
