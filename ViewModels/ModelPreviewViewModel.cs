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
    private sealed record PendingLoad(CancellationTokenSource Request, bool Watched = false, bool Confirmed = false);
    private PendingLoad? _pending;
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
        PrimaryTrack.QueueChanged += () => this.RaisePropertyChanged(nameof(PrimaryTrack));
        SecondaryTrack.QueueChanged += () => this.RaisePropertyChanged(nameof(SecondaryTrack));
    }

    // The loaded model before its materials, so another renderer can prepare them without reloading it.
    private ModelPreviewScene? _scene;
    // A watched scene can outlive the watch setting. Keep its asset index until the scene is replaced.
    private GameProfile? _displayProfile;
    private ModelPreviewScene? CurrentScene => _scene?.ModelPath == Path && (_scene.GlmMesh?.Level ?? 0) == _level
        ? _scene : null;
    private GameRenderer _target;
    public GameRenderer Target
    {
        get => _target;
        set
        {
            if (value == _target) return;
            this.RaiseAndSetIfChanged(ref _target, value);
            var scene = CurrentScene;
            if (_pending != null || scene != null && Preview != null) Loading = LoadMaterialsAsync();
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
        int selection, int level, ImmutableArray<SaberBlade> blades, ImmutableDictionary<int, bool> visibility,
        string animation, CancellationToken token)
    {
        var resolver = new AssetResolver(profile);
        var bytes = resolver.ReadBytes(path, cancellation: token);
        var skin = SkinResolver.Load(resolver, path, skinPath, token);
        skin.Visibility = visibility;
        if (!path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase))
            return ModelPreviewScene.Create(Md3Reader.Read(bytes, token), token, skin, blades);
        var mesh = ModelValidation.ReadMesh(path, bytes, level, token, strict: false);
        if (animation.Length > 0)
        {
            var replacement = ModelValidation.Override(mesh, resolver, animation, token);
            return ModelPreviewScene.Create(mesh with { AnimationName = animation }, token, skin, replacement, blades: blades)
                with { Clips = AnimationClip.Load(resolver, animation, replacement.FrameCount, token) };
        }
        if (!vehicle && !VehiclePose.HasExhaust(mesh))
        {
            GlaAnimation gla;
            try
            {
                gla = ModelValidation.ReadAnimation(mesh, resolver, token);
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
        return ModelPreviewScene.CreateVehicle(mesh, pose, token, skin: skin) with { Skeleton = pose.Animation };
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
            ConfigureWatch();
            Refresh(resuming: value);
        }
    }

    public string Path
    {
        get => _path;
        set
        {
            value ??= "";
            if (_path == value) return;
            ResetModelTools();
            this.RaiseAndSetIfChanged(ref _path, value);
            UpdateTeam(_reference?.Path == value ? _reference : null);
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
            _quick = null;
            bool reload = AssetIndex.IsPreviewModel(_equipmentPath) || AssetIndex.IsPreviewModel(value);
            if (HasQuickItem && !AssetIndex.IsPreviewModel(value))
            {
                RemoveBranch(-1);
                ItemIndex = 0;
            }
            this.RaiseAndSetIfChanged(ref _equipmentPath, value);
            this.RaisePropertyChanged(nameof(ItemNames));
            this.RaisePropertyChanged(nameof(ActiveItem));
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
    private void SetSkinPaths(string[] paths)
    {
        _skinPaths = paths;
        this.RaisePropertyChanged(nameof(ItemSkins));
    }
    private string[] _skins = [SkinResolver.Automatic, SkinResolver.Embedded];
    public string[] Skins { get => _skins; private set => this.RaiseAndSetIfChanged(ref _skins, value); }
    public string Skin
    {
        get => _skin;
        set
        {
            if (string.IsNullOrEmpty(value) || value == _skin) return;
            _parts = "";
            this.RaiseAndSetIfChanged(ref _skin, value);
            Loading = LoadAsync(preservePose: true);
        }
    }

    private void ResetSkin(bool keepSelection = false)
    {
        var selected = keepSelection ? Skin : ReferenceSkin();
        if (!AssetIndex.IsPreviewModel(Path))
        {
            this.RaiseAndSetIfChanged(ref _skin, selected, nameof(Skin));
            return;
        }
        string normalized = Path.Replace('\\', '/');
        string directory = normalized[..(normalized.LastIndexOf('/') + 1)];
        Skins = [SkinResolver.Automatic, SkinResolver.Embedded,
            .. (selected is SkinResolver.Automatic or SkinResolver.Embedded ? Array.Empty<string>() : new[] { selected }),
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
            var previous = _preview;
            if (value == null) _displayProfile = null;
            // First, because the viewport can cue the new sounds as soon as it gets the scene.
            EventSounds.SetSounds(_profile, value?.Motion?.Sounds.SelectMany(s => s.Names) ?? []);
            this.RaiseAndSetIfChanged(ref _preview, value);
            UpdateInspection(previous);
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
        if (changed || assetsChanged) _snapshot = null;
        if (changed && _watch) this.RaiseAndSetIfChanged(ref _watch, false, nameof(WatchAssets));
        if (changed || assetsChanged || activeChanged) ConfigureWatch();
        _entry = entry;
        this.RaisePropertyChanged(nameof(CanApplyShader));
        if (changed || assetsChanged)
        {
            if (changed)
            {
                EventSounds.SetSounds(null, []);
                _history.Clear();
                _recent = null;
                _animation = _validAnimation = GlaPath = "";
                this.RaisePropertyChanged(nameof(Recent));
            }
            ModelCategories = AssetCategorySource.For(profile?.Assets, "modelPath");
            EffectCategories = AssetCategorySource.For(profile?.Assets, "effect");
            this.RaisePropertyChanged(nameof(ModelCategories));
            this.RaisePropertyChanged(nameof(EffectCategories));
            RefreshSabers();
            ResetEffects(changed);
            Paths = [];
            SetSkinPaths([]);
            Skins = [SkinResolver.Automatic, SkinResolver.Embedded];
        }
        if (changed || (entryChanged && !sameDefinition))
        {
            _choices = [];
            _reference = null;
            UpdateTeam(null);
            this.RaisePropertyChanged(nameof(Variants));
            this.RaisePropertyChanged(nameof(HasVariants));
            this.RaisePropertyChanged(nameof(Variant));
            Path = "";
        }
        // During row selection the editors still belong to the previous row.
        if (Active) Refresh(readEditors: !entryChanged && !changed, resuming: activeChanged);
        else if (activeChanged || changed || assetsChanged) Loading = LoadAsync();
    }

    private void Refresh(bool readEditors = true, bool resuming = false)
    {
        if (Active && _profile != null)
        {
            if (Paths.Length == 0)
            {
                Paths = _profile.Assets.GetModelPaths();
                SetSkinPaths(_profile.Assets.GetSkinPaths());
                ResetSkin();
            }
            UpdateReferences(readEditors);
        }
        if (resuming && _watch) WatchChanged();
        else Loading = LoadAsync();
    }

    private async Task LoadMaterialsAsync()
    {
        // The displayed mesh is still the old one while a watched replacement is loading.
        if (_watch && _pending is { Watched: true } reload)
        {
            await LoadAsync(preservePose: true, watched: true, confirmed: reload.Confirmed);
            return;
        }
        // Read after the check, because a reload that just ended has replaced the scene.
        if (CurrentScene is not { } scene)
        {
            await LoadAsync(preservePose: true);
            return;
        }
        if (_displayProfile is not { } profile) return;
        _pending?.Request.Cancel();
        using var request = new CancellationTokenSource();
        _pending = new(request);
        try
        {
            var result = await PrepareModelAsync(scene, profile, request.Token, Target);
            request.Token.ThrowIfCancellationRequested();
            result = await PrepareEffectsAsync(result, profile, Target, request.Token);
            if (request.IsCancellationRequested) return;
            Status = result.Summary;
            Preview = result;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (IsPreviewError(ex))
        {
            if (!request.IsCancellationRequested) Status = $"Cannot load {Target} materials. {ex.Message}";
        }
        finally
        {
            if (_pending?.Request == request) _pending = null;
        }
    }

    private static bool IsPreviewError(Exception ex) => ex is IOException or InvalidDataException or ArgumentException
        or UnauthorizedAccessException or NotSupportedException or OverflowException or InvalidOperationException;

    private async Task LoadAsync(bool preservePose = false, bool watched = false, bool confirmed = false)
    {
        _bladeDelay?.Cancel();
        _bladeDelay = null;
        _pending?.Request.Cancel();
        _pending = null;
        _validation?.Cancel();
        this.RaisePropertyChanged(nameof(CanValidate));
        this.RaisePropertyChanged(nameof(CanApplyShader));
        // Keep the last complete pose for comparison when the watcher resumes.
        if (!Active && _watch && Preview != null && Preview.ModelPath == Path) return;
        var lastScene = _scene;
        if (!watched) _scene = null;
        if (!preservePose)
        {
            Preview = null;
            Search = "";
            PoseIndex = 0;
            Frame = 0;
        }
        Status = _profile == null ? "Open a profile to preview models." : "Select an MD3 or GLM or enter its game path.";
        if (!Active || _profile == null || !watched && !AssetIndex.IsPreviewModel(Path)) return;

        using var request = new CancellationTokenSource();
        _pending = new(request, watched, confirmed);
        Status = "Loading model…";
        try
        {
            var profile = watched ? await PlayerWatch.SnapshotAsync(_profile, request.Token) : _snapshot ?? _profile;
            request.Token.ThrowIfCancellationRequested();
            var path = Path;
            if (watched && !AssetIndex.IsPreviewModel(path))
            {
                if (_watch) ApplySnapshot(profile);
                Status = "Select an MD3 or GLM or enter its game path.";
                return;
            }
            int level = _level;
            var skin = EffectiveSkin;
            var visibility = _visibility;
            var animation = _animation;
            var equipment = EquipmentPath;
            var quick = QuickItem;
            var items = Attachments;
            if (_reference?.Team != null && _reference.Path == path) items = items.AddRange(_teamItems);
            var blades = path == _reference?.Path ? _blades : [];
            bool vehicle = _entry?.Extension == ".veh" && string.Equals(path, _reference?.Path, StringComparison.OrdinalIgnoreCase);
            int selection = CustomFrame ? 3 + (int)Frame : PoseIndex;
            ModelPreviewScene? scene = null;
            var target = Target;
            var result = _load != null ? await _load(profile, path, request.Token)
                : await Task.Run(() => Load(profile, path, skin, vehicle, selection, level, blades, visibility, animation, request.Token), request.Token);
            if (_load == null)
            {
                if (!result.IsVehicle && (items.Length != 0 || AssetIndex.IsPreviewModel(equipment)))
                {
                    if (AssetIndex.IsPreviewModel(equipment))
                        items = items.Insert(0, quick);
                    result = await Task.Run(() =>
                    {
                        var assets = new AssetResolver(profile);
                        var combined = result;
                        foreach (var item in items)
                        {
                            try { combined = combined.Attach(assets, item, request.Token); }
                            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                                or UnauthorizedAccessException or NotSupportedException or OverflowException)
                            {
                                string warning = $"Cannot attach {item.Path}. {ex.Message}";
                                combined = combined with { Warnings = (warning + Environment.NewLine + combined.Warnings).Trim() };
                            }
                        }
                        return combined;
                    }, request.Token);
                }
                scene = result;
                result = await PrepareModelAsync(result, profile, request.Token, target);
            }
            if (request.IsCancellationRequested) return;
            result = await PrepareEffectsAsync(result, profile, target, request.Token);
            if (request.IsCancellationRequested) return;
            if (watched)
            {
                if (!_watch) { Status = Preview?.Summary ?? ""; return; }
                if (!confirmed && WatchEditsPending)
                {
                    WatchConflict = true;
                    Status = "Player files changed while editing.";
                    return;
                }
                if (!confirmed && Preview?.ModelPath == path && IncompleteReload(Preview, result))
                {
                    Status = $"Reload incomplete. Kept the last pose. {result.Warnings}";
                    WatchConflict = true;
                    return;
                }
                ApplySnapshot(profile);
                if (_reference?.Path == path) UpdateTeam(_reference);
            }
            _scene = scene == null ? null : scene with { ModelPath = path };
            _validAnimation = animation;
            Status = result.Summary;
            _displayProfile = profile;
            Preview = result with { ModelPath = path };
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (IsPreviewError(ex))
        {
            if (!request.IsCancellationRequested)
            {
                if (preservePose && Preview?.ModelPath == Path)
                {
                    _scene = lastScene;
                    _animation = _validAnimation;
                    this.RaiseAndSetIfChanged(ref _level, Preview.GlmMesh?.Level ?? 0, nameof(Level));
                }
                else Preview = null;
                Status = $"Cannot preview {Path}. {ex.Message}";
            }
        }
        finally
        {
            if (_pending?.Request == request) _pending = null;
        }
    }
}
