using System;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed class MultilineFieldViewModel : FieldViewModel
{
    public MultilineFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        IsDescription = template.Field.Equals("description", StringComparison.OrdinalIgnoreCase);
        EndInit();
    }

    public bool IsDescription { get; }

    public override string EditorKind => "multiline";
}
