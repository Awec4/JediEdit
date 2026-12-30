# UI design rating guide

Review one workflow against the [screen conventions](ui-design.md). Decide
what helps users most and repeat the same checks after a change. Check the
[plan index](plans/README.md) first for existing work and acceptance criteria.

## Choose the review

| | Quick | Full |
| --- | --- | --- |
| Use for | Local changes to one task | New workflows, redesigns or shared controls |
| Coverage | One task, affected states and dimensions | All affected tasks, states and applicable dimensions |
| Window | Default 1000 × 640 and minimum 840 × 540 | Add wide 1920 × 1080 and resize the panes |
| Display scale | Record current scale | Sample 100%, 150% and 200% where supported |
| Appearance | Light and Dark | Add a tinted theme such as Dwarf |
| Input | Pointer and keyboard-only pass | Add relevant assistive technology checks |

Expand to a full review if saving, recovery, shared styles, keyboard navigation,
accessibility or multiple screens are affected. In either mode check affected
contrast pairs in **all nine themes**. Render shared style changes in all nine.
Vary one condition at a time where practical. Pick combinations likely to expose
problems and record gaps. Window sizes are Avalonia logical units. Record the
physical display resolution separately when testing scaling.

## Set up a repeatable review

Name the user, starting state and observable finish. Choose a task or adapt one.

| Task | Success condition |
| --- | --- |
| Browse | Find a named entry and identify its source. |
| Edit | Change one Form field, check Raw and return with other values intact. |
| Validate | Locate an invalid value, correct it and see the error clear. |
| Recover | Undo or revert a change and verify the value and file state. |
| Compare | Identify the winner and inspect a shadowed copy. |
| Save | Write a copy, verify its contents and confirm the original is unchanged. |
| Preview | Inspect the selection and return to the same editing context. |

Record revision and local changes, platform, sample, selection, input, theme,
size and scale. Match pane widths and scroll positions before and after.
Count relevant actions, backtracking, tab switches, scrolling and lost focus
or selection. Preserve deliberate confirmations.

