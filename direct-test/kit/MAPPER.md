# Standalone mapper preview

The new app reuses the earlier Mapper 0.1.2 and later 0.1.11 panel and section discovery approach, the Direct Test editor worker and the native frame decoder. No older executable is included. The Windows interface starts a local scan only after the operator confirms muted outputs and a disposable preset. It uses a single scratch slot. It does not record audio, install a driver, connect to a remote service or save presets.

## What is automatic

Full scan goes through 19 recognized block families including NAM, Pitch and Wah. It checks the actual Edit menu, enumerates exposed peers of the selected TYPE, confirms model selection and follows accessible section buttons. Selected Block and Selected Type narrow the same procedure. Validate Existing Mappings runs through the same eligible address checks. Progress bars show attempted families and types. Pause and Stop wait for the current safe restoration boundary.

Before each probe the app checks process, preset, scene, channel, model, page and control identity. Edit must remain visible. The app uses UI Automation patterns where available, with a scoped context menu and one wheel detent at a verified Edit control for supported custom controls. It does not move the cursor or send keyboard shortcuts. Unavailable controls are recorded. A transient failed step can be retried once. A failed restore aborts the run. Reload the scratch preset without saving before unmuting.

## What counts as evidence

A second MIDI input client receives incoming hardware frames. It cannot be assumed to see Edit's outgoing writes. The scanner records the value before a step, after it and after reversal. It searches incoming checksum-valid AM4 replies for the same three captions and normalized values, bounded by sequence markers. The matching address is a candidate only. No loopback, guessed request or unsolicited command is used to force feedback.

The build derives 13,572 eligible command recipes from the tested JavaScript resolver and unseeded transport. A matching layout, unique candidate, matching approved address and an independent restored display sample must exist before a direct write. A probe is restricted to one matching relative adjustment, Boolean or Bypass command. Raw messages, arbitrary addresses, preset changes and Save are unavailable through that interface. A verified row requires an independent response at that action and address, a following display frame, a corresponding Edit change, and restoration on both. No physical deck result is implied. Query and response timing alone cannot prove which client initiated a frame.

## Limits

This preview has no live AM4 or Edit acceptance yet. Full coverage depends on what the current firmware and accessibility provider expose. A virtualized, filtered or custom type picker, an empty-slot picker without the expected menu, unsupported wheel input, inaccessible subpages, inactive controls, missing metadata or absent display readback can leave gaps. One alternate toggle or choice state is explored for added controls and pages and mode or tone stack changes. The scan does not exhaust combinations of every selector value. New addresses, conditional layouts and NAM discoveries remain review candidates without an authorized independent command. No new production mapping is installed. A block replacement or type selection can reset other parameters. Final re-selection cannot reconstruct the original state, so a disposable saved starting point and reload without saving are essential.

Raw capture.jsonl is asynchronous, replaced per logged scan and capped at 500,000,000 bytes. Structured checkpoints and reports are separate. Checkpoints match firmware entered by the operator, Edit version, preset, scene and slot. Resume and Retry revisit that context. Reopen the same disposable starting point first. The JSON includes the available identity, range, units, options, evidence and status. CSV and summary.txt support review. verified.json is a review format. Use tests/validate-export.py to inspect its structure before any separate approval and catalog integration.
