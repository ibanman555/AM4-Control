# Direct Test 0.2.54.3 compared with 0.2.54.2

This private Windows encoder test remains under security hold. The Direct Test identity, profile, physical MIDI endpoints, parameter catalogs, acceleration curve and original 100 ms turn deadline are unchanged. Keep using the supported version pending clearance. No new Mapper installer is required.

## Encoder freezes

Two recorded AMP refresh gaps exceeded three seconds. Outgoing MIDI and corresponding hardware responses continued while the original plugin waited for Edit to change its caption. Both gaps started during a panel refresh with a write between the last AMP switch and the end of the panel. These writes occurred 25.332 ms and 24.849 ms after the start marker. The earlier 24 ms timer had already expired. The close markers arrived 2.554 ms and 2.440 ms after those writes. Other late writes did not always precede a stall, so timing is a plausible trigger and does not prove the editor's internal cause.

- Wait for the existing end marker before revalidating a turn. A missing marker times out at 40 ms from opening. The longest observed paired refresh was 31.70 ms. Short cycles release as soon as they finish. Neither the MIDI callback nor the transmit thread sleeps.
- Display exact numeric SET readbacks for the same verified control immediately, including the meter. Require a successful native send, a matching physical value and action, ordered native timestamps, no overlap, a response within 40 ms, and the same live layout, scene, channel and encoder context. There is no protocol transaction ID. These remain associations. Relative turns, switches and ambiguous responses continue to use Edit for their display.
- Reconcile with live Edit observations independently of the display. A new unrelated Edit value wins. Delayed captions from the last few detents have a 160 ms grace period. A missing confirmation expires after 2.5 seconds from the last readback. The screen cannot update the write cache or send anything. Diagnostics retain the actual Edit reading and report editor_behind separately.
- Wait for 1.2 seconds of quiet before a background layout scan. If a turn arrives during the scan, the editor helper can abandon it at a checkpoint and keep its previous complete layout. It still validates against live UI Automation before any transmission. Initial discovery, genuine recovery and deliberate navigation remain mandatory. A single blocked UI Automation call cannot be interrupted. Stale input still expires.
- The offline analyzer measures the full distance between the opening and closing markers instead of truncating evidence at the timeout. It reports late transmissions, matching responses and lost ticks.

## Offline evidence

The previous session contained 290 encoder events. One merged three-tick Bass turn expired while a routine read occupied the worker for 228.57 ms. The read started after only 419 ms of quiet. The new quiet interval would defer that read. A separate timing replay using tests/window.cjs found 9 potential holds across 288 recorded commands, including both suspect writes. These are marker intervals only and exclude the additional identity check. The replay does not predict hardware timing or prove an Edit fix.

The original script and compiled application are preserved at the 0.2.54.2 source revision listed in README.md and in the separate private review archive. This is a new build. The tests do not establish malware clearance, Windows 11 cold-start behavior or hardware acceptance.

## Previous changes in Direct Test 0.2.54.2 from 0.2.54.1

This is an unsigned, private engineering build under security hold. The baseline was preserved locally before edits at 89272b8cc0d32e3205cd2bb6de2f0904c01a27e1 with its source and original SHA-256 checked ZIP. No baseline binary is included.

| Area | Change |
| --- | --- |
| Startup | Ordered messages report script entry, UI Automation, precompiled helper, catalog and ready. The first discovery gets 30 seconds. Each advancing startup stage has 30 seconds of inactivity allowance within a 120 second total. Normal commands still have five seconds. |
| Recovery | Failed helpers must exit before relaunch. Back and owner exit stop the child. Retries back off. The plugin records stage, PID, timing, errors and exit status. Input from before readiness is discarded. |
| Channel | A selected slot must have matching suffix, tile and active channel, a unique scene and fresh layout. An uncertain letter may retain its last coherent display for up to 2.2 seconds within the same context. A verified change paints immediately. Uncertain state cannot authorize a write. |
| Switches | Toggles, ranges, number fields and choices can use the live peer path. Bypass checks On/Off and direction and reports repeated or pending commands. A send failure does not create a pending toggle. The established address and 100 ms event deadline remain. |
| Display timing | A 50 ms lead interval recognizes a longer observed refresh prefix. A turn can still wait at most 24 ms and must validate again. |
| Mapping | Original catalogs preserved. A model-specific guard blocks NoAmp Bass Pre Drive at 118/11. See AUDIT.md. |
| Deployment | Embedded engine in an engine subfolder with individual runtime files. A precompiled AM4.Editor.dll replaces runtime compilation. No new driver, service, network dependency or startup entry. |
| Compatibility | Check running MidiSrv, unique physical ports, second input and output opens, existing Bridge, engine owner, UIA setup and editor visibility. |
| Logs | Maximum 320 MB native plus 180 MB plugin. Same local directory, overwrite and opt-out. No automatic upload. |
| Utility | New separate Parameter Mapper preview. It cannot change plugin catalogs. |

Unchanged items include the experimental UUID, action identifiers, 32 page profile and artwork, 0.2.53 mapping data, encoder acceleration and scheduling, fallback relative motion, USB watcher and the physical shared-port design. The plugin still uses AM4-Edit for discovery and selected UI actions, including its scoped tuner handling.

## Compatibility and limits

Target Windows 11 x64 with working multi-client Windows MIDI Service, Windows PowerShell 5.1, Windows UI Automation, Stream Deck with Node 24 and AM4-Edit. The clean machine operated without separate MIDI Tools. The OS build and driver stack were absent from the old logs. The earliest compatible Windows build is therefore undetermined. Neither the Windows API target 10.0.19041 nor a Windows Server test host establishes a supported minimum. New logs include OS and architecture. A successful second port open does not prove which endpoint Edit selected.

Actual AM4 acceptance, real-time latency, cold launch on the affected PC, channel stability, long-run operation, user-policy compatibility and Defender clearance all remain open.
