using System.Collections.Generic;
using JediEdit.Models.Game;
using JediEdit.Services;

namespace JediEdit.ViewModels;

internal enum SaveMode { Package, Folder, Copy, Archive, Overwrite, Merge }

internal sealed record SaveRequest(SaveMode Mode, IReadOnlyList<GameFile> Files, PackageBundle? Preview,
    string? Target = null, PackageMerge? Merge = null);
