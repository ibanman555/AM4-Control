# AM4 Control for macOS — development only

Windows 0.2.53 is the user-confirmed baseline. GitHub Actions compiled the 0.1.1 diagnostic router and AX probe with the Apple SDK. Physical USB routing, AX discovery in AM4-Edit, Stream Deck input and hardware latency await volunteer testing. This is not a full controller or a compatibility announcement.

## Public quick-start package

[Download macOS diagnostic 0.1.1](https://ibanman555.github.io/AM4-Control/downloads/AM4-Control-0.1.1-macOS-Diagnostic-Quick-Start.zip). Extract the ZIP, then open **START-HERE.txt**. The [detailed guide](../../macos/quick-start-0.1.1/DETAILED-INSTRUCTIONS.txt) covers routing, deck actions, login startup and complete removal. Run `python3 macos/quick-start-0.1.1/package.py` from the repo root to reproduce the public ZIP in `macos/kits/` from the verified volunteer kit.

## Layout

- `macos/beta/`: original 0.1.0 diagnostic source, scripts, images, tests and instructions preserved byte-for-byte. The original packaged diagnostic plugin is intentionally release-only; its hash remains in the original SHA256SUMS. Use the original volunteer ZIP to validate all 26 kit files, including the packaged plugin.
- `macos/development/`: 0.1.1 development prototype, not a released plugin. Native C Core MIDI router derived from 0.1.0; AX probe unchanged. Five exact Windows runtime catalogs, pure resolver, encoder scheduling policy and adapter-independent queue. No generated MIDI, no writable AX, no Unix socket or real parameter adapter yet. Original 0.1.0 diagnostic monitor expects version 0.1.0 and is not a monitor for this prototype.
- `macos/development/reference/`: Windows lineage, exact catalog hashes, latency benchmark, scheduling diffs and aggregate historical mapping audit. No private raw logs.

## Development router (not a volunteer release)

Read original beta instructions first. Test a backed-up scratch preset at low monitoring level, never a live performance. Close Edit and other controllers, stop the original foreground beta router. Use locally installed Apple Command Line Tools and Python 3. In `macos/development`:

```sh
bash Build.sh
./build/am4-dev-router --list
python3 service.py install PHYSICAL_SOURCE_ID PHYSICAL_DESTINATION_ID
python3 service.py status
# To stop/remove the service (close Edit first):
python3 service.py remove
```

Choose the exact physical IDs from `--list`, not an example. Installation requires typing INSTALL. The user LaunchAgent keeps the one native router alive independently of Stream Deck, restarts after failure at a throttled interval, stores stable requested virtual endpoint IDs in its plist, and uses the same private directory/lock as 0.1.0. It refuses ambiguous/missing endpoints or a different device pair. Edit MIDI In = AM4 Beta From Hardware; MIDI Out = AM4 Beta To Hardware. Verify that Edit recognizes actual virtual endpoint identities after process restart and reconnect; this implementation restarts the process rather than maintaining virtual endpoints during USB loss. Do not assume uninterrupted endpoint availability or automatic Edit recovery. On failure remove the service and restore physical ports in Edit. State and logs remain for inspection; monitor log growth during extended testing. No root, external drivers, Windows executables, or extra physical MIDI writer. The current prototype does not yet expose IPC; the original diagnostic kit remains the first hardware test.

## Encoder and mapping development

From `macos/development`, run `node --test tests/*.cjs`. The encoder queue is bounded to 128 entries, preserves signed ticks, prioritizes queued turns over routine scans, checks adapter identity before each turn and invalidates on incomplete feedback. Context invalidation cancels pending work; adapters must enforce the generation check at dispatch. Pure tests use synthetic adapters, not actual hardware. The resolver preserves Windows mapping semantics and no MIDI transport. NAM and some model-specific controls remain unmapped/unverified; mapping presence does not establish actual Mac control. Use normalized AX captures and actual protocol evidence before enabling any write. Preserve notices; no raw historical scan publication.

## Windows reference / Mac goals

| Metric | Windows 0.2.53 | Mac target |
| --- | ---: | --- |
| Event to command dispatch median | 2.18 ms | Comparable |
| Dispatch p95 | 5.19 ms | <10 ms |
| Dispatch maximum | 78.30 ms | Reduce outliers |
| Queue wait p95 | 2.60 ms | Comparable |
| Bridge pipe reply median | 0.20 ms | Not a hardware acknowledgement |

Use monotonic clocks and trace IDs for encoder events, queue, AX validation, socket dispatch, Core MIDI send/receive and display. Fresh hardware-confirmed display feedback <50 ms is a goal, not an achieved value. Preserve 400 ms motion quiet, 900 ms valid idle interval, 450 ms recovery policy. Full scans already in flight are not preemptible. Record dropped/invalidated events and signed totals. No claim of physical detent latency from dispatch timestamps.

## Gates before any release

1. Actual Mac native compile and original diagnostic kit routing/SD+/AX tests; preserve 0.1.0 identity.
2. Stable virtual endpoint IDs, same-device selection, no duplicate MIDI, long/segmented SysEx and no echo loops; verify USB removal/reconnect, Edit restart, login, Back and Stream Deck quit. Test callback lifetime/teardown under load.
3. Native private Unix socket and protocol ownership, verified command framing/reply correlation, live AX context guard. Start with Gain only on actual hardware. No stale writes or replay.
4. Full mapping and UI parity, including disabled slots, bipolar GEQ, model/section/instance guards, bypass, channel/scene, presets, TYPE, tuner/save. Verify nine motion cases and seven Windows lifecycle cases independently on Mac; no assumption of full mapping.
5. Actual Intel and Apple Silicon tests, OS/SDK/Stream Deck versions, signing/notarization, installation/rollback. Do not publish Mac compatibility until verified.

The original release files are preserved in the developer's integration ZIP, not published by this source-only commit. Windows `main`, release assets and website are outside this branch update.

## Diagnostic volunteer kit 0.1.1

The [0.1.1 volunteer instructions](../../macos/diagnostic-0.1.1/Volunteer-Instructions.txt) cover the newer diagnostic router and encoder monitor. The diagnostic counts dial turns locally and forwards existing editor and hardware traffic. It does not generate AM4 parameter writes. Use one router at a time. The [local build script](../../macos/diagnostic-0.1.1/Build.sh) requires the Apple Command Line Tools. Native compilation, bidirectional hardware routing, login recovery and encoder feedback still need independent Mac validation.

[Download the complete 0.1.1 diagnostic volunteer kit](../../macos/kits/AM4-Control-Mac-Beta-0.1.1-Volunteer-Kit.zip?raw=1). Extract the ZIP and open START-HERE.txt. The kit includes the packaged diagnostic Stream Deck plugin. SHA-256 `d63abd590e08ddb242242c686f9733ee85eb822f4e05477f49451dc5904d4b35`. [Native build and test results](https://github.com/ibanman555/AM4-Control/actions/runs/48711589267).
