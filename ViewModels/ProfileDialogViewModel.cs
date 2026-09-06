using System;
using JediEdit.Models.Game;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class ProfileDialogViewModel : ViewModelBase
{
    public ProfileDialogViewModel(ProfileSettings? existing)
    {
        _name = existing?.Name ?? string.Empty;
        _gameDirectory = existing?.GameDirectory ?? string.Empty;
        Kind = existing?.Kind ?? GameKindDetector.Detect(existing?.GameDirectory);
        Existing = existing;
    }

    public ProfileSettings? Existing { get; }

    private string _name;
    public string Name
    {
        get => _name;
        set => this.RaiseAndSetIfChanged(ref _name, value);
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
            Kind = GameKindDetector.Detect(value);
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
        set => this.RaiseAndSetIfChanged(ref _kind, value);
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
}
