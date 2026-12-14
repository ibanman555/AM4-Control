# AM4 Parameter Mapper 0.2.10 for Windows x64

Private development review. Windows downloads remain on hold. This directory builds the standalone mapper. The Stream Deck plugin, editor worker, router, production downloads and website have no runtime dependency on it.

## Why this exists

The 0.2.0 executable delegated its form to an unsigned PowerShell script. Its locally built smoke test missed the signature policy applied to downloaded files. The new desktop mapper uses a compiled WinForms application, a dedicated MTA worker for UI Automation and the existing physical MIDI engine in one process. It ships no scripts or script runtime, has no PowerShell invocation and makes no changes to execution policy, security software or trust. The launcher in ../mapper/Program.cs and the scripts in that directory are retained solely for historical tests. The plugin still uses its own separate worker.

The shared Session.cs retains the port selection, USB guard, observation history, command lookup and async capture. Desktop uses ProbeTraffic for its probe state and Evidence.Authorize for writes from the existing 13,572-entry catalog. Desktop starts with both physical ports closed. The mute and scratch-preset acknowledgement and firmware field must be set before a scan. Stop does not interrupt a restoration in progress. The app cannot rebuild scratch preset contents after changing blocks. Always reload without saving. See START-HERE.txt.

The checkpoint directory is separate from older builds. Resume and Retry validate the original scope including the model, page and channel. Review exports require a unique address and evidence of direct feedback and restoration. Missing controls, ambiguous menus or failed confirmation can stop discovery or leave gaps. No hardware acceptance is implied.

## 0.2.10 Final Edit readback

One 0.2.8 recording shows a physical reversal to 3.00 dB and a display reply at AMP 58/8 before Edit selection validation stopped the scan. The mapper now saves that physical result before reading Edit. After hardware confirmation only, it can retry up to six incomplete selection snapshots within the existing bounded wait. It issues no command to restore a second time. It requires two consecutive complete matching snapshots with the same live control, layout, and original value. A changed context or a replaced control stops verification immediately. If confirmation cannot be recovered, discard the muted scratch edits without saving. A hardware response alone never qualifies.

## 0.2.9 AMP switch verification

Use **Test AMP switches** on one saved disposable AMP in FX Edit with physical outputs muted. The short run checks GEQ Off / On and Extras Out Boost on the current model, then returns to the starting page on normal completion. It opens the physical MIDI ports. It never enters TYPE, changes the model, or replaces a block. Its reports and optional capture use Desktop-0210/Switches, separate from regular scans. The existing **Check TYPE and switches** remains an accessibility check without MIDI.

The 0.2.8 run traversed three amp models. Local clicks and the wheel retry produced no movement on any of the five switch tests. All 251 models already have matching catalog recipes for AMP GEQ enable (58/133) and Out Boost (58/150). In all scan modes these two controls now use explicit action 2 state setting from those recipes. Verification requires an exact model, page, control identity, layout and fresh hardware display matching Edit before writing. The mapper sends the opposite state once, observes the action and the following display, checks Edit and requests the original state. The original state must be confirmed by another action, display and Edit readback. Missing action feedback or an unsafe reversal stops the scan. No fallback click, wheel, raw write or inferred address is allowed.

The report labels this path catalog-switch. It is a check of an existing mapping and supplies no invented discovery candidates. Other controls retain the Edit-first procedure. The individual Cab Low Cut display-boundary test now applies to matching AMP catalog entries on every model. It still requires the measured 0 to 640 Edit change, a confirmed independent 0 to 64 step with unchanged 20.0 Hz caption and the correct side, commands and range. A timeout never authorizes an extra step.

## 0.2.8 TYPE membership and switch retry

On Edit 1.01.01 the window contained 251 AMP entries but filtering descendants of the List returned zero. The reader now checks the unfiltered subtree of the List, then a matching viewport when the List is empty. If neither exposes children, the new entries must share a single Edit window with the new header, search, list and a unique blank Custom viewport with the exact list bounds. Partial or conflicting descendant sets stop the check. Two snapshots must agree on the window, cells, identities, names and geometry before action. An individual item is rechecked against its live editor process and bounds. Scrolling and selecting no longer require the List to be a raw ancestor. The selected model still comes from live Edit readback.

