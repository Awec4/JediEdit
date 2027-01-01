using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using JediEdit.Models.Game;
using ReactiveUI;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed class ProfileDialogViewModel : ViewModelBase
{
    private bool _kindUserChosen;
    public bool SuggestGameAssets { get; set; }
    private string _exclusions;
    public string Exclusions
    {
        get => _exclusions;
        set { this.RaiseAndSetIfChanged(ref _exclusions, value); RaiseValidationState(); }
    }

    private string _sources, _modules;
    public string SourceDirectories
    {
        get => _sources;
        set { this.RaiseAndSetIfChanged(ref _sources, value); RaiseValidationState(); }
    }
    public string Modules
    {
        get => _modules;
        set { this.RaiseAndSetIfChanged(ref _modules, value); RaiseValidationState(); }
    }

    private static IEnumerable<string> Paths(string lines) =>
        lines.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(ProfileSettings.PathComparer);

    public ProfileDialogViewModel(ProfileSettings? existing, string? defaultRootFolder = null, GameKind defaultKind = GameKind.JA)
    {
        SuggestGameAssets = existing?.SuggestGameAssets ?? false;
        _exclusions = existing?.AssetExclusions ?? "";
        _sources = string.Join(Environment.NewLine, existing?.AssetSourceDirectories ?? []);
        _modules = string.Join(Environment.NewLine, existing?.AssetModules ?? []);
        _name = existing?.Name ?? string.Empty;
        _gameDirectory = existing?.GameDirectory ?? defaultRootFolder ?? string.Empty;
        // Assign the field directly: only a user interaction (public setter)
        // may disable future auto-detection. When there is nothing to detect
        // (existing kind and no directory), fall back to the settings default.
        _kind = existing?.Kind
            ?? (GameKindDetector.Detect(_gameDirectory.Length > 0 ? _gameDirectory : null) is GameKind detected && detected != GameKind.JA
                ? detected
                : defaultKind);

        // Prefill the name from the default root folder (same rule the
        // directory setter applies).
        if (existing == null && _gameDirectory.Length > 0 && string.IsNullOrWhiteSpace(_name))
        {
            _name = System.IO.Path.GetFileName(_gameDirectory.TrimEnd('\\', '/'));
        }

        Existing = existing;
    }

    public ProfileSettings? Existing { get; }

    public string Header => Existing == null ? "New game profile" : "Edit game profile";

    public string Description => Existing == null
        ? "Profiles remember a game folder, loaded files, and map links."
        : "Update this profile's name, game folder, or game kind.";

    private bool _validationAttempted;

    private string _name;
    public string Name
    {
        get => _name;
        set
        {
            this.RaiseAndSetIfChanged(ref _name, value);
            _validationAttempted = true;
            RaiseValidationState();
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
        string name = Name.Trim();
        string? gameDirectory = string.IsNullOrWhiteSpace(GameDirectory) ? null : GameDirectory.Trim();

        if (Existing == null)
        {
            return new ProfileSettings
            {
                Name = name,
                GameDirectory = gameDirectory,
                SuggestGameAssets = SuggestGameAssets,
                AssetSourceDirectories = Paths(SourceDirectories).ToList(),
                AssetExclusions = Exclusions,
                AssetModules = Paths(Modules).ToList(),
                Kind = Kind
            };
        }

        // Build a detached copy so cancelling the dialog (or the parent
        // settings dialog) never mutates the live profile object.
        return new ProfileSettings
        {
            Id = Existing.Id,
            LastUsedUtc = Existing.LastUsedUtc,
            LastExportFolder = Existing.LastExportFolder,
            ColumnLayouts = Existing.CopyLayouts(),
            Name = name,
            GameDirectory = gameDirectory,
            SuggestGameAssets = SuggestGameAssets,
            AssetSourceDirectories = Paths(SourceDirectories).ToList(),
            AssetModules = Paths(Modules).ToList(),
            AssetExclusions = Exclusions,
            Kind = Kind,
            Pk3Paths = Existing.Pk3Paths?.ToList() ?? new List<string>(),
            LoosePaths = Existing.LoosePaths?.ToList() ?? new List<string>()
        };
    }

    public bool IsValid => ValidationError.Length == 0;

    public string ValidationError => string.IsNullOrWhiteSpace(Name) ? "A profile name is required." :
        Paths(SourceDirectories).Concat(Paths(Modules)).Any(p => !Path.IsPathFullyQualified(p) ||
            p.IndexOfAny(Path.GetInvalidPathChars()) >= 0) ? "Use absolute scan paths, one per line." : AssetExclusion.Error(Exclusions);

    /// <summary>Validation is hidden until the user edits the name or tries to submit.</summary>
    public bool ShowValidationError => _validationAttempted && !IsValid;

    public string VisibleValidationError => ShowValidationError ? ValidationError : string.Empty;

    /// <summary>Reveals the required-name error after a failed OK attempt.</summary>
    public void MarkValidationAttempted()
    {
        _validationAttempted = true;
        RaiseValidationState();
    }

    private void RaiseValidationState()
    {
        this.RaisePropertyChanged(nameof(ValidationError));
        this.RaisePropertyChanged(nameof(ShowValidationError));
        this.RaisePropertyChanged(nameof(VisibleValidationError));
    }
}
