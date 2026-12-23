# Third-party notices

JediEdit's GPL-3.0-or-later grant covers its original work. The following
materials retain their upstream terms.

## mbii-foundry

The [vendored schemas and data](Vendor/mbii-foundry/) are provided under
[Apache License 2.0](Vendor/mbii-foundry/LICENSE). JediEdit transforms this
metadata into the editor's MBCH template and enum JSON files. See the
[generation mapping](Vendor/mbii-foundry/README.md) in the source tree.

## Application dependencies

The resolved application packages for Avalonia 12.1.2 and ReactiveUI 24.2.0
declare MIT in NuGet metadata, including the Avalonia controls, ReactiveUI,
Splat, MicroCom.Runtime, SkiaSharp, HarfBuzzSharp, Tmds.DBus.Protocol and
System packages, with one exception. Avalonia.Angle.Windows.Natives supplies
its own license file (Copyright 2018 The ANGLE Project Authors).
Package declarations do not cover every bundled font or native component.

## Binary release checklist

This inventory is incomplete for binary redistribution. For each target,
review the actual publish output against the resolved dependency graph.
Include the applicable upstream copyright and license texts for managed
libraries, native binaries, Inter fonts and any bundled .NET runtime.
Include the GPL and mbii-foundry license shipped by the project. Publish the
matching corresponding source with build scripts alongside the binaries.
Exclude local game assets and test archives.
