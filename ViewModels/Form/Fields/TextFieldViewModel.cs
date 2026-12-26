using System;
using JediEdit.Services;

namespace JediEdit.ViewModels;

public sealed class TextFieldViewModel : FieldViewModel
{
    public TextFieldViewModel(FieldTemplate template, string value, bool isTopLevel, Action changed)
        : base(template, value, isTopLevel, changed)
    {
        EndInit();
    }

    public override string EditorKind => "text";
}
