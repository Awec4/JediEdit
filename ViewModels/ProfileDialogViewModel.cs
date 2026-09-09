using System;
using JediEdit.Models.Game;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ProfileDialogViewModel : ViewModelBase
{
    private bool _kindUserChosen;

    public ProfileDialogViewModel(ProfileSettings? existing)
    {
        _name = existing?.Name ?? string.Empty;
        _gameDirectory = existing?.GameDirectory ?? string.Empty;
        // Assign the field directly: only a user interaction (public setter)
        // may disable future auto-detection.
        _kind = existing?.Kind ?? GameKindDetector.Detect(existing?.GameDirectory);
        Existing = existing;
    }

    public ProfileSettings? Existing { get; }

    private string _name;
    public string Name
    {
        get => _name;
        set
        {
            this.RaiseAndSetIfChanged(ref _name, value);
            this.RaisePropertyChanged(nameof(ValidationError));
        }
    }

    private string _gameDirectory;
    public string GameDirectory
    {
        get => _gameDirectory;
        set
        {
            if (string.Equals(_gameDirectory, value, StringComparison.Ordinal))
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _gameDirectory, value);

            // Only auto-detect while the user has not picked a kind themselves
            // (the old code overwrote an explicitly chosen Kind on every edit).
            if (!_kindUserChosen)
            {
                AutoDetectKind(value);
            }

            if (string.IsNullOrWhiteSpace(Name))
            {
                Name = System.IO.Path.GetFileName(value.TrimEnd('\\', '/'));
            }
        }
    }

    private GameKind _kind;
    public GameKind Kind
    {
        get => _kind;
        set
        {
            if (_kind == value)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref _kind, value);
            _kindUserChosen = true;
        }
    }

    private void AutoDetectKind(string directory)
    {
        var detected = GameKindDetector.Detect(directory);
        if (_kind != detected)
        {
            _kind = detected;
            this.RaisePropertyChanged(nameof(Kind));
        }
    }

    public Array Kinds { get; } = Enum.GetValues<GameKind>();

    public ProfileSettings BuildSettings()
    {
        var settings = Existing ?? new ProfileSettings();
        settings.Name = Name.Trim();
        settings.GameDirectory = string.IsNullOrWhiteSpace(GameDirectory) ? null : GameDirectory.Trim();
        settings.Kind = Kind;
        return settings;
    }

    public bool IsValid => !string.IsNullOrWhiteSpace(Name);

    public string ValidationError => IsValid ? string.Empty : "A profile name is required.";
}
