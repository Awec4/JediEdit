using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Fa;
using JediEdit.Models.Game;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ModelPreviewViewModel : ReactiveObject
{
    private readonly Func<GameProfile, string, CancellationToken, Task<ModelPreviewScene>> _load;
    private CancellationTokenSource? _pending;
    private GameProfile? _profile;
    private GameEntry? _entry;
    private string? _reference;
    private bool _active;
    private string _path = "";
    private string _status = "";
    private string[] _paths = [];
    private ModelPreviewScene? _preview;

    public ModelPreviewViewModel(Func<GameProfile, string, CancellationToken, Task<ModelPreviewScene>>? load = null)
    {
        _load = load ?? ((profile, path, token) => Task.Run(() =>
        {
            var bytes = new AssetResolver(profile).ReadBytes(path, cancellation: token);
            return path.EndsWith(".glm", StringComparison.OrdinalIgnoreCase)
                ? ModelPreviewScene.Create(GlmReader.Read(bytes, token), token)
                : ModelPreviewScene.Create(Md3Reader.Read(bytes, token), token);
        }, token));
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
            Loading = LoadAsync();
        }
    }

    public string[] Paths { get => _paths; private set => this.RaiseAndSetIfChanged(ref _paths, value); }
    public string Status { get => _status; private set => this.RaiseAndSetIfChanged(ref _status, value); }
    public ModelPreviewScene? Preview { get => _preview; private set => this.RaiseAndSetIfChanged(ref _preview, value); }
    public Task Loading { get; private set; } = Task.CompletedTask;

    public void SetContext(GameProfile? profile, GameEntry? entry, bool assetsChanged = false)
    {
        bool changed = !ReferenceEquals(profile, _profile);
        bool entryChanged = !ReferenceEquals(entry, _entry);
        if (!changed && !assetsChanged && !entryChanged) return;
        _profile = profile;
        _entry = entry;
        if (changed || assetsChanged) Paths = [];
        if (changed || entryChanged)
        {
            _reference = null;
            Path = "";
        }
        if (Active) Refresh();
    }

    private void Refresh()
    {
        if (Active && _profile != null)
        {
            if (Paths.Length == 0) Paths = _profile.Assets.GetModelPaths();
            var fields = _entry?.BlockPath == null
                ? _entry?.File.Document.Descendants()
                : _entry.ResolveBlock()?.Children;
            string? reference = fields?.OfType<FaKeyValueToken>().Select(t => t.Value.Trim())
                .FirstOrDefault(AssetIndex.IsPreviewModel);
            if (reference != _reference)
            {
                _reference = reference;
                this.RaiseAndSetIfChanged(ref _path, reference ?? "", nameof(Path));
            }
        }
        Loading = LoadAsync();
    }

    private async Task LoadAsync()
    {
        _pending?.Cancel();
        _pending = null;
        Preview = null;
        Status = _profile == null ? "Open a profile to preview models." : "Select an MD3 or GLM or enter its game path.";
        if (!Active || _profile == null || !AssetIndex.IsPreviewModel(Path)) return;

        using var request = new CancellationTokenSource();
        _pending = request;
        Status = "Loading model…";
        try
        {
            var result = await _load(_profile, Path, request.Token);
            if (request.IsCancellationRequested) return;
            Status = result.Summary;
            Preview = result;
        }
        catch (OperationCanceledException) when (request.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException or NotSupportedException)
        {
            if (!request.IsCancellationRequested) Status = $"Cannot preview {Path}. {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(request, _pending)) _pending = null;
        }
    }
}
