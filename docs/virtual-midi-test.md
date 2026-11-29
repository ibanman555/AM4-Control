# Native virtual MIDI acceptance test

1. Record Windows build, MIDI Services runtime and AM4-Edit version.
2. Create an application-owned MIDI 1.0-compatible virtual endpoint using the Windows MIDI Services SDK; enable legacy exposure if required.
3. Confirm AM4-Edit lists both directions. Do not connect AM4-Edit directly to hardware at the same time.
4. Open the physical AM4 input/output in the bridge. Forward editor traffic and hardware replies byte-for-byte; observe without injecting writes.
5. Compare complete SysEx messages with the existing working Bome setup. Test preset changes and hardware/editor knob changes.
6. Test disconnect, reconnect and application shutdown.
7. Only after passing, implement encoder writes and parameter cache using the verified v2.10 project.

Fallback: retain the existing Bome router. No loopMIDI dependency.

The native endpoint adapter has not yet been implemented. The JavaScript routing tests use mock ports and do not establish Windows compatibility.
