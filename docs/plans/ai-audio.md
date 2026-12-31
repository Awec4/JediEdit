# Optional AI audio plugin

[Plan index](README.md) · [Roadmap](../ROADMAP.md) · [Audio support](audio-support.md)

Generate short sound effects and dialogue locally from a prompt or an
authorized reference recording. Let the user audition alternatives and
choose exactly which clip enters the project. AIA-01 is the only Ready task.
No provider has been selected or benchmarked in JediEdit.

## Delivery order

1. Run AIA-01 independently of the audio player. Make a separate decision
   for sound effects and speech so a poor result in one area does not stall the other.
2. Build the worker connection and queue with a fake provider. Connect the
   first viable model from a user-configured local installation. Managed
   downloads can follow.
3. For the first integrated release, generate a short effect from text,
   vary a selected clip, compare results and stage one replacement. Develop
   reference dialogue independently using the same review workflow.
4. Add presets and numbered sets, then expand to voice packs, regional
   edits and additional devices where the trials support them.

## AIA-01 Local inference benchmarks

| Task | Status | Size | Requires |
| --- | --- | --- | --- |
| AIA-01 | Ready | M | none |

Run a standalone experiment. Keep weights, environments, reference clips
and generated files outside the repository. Do not add runtime dependencies
to JediEdit. Start with [Stable Audio 3 Small-SFX](https://huggingface.co/stabilityai/stable-audio-3-small-sfx)
and [Qwen3-TTS 0.6B Base](https://huggingface.co/Qwen/Qwen3-TTS-12Hz-0.6B-Base).
Use the [sound editing guide](https://github.com/Stability-AI/stable-audio-3/blob/main/docs/guides/prompting.md)
and [speech examples](https://github.com/QwenLM/Qwen3-TTS) to identify
supported inputs. Verify actual checkpoint capabilities before exposing controls.

- [ ] Record exact model and runtime revisions, download and installed sizes,
      license terms, redistribution constraints and required notices separately
      for code and weights. Document any account or network requirement during setup.
- [ ] Generate a two-second impact from text and three variations of a
      synthetic impact at low and high reference influence. Compare the attack,
      tail, audible differences, duration and clipping. Repeat a fixed seed.
- [ ] Use a consenting speaker's clean recording and transcript to generate
      two new lines, including a proper name. Compare intelligibility,
      pronunciation and speaker consistency. Check whether the reference
      words leak into the output. Record any limits on expressive delivery.
- [ ] Start with Windows CPU and NVIDIA CUDA where available. Record OS,
      device, cold start, three warm generation times per case, peak RAM and
      VRAM, output format and failures. Retry with networking disabled after
      installation. Record unavailable configurations as untested.
- [ ] Record results here by provider. Recommend proceeding only for modes
      that run offline, yield decodable clips and pass listening review for
      the intended use. Report measured wait times and whether they suit
      interactive or queued use. A documented rejection also completes the trial.

## First integrated release

The first sound workflow uses AIA-02, AIA-04, AIA-05, AIA-06 and AIA-10.
Test the review path with synthetic candidates while model work proceeds.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AIA-02 | Blocked | M | AIA-01 | Launch a configured local worker and negotiate protocol version, modes, limits and devices. Test a missing runtime, incompatible version, malformed response and worker exit. The editor must remain usable. |
| AIA-04 | Blocked | M | AIA-02 | Queue jobs with progress, cancel, retry and idle shutdown. Start with one active job. Test cancellation during load and inference, a hung process, device exhaustion and late results after switching profiles. |
| AIA-05 | Blocked | M | AIA-04 | Generate temporary sound effects from a prompt, duration, count and optional seed. Enforce provider limits and show actual duration. Test an empty prompt, excessive count and a partial result. |
| AIA-06 | Blocked | M | AIA-05 | Generate variations from the exact selected loose file, PK3 member or staged clip. Offer a prompt and reference strength where supported. Test shadowed copies, an unreadable reference and reusing a candidate without changing the original. |
| AIA-10 | Blocked | M | AIA-04, ASSET-11, AUDIO-03, AUDIO-04 | Audition, compare, convert and explicitly export, add or stage one candidate. Test the review workflow below with fake output, including a rejected clip and a canceled save. |

### Dialogue and sound sets

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AIA-08 | Blocked | M | AIA-04 | Generate new dialogue from an authorized recording, transcript where required, target text and language. Offer delivery controls only when supported. Test missing consent, mismatched inputs, unsupported languages and rejection of a take. Use AIA-10 for project changes. |
| AIA-09 | Blocked | S | AIA-04 | Offer opt-in local history and reusable presets with model revision, prompt, seed and settings. Test rerunning with a missing model or reference and clearing history. Flag differences across devices or revisions that can affect repeatability. |
| AIA-11 | Blocked | M | AIA-06, AIA-10, AUDIO-05 | Generate numbered sets with consistent settings. Audition in sequence or at random, lock accepted takes and regenerate selected gaps. Test padded names, destination collisions, cancellation and retry without replacing approved takes. |

## Optional extensions

Keep user-configured local installations as the first release path. The worker
and review flow can ship without managed downloads. AIA-03 is a local manifest
preview only. Before AIA-15, the maintainer must choose whether JediEdit will
offer managed installs at all and approve the distribution source and terms.
If declined, keep manual installation and close the installer follow-ups.

| Task | Status | Size | Requires | Deliverable and acceptance check |
| --- | --- | --- | --- | --- |
| AIA-03 | Blocked | S | AIA-02 | Read a versioned local manifest for an isolated runtime and model. Show source, license, size and device requirements offline. Reject unsupported versions and unapproved sources without downloading. |
| AIA-07 | Blocked | M | AIA-04 | Evaluate the local VoiceDesign candidate on three original lines. Compare identity across lines. Save a chosen profile only by explicit action. Test unavailable controls, deletion and an unsupported provider. |
| AIA-12 | Blocked | M | AIA-08, AIA-10, AUDIO-10 | Assign one authorized reference voice and a script to verified dialogue slots. Review and retry per slot. Preserve accepted takes, fallbacks and nonverbal slots marked for manual review. |
| AIA-13 | Blocked | M | AIA-06, AIA-10, AUDIO-01, AUDIO-08 | Trial inpainting inside one selected sample range. Compare both joins. Assert exact samples outside it before encoding and reject invalid ranges or unsupported modes. |
| AIA-14 | Blocked | M | AIA-01, AIA-02, AIA-04 | Repeat the benchmark on Linux with one candidate chosen from the measurements. Check explicit device selection, unavailable acceleration and consent before CPU fallback. |
| AIA-15 | Blocked | M | AIA-03, pending distribution decision | With explicit consent, install an approved runtime and model from the previewed manifest. Test failed integrity checks, interrupted transfers, low space and offline restart. |
| AIA-16 | Blocked | M | AIA-15 | Upgrade or remove a managed installation. Restore the previous runnable version on failure. Preserve manually installed runtimes and user takes. |
| AIA-17 | Blocked | S | AIA-12, AIA-07 | Select a saved designed voice for dialogue slots. Recheck identity after retry and refuse an unavailable profile without overwriting takes. |
| AIA-18 | Blocked | S | AIA-12, AUDIO-21 | Publish reviewed slots through the pack exporter. Reopen and compare fallbacks, accepted takes and unchanged nonverbal slots. |
| AIA-19 | Blocked | M | AIA-13 | Evaluate continuation and ambient loop joins independently. Compare untouched source samples, loop seams and cancellation. Disable unsupported modes. |
| AIA-20 | Blocked | M | AIA-01, AIA-02, AIA-04 | Repeat the device benchmark on Apple Silicon. Record memory, latency, quality and unavailable paths separately from Linux. |
| AIA-21 | Blocked | M | AIA-14 | Add one additional provider or accelerator only if supported by a measured result. Reuse the worker protocol, isolate optional dependencies and verify failure and explicit fallback. |

## Audio dependencies

The [audio plan](audio-support.md) owns the shared tools. These dependencies
run in one direction. Ordinary audio work must remain independent of AI.

| Workflow | Integration boundary |
| --- | --- |
| First review | [ASSET-11](audio-support.md#asset-11-inspector-playback) plays candidates. [AUDIO-04](audio-support.md#inspection-and-comparison) compares temporary takes against the original before staging. [AUDIO-03](audio-support.md#conversion-and-editing) converts for the destination. Recheck the resulting file with [ASSET-05](asset-authoring.md#asset-05-image-and-sound-checks). |
| Reference selection | Allow whole clips first. AUDIO-01 adds waveform regions, AUDIO-02 adds an entry point at a sound field and AUDIO-06 shows affected uses. Route optional rename updates through [ASSET-12](asset-authoring.md#split-off-asset-work). |
| Sets and packs | AUDIO-05 supplies grouping for AIA-11. [AUDIO-10](audio-support.md#voice-packs-and-contextual-previews) supplies slots and fallbacks for AIA-12. AUDIO-21 handles AIA-18 pack publication. AUDIO-07 adds profile audits, AUDIO-08 adds trimming and leveling, and AUDIO-09 adds batch conversion and repair. |
| In-game context | Use AUDIO-11 for contextual audition and [MV-38](model-viewer-enhancements.md#effect-inspection) for synchronized effect events once available. Neither blocks standalone generation or review. |

## Worker and data boundaries

Keep the integration narrow. The [desktop application](../architecture.md)
owns the UI, asset resolution, playback and saves. Evaluate Python and
PyTorch in a separate worker using versioned JSON over standard input and
output. Reserve standard error for bounded diagnostics. A general plugin
host and remote inference are outside this plan.

- Start only on explicit use. With the plugin absent or disabled, start no
  worker, install nothing and make no network requests for AI. Keep generation
  offline after setup. Report missing local files instead of fetching them.
- Pass only the selected reference and job parameters. Use a private job
  directory and opaque job IDs. Never pass archive write access or accept a
  worker-selected project destination. Process separation alone does not
  sandbox an executable. Run only explicitly configured, trusted workers.
- Require permission to use the recording and consent for voice replication.
  Never train on a profile. Keep reference audio, transcripts and speaker
  embeddings temporary unless the user explicitly saves them. Exclude these
  and prompts from routine logs, diagnostic exports and game packages.

## Review workflow

1. Validate job identity, output location, byte and duration limits, channels
   and decodability before playback. Discard stale, corrupt or oversized output.
2. Compare takes at matched playback volume. Offer regeneration, independent
   export, adding a new asset or staging a replacement. Show destination,
   format changes, conflicts and loader warnings before approval.
3. Copy approved bytes into editor-owned storage before clearing temporary
   files. Use [ASSET-02](asset-authoring.md#asset-02-change-review) for change
   review. Preserve loose-copy defaults, overwrite confirmation and atomic
   creation of fresh PK3s. Never modify the source archive.
4. Verify discard, crash recovery and shutdown clean up temporary files
   without invalidating staged audio. Reopen the saved result and check
   untouched members byte for byte.

Follow the [shared checks](README.md#definition-of-done). Use TestApp,
synthetic clips, a fake worker and fake output for automated tests. They
must run without game files, model downloads, Python, a GPU or an audio
device. Record real-model listening and hardware checks separately.
