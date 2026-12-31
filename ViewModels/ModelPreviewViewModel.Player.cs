using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JediEdit.Rendering;
using JediEdit.Services.Preview;
using ReactiveUI;

namespace JediEdit.ViewModels;

public sealed partial class ModelPreviewViewModel
{
    private int _projection;
    private string _referenceModel = "", _comparison = "", _gripAnchor = "", _gripReport = "";
    private bool _stretch;
    public string[] Projections { get; } = Enum.GetNames<ModelView>();
    public int Projection
    {
        get => _projection;
        set
        {
            if ((uint)value >= Projections.Length || value == _projection) return;
            this.RaiseAndSetIfChanged(ref _projection, value);
            this.RaisePropertyChanged(nameof(Perspective));
        }
    }
    public bool Perspective => Projection == (int)ModelView.Perspective;
    public string ReferenceModel { get => _referenceModel; set => this.RaiseAndSetIfChanged(ref _referenceModel, value ?? ""); }
    public string Proportions { get => _comparison; private set => this.RaiseAndSetIfChanged(ref _comparison, value); }
    public string GripAnchor { get => _gripAnchor; set => this.RaiseAndSetIfChanged(ref _gripAnchor, value?.Trim() ?? ""); }
    public string GripReport { get => _gripReport; internal set => this.RaiseAndSetIfChanged(ref _gripReport, value); }
    public string TestClips => Preview is { Clips.IsEmpty: false } scene
        ? string.Join(Environment.NewLine, PlayerPose.Resolve(scene.Clips).AsEnumerable()) : "No animation clips available.";
    public void QueueTestClips()
    {
        if (Preview == null) return;
        var clips = PlayerPose.Resolve(Preview.Clips).Where(p => p.Clip != null).Select(p => p.Clip!).ToArray();
        if (clips.Length == 0) { Status = "No matching test clips. Queue unchanged."; return; }
        PrimaryTrack.SetTestClips([.. clips]);
    }

    public async Task CompareSkeletonAsync()
    {
        if (Preview is not { Skeleton: { } actor } scene || _displayProfile == null) { Proportions = "Select a GLM with a skeleton."; return; }
        var assets = new AssetResolver(_displayProfile);
        string path = ReferenceModel;
        string result;
        try
        {
            result = await Task.Run(() =>
            {
                var reference = ModelValidation.Check(assets, path, CancellationToken.None).Animation;
                return "Joint length and share of skeleton height · current / reference" + Environment.NewLine +
                    string.Join(Environment.NewLine, JointComparison.Compare(actor.Bones, reference.Bones));
            });
        }
        catch (Exception ex) when (IsPreviewError(ex))
        {
            result = ex.Message;
        }
        if (SameModel(scene) && path == ReferenceModel) Proportions = result;
    }

    public bool Stretch
    {
        get => _stretch;
        set { this.RaiseAndSetIfChanged(ref _stretch, value); this.RaisePropertyChanged(nameof(Checker)); }
    }
    internal UvLayout? Checker
    {
        get
        {
            if (!Stretch || Preview == null || SelectedNode is not { Kind: ModelPart.Surface } surface) return null;
            try { return UvLayout.Select(Preview, surface.Index, default); }
            catch (InvalidDataException) { return null; }
        }
    }
}
