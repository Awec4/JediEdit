using System;
using System.ComponentModel;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Models.Game;
using JediEdit.Services;
using JediEdit.Services.Audio;
using JediEdit.Services.Preview;

namespace JediEdit.ViewModels;

/// <summary>Plays the sound that a form field names, one field at a time. It never changes the field.
/// Use it from the UI thread and call <see cref="Tick"/> while <see cref="IsActive"/>.</summary>
internal sealed class FieldSoundViewModel(GameProfile profile, SoundOptions options, TimeProvider? time = null)
{
    private FieldViewModel? _field;
    private CancellationTokenSource? _load;
    private SoundPlayerViewModel? _player;

    /// <summary>True while a sound loads or plays.</summary>
    internal bool IsActive => _load != null;

    /// <summary>Starts the sound, or stops it if this field is already active. Never faults.</summary>
    internal async Task ToggleAsync(FieldViewModel field, AssetReference reference)
    {
        bool stop = IsActive && _field == field;
        Stop();
        if (stop) return;
        Show(field);
        field.IsSoundActive = true;
        // Stop cancels this after the method returned, so it is not disposed here.
        var load = new CancellationTokenSource();
        _load = load;
        var player = new SoundPlayerViewModel(options, time);
        string note;
        try
        {
            var source = await Task.Run(() => AssetReferences.FindSource(profile, reference), load.Token);
            if (source != null)
            {
                await player.LoadAsync(token => AssetResolver.ReadSource(source, AssetResolver.MaxAssetBytes, token), load.Token);
                field.SoundNote = $"{source.EntryName} · {(source.ArchivePath is { } pk3 ? Path.GetFileName(pk3) : source.LoosePath)}";
                _player = player;
                player.Play();
                return;
            }
            note = $"'{reference.Name}' was not found in this profile.";
        }
        catch (OperationCanceledException)
        {
            player.Dispose();
            return;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            note = $"Cannot play this sound. {ex.Message}";
        }
        player.Dispose();
        if (_load != load) return;
        Stop();
        field.SoundNote = note;
    }

    internal void Tick()
    {
        if (_player is not { } player) return;
        player.Tick();
        if (player.IsPlaying) return;
        // The source stays visible, because many sounds are shorter than a glance.
        string message = player.Message;
        Stop();
        if (message.Length > 0) _field!.SoundNote = message;
    }

    internal void Stop()
    {
        _load?.Cancel();
        _load = null;
        _player?.Dispose();
        _player = null;
        if (_field != null) _field.IsSoundActive = false;
    }

    private void Show(FieldViewModel field)
    {
        Clear();
        _field = field;
        field.PropertyChanged += OnFieldChanged;
    }

    private void Clear()
    {
        if (_field == null) return;
        _field.PropertyChanged -= OnFieldChanged;
        _field.SoundNote = "";
        _field = null;
    }

    // The note and the sound belong to the old text.
    private void OnFieldChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(FieldViewModel.Value)) return;
        Stop();
        Clear();
    }
}
