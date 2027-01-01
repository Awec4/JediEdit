using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    internal Func<SoundOptions> SoundOptions { get; init; } = static () => new();
    internal EventSoundsViewModel EventSounds => field ??= new(SoundOptions);

    private bool _animationEffects = true;
    public bool AnimationEffects
    {
        get => _animationEffects;
        set
        {
            if (_animationEffects == value) return;
            this.RaiseAndSetIfChanged(ref _animationEffects, value);
            RefreshEffects();
        }
    }

    private string _mountedPath = "", _socket = "";
    private bool _continuous, _follow;
    public string MountedPath { get => _mountedPath; set => this.RaiseAndSetIfChanged(ref _mountedPath, value ?? ""); }
    public string Socket { get => _socket; private set => this.RaiseAndSetIfChanged(ref _socket, value); }
    public bool Continuous { get => _continuous; set { this.RaiseAndSetIfChanged(ref _continuous, value); if (Socket != "") RefreshEffects(); } }
    public bool FollowEmitter { get => _follow; set { this.RaiseAndSetIfChanged(ref _follow, value); if (Socket != "") RefreshEffects(); } }

    public void MountEffect()
    {
        if (SelectedNode is not { Kind: ModelPart.Tag or ModelPart.Bolt } node || !Complete(MountedPath))
        {
            Status = "Select a bolt or tag in the model tree and choose an effect.";
            return;
        }
        Socket = node.Name;
        if (!TestEffects) TestEffects = true;
        else RefreshEffects();
    }

    public void DetachEffect()
    {
        Socket = "";
        RefreshEffects();
    }

    private string _flashPath = "", _trailPath = "", _clashPath = "";
    private bool _testEffects;
    private int _effectMode;
    private decimal _impactBlade = 1;
    private string[]? _effectPaths;

    public string[] EffectModes { get; } = ["Weapon shot", "Saber clash"];
    public bool IsClash => EffectMode == 1;
    public string[] EffectPaths => !TestEffects || _profile == null ? [] : _effectPaths ??=
        [.. _profile.Files.Where(EffectDependencies.IsSource).Select(AssetReferences.EffectName)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)];

    public bool TestEffects
    {
        get => _testEffects;
        set
        {
            if (value == _testEffects) return;
            this.RaiseAndSetIfChanged(ref _testEffects, value);
            this.RaisePropertyChanged(nameof(EffectPaths));
            RefreshEffects();
        }
    }

    public int EffectMode
    {
        get => _effectMode;
        set
        {
            if (value is < 0 or > 1 || value == _effectMode) return;
            this.RaiseAndSetIfChanged(ref _effectMode, value);
            this.RaisePropertyChanged(nameof(IsClash));
            RefreshEffects();
        }
    }

    public decimal ImpactBlade
    {
        get => _impactBlade;
        set
        {
            value = Math.Clamp(decimal.Truncate(value), 1, 8);
            if (value == _impactBlade) return;
            this.RaiseAndSetIfChanged(ref _impactBlade, value);
            RefreshEffects();
        }
    }

    public string FlashPath { get => _flashPath; set => SetEffect(ref _flashPath, value); }
    public string TrailPath { get => _trailPath; set => SetEffect(ref _trailPath, value); }
    public string ClashPath { get => _clashPath; set => SetEffect(ref _clashPath, value); }

    private void SetEffect(ref string path, string? value, [CallerMemberName] string? property = null)
    {
        value ??= "";
        if (path == value) return;
        bool reload = Complete(path) || Complete(value);
        this.RaiseAndSetIfChanged(ref path, value, property);
        if (reload) RefreshEffects();
    }

    private static bool Complete(string path) => path.EndsWith(".efx", StringComparison.OrdinalIgnoreCase);

    private void ResetEffects(bool profileChanged)
    {
        _effectPaths = null;
        if (profileChanged)
        {
            this.RaiseAndSetIfChanged(ref _testEffects, false, nameof(TestEffects));
            this.RaiseAndSetIfChanged(ref _flashPath, "", nameof(FlashPath));
            this.RaiseAndSetIfChanged(ref _trailPath, "", nameof(TrailPath));
            this.RaiseAndSetIfChanged(ref _clashPath, "", nameof(ClashPath));
        }
        this.RaisePropertyChanged(nameof(EffectPaths));
    }

    private void RefreshEffects()
    {
        if (!Active || _profile == null) return;
        Loading = CurrentScene is { } scene ? LoadMaterialsAsync(scene) : LoadAsync(preservePose: true);
    }

    private async Task<ModelPreviewScene> PrepareEffectsAsync(ModelPreviewScene scene, GameProfile profile,
        GameRenderer target, CancellationToken token)
    {
        if (scene.IsVehicle) return scene;
        var notes = new List<string> { scene.Warnings };
        var events = new List<FrameEffect>();
        var blades = new List<BladeEffect>();
        var cache = new Dictionary<string, EffectScene?>();
        var sounds = Array.Empty<AnimationSound>();
        if (scene.CanPlay && scene.GlmMesh is { } mesh)
        {
            var records = await AnimationEvents.LoadAsync(profile, mesh.GlaPath, scene.Clips, notes, token);
            sounds = records.Sounds;
            foreach (var record in AnimationEffects ? records.Effects : [])
            {
                token.ThrowIfCancellationRequested();
                if (record.Bolt != null && scene.EffectPlacement(0, default, mount: record.Bolt) == null)
                {
                    notes.Add($"animevents.cfg · Missing or invalid bolt {record.Bolt} for {record.Clip.Name}.");
                    continue;
                }
                if (await MotionEffect(record.Effect) is { } effect) events.Add(new(record, effect));
            }
        }
        if (scene.BladeRange.Count > 0 && await MotionEffect("saber/saber_cut.efx") is { } cut)
            blades.Add(new(scene.BladeRange.First, scene.BladeRange.Count, cut));
        foreach (var item in scene.Items)
            if (item.Spec.FloorContacts && item.Child.BladeRange is { Count: > 0 } range &&
                await MotionEffect(item.Spec.ContactEffect) is { } effect)
                blades.Add(new(item.First + range.First, range.Count, effect));

        if (events.Count + blades.Count + sounds.Length > 0)
            scene = scene with { Motion = new([.. events], [.. blades]) { Sounds = sounds } };
        string Warnings() => string.Join(Environment.NewLine, notes.Distinct()).Trim();
        if (!TestEffects) return scene with { Warnings = Warnings() };
        int blade = IsClash ? (int)ImpactBlade : 0;
        string burstPath = IsClash ? ClashPath : FlashPath, trailPath = IsClash ? "" : TrailPath;
        if (Socket.Length == 0 && scene.EffectPlacement(blade, default) == null)
        {
            notes.Add(blade == 0 ? "No usable muzzle tag or bolt. Showing the model alone."
                : $"Blade {blade} is unavailable. Choose a saber with that blade.");
            return scene with { Warnings = Warnings() };
        }

        string socket = Socket, mountedPath = MountedPath;
        bool continuous = Continuous, follow = FollowEmitter;
        bool usable = scene.EffectPlacement(blade, default) != null;
        if (!usable && (Complete(burstPath) || Complete(trailPath))) notes.Add("Missing weapon effect anchor.");
        var burst = usable ? await LoadEffect(burstPath) : null;
        token.ThrowIfCancellationRequested();
        var trail = usable ? await LoadEffect(trailPath) : null;
        EffectScene? mounted = null;
        if (socket.Length != 0)
        {
            if (scene.EffectPlacement(0, default, mount: socket) == null) notes.Add($"Missing bolt or tag {socket}.");
            else mounted = await LoadEffect(mountedPath, continuous);
        }
        return scene with
        {
            Effects = burst == null && trail == null && mounted == null ? null
                : new(blade, burst, trail, mounted, mounted == null ? null : socket, follow, mounted != null && continuous),
            Warnings = Warnings()
        };

        async Task<EffectScene?> MotionEffect(string path)
        {
            string key = EffectLoader.Key(path);
            if (cache.TryGetValue(key, out var cached)) return cached;
            if (cache.Count >= 64)
            {
                notes.Add("Only the first 64 different motion effects can be previewed.");
                return null;
            }
            return cache[key] = await LoadEffect(key + ".efx");
        }

        async Task<EffectScene?> LoadEffect(string path, bool repeat = false)
        {
            if (!Complete(path)) return null;
            string key = EffectLoader.Key(path);
            try
            {
                token.ThrowIfCancellationRequested();
                var file = DuplicateResolver.Winner(profile.Files.Where(f => EffectDependencies.IsSource(f) &&
                    EffectLoader.Key(AssetReferences.EffectName(f)) == key));
                if (file == null)
                {
                    string asset = $"effects/{key}.efx";
                    file = await Task.Run(() =>
                    {
                        if (AssetIndex.GamePath(asset) == null || new AssetResolver(profile).Resolve(asset) is not { } source) return null;
                        var bytes = AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes, token);
                        return new GameFile(bytes, asset, source.ArchivePath, source.LoosePath, 0);
                    }, token);
                }
                if (file == null)
                {
                    notes.Add($"Missing effect: {path}");
                    return null;
                }
                var definition = EffectLoader.Load(profile, file);
                if (definition.Primitives.IsEmpty)
                {
                    notes.Add($"{path} has no primitives.");
                    return null;
                }
                var materials = await EffectMaterials.PrepareAsync(definition, profile, target, token);
                notes.AddRange(materials.Warnings);
                return new(definition, materials, new(default, OrbitCamera.StartDistance / scene.EffectScale), repeat: repeat)
                    { ShowFloor = false };
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException
                or UnauthorizedAccessException or NotSupportedException or OverflowException)
            {
                notes.Add($"Cannot preview {path}. {ex.Message}");
                return null;
            }
        }
    }
}
