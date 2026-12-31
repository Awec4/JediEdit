# Audio support

[Plan index](README.md) · [Roadmap](../ROADMAP.md) · [Asset authoring](asset-authoring.md) · [Preview tools](model-viewer-enhancements.md)

The first goal is to hear the exact sound selected in Assets, then audition
sounds from the fields that use them. Today JediEdit can locate sounds, check
WAV and MP3 headers, export files and stage replacements. The effect preview
lists sounds silently. [ASSET-05](asset-authoring.md#asset-05-image-and-sound-checks)
checks loader compatibility from a bounded header read. A successful check
does not guarantee that the full recording decodes or plays in the game.

## Delivery order

1. Evaluate AUDIO-14 decoding independently of ASSET-11 playback. After playback,
   prioritize inline audition (AUDIO-02), comparison (AUDIO-04)
   and sound sets (AUDIO-05). Each can use the same player independently.
2. Investigate conversion (AUDIO-03) and reference coverage (AUDIO-06) in
   parallel with playback. Neither needs an output device. Start
   [MV-38](model-viewer-enhancements.md#effect-inspection) when ASSET-11 and
   MV-29 are complete. It can ship before waveform or editing tools.
3. Build audits and single-file edits before batch repair. Split the larger
   voice, contextual preview and spatial tasks by profile or event type
   before implementation. Leave spectral analysis until basic inspection works.

This plan owns ASSET-11 and AUDIO-01 through AUDIO-16. The asset plan owns
[ASSET-12](asset-authoring.md#split-off-asset-work) for confirmed reference
updates. The viewer plan owns MV-38 for timed effect playback. Record
verification in each owning plan using the [shared checks](README.md#definition-of-done).

The [optional AI audio plugin](ai-audio.md#audio-dependencies) consumes these
tools. Its model trials can run independently. Keep playback, editing and
conversion available without the plugin, a model download or a Python runtime.

## ASSET-11 Inspector playback

| Task | Status | Size | Requires |
| --- | --- | --- | --- |
| ASSET-11 | Proposed | M | none |

Split from ASSET-08. Avalonia supplies no player here. The first candidate
is SoundFlow 1.4.2, previously identified as MIT with native libraries for
Windows, Linux and macOS. It has not been tried in JediEdit.

Before marking Ready

- [ ] Verify package dependencies, licensing and native deployment. Try WAV
      and MP3 on Windows and Linux and startup and playback without an audio
      device. Record the results, decision and any untested platforms.
- [ ] Add the chosen package and native library to the
      [third-party notices](../../THIRD-PARTY-NOTICES.md). Check whether
      decoding works independently of playback. Evaluate encoding separately.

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
| AUDIO-13 | Proposed | M | AUDIO-01 | Choose a frequency scale and window size for a spectrogram linked to the waveform selection. Verify a known tone and silence, cancel on selection change and cap cached data. |
| AUDIO-14 | Proposed | M | — | Choose a bounded device-independent WAV and MP3 decoder shared with ASSET-26. Return metadata, samples, peak and RMS. Test known samples, variable bitrate, truncated frames, cancellation and absent audio hardware. |
| AUDIO-15 | Blocked | S | AUDIO-01, ASSET-11 | Seek, play or loop a waveform selection and vary speed. Check exact boundaries and stop on source changes. |
| AUDIO-16 | Proposed | M | MV-14, ASSET-11 | Dispatch verified AEV_SOUND records using the animation clock. Test skipped frames, reverse, looping, muted markers and missing clips. Seeking and hiding must leave no lingering voices. |

Use existing staged rename review for AUDIO-05. Keep reference updates
optional and route them through ASSET-12. A numbering gap alone cannot prove
that the game expects another variant.

## Conversion and editing

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-03 | Proposed | M | ASSET-05 | Select and license an encoder. Convert between WAV and MP3, resample and downmix. Offer **Fix compatibility** with a destination-based preset and an output summary. Reopen generated files, check headers and decoded duration, and test unavailable encoders and malformed input. |
| AUDIO-08 | Proposed | M | AUDIO-01, AUDIO-03 | Preview trims, leading and trailing silence removal, fades, loop boundaries and normalization. Choose level targets and silence thresholds before implementation. Test exact sample ranges, silent input, clipping protection and cancel. |
| AUDIO-09 | Proposed | M | AUDIO-03, AUDIO-07, AUDIO-08 | Apply reviewed conversions and repairs to selected files or directories. Show destination, size, conflicts and skipped files before staging. Define cancellation and retry behavior. Test duplicate paths, mixed valid and corrupt inputs, partial failure and reopening the saved output. |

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
| AUDIO-06 | Proposed | M | EDIT-13, ASSET-42 | Define covered formats and sound lookup rules. List exact uses, missing targets, overrides and sounds with no known uses. Navigate both ways and export selected sounds with dependent definitions. Test repeated tokens, sound lists, ambiguous names, incomplete scans and a reopened bundle. |
| AUDIO-07 | Proposed | M | ASSET-05, AUDIO-05, AUDIO-06 | Scan a profile with progress, cancellation and filters. Separate loader failures and missing references from possible clipping, excess silence, loop clicks, inconsistent set levels, duplicate content, large files and unknown usage. Calibrate thresholds on synthetic fixtures and verify skipped or unreadable files are reported. |

Build on [EDIT-13](editor-improvements.md#edit-13-reference-occurrences).
Use ASSET-42 for the shared coverage agreement with ASSET-12 before
implementing AUDIO-06. Read-only search can ship independently. Show skipped
sources and unresolved dynamic names. Never infer safe deletion from zero
matches. ASSET-12 owns confirmation per occurrence and the decision about
staging versus unsaved text.

## Voice packs and contextual previews

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AUDIO-10 | Proposed | L | AUDIO-05 | Verify one profile's `sounds.cfg`, voice folders, slots and fallback order before enabling writes. List missing slots, audition individual or random category sounds and compare packs. Then import and export a pack. Test fallback cycles, missing files and lossless reopen. |
| AUDIO-11 | Proposed | L | ASSET-11, AUDIO-05, MV-14, MV-38, AUDIO-16 | Start with saber activation, hum, swings, impacts and shutdown. Extend to weapon charge, fire, empty and reload, vehicle engine transitions and destruction, siege announcements and character reactions. Verify each event mapping per profile. Test rapid transitions, absent cues and stopping loops when leaving preview. |
| AUDIO-12 | Proposed | L | AUDIO-11 | Move a listener and sources in a preview scene. Model attenuation, stereo positioning, Doppler, relative levels, concurrent voices and loop transitions. Enable pitch variation only where supported. Test stationary and moving sources, voice limits and repeatable results. Label approximations until compared with the game. |

For animation-triggered audio, AUDIO-16 extends [MV-14](model-viewer-enhancements.md#animation-and-events)
frame dispatch after verifying sound records for the profile. Test skipped
frames, reverse playback and loop boundaries. For effect primitives, use
MV-38's opt-in playback, visible muted markers, seeded selection and bounded
voices. Seeking must not replay old events. Pause, hide and profile changes
must silence active voices. Use the same session controls across previews.
