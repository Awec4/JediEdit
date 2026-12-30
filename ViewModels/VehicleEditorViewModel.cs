using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed class VehicleEditorViewModel : ViewModelBase
{
    private readonly VehicleModelEdit _edit;
    private readonly Action<byte[]>? _stage;
    private readonly int[] _tags;
    private readonly int[] _surfaces;
    private int _tagIndex, _surfaceIndex, _tab;
    private DamageRegion _region;
    private string _message = "";
    private ModelPreviewScene _preview;

    /// <param name="stage">Takes the edited model instead of the export to a new PK3.</param>
    public VehicleEditorViewModel(VehicleModelEdit edit, Action<byte[]>? stage = null)
    {
        _stage = stage;
        _edit = edit;
        LooseEntry = edit.EntryPath;
        var indices = Enumerable.Range(0, edit.Model.Surfaces.Length);
        _tags = indices.Where(i => edit.Model.Surfaces[i].IsBolt && edit.Model.Surfaces[i].Vertices.Length == 3)
            .OrderByDescending(i => edit.Model.Surfaces[i].Name.StartsWith("*muzzle", StringComparison.OrdinalIgnoreCase))
            .ThenBy(i => edit.Model.Surfaces[i].Name).ToArray();
        _surfaces = indices.Where(i => !edit.Model.Surfaces[i].IsBolt).ToArray();
        Tags = _tags.Select(i => edit.Model.Surfaces[i].Name).ToArray();
        Surfaces = _surfaces.Select(i => edit.Model.Surfaces[i].Name).ToArray();
        _tab = HasTags ? 0 : 1;
        _region = CurrentRegion;
        _preview = edit.Preview(Selected);
    }

    public string[] Tags { get; }
    public string[] Surfaces { get; }
    public DamageRegion[] Regions { get; } = Enum.GetValues<DamageRegion>();
    public bool HasTags => _tags.Length > 0;
    public bool HasSurfaces => _surfaces.Length > 0;
    public bool CanUndo => _edit.Changes > 0;
    public bool Modified => _edit.Modified;
    public bool Staging => _stage != null;
    public string SaveLabel => Staging ? "Stage model" : "Save new PK3...";
    public bool IsLoose => !Staging && _edit.Archive == null;
    public string LooseEntry { get; set; }
    public string Location => $"{_edit.EntryPath}   /   {_edit.Pose}";
    public string SaveDescription => Staging ? "Stage model keeps the changes in Assets. Save there to write a new file." :
        _edit.Archive == null ? "New PK3 with this model" :
        $"New copy of {System.IO.Path.GetFileName(_edit.Archive)} with this model replaced";
    public string SuggestedName => _edit.Archive == null ? "vehicle-edit.pk3" :
        System.IO.Path.GetFileNameWithoutExtension(_edit.Archive) + "_edited.pk3";
    public string ChangeCount => $"{_edit.Changes} applied";
    public string Message { get => _message; set => this.RaiseAndSetIfChanged(ref _message, value); }
    public ModelPreviewScene Preview { get => _preview; private set => this.RaiseAndSetIfChanged(ref _preview, value); }

    private bool _highlight = true;
    public bool Highlight
    {
        get => _highlight;
        set
        {
            this.RaiseAndSetIfChanged(ref _highlight, value);
            Preview = _edit.Preview(Selected);
        }
    }

    private int Selected => Tab == 0
        ? (HasTags ? _tags[TagIndex] : -1)
        : (HasSurfaces && Highlight ? _surfaces[SurfaceIndex] : -1);
    private DamageRegion CurrentRegion => HasSurfaces
        ? VehiclePose.Region(_edit.Model.Surfaces[_surfaces[SurfaceIndex]].Name) : DamageRegion.Unmapped;

    public int Tab
    {
        get => _tab;
        set { if (value >= 0 && value != _tab) { this.RaiseAndSetIfChanged(ref _tab, value); Refresh(); } }
    }

    public int TagIndex
    {
        get => _tagIndex;
        set { if ((uint)value < _tags.Length && value != _tagIndex) { this.RaiseAndSetIfChanged(ref _tagIndex, value); Refresh(); } }
    }

    public int SurfaceIndex
    {
        get => _surfaceIndex;
        set { if ((uint)value < _surfaces.Length && value != _surfaceIndex) { this.RaiseAndSetIfChanged(ref _surfaceIndex, value); Refresh(); } }
    }

    public DamageRegion Region
    {
        get => _region;
        set
        {
            this.RaiseAndSetIfChanged(ref _region, value);
            this.RaisePropertyChanged(nameof(Rename));
        }
    }

    public string Rename => HasSurfaces ? _edit.ProposedName(_surfaces[SurfaceIndex], Region) : "";
    public string SurfaceDetails => HasSurfaces ?
        $"{_edit.Model.Surfaces[_surfaces[SurfaceIndex]].Name} / {CurrentRegion}" +
        (_edit.Model.Surfaces[_surfaces[SurfaceIndex]].VisibleByDefault ? "" : " (hidden by model)") : "";

    public string TagDetails
    {
        get
        {
            if (!HasTags) return "";
            int index = _tags[TagIndex];
            var p = _edit.Position(index);
            string angle = _edit.Direction(index) is { } d
                ? $"{Services.VehicleDiagnostics.Angle(d, Vector3.UnitX):F2}\u00B0 off forward" : "Degenerate tag";
            return $"X {p.X:F2}   Y {p.Y:F2}   Z {p.Z:F2}\n{angle}";
        }
    }

    public void Adjust(Vector3 offset, Vector3 rotation, bool forward = false)
    {
        _edit.Adjust(_tags[TagIndex], offset, rotation, forward);
        Refresh();
    }

    public void Assign()
    {
        _edit.Assign(_surfaces[SurfaceIndex], Region);
        Refresh();
    }

    public void Undo()
    {
        _edit.Undo();
        Refresh();
    }

    private void Refresh()
    {
        Region = CurrentRegion;
        Preview = _edit.Preview(Selected);
        Message = "";
        this.RaisePropertyChanged(nameof(TagDetails));
        this.RaisePropertyChanged(nameof(SurfaceDetails));
        this.RaisePropertyChanged(nameof(ChangeCount));
        this.RaisePropertyChanged(nameof(Modified));
        this.RaisePropertyChanged(nameof(CanUndo));
    }

    /// <summary>Hands the edited model to the asset browser, which can refuse it.</summary>
    public void Stage()
    {
        if (_stage == null) throw new InvalidOperationException("Save this model to a new PK3 instead.");
        if (!Modified) throw new InvalidOperationException("Apply a change before staging.");
        _stage(_edit.ToBytes());
    }

    public Task SaveAsync(string target)
    {
        string entry = LooseEntry;
        return Task.Run(() => _edit.Save(target, entry));
    }
}
