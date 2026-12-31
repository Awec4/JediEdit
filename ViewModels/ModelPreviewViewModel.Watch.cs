using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Threading;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private PlayerWatch? _watcher;
    private GameProfile? _snapshot;
    private bool _watch, _watchConflict;
    internal Func<bool>? PendingEditorChanges { get; init; }
    public bool WatchAssets
    {
        get => _watch;
        set
        {
            if (_watch == value) return;
            this.RaiseAndSetIfChanged(ref _watch, value);
            if (!value && _snapshot != null)
            {
                _snapshot = null;
                if (_profile != null)
                {
                    Paths = _profile.Assets.GetModelPaths();
                    SetSkinPaths(_profile.Assets.GetSkinPaths());
                    ResetSkin(keepSelection: true);
                }
            }
            ConfigureWatch();
        }
    }
    public bool WatchConflict { get => _watchConflict; private set => this.RaiseAndSetIfChanged(ref _watchConflict, value); }

    private void ConfigureWatch()
    {
        _watcher?.Dispose();
        _watcher = null;
        WatchConflict = false;
        if (!_watch || !Active || _profile is not { } profile) return;
        try
        {
            var roots = profile.Assets.LooseRoots().Select(r => r.Path)
                .Concat(profile.LooseSources.Keys.Select(p => System.IO.Path.GetDirectoryName(p)!));
            if (profile.Settings.GameDirectory is { Length: > 0 } root) roots = roots.Append(root);
            PlayerWatch? watch = null;
            watch = new(roots, PlayerWatch.Archives(profile), _ => Dispatcher.UIThread.Post(() =>
            {
                if (_watcher == watch && _profile == profile) WatchChanged();
            }));
            _watcher = watch;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            this.RaiseAndSetIfChanged(ref _watch, false, nameof(WatchAssets));
            Status = $"Cannot watch player assets. {ex.Message}";
        }
    }

    private bool WatchEditsPending => PendingEditorChanges?.Invoke() == true || _profile?.Files.Any(f => f.HasPendingEdits) == true;

    internal void WatchChanged()
    {
        if (!_watch || !Active || _profile == null) return;
        if (WatchEditsPending)
        {
            WatchConflict = true;
            Status = "Player files changed while editing.";
            return;
        }
        Loading = LoadAsync(true, watched: true);
    }

    public void KeepPreview() => WatchConflict = false;
    public void ReloadWatched()
    {
        WatchConflict = false;
        if (_watch && Active) Loading = LoadAsync(true, watched: true, confirmed: true);
    }

    private void ApplySnapshot(GameProfile profile)
    {
        WatchConflict = false;
        _snapshot = profile;
        Paths = profile.Assets.GetModelPaths();
        SetSkinPaths(profile.Assets.GetSkinPaths());
        ResetSkin(keepSelection: true);
    }

    private static bool IncompleteReload(ModelPreviewScene before, ModelPreviewScene scene)
    {
        return before.Skeleton != null && scene.Skeleton == null ||
            before.Skin?.Path != null && scene.Skin?.Path == null ||
            before.Skin?.Warning == null && scene.Skin?.Warning != null ||
            before.Items.Length > scene.Items.Length ||
            Bolts(before).Except(Bolts(scene), StringComparer.OrdinalIgnoreCase).Any() ||
            FailedTextures(scene).Except(FailedTextures(before), StringComparer.OrdinalIgnoreCase).Any();

        static IEnumerable<string> Bolts(ModelPreviewScene model) =>
            model.GlmMesh?.Surfaces.Where(s => s.IsBolt).Select(s => s.Name) ?? [];

        static IEnumerable<string> FailedTextures(ModelPreviewScene model) =>
            model.Batches.ToArray().SelectMany(batch => batch.Material.Passes.ToArray())
                .Where(pass => pass.Diagnostic != null).Select(pass => pass.Definition.Path);
    }
}
