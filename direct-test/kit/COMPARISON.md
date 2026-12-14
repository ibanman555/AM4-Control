# Direct Test 0.2.54.2 compared with 0.2.54.1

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
