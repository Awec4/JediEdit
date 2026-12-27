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
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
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
        Loading = _scene != null ? LoadMaterialsAsync(_scene) : LoadAsync(preservePose: true);
    }

    private async Task<ModelPreviewScene> PrepareEffectsAsync(ModelPreviewScene scene, GameProfile profile,
        GameRenderer target, CancellationToken token)
    {
        if (!TestEffects || scene.IsVehicle) return scene;
        int blade = IsClash ? (int)ImpactBlade : 0;
        string burstPath = IsClash ? ClashPath : FlashPath, trailPath = IsClash ? "" : TrailPath;
        if (scene.EffectPlacement(blade, default) == null)
            return scene with { Warnings = (scene.Warnings + Environment.NewLine + (blade == 0
                ? "No usable muzzle tag or bolt. Showing the model alone."
                : $"Blade {blade} is unavailable. Choose a saber with that blade.")).Trim() };

        var notes = new List<string> { scene.Warnings };
        var burst = await LoadEffect(burstPath);
        token.ThrowIfCancellationRequested();
        var trail = await LoadEffect(trailPath);
        return scene with
        {
            Effects = burst == null && trail == null ? null : new(blade, burst, trail),
            Warnings = string.Join(Environment.NewLine, notes.Distinct()).Trim()
        };

        async Task<EffectScene?> LoadEffect(string path)
        {
            if (!Complete(path)) return null;
            string key = EffectLoader.Key(path);
            var file = DuplicateResolver.ByPriority(profile.Files.Where(f => EffectDependencies.IsSource(f) &&
                EffectLoader.Key(AssetReferences.EffectName(f)) == key)).FirstOrDefault();
            if (file == null)
            {
                notes.Add($"Missing effect: {path}");
                return null;
            }
            try
            {
                var definition = EffectLoader.Load(profile, file);
                if (definition.Primitives.IsEmpty)
                {
                    notes.Add($"{path} has no primitives.");
                    return null;
                }
                var materials = await EffectMaterials.PrepareAsync(definition, profile, target, token);
                notes.AddRange(materials.Warnings);
                return new(definition, materials, new(default, OrbitCamera.StartDistance / scene.EffectScale))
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
