# Audio support

[Plan index](README.md) · [Roadmap](../ROADMAP.md) · [Asset authoring](asset-authoring.md) · [Preview tools](model-viewer-enhancements.md)

The first goal is to hear the exact sound selected in Assets, then audition
sounds from the fields that use them. Today JediEdit can locate sounds, check
WAV and MP3 headers, export files and stage replacements. The effect preview
lists sounds silently. [ASSET-05](asset-authoring.md#asset-05-image-and-sound-checks)
checks loader compatibility from a bounded header read. A successful check
does not guarantee that the full recording decodes or plays in the game.

## Delivery order

1. All three backend trials have passed and ASSET-11 plays sounds in the
   inspector. AUDIO-14 measures decoded samples for analysis. Keep
   ASSET-11 playback independent of the AUDIO-14 analysis API.
2. After playback, prioritize field audition, comparison and sets. Timed
   effects use MV-38 and the same player. Reference work starts with
   [ASSET-42](asset-authoring.md#asset-42-literal-asset-occurrences).
3. Test one conversion and one reversible sample edit before batch repair.
   Start contextual playback with saber events. Later event types and spatial
   controls have independent checks.

This plan owns ASSET-11 and the AUDIO series. The asset plan owns
[ASSET-12](asset-authoring.md#split-off-asset-work) for confirmed reference
updates. The viewer plan owns MV-38 for timed effect playback. Record
verification in each owning plan using the [shared checks](README.md#definition-of-done).

The [optional AI audio plugin](ai-audio.md#audio-dependencies) consumes these
tools. Its model trials can run independently. Keep playback, editing and
conversion available without the plugin, a model download or a Python runtime.

## Backend trials

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-17 | Done | M | — | Verify device playback, licensing and native deployment on Windows and Linux. |
| AUDIO-18 | Done | S | — | Compare bounded WAV and MP3 decoding without audio hardware. |
| AUDIO-19 | Done | S | ASSET-05 | Test an encoder for destination presets, distribution terms and failure isolation. |

Use temporary harnesses and synthetic speech-free clips. Record pinned versions,
transitive and native dependencies, license and redistribution requirements,
OS, architecture, results and untested cases. Record a go/no-go per trial.
A negative result keeps the consumer blocked until an alternative passes.
Add the chosen library and native components to the
[notices](../../THIRD-PARTY-NOTICES.md) in the first task that ships them.

### AUDIO-17 Playback trial

Start with SoundFlow 1.4.2 as an unverified candidate. Exercise WAV and MP3
startup, explicit play, stop, rapid switching and release in a published build
on Windows and Linux. Disconnect output and start with no device. A crash,
missing runtime or failure to release a device rules out that configuration.
Record actual listening separately. Do not require hardware for automated tests.

**Decision: go** with SoundFlow 1.4.2 (MIT, .NET 8 build, no managed dependencies) with its
bundled miniaudio library. Windows 10 x64 used a framework-dependent publish. Ubuntu 26.04
x64 under WSL 2 used a self-contained publish and its PulseAudio server.
Output was muted except in the Windows listening and device loss checks.

- [x] WAV, CBR and VBR MP3 start only on request, run at real-time speed and stop.
  First audio followed 240–300 ms after opening the device, including a 200 ms wait.
- [x] 300 rapid source switches and 30 engine and device cycles finish without a crash
  or growth in open handles on both systems.
- [x] Linux without a server or sound card throws `InvalidOperationException` when the
  device opens. The process continues to a normal exit.
- [x] Linux losing its server during playback stops the callbacks. Player, device and
  engine still release within 20 ms.
- [x] Listening on Windows: WAV and MP3 were clean. Twelve quick switches never overlapped and ended silent.
- [x] Windows with every output disabled lists no devices and throws `InvalidOperationException`
  when one is opened. The process continues.
- [x] Windows losing its only output during playback goes silent and stops the callbacks, detected within
  0.6 s. Player, device and engine release within 2 ms each. Playing works once an output is back.

Listening on a Linux desktop with real hardware is unverified. So is whether sound moves to another
output when one of several disappears on Windows. An earlier run did not record the device change.

ASSET-11 must allow for two defects, seen on both systems. After a loss the device still reports running and
the player `Playing`, so detect it from callbacks that stop arriving. `ActiveBackend` names
the wrong backend (`Null` for WASAPI and `Oss` for PulseAudio), so never show or test it.
The package carries natives for other systems. Publish with a runtime identifier to ship one.
macOS, ARM and other Linux distributions are untested.

### AUDIO-18 Decoder trial

Feed known samples, variable-bitrate MP3, truncated frames and an oversized
declared duration into a device-free stream reader. Measure peak memory at
two durations with the same buffer size. Require bounded streaming, stable
sample count and levels, cancellation and no device initialization. Record
any delay or padding correction before selecting a decoder.

**Decision: go** with SoundFlow 1.4.2's `MiniAudioCodecFactory`, which needs no audio engine.
Tested on the AUDIO-17 systems with 30 and 300 second 1 kHz tones in 8,192-sample blocks.

| Check | miniaudio through SoundFlow | NLayer 3.1.1 (MIT, managed) |
| --- | --- | --- |
| Sample count, CBR, VBR and WAV | Exact | Exact |
| First audible sample | No offset | No offset |
| Peak memory at 30 and 300 s, Windows | 29 and 30 MB | 31 and 37 MB |
| Retained at 300 and 1,800 s | Not measured separately | 1.1 and 6.0 MB, a frame index |
| 300 s stereo MP3, Windows | 1.0 s, with resampling | 2.7 s |
| Truncated MP3 | Ends at the cut | Ends at the cut |
| 3,000 damaged bytes inside 30 s | Resumes, 29.1 s decoded | Stops silently at 11.5 s |
| Garbage or empty input | Exception | Exception |
| Stream without seeking | **Access violation ends the process** | Exception |

No audio device library was loaded while decoding. Blocks can be canceled between reads.
LAME delay and padding are already removed when the file has an encoder tag. AUDIO-14 must

- buffer archive members into a seekable stream within the existing size limits
- pass the source rate and channels, or the decoder resamples to 48,000 Hz stereo
- record read errors in the stream itself, since the decoder reports them as a normal end
- count decoded samples. A false header gave 7,913 s for a 30 s MP3 and a negative WAV length.

### AUDIO-19 Encoder trial

Use the [destination presets](#initial-openjk-presets) and synthetic PCM.
Check mono and stereo, resampling, malformed input, missing encoder and an
interrupted write in a temporary directory. Reopen independently and record
duration error, headers and deployment terms. No tool or package is selected
until these checks pass.

**Decision: go** for MP3 with NAudio.Lame 2.1.0 (MIT), which needs NAudio.Core (MIT) and
LAME (LGPL). Windows used the bundled LAME 3.100 and Ubuntu 26.04 its own LAME 3.101.

- [x] Mono and stereo, and 11,025, 22,050 and 48,000 Hz input resampled to 44,100 Hz, have no
  duration error over 5 s. NLayer and miniaudio both reopen them with the expected header.
- [x] Six channels are rejected. Empty input gives an 834-byte file, so reject it beforehand.
- [x] A write that fails partway surfaces `IOException`, leaves no destination file when
  written to a temporary file, and does not affect the next encode.
- [x] A missing library surfaces `DllNotFoundException`.
- [x] PCM WAV at 22,050 Hz in mono and stereo reopens at the exact length. It needs only a
  44-byte header and no package.

AUDIO-03 must handle the following. 128 kbps CBR lowers the level by 0.43 dB and 192 kbps by
0.25 dB. VBR quality 2 and 320 kbps keep it. Setting `Scale` to 1/0.95 corrects 128 kbps.
On Linux the wrapper looks for a Windows file name. Resolve it to `libmp3lame.so.0` for the
embedded `LameDLLWrap` assembly and show a missing encoder when that is not installed. Ship the
LAME license and source offer on Windows. WAV output still needs a resampler. 32-bit Windows,
macOS and partial PCM frames are untested.

## ASSET-11 Inspector playback

| Task | Status | Size | Requires |
| --- | --- | --- | --- |
| ASSET-11 | Done | M | AUDIO-17 |

Use the verified playback configuration. If playback needs a separate decoder,
reuse the chosen stream reader and record that dependency before promotion.

First usable version

- [x] Provide keyboard-accessible play, stop, position and volume in the
      inspector. Start only on request. Use the selected loose file, exact
      PK3 member or staged replacement, even when another copy wins.
- [x] Separate source reading, decoding and device output. Keep work off the
      UI thread, bound buffering and cancel stale loads. Stop and release
      resources on selection change, hide, close or profile switch.
- [x] Test synthetic WAV and MP3 clips with a fake output and clock. Cover
      end of stream, rapid switching, duplicate member names, a corrupt
      stream and device loss. Keep inspection, export and replacement
      available when playback fails. Record actual listening checks separately.

**Evidence.** [SoundPlayerTests](../../JediEdit.Tests/SoundPlayerTests.cs) uses a fake output and clock for
end of stream, seeking, rapid switching, duplicate members, staged replacements, undecodable
input, device loss and a missing device. `KeyboardAccessTests.AssetInspector_PlaysSoundByKeyboardAndStopsWhenHiddenOrClosed`
checks the controls. A muted run of the same player on real devices, on Windows 10 and Ubuntu under
WSL, gave exact durations for 30 and 300 second clips, seeked during playback and ended cleanly.
Playback decodes to 48,000 Hz stereo. AUDIO-14 reads the source rate and channels.
Listening through the finished inspector is unverified.

## Inspection and comparison

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-01 | Done | M | AUDIO-14 | Show duration, encoding, sample rate, channels, bitrate where known, peak and RMS levels. Zoom and select a waveform range without an output device. Test known peaks, silence, selection boundaries and long clips with bounded memory. |
| AUDIO-02 | Done | S | ASSET-11 | Add play and stop beside `soundRef` fields. Resolve the profile winner and show its source. Test a missing reference, keyboard use and switching fields without committing text or dirtying the form. |
| AUDIO-04 | Done | S | ASSET-11 | Switch between original and staged audio or winning and shadowed copies at the same elapsed time and volume. Label both sources. Test a shorter replacement, end of clip and discarding the staged version during playback. |
| AUDIO-05 | Done | M | ASSET-11 | Group numbered variants by directory, stem and suffix. Audition sequentially or randomly at a chosen interval. Compare levels and durations, flag gaps and identical recordings, and review batch renames. Test padded numbers, unrelated digits, collisions and seeded repeats. |
| AUDIO-13 | Ready | M | AUDIO-01 | Use a linear frequency axis and 1024-sample Hann windows at 50% overlap for the selected range. Check a known bin and silence. Cancel on change and bound cached tiles. |
| AUDIO-14 | Done | M | AUDIO-18 | Stream normalized PCM blocks with rate, channels and sample counts. Accumulate peak and RMS in one pass for ASSET-26 and waveform analysis. Test silence, known samples, variable bitrate, corruption, cancellation and no device. |
| AUDIO-15 | Ready | S | AUDIO-01, ASSET-11 | Seek, play or loop a waveform selection and vary speed. Check exact boundaries and stop on source changes. |
| AUDIO-16 | Done | M | MV-14, ASSET-11 | Verify one profile’s AEV_SOUND mapping. Dispatch each forward crossing once, including skipped frames and loop wraps. Mark muted and reverse crossings silently. Test missing clips, seek and hide. |

### AUDIO-02 Field audition

Reuse `SoundPlayerViewModel` and the resolver behind **Go to**. Playing never commits or changes the field.

- [x] Play and stop beside `soundRef` fields, naming the winning source.
- [x] Test a missing reference, keyboard use and switching fields with text left unchanged.

**Evidence.** `SoundPlayerTests` covers the winner between two archives, missing and undecodable sounds and
switching while loading. `KeyboardAccessTests.PlayButton_PlaysByKeyboardWithoutWritingTheTypedText` covers
the button, uncommitted text and stopping with the section and window. List fields of effects have
the button too. Listening is unverified.

### AUDIO-04 Source comparison

- [x] Switch between two labeled sources at the same time and volume in the inspector.
- [x] Test a shorter replacement, the end of a clip and discarding the staged version while it plays.

**Evidence.** `SoundPlayerTests` checks sample levels to prove that the time and volume survive a switch, and covers
shorter, ended, broken and rapidly changed copies. `KeyboardAccessTests.AssetInspector_ComparesStagedSoundByKeyboardAndDiscardsItWhilePlaying`
covers the list and discarding. Copies need the same path, so an MP3 does not compete with a WAV here.
Listening is unverified.

### AUDIO-05 Numbered variants

- [x] Group by directory, stem and suffix, then play in order or from a seeded shuffle.
- [x] Flag gaps and identical recordings. Level comparison follows AUDIO-14.
- [x] Review batch renames with padded numbers, unrelated digits and collisions.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Variants.cs) covers grouping, gaps, equal
samples in different files, seeded order, pauses on one open device, broken sounds, renumbering, a saved
PK3 and undo. `KeyboardAccessTests.SoundVariants_PlayAndRenumberByKeyboard` checks the window.
The winning copy of each path counts, in either format. New names are staged without changing references.
Listening is unverified.

### AUDIO-16 Animation sounds

- [x] Verify the AEV_SOUND mapping of one profile before playing anything.
- [x] Test skipped frames, loop wraps, reverse crossings, missing clips, seek and hide.

**Evidence.** In 117 `animevents.cfg` files of local game archives, `AEV_SOUND` holds frame, name, lowest, highest
and chance. `AEV_SOUNDCHAN` has a channel before the name. Read that way, 372 of 379 literal names resolve to a
sound in the archives. [MotionPlaybackTests](../../JediEdit.Tests/MotionPlaybackTests.cs) covers crossings and
[EventSoundsTests](../../JediEdit.Tests/EventSoundsTests.cs) the mix, voice limit, silence, missing sounds and cache eviction during a burst.
`KeyboardAccessTests.AnimationSounds_AreOffUntilChosenAndStopWithThePreview` covers pause and hide. `AEV_FOOTSTEP`
depends on the surface and names starting with `*` on the player model, so neither plays. Listening is unverified.

### AUDIO-14 Sample stream

Use the decoder chosen in [AUDIO-18](#audio-18-decoder-trial) and its four conditions. Extend
`SoundClip`, which ASSET-11 added for playback at a fixed rate.

- [x] Stream PCM blocks with the source rate, channels and decoded sample count.
- [x] Accumulate peak and RMS in the same pass.
- [x] Test silence, known samples, variable bitrate, corruption, a failing source,
  cancellation and a system with no audio device.

**Evidence.** [SoundSamplesTests](../../JediEdit.Tests/SoundSamplesTests.cs) covers these with synthetic clips.
`SoundSamples` reads the rate and channels from the WAV format chunk or the first MP3 frame, because the
decoder only reports the format it was asked for. Resampling also distorts levels: a constant 0.5 peaked
at 0.58 after conversion to 48,000 Hz. The trial clips gave exact counts on Windows and Ubuntu under WSL, where
30 minutes of MP3 took about 2 s and 64 KB beyond the file. No system audio library was loaded.
In the archives of local game installations, 1,042 distinct sounds decoded with the duration that playback uses.
This found valid MP3s of up to 11 frames that the decoder refused because of an ID3v1 tag at the end.
The tag is now left out, which also fixes their playback. An 8-bit WAV reads up to 0.1 dB off.

Use existing staged rename review for AUDIO-05. Keep reference updates
optional and route them through ASSET-12. A numbering gap alone cannot prove
that the game expects another variant.

### AUDIO-01 Waveform and levels

Read one pass of `SoundSamples` and keep only the peaks that the view can show.

- [x] Show the format, duration and levels of the inspected copy.
- [x] Zoom and select a range without opening an audio device.
- [x] Test known peaks, silence, selection boundaries and long clips.

**Evidence.** [SoundWaveformTests](../../JediEdit.Tests/SoundWaveformTests.cs) covers these and switching copies.
`KeyboardAccessTests.AssetInspector_SelectsAndZoomsWaveformByKeyboardAndPointer` checks the window.
The outline holds at most 262,144 buckets, or 2 MB, and merges pairs of buckets when it is full. A
30 minute MP3 took 2.3 s and then has one bucket per 512 frames. Selections are decoded again, so their
levels do not depend on the buckets. All channels share one outline.

### AUDIO-13 Spectrogram

- [ ] Show a linear frequency axis for the selected range.
- [ ] Check a known bin, silence, cancellation and bounded tiles.

### AUDIO-15 Selection playback

- [ ] Seek, play or loop the selection of AUDIO-01 and vary its speed.
- [ ] Check exact boundaries and stop on source changes.

## Conversion and editing

### AUDIO-03 Sound conversion

- [x] Review resampling, downmix and lossy changes before staging.
- [x] Reopen the result and compare its header and decoded duration.
- [x] Test corrupt input and a missing encoder.

**Evidence.** [SoundConversionTests](../../JediEdit.Tests/SoundConversionTests.cs) covers the presets, resampling, lengths,
levels, unusable input and a missing encoder. `AssetAuthoringTests.ConvertedSoundIsStagedUnderItsNewNameAndSaved`
covers staging and saving. The same suite checks discard with and without an independent rename, original
bytes in the saved archive and a reused destination. `KeyboardAccessTests.SoundConversion_ReviewsAndReturnsTheChoice` checks the window. On
Windows, 1,891 sampled game sounds were converted to the other format with equal lengths and no failures. The same
build encoded synthetic tones on Ubuntu under WSL with the LAME package of the system. Without the library, MP3
reports it and WAV still works. Sounds with more than two channels are refused. Conversion stays in memory, up to
64 MiB. Listening to converted sounds and macOS are unverified.

### AUDIO-08 Clip editing

- [ ] Preview trim, edge-silence removal, fades, loop bounds and peak normalization.
- [ ] Check exact boundaries, silence, clipping prevention, undo and cancel.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-03 | Done | M | ASSET-05, AUDIO-19, AUDIO-14 | Convert WAV and MP3 using the approved encoder and destination presets. Show resampling, downmix and lossy changes before staging. Reopen to verify headers and decoded duration. Test corrupt input and a missing encoder. |
| AUDIO-08 | Ready | M | AUDIO-01, AUDIO-03 | Preview trim, edge-silence removal, fades, loop bounds and peak normalization on one clip. Use half-open sample ranges. Check exact boundaries, silence, clipping prevention, undo and cancel. |
| AUDIO-09 | Blocked | M | AUDIO-03, AUDIO-07, AUDIO-08, ASSET-43 | Review destination, size, collisions and exclusions per file or folder. Stage one validated group per source. Cancel the pending group and keep prior groups. Retry failed inputs without duplicating successes. Reopen mixed outputs. |

For AUDIO-08 start with an editable peak ceiling of −1 dBFS and edge silence
below −60 dBFS for at least 100 ms. Preserve wholly silent input. Do not
rewrite interior pauses. Preview from the original samples and encode once
after confirmation. AUDIO-07 can use the same thresholds as labeled hints.
Calibrate level spread, loop discontinuity and size warnings with named
synthetic boundary cases. No heuristic alone authorizes a change.

### Initial OpenJK presets

Derive defaults from the **destination** and [existing checks](../../Services/AssetFormatCheck.cs).
Verify other profiles separately. Show any lossy re-encoding or channel change
before staging. A changed extension requires review of the new path and references.

| Destination | PCM WAV | MP3 |
| --- | --- | --- |
| Under `music/` | Stereo, 22,050 Hz, 16-byte format block immediately followed by nonempty data | Stereo, 44,100 Hz |
| Elsewhere | Mono, preserve a compatible source rate | Mono or stereo, 44,100 Hz |

Browsing, playback and analysis must leave all bytes unchanged. Keep edits
in memory until the user stages a replacement. Validate the output under
its game path and show warnings without blocking ordinary export. Use
[ASSET-02](asset-authoring.md#asset-02-change-review) for review, default to
loose copies, confirm overwrites and write fresh PK3s atomically.

## References and audits

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-06 | Done | M | EDIT-13, ASSET-42 | Show exact sound uses and profile winners in both directions. Resolve only verified literal names and lists. Label missing, overridden, ambiguous and no-known-use results. Test partial scans, repeated names and stale jumps. |
| AUDIO-20 | Done | M | AUDIO-06 | Export selected sounds with dependent definitions and source identities. List unresolved names. Reopen the bundle and compare every selected member. |
| AUDIO-07 | Ready | M | ASSET-05, AUDIO-05, AUDIO-06, AUDIO-14 | Scan with progress, filters and cancellation. Separate loader and missing-target failures from level, silence, loop, duplicate, size and usage warnings. Test threshold boundaries and skipped or unreadable files. |

### AUDIO-06 Sound references

Build on [EDIT-13](editor-improvements.md#edit-13-reference-occurrences).
Use the ASSET-42 literal ranges and coverage gaps shared with ASSET-12. Read-only search can ship independently. Show skipped
sources and unresolved dynamic names. Never infer safe deletion from zero
matches. ASSET-12 confirms each occurrence and applies accepted document
changes as unsaved text. AUDIO-20 owns export.

- [x] **Assets… → Sound references…** lists the uses of the selected sound, or every literal
  sound name with the copy that it plays.
- [x] Missing, overridden and ambiguous uses are labeled. Sounds without a known use and
  skipped inputs or names have separate views, and partial coverage is always stated.
- [x] **Go to use** selects the exact range in the document and refuses a changed revision.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.Sounds.cs) covers repeated
names, a losing copy, partial scans, filtering, cancellation, unchanged bytes and stale jumps.
`KeyboardAccessTests.Assets_GoToSoundUseByKeyboard` checks the window. Sound set names, ICARUS scripts
and maps are outside the literal scan. UI verification was headless.
The full suite passed 2,737 tests with game files, split into three parallel groups. An earlier
split run had two failures outside this change, in `DiagnosticLocation_HiddenField_EnterJumpsToRawOccurrence`
and `ChangingRendererDuringWatchedReloadKeepsNewAnimationAndRenderer`. Both passed four isolated repeats.

### AUDIO-07 Sound audit

- [ ] Report loader and missing-target failures separately from warnings about levels, silence, loops and size.
- [ ] Test threshold boundaries, cancellation and unreadable files.

### AUDIO-20 Sound bundle

Build on the AUDIO-06 results and the existing [package bundle](../../Services/PackageBundle.cs).

- [x] Export selected sounds with the documents that name them and their source identities.
- [x] List unresolved names beside the bundle.
- [x] Reopen it and compare every selected member.

**Evidence.** [AssetAuthoringTests](../../JediEdit.Tests/AssetAuthoringTests.SoundBundle.cs) covers winning documents, a
sound named with the other extension, staged and unsaved bytes, repeated paths, existing files, cancellation and a
report without local folders. `KeyboardAccessTests.SoundExport_ReviewsFilesAndReturnsTheChoice` checks the review.
Documents that are only in a PK3 opened for the session are not searched.

## Voice packs and contextual previews

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-10 | Blocked | M | AUDIO-05, ASSET-61 | Inspect one verified profile’s voice slots, folders and fallback order. Audition one slot or seeded category and compare packs. Test a fallback cycle, unknown and missing slots. |
| AUDIO-11 | Ready | M | ASSET-11, AUDIO-05 | Audition one profile’s verified saber activation, hum, swing, impact and shutdown with manual controls. Test rapid transitions, missing cues and cleanup on exit. Timed animation and effect events stay separate. |
| AUDIO-12 | Blocked | M | AUDIO-11 | Preview one listener and one source. Label linear distance falloff and stereo panning as approximations. Test centered, left, right and out-of-range stationary and moving sources. |
| AUDIO-21 | Blocked | M | AUDIO-10, ASSET-43 | Import or export one reviewed voice pack. Preserve fallbacks, unknown slots and existing takes. Check collisions, cancellation and lossless reopen. |
| AUDIO-22 | Blocked | M | AUDIO-11, MV-38 | Add verified weapon charge, fire, empty and reload events. Test effect overlap and an interrupted charge without double playback. |
| AUDIO-23 | Blocked | M | AUDIO-11 | Add verified vehicle engine transitions and destruction. Verify crossfades and loop cleanup after switching vehicles. |
| AUDIO-24 | Blocked | M | AUDIO-10, AUDIO-16, MV-38 | Resolve siege announcements and character reactions from verified events. Check slot fallbacks, muted markers and seeks with no stale voices. |
| AUDIO-25 | Blocked | M | AUDIO-12 | Add bounded concurrent voices, relative levels, Doppler and loop transitions. Gate pitch variation on profile evidence. Test repeatability, limits and stationary pitch. |

### AUDIO-11 Saber sounds

- [ ] Audition the verified activation, hum, swing, impact and shutdown sounds of one profile.
- [ ] Test rapid transitions, missing sounds and cleanup.

For animation-triggered audio, AUDIO-16 extends [MV-14](model-viewer-enhancements.md#animation-and-events)
frame dispatch after verifying sound records for the profile. Test skipped
frames, reverse playback and loop boundaries. For effect primitives, use
MV-38's opt-in playback, visible muted markers, seeded selection and bounded
voices. Seeking must not replay old events. Pause, hide and profile changes
must silence active voices. Use the same session controls across previews.