GEQ Off / On and Extras Out Boost exposed a checkbox but no toggle or invoke action on this rig. In 0.2.8 the local hit test preferred the lower center of these two switches. After an unchanged Edit value with zero matching feedback the one retry can use a wheel step at the checked control. Both baselines, the exact catalog entry, the layout and the original control must agree. Restoration uses the inverse wheel step when needed. A confirmed Edit round trip and matching hardware evidence are still required before an independent write. The conditional Cab Blend observations remain excluded.

## 0.2.7 TYPE list positions

The 0.2.6 check confirmed the AMP item count but rejected the layout. A list can include space below the last item. Counting rows and dividing the viewport height by that count can shift a computed row away from its actual control. The mapper now enumerates the actual rectangles in each column and orders them by their centers. It does not use a uniform row pitch or require a full column. It uses the observed position for horizontal scrolling. The layout comparison checks relative positions after scrolling or reopening. Counts, ownership, distinct targets, correct page, channel, model readback and the existing MIDI checks remain mandatory. Check TYPE and switches includes all observed TYPE item rectangles in picker-check.txt. The report omits search contents and item labels.

## 0.2.6 accessible TYPE list

On AM4-Edit 1.01.01 the 5F1 picker exposed a List with 251 ListItem controls, zero exact AMP catalog labels and a horizontal scrollbar. The older anonymous grid and named-row paths remain available. The accessible list path is restricted to the expected AMP, DRV and REV catalog counts. It checks list ownership, item bounds, distinct positions and the live search value if available. A field name alone cannot establish the search text. Geometry enumerates existing entries only, including a partial final column. It never supplies a model name or MIDI address.

Check TYPE and switches opens no MIDI ports and makes no model selection. If a horizontal scroll position can be read and restored, the check tests reaching an offscreen item and returning. The check records unsupported scrolling separately. During a scan each selection requires the same grid layout and a live item in the owning list. The resulting model has to settle in Edit before parameter work. Original-model recovery uses confirmed selection evidence and exact readback. Always reload a disposable preset without saving after a scan.

## 0.2.5 picker check and Low Cut handling

Start with Check TYPE and switches on the single AMP. Its worker cannot dispatch MIDI. It probes the two switch hit regions without clicking, restores the page, then inspects the picker. It will not choose a model to dismiss it. Open Reports contains picker-check.txt with geometry, action availability and the result. The check may leave an unknown picker open. Close it manually before doing anything else. The check does not confirm traversal. Named AMP choices under the filter header require a known current model, unique catalog names, one parent, an empty search and an identifiable close control. Unknown targets and ambiguous close buttons still stop navigation.

The 0.2.4 results showed raw 0 to 64 with identical 20.0 Hz captions on both individual 5F1 Cab Low Cuts. Only after that exact response, a matching Edit value, an earlier observed wheel step of 640 and a fresh identity check can one additional fine step be sent. It must reach raw 128 and produce a real caption change in both Edit and hardware to verify. The return to 64 is checked before the last inverse step. A conflict stops the run. A rounded change alone cannot pass. The step size beyond the first detent is a test hypothesis.

Desktop-0210 stores its own optional capture with its reports. Logged MIDI scans overwrite it. The picker check and unlogged runs do not refresh it. The default is capture enabled.

## Verification carried forward from 0.2.4

In the 0.2.2 run with firmware 3.00 and Edit 1.01.01, most controls reported only after movement. A longer wait alone cannot provide a missing baseline. The mapper now decodes the wheel responses (4 and 6) separately from a single direct detent (3 and 5). On switches, it compares the caption to the Boolean float in the reply. The first two payload bytes alone did not change on AMP Bypass. MUTE and -- have special meaning only on the two Cab mute addresses.

For a known control, the mapper listens first. If the original display value is absent, it can send one display read. The read allowlist contains only 71 exact addresses observed with matching hardware replies in previous Edit captures. The same limit of one read per phase applies after a direct test and after its reversal when a display is missing. No background poller runs. A read alone does not authorize a write.

If a probe lacks an initial display, the mapper retains the change and reversal as observations. The immediate retry may use that freshly restored display as its initial value for up to 3.5 seconds. This requires the same control ID, preset, scene, channel, model, section, layout, condition and original value with no intervening conflict. A successful Edit step keeps its direction on retry. Both tries are saved. The mapper checks the observed direction, exact layout and one approved address before sending a direct command.

The independent test uses the catalog's original command. A confirmed fine detent gets one opposite fine detent. A confirmed switch gets the corresponding reverse command. Each requires the same target, a matching action reply, a later display and consistent state. Hardware-only changes can be reversed but cannot pass verification. Uncertain recovery stops the scan. No raw command entry, Save or arbitrary parameter write is available.

