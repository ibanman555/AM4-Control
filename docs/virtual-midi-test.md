# Native virtual MIDI acceptance

Start with the [Windows bridge and hardware test](../bridge/TESTING.md). The 0.1.0 probe uses a Windows-managed A/B pair to test AM4-Edit enumeration, SysEx transport, and USB reconnection on build 26300.9974. AM4-Edit connected and Gain tracked both ways. Replugging USB required reopening v0.1.0. On November 29, 2026, the v0.1.1 retest passed on the same rig. The console reported port removal, waited for the saved ports, and reopened them automatically. Gain tracking resumed. The last visible cumulative counts were 8,776 complete SysEx messages toward the AM4 and 8,775 toward AM4-Edit, with zero missing log entries.

## Code 2 hardware test, November 30, 2026

Bridge v0.2.0 passed the three-way Gain and USB reconnect tests on Windows 11 Pro build 26300.9974. Gain changes tracked across the AM4 front panel, AM4-Edit and the Livid Code 2 encoder. After a USB unplug and replug, the bridge reconnected automatically and communication resumed.

The next transport test is an application-owned virtual device with MIDI 1.0 client exposure. Passing the A/B test alone does not establish compatibility for that endpoint type.

## v2.10 synchronization reference

The reviewed source is AM4_Code2_v2.10_Hardware_Three_Way_Sync_Fix.bmtp. The transparent bridge implements the two existing editor/hardware routes. It originates no reads or writes. Preserve these controller rules when implementing the Stream Deck actions:

- Observe editor action 26 reads on Amp block 3A to select Bass/Mid/Treble layout (0C/0D/0E or 3E/3F/40). Invalidate the affected caches on a layout change.
- Gain 0B, Presence 1E, Depth 1A, Master 0F and Level 00 have fixed addresses. Observe editor action 02 writes and hardware action 0D replies passively. Hardware replies refresh the cache even after local movement. Suppress duplicate display updates only. Hardware feedback depends on which parameters AM4-Edit polls.
- On a cold encoder, accumulate deltas until the action 0E read seeds the value. Preserve acceleration, direction changes, the 110 ms movement gap and the Level scaling. Use the original per-control packing and checksum rules.
- Consume only the expected hardware action 02 replies to controller-originated writes, using the matching parameter, count and 75 ms guard. Editor-originated requests and their replies pass in both directions.
- The first controller acceptance test must alternate edits on hardware, editor and dial for each of the eight controls, including both tone layouts. Check dial graphics and confirm the next detent starts from the latest actual value.

The Windows bridge, the existing JavaScript router tests, and the future Stream Deck plugin have different acceptance criteria. The plugin UI and controller-write path follow the transport tests.