From the repository root, [capture the bundled samples](../tools/README.md#looking-at-the-ui).

```powershell
./tools/screenshot.ps1 -Row sample.efx -View form,raw -Theme dark -Width 1000 -Height 640
./tools/screenshot.ps1 -Row gfx/sample/spark -View form -Theme light -Width 840 -Height 540
```

These show different tasks. For comparisons repeat the same row and view.
Rename each PNG in `obj/agent/screenshots/` before capturing that view again.
Keep captures, private paths and game files out of git.

| State | How to reach it | Screenshot enough? |
| --- | --- | --- |
| Empty | Start without a profile or filter out every row. | Layout only |
| Selected | Use either sample above. The shader row uses the material name. | Layout only |
| Dense or long | Load a disposable shader with many uniquely named materials, long paths and repeated stages. | Clipping only |
| Edited or reverted | Change a Form value and type the original back. Then commit a new change and use Undo. | No |
| Unsaved | Commit an edit, reselect the entry and check Changed only and Compare changes. | No |
| Warning or error | Load a fixture with a missing reference or enter an invalid number. Check the reported issue and correct it. | No |
| Override | Load two test PK3s with different content at the same internal path. Compare the copies. | Labels only |
| Busy | Use a delayed test load. Check disabled controls and recovery after completion. | No |
| Cancel or failure | Cancel a save or close prompt. Simulate a failed write with a test double. Verify pending edits survive both paths. | No |
| Focus or preview | Tab through the task, operate controls and return from dialogs. Play the preview. | No |

Run `dotnet run --project JediEdit.csproj` for interaction, motion, scaling
and OpenGL. Headless captures leave 3D viewports empty and cannot perform edits.
Use disposable copies for write checks. If a fixture or test hook is unavailable,
record the missing check.

## Rate eight dimensions

Give each finding one primary dimension. Affect another rating only for a
distinct observed consequence. Record strengths worth preserving too.

| Dimension | What to check |
| --- | --- |
| Layout and composition | Alignment, spacing, grouping and usable space for the grid, editor and preview. |
| Navigation and usability | Command discovery, labels, detours and return to the correct entry. |
| Edit safety and feedback | Edited versus invalid fields, unsaved files, Form/Raw agreement, winner versus shadowed source, save destination, copy versus overwrite, cancellation and recovery. |
| Visual hierarchy | Which selection, message and action stand out first? Does metadata compete with them? |
| Consistency | Compare wording, control placement, state meanings and keyboard behaviour across panes. |
| Accessibility and readability | Apply the checks below to essential information and actions. |
| Responsiveness and adaptability | Resize and scale. Check wrapping, clipping, reachable commands and preview proportions. |
| Visual quality and polish | Palette, typography, composition, icons, baselines, borders and transitions across hover, press, selection and disabled states. |

For example, misaligned fields belong to Layout, a command lost on resize to
Responsiveness and an unclear save target to Edit safety. Record a screenshot
for appearance, measurements for size or contrast, a walkthrough for operation
and tests for repeatable behaviour. Separate observed user errors from predicted
confusion. A screenshot cannot establish that users missed a command.

### Accessibility checks

Use these desktop targets adapted from WCAG 2.2. Record the control, state,
theme, foreground, actual background and measured result.

- [Text](https://www.w3.org/TR/WCAG22/#contrast-minimum) needs **4.5:1**,
  or **3:1** for large text (at least 18 pt regular or 14 pt bold).
- [Essential control and state graphics](https://www.w3.org/TR/WCAG22/#non-text-contrast)
  need **3:1** against adjacent colours. Test active states including focus.
- [Pointer targets](https://www.w3.org/TR/WCAG22/#target-size-minimum)
  should have a **24 × 24 logical unit** hit area or larger. Document any
  applicable exception, such as sufficient spacing around a smaller target.
- Check readable text, meaningful accessible names, logical focus order,
  visible unobscured focus, keyboard access and state cues independent of colour.

Automate checks of known pairs across [all palettes](../Themes/Themes).
Confirm actual usage, opacity and backgrounds in the rendered control before
reporting a palette risk as a UI failure. Compare unrounded ratios.

## Score the evidence

Rate each assessed dimension using its most consequential demonstrated
weakness. Cite the deciding observation. A cosmetic defect alone rarely
warrants level 1. Compare individual ratings only for matching coverage.

| Level | Anchor |
| --- | --- |
| 1 · Critical | The task is blocked, data is at risk or essential information is inaccessible. |
| 2 · Poor | Substantial or recurring problems cause errors, workarounds or serious uncertainty. |
| 3 · Adequate | The task works with noticeable extra effort or interpretation. |
| 4 · Good | Minor, isolated shortcomings remain. |
| 5 · Excellent | Positive checks across the agreed scope show no meaningful shortcoming. |

Use **Unverified** when evidence is insufficient and name the missing check.
Use **N/A** only with a reason. Never average ratings. Assign each finding
a separate severity for prioritisation.

- **Blocker** prevents completion, denies essential access or risks data loss.
- **Major** causes significant errors, confusion or repeated workarounds.
- **Moderate** adds measurable friction or substantially reduces clarity.
- **Minor** affects an isolated detail or causes a small inconvenience.

## Improve one issue at a time

1. Address blockers first, then frequent friction and cosmetic issues. Give
   each finding a local ID and link its owning task. Reuse
   [EDIT-04](plans/editor-improvements.md#edit-04-field-and-file-state) for
   field/file state and header contrast, [PLAT-03](plans/platform-maintenance.md)
   for broader themed control checks.
2. Specify a change, observable pass condition and behaviour to preserve.
   For review-only work, report findings and proposed checks here.
3. For implementation follow [repository](../AGENTS.md) and
   [view guidance](../Views/AGENTS.md). Repeat the baseline and check adjacent
   screens sharing the control.
4. Check for regressions in focus, selection, scroll position, shortcuts,
   validation, Form/Raw sync, untouched bytes and save or close safeguards.
   Record failures even if a rating improves. Accept the change only when
   checks pass. Record verified outcomes in the owning plan.

## Worked example

**R-01 · Responsiveness · Provisional level 3 · Moderate**

At 840 × 540 in Light, select `gfx/sample/spark` and open Form. The ribbon
uses three rows, about 114 of 540 logical units. Less room remains for fields.
Extra scrolling is a prediction. Count scroll actions needed to reach
Polygon offset at default and minimum size from the top of General.
Leave task impact **Unverified** until this check confirms the rating
and severity or gives reason to revise them.

**Proposed check** — Fit commands in at most two rows at minimum width.
Verify every command remains keyboard reachable and Save and Overwrite
remain distinct. Record the clipped Origin value separately as R-02.

## Review record

**Workflow, success condition and review mode** —

**Revision, environment, fixtures and reproduction steps** —

**States checked, evidence references and gaps** —

| Dimension | Before | After | Deciding evidence and impact |
| --- | --- | --- | --- |
| | | | |

| ID | Severity | Finding | Proposed change and pass condition | Plan | Result |
| --- | --- | --- | --- | --- | --- |
| | | | | | |

**Strengths to preserve, blockers, regressions and test results** —

**Decision, remaining risks and next priority** —

Include only assessed dimensions for a quick review. Account for every
dimension in a full review. Leave After blank for review-only work.