The disabled, NA-valued Cab 1 Blend and Cab 2 Blend pair remains in reports and can be omitted from a Cab layout comparison only when both matching live placeholders are present. The active Blend controls are conditional observations. Their commands remain unapproved. The 0.2.9 catalog checks above supersede the earlier switch click tests. The TYPE reader includes structural geometry separately from checks of each actionable cell. An unchanged panel can receive one checked local button activation. An unconfirmed picker closure still stops the scan.

For a broader MIDI test use Scan Selected Type on a single disposable model with physical outputs muted. This mode avoids the TYPE picker and block replacement. Keep results.json and summary.txt from Desktop-0210. Optional capture.jsonl is capped at 500,000,000 bytes and is overwritten on a logged run. Conditional discoveries are excluded from verified.json. Never import an unreviewed result into a working catalog.

## Verification and progress

The first model shows a moving indicator while its model count is unknown. The status line shows the current control number within the page. The overall bar advances by completed block families. Pending, inactive and unresolved entries now have separate counts. Final failures and unresolved probes show a reason in the activity window. Open Reports requests a fresh snapshot at the next safe step, including during a pause. Each row is still checkpointed independently.

The 0.2.2 scanner could proceed after a change in Edit alone. In an automatic sweep with zero verifications, the scanner now stops at the end of a model once it has attempted at least two distinct eligible addresses. This gives controls on other pages of the same model a chance to verify. A failed restoration still stops immediately. Single-type scans stay on the loaded model. An incomplete run can have pending entries.

The JSON records observations, mismatches, phase boundaries, additional waits, attempts, hardware actions, direct values and restoration evidence. Each probe has at most two Edit attempts. A direct write is never retried. A layout discrepancy lists the extra and missing names.

## 0.2.2 navigation and recovery

0.2.1 opened TYPE before the first parameter probe and expected a named row for the current model. Earlier AMP, Drive and Reverb captures contain an anonymous grid under Filter by Color. The current model name is on the main editor panel. The new scanner visits that panel first. It records all visible controls before any write, then checkpoints each probe and records navigation in the summary. A selected-type scan never opens TYPE. Full scans begin with the loaded family even if it is outside slot one.

For anonymous grids, the scanner checks the live picker header, close control, search field, viewport, repeating cells and scrolling. It rejects filtered results. It never derives a model or address from a cell number. It checks the exact peer under a candidate point and uses a local window button message pair only if the cell has no selection action. It checks the actual model, scene, preset, channel, family and slot again after the picker closes. Named lists include tree items. A picker that cannot be dismissed prevents further changes. A late Edit response gets additional read-only checks before restoration, with no second direct write.

The block switcher accepts a confirmed family list or the exact four-command scratch menu. Only Full, Validate and their resumed runs can clear the sole block in a confirmed disposable preset. Cut, copy, reset and preset save are never requested. The picker for an empty slot must expose a unique effect. Scanning stops if the replacement is uncertain. The mapper can minimize itself when it covers a target. Other windows stay untouched. A user stop completes the in-progress probe without initiating more block replacements. Reload the disposable preset without saving.

This branch has no physical acceptance. Live cell activation, scrollbar support, empty-slot insertion and the actual MIDI response still depend on Edit and the hardware. An unavailable cell or unreachable original type is a reportable gap. Stop and Restore cannot reconstruct preset content. Do not use a working preset.

## Rebuild for review

From a clean checkout of this experimental branch, use .NET SDK 8.0.428, Node 24 and Python 3.11+ in direct-test. The frozen production plugin assets referenced by baseline.json must be present in the checkout. No previously compiled AM4 binary is an input.

```
python desktop/build.py
```

This rebuilds the catalog, verifies the pinned input hashes, restores the locked project and publishes a separate self-contained app. The archive in dist includes a list of file hashes. The build extracts the archive into a path containing spaces and checks its contents. Windows builds run offline self-tests of the exact extracted executable, including a real form with simulated acknowledgements, no editor selection and no MIDI open. Linux cross-builds report these Windows tests as pending. The CI job runs the older protocol and plugin regression suite before this test. It scans the distribution and extracted files with Defender when available. No releases or binary artifacts are uploaded by the workflow.

A CI pass cannot guarantee acceptance by SmartScreen, a local application control policy or antivirus. The package is unsigned. No browser download or Windows 11 hardware session is simulated. The earlier reported alert remains unresolved. Never override a block.
