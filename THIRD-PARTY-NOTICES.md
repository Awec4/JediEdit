# Third-party notices

JediEdit's GPL-3.0-or-later grant covers its original work. The following
materials retain their upstream terms.

## Application dependencies

ModelContextProtocol.Core 2.5.0 is distributed under Apache-2.0.
Include its license and applicable notices in binary distributions.

SoundFlow 1.4.2 (Copyright 2025 LSXPrime) is distributed under MIT and includes the
native miniaudio library (MIT No Attribution or public domain). Include the package's
`LICENSE.md` and `SOUNDFLOW-THIRD-PARTY-NOTICES.txt` in binary distributions. The latter
also lists optional SoundFlow extensions that JediEdit does not use.

NAudio.Lame 2.1.0 (Copyright 2013-2019 Corey Murtagh) and NAudio.Core are distributed under
MIT. NAudio.Lame includes the native LAME 3.100 encoder for Windows (`libmp3lame.32.dll` and
`libmp3lame.64.dll`), which is under the GNU Library General Public License, version 2 or
later. Include both license texts in Windows distributions and offer the
[LAME 3.100 source](https://lame.sourceforge.io). Users can replace the separate LAME files.
Other systems use their own LAME package.

The resolved application packages for Avalonia 12.1.2 and ReactiveUI 24.2.0
declare MIT in NuGet metadata, including the Avalonia controls, ReactiveUI,
Splat, MicroCom.Runtime, SkiaSharp, HarfBuzzSharp, Tmds.DBus.Protocol and
System packages, with one exception. Avalonia.Angle.Windows.Natives supplies
its own license file (Copyright 2018 The ANGLE Project Authors).
Package declarations do not cover every bundled font or native component.

## Heading fonts

[IBM Plex Mono SemiBold](https://github.com/google/fonts/tree/main/ofl/ibmplexmono)
and [Cormorant Garamond](https://github.com/google/fonts/tree/main/ofl/cormorantgaramond)
are bundled unmodified under the SIL Open Font License 1.1. Each font's
copyright and licence are included alongside it in [Assets/Fonts](Assets/Fonts).

## Binary release checklist

This inventory is incomplete for binary redistribution. For each target,
review the actual publish output against the resolved dependency graph.
Include the applicable upstream copyright and license texts for managed
libraries, native binaries, Inter fonts and any bundled .NET runtime.
Include the GPL shipped by the project. Publish the
matching corresponding source with build scripts alongside the binaries.
Exclude local game assets and test archives.
