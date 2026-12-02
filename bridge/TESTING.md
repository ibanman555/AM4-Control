# AM4 Bridge 0.2.0 • Windows x64 transport test

## Connect once

1. Close AM4-Edit and stop the Bome project so only the bridge routes editor traffic. Leave the AM4 USB cable connected. Stream Deck is unnecessary for this test.
2. In Microsoft's Windows MIDI Services tools, create a **bidirectional loopback pair** named **AM4 Control**, with sides A and B exposed to MIDI 1.0 applications. In MIDI Settings look for loopback endpoints. If your tool offers separate names, use **AM4 Control (A)** and **AM4 Control (B)**. A single basic loopback echoes back to its sender and is unsuitable for this wiring.
3. Extract the release ZIP and launch **AM4-Bridge.exe**. The first run lists numbered devices for each of four connections. Choose the physical AM4 for hardware input and output. Choose **B** for both editor-facing bridge ports. The program saves Windows device IDs. If it lists no B input or output, record which side is missing and the installed MIDI Services runtime version.
4. Start AM4-Edit. In its MIDI device preferences choose **A** for **both** input and output. If A is absent, record which menu is missing it. If the editor rejects A, record its exact error. Never route A directly back to B in another app.
5. On subsequent starts, the bridge reopens the saved IDs. To change devices run `AM4-Bridge.exe --setup`. For a source checkout on Windows, `dotnet run --project bridge` uses the .NET 8 SDK. The alternative `bridge\Start-Bridge.cmd` attempts a local build with the Windows .NET Framework compiler.

## Record the result on the test PC

Target: Windows 11 Pro 26H2 build 26300.9974. Note the exact Windows build, AM4 firmware, AM4-Edit version, MIDI Services version, and selected A/B names. Mark each item independently.

| Check | Passing observation |
|---|---|
| Discovery | Both A directions appear in AM4-Edit and both B directions in the bridge. |
| Handshake | AM4-Edit finishes connecting and reads the correct preset. The two complete-SysEx counters advance. |
| Edit to hardware | With the Amp block visible, change Gain and Bass in the editor. The AM4 displays the same values. |
| Hardware to Edit | Change those parameters on the AM4. The editor follows. Also try a preset change. |
| Long messages | Read a preset. Compare the ordered F0…F7 frames and payloads against a known-good Bome capture of the same operation and preset. Ignore timestamps and unrelated periodic reads. A counter alone cannot prove payload integrity. |
| Reconnection | Disconnect USB, wait for a disconnect, reconnect to the same socket. Repeat both parameter changes without restarting the bridge. Note separately whether AM4-Edit needed a rescan. |
| Shutdown | Press Ctrl+C; the final summary prints and the log closes. Reopen the bridge and editor. |

The session log path is printed on startup. Open `%LOCALAPPDATA%\AM4-Control\Bridge` for timestamped logs containing endpoint IDs, connection events, and full hex for each message accepted by the destination API. Endpoint acceptance and editor/hardware response are separate observations. A nonzero missing-log count invalidates a byte comparison. Existing sessions are never replayed. Windows may assign new device IDs when USB sockets change; use --setup in that case.

**Bome fallback.** Close the bridge, restore the working v2.10 Bome project and the original editor ports. Record this as a separate control run. It does not establish native compatibility.

This release tests a Windows-managed native A/B pair through the MIDI 1.0 application API. Creation of a private virtual device by the plugin itself is a separate SDK test. No MidiFire or loopMIDI component is used.

[Microsoft Windows MIDI Services](https://microsoft.github.io/MIDI/) · [Microsoft loopback documentation](https://microsoft.github.io/MIDI/tools/midiloopbacksetup/)

## Code 2 Gain test

Close the previous bridge and Bome. Connect the Code 2 via USB, extract the ZIP and double-click Test-Code2-Gain.cmd. Select the Code 2 input and output (Code 1 on the reference rig). The bridge reuses the saved AM4 and side B mapping. In AM4-Edit keep both ports on side A and open the Amp block. Use the v2.10 mapping: channel 1 relative CC4, 127 up and 1 down, ring feedback CC72. Test the encoder in both directions, then change Gain in the editor and on the AM4. Check that the ring follows and the next detent starts from the new value. Hardware ring updates depend on the editor polling Gain. Double-clicking AM4-Bridge.exe still runs the ordinary bridge.

## Stream Deck + AMP Gain

1. Install the AM4 Control Gain plugin from the repository's downloads folder by double-clicking the .streamDeckPlugin file. Use Elgato Stream Deck 7.1 or later.
2. Close the old bridge. Extract AM4 Bridge 0.3.1 for Windows x64 and open PowerShell in its extracted folder. Run `.\AM4-Bridge.exe --streamdeck`. The bridge uses the saved physical AM4 and side B selections. Keep AM4-Edit on side A.
3. Choose a preset with an active AMP and a Gain knob. In Elgato select Stream Deck +, click Dials, and drag **AM4 Control → AMP Gain** onto an available dial.
4. Compare the strip value with AMP Gain in AM4-Edit. Turn one detent slowly in each direction and verify hardware, editor and strip track each other. Then change Gain from the AM4 and from AM4-Edit separately and verify the strip follows. Restore your original Gain.
5. Offline means the plugin cannot reach the running bridge in Stream Deck mode. Reading means the bridge is waiting for Gain data. The bridge polls Gain when idle while the action is visible. The action reconnects when the bridge returns.

The action uses the existing AMP Gain SysEx address from the Code 2 test. This first test covers one dial and the 0.00–10.00 Gain scale.


## Block-view controls

Install plugin 0.2.5 and start Bridge 0.3.4 with `--streamdeck`. Open FX Edit and select AMP in Virtual Plus. On Shiver Clean check Gain, Bass, Treble and Presence, then swipe for Depth, Master, Bright and Level. Swipe again for Bypass. Check one step from Virtual Plus, one change on the AM4 and one in AM4-Edit. Restore the original settings. Repeat on a different block. Cover the editor window to confirm direct input still works. For an unmapped control, press its dial, change just that control in Edit, then press the dial again to save the mapping. For a mismatch, capture the block type, channel, control label, before/after value and bridge log alongside a short recording.
