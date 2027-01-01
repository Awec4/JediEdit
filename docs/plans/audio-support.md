# Audio support

[Plan index](README.md) · [Roadmap](../ROADMAP.md) · [Asset authoring](asset-authoring.md) · [Preview tools](model-viewer-enhancements.md)

The first goal is to hear the exact sound selected in Assets, then audition
sounds from the fields that use them. Today JediEdit can locate sounds, check
WAV and MP3 headers, export files and stage replacements. The effect preview
lists sounds silently. [ASSET-05](asset-authoring.md#asset-05-image-and-sound-checks)
checks loader compatibility from a bounded header read. A successful check
does not guarantee that the full recording decodes or plays in the game.

## Delivery order

1. Run AUDIO-17, AUDIO-18 and AUDIO-19 independently. A library may pass
   one trial and fail another. Record a decision per capability. Keep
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
| AUDIO-17 | Ready | M | — | Verify device playback, licensing and native deployment on Windows and Linux. |
| AUDIO-18 | Ready | S | — | Compare bounded WAV and MP3 decoding without audio hardware. |
| AUDIO-19 | Ready | S | ASSET-05 | Test an encoder for destination presets, distribution terms and failure isolation. |

Use temporary harnesses and synthetic speech-free clips. Record pinned versions,
transitive and native dependencies, license and redistribution requirements,
OS, architecture, results and untested cases. Record a go/no-go per trial.
A negative result keeps the consumer blocked until an alternative passes.
Add the chosen library and native components to the
[notices](../../THIRD-PARTY-NOTICES.md) before promoting integration.

### AUDIO-17 Playback trial

Start with SoundFlow 1.4.2 as an unverified candidate. Exercise WAV and MP3
startup, explicit play, stop, rapid switching and release in a published build
on Windows and Linux. Disconnect output and start with no device. A crash,
missing runtime or failure to release a device rules out that configuration.
Record actual listening separately. Do not require hardware for automated tests.

### AUDIO-18 Decoder trial

Feed known samples, variable-bitrate MP3, truncated frames and an oversized
declared duration into a device-free stream reader. Measure peak memory at
two durations with the same buffer size. Require bounded streaming, stable
sample count and levels, cancellation and no device initialization. Record
any delay or padding correction before selecting a decoder.

### AUDIO-19 Encoder trial

Use the [destination presets](#initial-openjk-presets) and synthetic PCM.
Check mono and stereo, resampling, malformed input, missing encoder and an
interrupted write in a temporary directory. Reopen independently and record
duration error, headers and deployment terms. No tool or package is selected
until these checks pass.

## ASSET-11 Inspector playback

| Task | Status | Size | Requires |
| --- | --- | --- | --- |
| ASSET-11 | Blocked | M | AUDIO-17 |

Use the verified playback configuration. If playback needs a separate decoder,
reuse the chosen stream reader and record that dependency before promotion.

First usable version

- [ ] Provide keyboard-accessible play, stop, position and volume in the
      inspector. Start only on request. Use the selected loose file, exact
      PK3 member or staged replacement, even when another copy wins.
- [ ] Separate source reading, decoding and device output. Keep work off the
      UI thread, bound buffering and cancel stale loads. Stop and release
      resources on selection change, hide, close or profile switch.
- [ ] Test synthetic WAV and MP3 clips with a fake output and clock. Cover
      end of stream, rapid switching, duplicate member names, a corrupt
      stream and device loss. Keep inspection, export and replacement
      available when playback fails. Record actual listening checks separately.

## Inspection and comparison

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-01 | Blocked | M | AUDIO-14 | Show duration, encoding, sample rate, channels, bitrate where known, peak and RMS levels. Zoom and select a waveform range without an output device. Test known peaks, silence, selection boundaries and long clips with bounded memory. |
| AUDIO-02 | Blocked | S | ASSET-11 | Add play and stop beside `soundRef` fields. Resolve the profile winner and show its source. Test a missing reference, keyboard use and switching fields without committing text or dirtying the form. |
| AUDIO-04 | Blocked | S | ASSET-11 | Switch between original and staged audio or winning and shadowed copies at the same elapsed time and volume. Label both sources. Test a shorter replacement, end of clip and discarding the staged version during playback. |
| AUDIO-05 | Blocked | M | ASSET-11 | Group numbered variants by directory, stem and suffix. Audition sequentially or randomly at a chosen interval. Compare levels and durations, flag gaps and identical recordings, and review batch renames. Test padded numbers, unrelated digits, collisions and seeded repeats. |
| AUDIO-13 | Blocked | M | AUDIO-01 | Use a linear frequency axis and 1024-sample Hann windows at 50% overlap for the selected range. Check a known bin and silence. Cancel on change and bound cached tiles. |
| AUDIO-14 | Blocked | M | AUDIO-18 | Stream normalized PCM blocks with rate, channels and sample counts. Accumulate peak and RMS in one pass for ASSET-26 and waveform analysis. Test silence, known samples, variable bitrate, corruption, cancellation and no device. |
| AUDIO-15 | Blocked | S | AUDIO-01, ASSET-11 | Seek, play or loop a waveform selection and vary speed. Check exact boundaries and stop on source changes. |
| AUDIO-16 | Blocked | M | MV-14, ASSET-11 | Verify one profile’s AEV_SOUND mapping. Dispatch each forward crossing once, including skipped frames and loop wraps. Mark muted and reverse crossings silently. Test missing clips, seek and hide. |

Use existing staged rename review for AUDIO-05. Keep reference updates
optional and route them through ASSET-12. A numbering gap alone cannot prove
that the game expects another variant.

## Conversion and editing

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-03 | Blocked | M | ASSET-05, AUDIO-19, AUDIO-14 | Convert WAV and MP3 using the approved encoder and destination presets. Show resampling, downmix and lossy changes before staging. Reopen to verify headers and decoded duration. Test corrupt input and a missing encoder. |
| AUDIO-08 | Blocked | M | AUDIO-01, AUDIO-03 | Preview trim, edge-silence removal, fades, loop bounds and peak normalization on one clip. Use half-open sample ranges. Check exact boundaries, silence, clipping prevention, undo and cancel. |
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
| AUDIO-06 | Ready | M | EDIT-13, ASSET-42 | Show exact sound uses and profile winners in both directions. Resolve only verified literal names and lists. Label missing, overridden, ambiguous and no-known-use results. Test partial scans, repeated names and stale jumps. |
| AUDIO-20 | Blocked | M | AUDIO-06 | Export selected sounds with dependent definitions and source identities. List unresolved names. Reopen the bundle and compare every selected member. |
| AUDIO-07 | Blocked | M | ASSET-05, AUDIO-05, AUDIO-06, AUDIO-14 | Scan with progress, filters and cancellation. Separate loader and missing-target failures from level, silence, loop, duplicate, size and usage warnings. Test threshold boundaries and skipped or unreadable files. |

### AUDIO-06 Sound references

Build on [EDIT-13](editor-improvements.md#edit-13-reference-occurrences).
Use the ASSET-42 literal ranges and coverage gaps shared with ASSET-12. Read-only search can ship independently. Show skipped
sources and unresolved dynamic names. Never infer safe deletion from zero
matches. ASSET-12 confirms each occurrence and applies accepted document
changes as unsaved text. AUDIO-20 owns export.

## Voice packs and contextual previews

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-10 | Blocked | M | AUDIO-05, ASSET-61 | Inspect one verified profile’s voice slots, folders and fallback order. Audition one slot or seeded category and compare packs. Test a fallback cycle, unknown and missing slots. |
| AUDIO-11 | Blocked | M | ASSET-11, AUDIO-05 | Audition one profile’s verified saber activation, hum, swing, impact and shutdown with manual controls. Test rapid transitions, missing cues and cleanup on exit. Timed animation and effect events stay separate. |
| AUDIO-12 | Blocked | M | AUDIO-11 | Preview one listener and one source. Label linear distance falloff and stereo panning as approximations. Test centered, left, right and out-of-range stationary and moving sources. |
| AUDIO-21 | Blocked | M | AUDIO-10, ASSET-43 | Import or export one reviewed voice pack. Preserve fallbacks, unknown slots and existing takes. Check collisions, cancellation and lossless reopen. |
| AUDIO-22 | Blocked | M | AUDIO-11, MV-38 | Add verified weapon charge, fire, empty and reload events. Test effect overlap and an interrupted charge without double playback. |
| AUDIO-23 | Blocked | M | AUDIO-11 | Add verified vehicle engine transitions and destruction. Verify crossfades and loop cleanup after switching vehicles. |
| AUDIO-24 | Blocked | M | AUDIO-10, AUDIO-16, MV-38 | Resolve siege announcements and character reactions from verified events. Check slot fallbacks, muted markers and seeks with no stale voices. |
| AUDIO-25 | Blocked | M | AUDIO-12 | Add bounded concurrent voices, relative levels, Doppler and loop transitions. Gate pitch variation on profile evidence. Test repeatability, limits and stationary pitch. |

For animation-triggered audio, AUDIO-16 extends [MV-14](model-viewer-enhancements.md#animation-and-events)
frame dispatch after verifying sound records for the profile. Test skipped
frames, reverse playback and loop boundaries. For effect primitives, use
MV-38's opt-in playback, visible muted markers, seeded selection and bounded
voices. Seeking must not replay old events. Pause, hide and profile changes
must silence active voices. Use the same session controls across previews.
