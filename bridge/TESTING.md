# AM4 Bridge — Windows 0.2.53 baseline verification

The confirmed 0.2.53 plugin contains the archived SD+ Bridge 0.3.5 candidate 1. Its exact executable is verified by SHA-256 `b2012bf7530d3110d6216bc201e738be47999aae4513fb559ed5407b9ae1fb86`. The C# source revision corresponding to this binary has not been established. The historical standalone Bridge source and CI build below do **not** reproduce the confirmed SD+ executable and must not substitute for it.

## Connect once

Follow the [current setup guide](../README.md#current-windows-development-baseline--0253). Existing 0.2.51 users upgrade without changing the persistent router. For a fresh installation, bootstrap with the exact 0.2.51 plugin and original setup script; the script rejects a fresh 0.2.53 install. Use both AM4-Edit ports A, Bridge editor ports B, and physical AM4 hardware ports. The per-user logon task runs one hidden router independently of Stream Deck.

## Acceptance and regression tests

| Case | Evidence |
|---|---|
| Profile loads parameters | Passed on 0.2.51; full rerun pending |
| Gain three-way sync | Passed on 0.2.51; 0.2.53 immediate hardware response confirmed |
| Gain with Edit minimized | Passed on 0.2.51; full rerun pending |
| Back retains Edit connection | Passed on 0.2.51; full rerun pending |
| Reentry without Preferences | Passed on 0.2.51; full rerun pending |
| Stream Deck quit retains router | Passed on 0.2.51; full rerun pending |
| Login/reboot automatic connection | Passed on 0.2.51; full rerun pending |
| Clean Windows install, duplicate prevention, USB reconnect, Edit restart | New regression run pending |

Verify the exact installer, Bridge hash, profile and five catalogs before testing. Run `node --test test/windows-0.2.53-idle-policy.test.cjs`; seven isolated policy cases exercise the actual committed scheduler. Measure encoder event-to-dispatch, queue delay, reply timing and signed tick preservation separately from hardware response. See [release notes](../docs/release-0.2.53.md) for benchmarks and scope. A fresh pipe reply is not confirmation of a hardware value.

## Historical standalone Bridge test procedures

The following instructions describe older experimental standalone builds only. Do not follow them to install 0.2.53.


### Historical connection setup

1. Close AM4-Edit before you configure the bridge. Leave the AM4 USB cable connected. Stream Deck is unnecessary for this test.
2. Follow the [saved MIDI loopback setup in the main README](../README.md#save-the-midi-loopback-across-reboots). Activate a Windows MIDI Services configuration profile and save the bidirectional **AM4 Control** pair for automatic restoration after reboot. Verify that both sides A and B are visible to MIDI 1.0 applications. Do not use a single basic loopback.
3. Extract the release ZIP and launch **AM4-Bridge.exe**. The first run lists numbered devices for each of four connections. Choose the physical AM4 for hardware input and output. Choose **B** for both editor-facing bridge ports. The program saves Windows device IDs. If it lists no B input or output, record which side is missing and the installed MIDI Services runtime version.
4. Start AM4-Edit. In its MIDI device preferences choose **A** for **both** input and output. If A is absent, record which menu is missing it. If the editor rejects A, record its exact error. Never route A directly back to B in another app.
5. On subsequent starts, the bridge reopens the saved IDs. The persistent loopback should already exist after reboot; do not recreate it each time. To change devices run `AM4-Bridge.exe --setup`. For a source checkout on Windows, `dotnet run --project bridge` uses the .NET 8 SDK. The alternative `bridge\Start-Bridge.cmd` attempts a local build with the Windows .NET Framework compiler.

## Record the result on the test PC

Target: Windows 11 Pro 26H2 build 26300.9974. Note the exact Windows build, AM4 firmware, AM4-Edit version, MIDI Services version, and selected A/B names. Mark each item independently.

| Check | Passing observation |
|---|---|
| Discovery | Both A directions appear in AM4-Edit and both B directions in the bridge. |
| Handshake | AM4-Edit finishes connecting and reads the correct preset. The two complete-SysEx counters advance. |
| Edit to hardware | With the Amp block visible, change Gain and Bass in the editor. The AM4 displays the same values. |
| Hardware to Edit | Change those parameters on the AM4. The editor follows. Also try a preset change. |
| Long messages | Read a preset. Compare the ordered F0…F7 frames and payloads against a known-good MIDI capture of the same operation and preset. Ignore timestamps and unrelated periodic reads. A counter alone cannot prove payload integrity. |
| Reconnection | Disconnect USB, wait for a disconnect, reconnect to the same socket. Repeat both parameter changes without restarting the bridge. Note separately whether AM4-Edit needed a rescan. |
| Shutdown | Press Ctrl+C; the final summary prints and the log closes. Reopen the bridge and editor. |

The session log path is printed on startup. Open `%LOCALAPPDATA%\AM4-Control\Bridge` for timestamped logs containing endpoint IDs, connection events, and full hex for each message accepted by the destination API. Endpoint acceptance and editor/hardware response are separate observations. A nonzero missing-log count invalidates a byte comparison. Existing sessions are never replayed. Windows may assign new device IDs when USB sockets change; use --setup in that case.

This release tests a Windows-managed native A/B pair through the MIDI 1.0 application API. Creation of a private virtual device by the plugin itself is a separate SDK test. No MidiFire or loopMIDI component is used.

[Microsoft Windows MIDI Services](https://microsoft.github.io/MIDI/) · [Microsoft loopback documentation](https://microsoft.github.io/MIDI/tools/midiloopbacksetup/)

## Stream Deck + AMP Gain

1. Install the AM4 Control Gain plugin from the repository's downloads folder by double-clicking the .streamDeckPlugin file. Use Elgato Stream Deck 7.1 or later.
2. Close the old bridge. Extract AM4 Bridge 0.3.1 for Windows x64 and open PowerShell in its extracted folder. Run `.\AM4-Bridge.exe --streamdeck`. The bridge uses the saved physical AM4 and side B selections. Keep AM4-Edit on side A.
3. Choose a preset with an active AMP and a Gain knob. In Elgato select Stream Deck +, click Dials, and drag **AM4 Control → AMP Gain** onto an available dial.
4. Compare the strip value with AMP Gain in AM4-Edit. Turn one detent slowly in each direction and verify hardware, editor and strip track each other. Then change Gain from the AM4 and from AM4-Edit separately and verify the strip follows. Restore your original Gain.
5. Offline means the plugin cannot reach the running bridge in Stream Deck mode. Reading means the bridge is waiting for Gain data. The bridge polls Gain when idle while the action is visible. The action reconnects when the bridge returns.

This first test covers one dial and the 0.00–10.00 Gain scale.

## Block-view controls

Install plugin 0.2.6 and start Bridge 0.3.4 with `--streamdeck`. Open FX Edit and select AMP in Virtual Plus. On Shiver Clean check Gain, Bass, Treble and Presence, then swipe for Depth, Master, Bright and Level. Swipe again for Bypass. Check one step from Virtual Plus, one change on the AM4 and one in AM4-Edit. Restore the original settings. Repeat on a different block. Cover the editor window to confirm direct input still works. For an unresolved control, capture one isolated adjustment in Edit. For a mismatch, capture the block type, channel, control label, before/after value and bridge log alongside a short recording.
