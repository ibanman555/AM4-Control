# AM4 Parameter Mapper 0.2.3 for Windows x64

Private development review. Windows downloads remain on hold. This directory builds the standalone mapper. The Stream Deck plugin, editor worker, router, production downloads and website have no runtime dependency on it.

## Why this exists

The 0.2.0 executable delegated its form to an unsigned PowerShell script. Its locally built smoke test missed the signature policy applied to downloaded files. The new desktop mapper uses a compiled WinForms application, a dedicated MTA worker for UI Automation and the existing physical MIDI engine in one process. It ships no scripts or script runtime, has no PowerShell invocation and makes no changes to execution policy, security software or trust. The launcher in ../mapper/Program.cs and the scripts in that directory are retained solely for historical tests. The plugin still uses its own separate worker.

The shared Session.cs retains the port selection, USB guard, observation history, command lookup, gate for independent probes and async capture. The existing Evidence.cs, native sources and generated 13,572-entry catalog are used directly. Desktop starts with both physical ports closed. The mute and scratch-preset acknowledgement and firmware field must be set before a scan. Stop does not interrupt a restoration in progress. The app cannot rebuild scratch preset contents after changing blocks. Always reload without saving. See START-HERE.txt and ../kit/MAPPER.md.

The checkpoint directory is separate from older builds. Resume and Retry validate the original scope including the model, page and channel. Review exports require a unique address and evidence of direct feedback and restoration. Missing controls, ambiguous menus or failed confirmation can stop discovery or leave gaps. No hardware acceptance is implied.

## 0.2.3 verification and progress

The first model shows a moving indicator while its model count is unknown. The status line shows the current control number within the page. The overall bar advances by completed block families. Pending, inactive and unresolved entries now have separate counts. Final failures and unresolved probes show a reason in the activity window. Open Reports requests a fresh snapshot at the next safe step, including during a pause. Each row is still checkpointed independently.

The 0.2.2 scanner could proceed after a change in Edit alone. In an automatic sweep with zero verifications, the scanner now stops at the end of a model once it has attempted at least two distinct eligible addresses. This gives controls on other pages of the same model a chance to verify. A failed restoration still stops immediately. Single-type scans stay on the loaded model. An incomplete run can have pending entries.

For a known address, results.json records the latest hardware observation from each phase, the number of decoded frames, matching address count, extra wait and mismatches. A late initial response can get up to 480 ms of extra time on the first attempt or 2,880 ms on the second. A restored display can get up to 2,560 ms extra before a write. All checks are passive. The same session still requires an isolated change and reversal, the exact approved layout and command, and fresh display confirmation. A new wait cannot make an old frame eligible. A layout discrepancy lists the extra and missing names. This change adds no addresses or parameter writes.

Checkpoints are isolated in Desktop-023. Preserve the previous raw capture before another logged run. The same 500 MB raw file is reused. Simulated tests cover the 5F1 panel counts, missing feedback after a change, a control that does not move, a mismatched layout, a delayed reply, and refusal to leave the initial model when no mapping verifies. These tests cannot determine the failure reasons on a physical 0.2.2 session.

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
