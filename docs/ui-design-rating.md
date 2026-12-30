# UI design rating guide

Use this guide to review a JediEdit workflow and decide which change would
help users most. Rate the same task before and after each change. Keep the
[UI design guide](ui-design.md) open for screen conventions, theme tokens
and editing invariants.

## Set up a repeatable review

1. **Define success before looking at the design.** Name the user, starting
   state, task and observable finish. For example, a keyboard user selects an
   entry, edits one Form field, checks the change in Raw and returns to Form
   without altering any other value. Record the steps and any wrong turns.
2. **Fix the comparison conditions.** Record the revision and local changes,
   platform, display scale, window size, theme, sample, selection and input
   method. Use the same content, pane widths and scroll positions on both runs.
3. **Exercise the states that can change the outcome.** Start at 1000 × 640,
   shrink to 840 × 540 and try a wide window. Check long labels, dense data
   and empty, busy, dirty, warning and error states where applicable. Start
   with Light, Dark and a tinted theme. Check all themes for a shared style
   change. Record any gaps.
4. **Collect evidence.** Capture the full window for context and a detail
   when needed. Walk the task with pointer and keyboard. Separate observed
   failures from predictions about what a user might find confusing.

From the repository root, these [screenshot commands](../tools/README.md#looking-at-the-ui)
use bundled samples and leave local results under `obj/agent/screenshots/`.
Copy each PNG to a distinct name before the next capture of that view.

```powershell
./tools/screenshot.ps1 -Row sample.efx -View form,raw -Theme dark -Width 1000 -Height 640
./tools/screenshot.ps1 -Row sample.efx -View form,raw -Theme light -Width 840 -Height 540
```

Inspect the images. A successful capture alone says nothing about usability.
Run `dotnet run --project JediEdit.csproj` for focus, interaction, scaling,
motion and OpenGL previews. Headless captures leave 3D viewports empty.
Keep private paths, game files and local captures out of git.

## Rate eight dimensions

For each dimension, cite a visible or reproducible observation and explain
its effect on the task. Record strengths worth preserving alongside defects.

| Dimension | Review question | What to inspect in JediEdit |
| --- | --- | --- |
| 1. Visual appeal · Aesthetics | Does the whole screen look polished and inviting? | Judge the palette, typefaces, composition, imagery and icons together. Check whether the editor and preview feel coordinated and whether accent colours compete with the content. |
| 2. Layout and composition · Structure | Can users see which elements belong together? | Trace label and field alignment, spacing within and between groups, and the balance of grid, editor and preview. Look for wasted space that forces scrolling elsewhere or crowded groups that obscure relationships. |
| 3. Navigation and usability · Usability | Can users find, complete and recover from the task? | Follow the labels on buttons, menus and tabs. Count actions, backtracking and repeated selections. Check whether users can find diagnostics, return to the right entry and cancel safely. Preserve deliberate overwrite confirmations. |
| 4. Visual hierarchy · Clarity | What draws attention first, second and third? | Check heading and body text, size, weight, colour and contrast. Locate the selected entry, edited field, most urgent message and next action. Check whether secondary metadata distracts from them. |
| 5. Consistency · Cohesion | Can users transfer what they learned to another screen? | Compare equivalent controls in two panes or dialogs. Check wording, typography, colours, dimensions, padding, placement and keyboard behaviour. Verify that the same state carries the same meaning throughout. |
| 6. Accessibility and readability · Inclusivity | Can users read, identify and operate every essential control? | Check text size, measured foreground/background contrast, target size, accessible names, focus order and visible focus. Verify that selection, edits and errors remain understandable without colour. Try the task using only the keyboard. |
| 7. Responsiveness and adaptability · Flexibility | Does the task survive resizing and display scaling? | Resize panes and the window. Check wrapping, reachable actions, text and image scaling, preview proportions, clipping and excess gaps. JediEdit targets desktop. Include touch and mobile layouts if the reviewed feature targets them. |
| 8. Attention to detail and polish · Refinement | Do small details hold up as controls change state? | Inspect icon edges, baselines, borders, shadows and corner radii. Try hover, pressed, selected, focused and disabled states. Watch for abrupt jumps, flicker, stale labels and transitions that obscure the result. |

## Score the evidence

Give each assessed dimension one integer from 1 to 10. Choose the band by
user impact. Within a two-point band, use the lower score when the problem
recurs across states or affects the main path, and the higher score when
it is isolated. Cite the deciding observation.

| Score | Meaning | Anchor |
| --- | --- | --- |
| 1–2 | Very poor | A major failure blocks the task or makes its outcome unsafe. Substantial rework is needed. |
| 3–4 | Below average | Several noticeable problems cause repeated errors, detours or reliance on a workaround. |
| 5–6 | Adequate | The task works, but users must spend extra effort scanning, interpreting or adjusting the UI. |
| 7–8 | Good | The main path is clear and reliable. Minor issues remain in specific details or states. |
| 9 | Excellent | Execution holds up across the tested states with only a small, identifiable shortcoming. |
| 10 | Outstanding | The full agreed scope has been verified and no meaningful improvement is evident in this dimension. |

Mark insufficient evidence **Unverified** and explain what check is missing.
Use **N/A** only when a dimension genuinely does not apply, with a reason.
Never substitute zero or assume a pass. If all applicable dimensions are
verified, report their unweighted mean to one decimal place alongside the
individual scores. Compare means only for identical scope and coverage.

Flag blocked tasks, inaccessible essential actions and risks to user data
separately. A high average cannot clear a blocker. Give each defect one ID
and a primary dimension. Adjust another score only for a distinct observed
effect, such as a clipped label also causing selection of the wrong command.

## Improve one issue at a time

1. **Prioritize by consequence.** Address blockers first, then frequent
   friction on common tasks, then cosmetic issues. For equal impact, prefer
   the smaller reversible change. In a review-only task, deliver the findings
   and proposed checks here.
2. **Predict the result.** Specify one change, a pass condition and something
   that must stay intact. For example, if a long entry name hides an action,
   let the name truncate with access to its full text. At minimum width the
   action must remain visible and keyboard reachable, with focus order intact.
3. **Implement within scope.** Follow [repository guidance](../AGENTS.md)
   and [view guidance](../Views/AGENTS.md). Reuse semantic brushes and
   existing controls. Preserve untouched bytes, Form/Raw synchronization,
   save defaults and close prompts. Add regression tests for fixes and
   behaviour changes using fixtures that require no game files.
4. **Repeat the baseline.** Compare captures side by side, replay the steps
   and inspect adjacent screens using the changed control. Re-score against
   the same anchors. Record any regression even when the average improves.
   Keep a change only if its acceptance check passes without introducing
   regressions. Revise or undo your own unsuccessful changes.
5. **Close the iteration.** Run focused tests such as
   `./tools/test.ps1 KeyboardAccessTests` for keyboard changes. Run
   `./tools/test.ps1 -Full` once before finishing code changes. Update the
   [design guide](ui-design.md), [user guide](user-guide.md) and
   [accessibility notes](accessibility.md) where affected. Continue with
   the next in-scope issue while evidence supports a useful change. Stop
   when the agreed checks pass or further progress requires missing evidence
   or a product decision. Document remaining risks.

## Review record

Copy this into the review or owning plan. Use one finding per row and
retain the baseline across iterations. Leave the after column blank for
a review without implementation.

**Workflow and success condition** —

**Revision, environment, sample and steps** —

**States checked, evidence references and coverage gaps** —

| Dimension | Before | After | Deciding evidence and user impact |
| --- | --- | --- | --- |
| Visual appeal | | | |
| Layout and composition | | | |
| Navigation and usability | | | |
| Visual hierarchy | | | |
| Consistency | | | |
| Accessibility and readability | | | |
| Responsiveness and adaptability | | | |
| Attention to detail and polish | | | |
| Mean if verified | | | |

| ID and priority | Dimension and symptom | Proposed change | Acceptance check | Result and decision |
| --- | --- | --- | --- | --- |
| | | | | |

**Blockers, test results, remaining risks and next priority** —
