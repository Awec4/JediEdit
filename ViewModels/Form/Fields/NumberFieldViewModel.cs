using System;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed class NumberFieldViewModel : FieldViewModel
{
    public NumberFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        EndInit();
    }

    public override string EditorKind => "number";
}
