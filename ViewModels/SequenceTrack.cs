using System;
using System.Collections.Immutable;
using System.Linq;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class SequenceTrack : ReactiveObject
{
    private ImmutableArray<AnimationClip> _clips = [];
    private string _choice = "";
    private int _index = -1;
    private bool _locked, _repeat;
    internal event Action? QueueChanged;
    internal ImmutableArray<AnimationClip> Queue { get; private set; } = [];
    internal bool Active => Locked && !Queue.IsEmpty;
    public string[] Choices => _clips.Select(c => c.Name).ToArray();
    public string Choice { get => _choice; set => this.RaiseAndSetIfChanged(ref _choice, value ?? ""); }
    public string[] Items => Queue.Select(c => $"{c.Name} · {c.Start} · {c.Fps} fps").ToArray();
    public int Index { get => _index; set => this.RaiseAndSetIfChanged(ref _index, value); }
    public bool Locked
    {
        get => _locked;
        set
        {
            if (_locked == value) return;
            this.RaiseAndSetIfChanged(ref _locked, value);
            QueueChanged?.Invoke();
        }
    }

    public bool Repeat
    {
        get => _repeat;
        set
        {
            if (_repeat == value) return;
            this.RaiseAndSetIfChanged(ref _repeat, value);
            if (Active) QueueChanged?.Invoke();
        }
    }

    internal void Configure(ImmutableArray<AnimationClip> clips)
    {
        if (_clips.SequenceEqual(clips)) return;
        _clips = clips;
        Clear();
        Choice = "";
        this.RaisePropertyChanged(nameof(Choices));
    }

    private void Update(ImmutableArray<AnimationClip> clips, int index = 0)
    {
        Queue = clips;
        this.RaisePropertyChanged(nameof(Items));
        Index = Math.Min(index, clips.Length - 1);
        if (clips.IsEmpty) Locked = false;
        else if (Locked) QueueChanged?.Invoke();
    }

    public void Add()
    {
        if (_clips.FirstOrDefault(c => c.Name == Choice) is { } clip)
            Update(Queue.Add(clip), Queue.Length);
    }

    internal void SetTestClips(ImmutableArray<AnimationClip> clips)
    {
        if (clips.IsEmpty) return;
        Update(clips);
        Locked = true;
    }

    public void Remove()
    {
        if ((uint)Index < Queue.Length) Update(Queue.RemoveAt(Index), Index);
    }

    public void Clear() => Update([]);
    public void ByName() => Update([.. Queue.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)]);
    public void ByFrame() => Update([.. Queue.OrderBy(c => c.Start)]);
}

public sealed partial class ModelPreviewViewModel
{
    public SequenceTrack PrimaryTrack { get; } = new();
    public SequenceTrack SecondaryTrack { get; } = new();

    private void ClearTracks()
    {
        PrimaryTrack.Configure([]);
        SecondaryTrack.Configure([]);
    }
}
