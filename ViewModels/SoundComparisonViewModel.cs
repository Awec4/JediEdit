using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Services;
using JediEdit.Services.Audio;
using ReactiveUI;

namespace JediEdit.ViewModels;

/// <summary>Switches one player between copies of a sound and keeps its time and volume. Use it from the UI thread.</summary>
internal sealed class SoundComparisonViewModel : ViewModelBase, IDisposable
{
    private SoundCopy _selected;
    private SoundCopy? _loaded;
    // The copy played before stays decoded, so that switching back is immediate.
    private (SoundCopy Copy, SoundClip Clip)? _spare;
    private CancellationTokenSource? _load;
    private bool _disposed;

    internal SoundComparisonViewModel(IReadOnlyList<SoundCopy> copies, SoundOptions options, TimeProvider? time = null)
    {
        Copies = new(copies);
        Player = new(options, time);
        _selected = copies[0];
        Loading = LoadAsync(_selected);
    }

    public SoundPlayerViewModel Player { get; }
    public ObservableCollection<SoundCopy> Copies { get; }
    public bool HasChoices => Copies.Count > 1;
    public bool CanDiscard => Copies.Any(c => c.Discardable);

    /// <summary>Completes once the last selected copy has loaded or failed. Never faults.</summary>
    internal Task Loading { get; private set; }

    /// <summary>The chosen copy. The previous one goes on until this one is ready.</summary>
    public SoundCopy? Selected
    {
        get => _selected;
        set
        {
            // The list clears its selection while items are removed.
            if (_disposed || value == null || value == _selected || !Copies.Contains(value)) return;
            _selected = value;
            this.RaisePropertyChanged();
            Loading = LoadAsync(value);
        }
    }

    private async Task LoadAsync(SoundCopy copy)
    {
        _load?.Cancel();
        // A later selection cancels this, so it is not disposed here.
        var load = _load = new CancellationTokenSource();
        if (copy == _loaded) return;
        if (_spare is { } spare && spare.Copy == copy)
        {
            _spare = null;
            Use(copy, spare.Clip);
            return;
        }
        SoundClip? clip = null;
        string message = "";
        try
        {
            clip = await Task.Run(() => SoundClip.Open(copy.Read(load.Token), load.Token), load.Token);
        }
        catch (OperationCanceledException) { return; }
        catch (Exception ex) when (IsReadError(ex))
        {
            message = $"Cannot play {copy.Label}. {ex.Message}";
        }
        if (load.IsCancellationRequested)
        {
            clip?.Dispose();
            return;
        }
        Use(copy, clip);
        if (message.Length > 0) Player.Message = message;
    }

    internal static bool IsReadError(Exception ex) => ex is IOException or InvalidDataException or UnauthorizedAccessException
        or NotSupportedException or InvalidOperationException;

    private void Use(SoundCopy copy, SoundClip? clip)
    {
        var previous = Player.Replace(clip);
        _spare?.Clip.Dispose();
        _spare = previous != null && _loaded != null && Copies.Contains(_loaded) ? (_loaded, previous) : null;
        if (_spare == null) previous?.Dispose();
        _loaded = clip == null ? null : copy;
    }

    /// <summary>Forgets a copy that no longer exists and goes on with <paramref name="next"/> if it was chosen.</summary>
    internal void Remove(SoundCopy copy, SoundCopy next)
    {
        if (Selected == copy) Selected = next;
        Copies.Remove(copy);
        if (_spare is { } spare && spare.Copy == copy)
        {
            spare.Clip.Dispose();
            _spare = null;
        }
        this.RaisePropertyChanged(nameof(Selected));
        this.RaisePropertyChanged(nameof(HasChoices));
        this.RaisePropertyChanged(nameof(CanDiscard));
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _load?.Cancel();
        Player.Dispose();
        _spare?.Clip.Dispose();
        _spare = null;
    }
}
