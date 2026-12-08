# AM4 Control for macOS — development branch

**Development only. No macOS hardware compatibility is established.** Windows 0.2.53 remains the user-confirmed baseline and is not modified here.

This branch starts from the existing Windows main commit without merging or changing it. Preserve the separate original Mac 0.1.0 pass-through diagnostic kit, its UUID and exact volunteer archive. The 0.1.1 development source is distinct from that diagnostic package. Do not publish a new installer or change Windows release assets.

## Current staged code

The pure encoder scheduler and idle policy are included here for review. They are not connected to a real MIDI writer or AX adapter. Full Mac handoff source, five exact runtime catalogs, resolver and native router/launchd prototype are in the prepared integration archive; these still need to be imported into this branch. Do not mistake this staging commit for a complete port.

## Windows 0.2.53 reference

- Encoder-to-pipe dispatch median 2.18 ms; p95 5.19 ms (previously 75.82 ms); max 78.30 ms.
- Queue wait p95 2.60 ms; bridge reply median 0.20 ms (not hardware acknowledgement).
- Mac target p95 dispatch <10 ms; confirmed display feedback <50 ms is aspirational.
- Queue user turns first; 400 ms motion quiet, 900 ms valid idle scans, 450 ms discovery/recovery. Incomplete feedback invalidates immediately. Never replay stale context or invent hardware values.

## Native router requirements

One Core MIDI router owns physical input/output; AM4-Edit uses stable directional virtual endpoints. Keep the router independent of Stream Deck, with opt-in per-user launchd startup, no root, no second writer, no Windows binaries or driver dependencies. Use a private Unix socket only after validating the protocol and native routing. Verify endpoint identities across login and USB reconnection; process restarts alone are not proof of stable Editor reconnection.

Hardware gates: compile on a real Mac; validate bidirectional routing, segmented SysEx, AX identity/discovery, physical SD+ events, USB removal and reappearance, Edit restart, profile exit and login restart. No actual MIDI parameter writes in this staging commit. Intel and Apple Silicon compatibility remain untested.
