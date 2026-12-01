# Native virtual MIDI acceptance

Start with the [Windows bridge and hardware test](../bridge/TESTING.md). The 0.1.0 probe uses a Windows-managed A/B pair to test AM4-Edit enumeration, SysEx transport, and USB reconnection on build 26300.9974. AM4-Edit connected and Gain tracked both ways. Replugging USB required reopening v0.1.0. On November 29, 2026, the v0.1.1 retest passed on the same rig. The console reported port removal, waited for the saved ports, and reopened them automatically. Gain tracking resumed. The last visible cumulative counts were 8,776 complete SysEx messages toward the AM4 and 8,775 toward AM4-Edit, with zero missing log entries.

## Code 2 hardware test, November 30, 2026

Bridge v0.2.0 passed the three-way Gain and USB reconnect tests on Windows 11 Pro build 26300.9974. Gain changes tracked across the AM4 front panel, AM4-Edit and the Livid Code 2 encoder. After a USB unplug and replug, the bridge reconnected automatically and communication resumed.

The next transport test is an application-owned virtual device with MIDI 1.0 client exposure. Passing the A/B test alone does not establish compatibility for that endpoint type.

## Stream Deck + preset and block view

The four upper keys represent preset slots 1–4 in signal-chain order. Preserve empty positions. A key press selects that block for the four dials. Each touchscreen segment shows its parameter name and formatted value. Holding the rightmost segment advances one group of four. A preset change invalidates old slot and dial assignments before the next encoder write. Block selection on the Deck can be local; changing the open panel in AM4-Edit requires independent verification.

The [forgefx-midi AM4 codec](https://github.com/sKuhLight/forgefx-midi/tree/master/src/am4) describes four slot registers, block type IDs, parameter names and value formatting. Its blockTypes.ts comment and setParam.ts implementation differ by one on the starting slot address. Confirm slot order from a known preset capture. Also verify the order of the visible editor controls separately from parameter IDs or poll order.

For the first capture use the ordinary v0.2.0 bridge with the saved A/B routing. Start on another preset, recall a known four-block preset in AM4-Edit, click Amp and capture the visible controls and values in a screenshot. Change one named parameter to a recorded value, pause, then change it again. Stop the bridge with Ctrl+C and retain the timestamped log. Compare editor requests with hardware replies. Check whether labels, units and layout are present or must be supplied by a firmware-aware catalog.

## v2.10 synchronization reference

The reviewed source is AM4_Code2_v2.10_Hardware_Three_Way_Sync_Fix.bmtp. The transparent bridge implements the two existing editor/hardware routes. It originates no reads or writes. Preserve these controller rules when implementing the Stream Deck actions:

- Observe editor action 26 reads on Amp block 3A to select Bass/Mid/Treble layout (0C/0D/0E or 3E/3F/40). Invalidate the affected caches on a layout change.
- Gain 0B, Presence 1E, Depth 1A, Master 0F and Level 00 have fixed addresses. Observe editor action 02 writes and hardware action 0D replies passively. Hardware replies refresh the cache even after local movement. Suppress duplicate display updates only. Hardware feedback depends on which parameters AM4-Edit polls.
- On a cold encoder, accumulate deltas until the action 0E read seeds the value. Preserve acceleration, direction changes, the 110 ms movement gap and the Level scaling. Use the original per-control packing and checksum rules.
- Consume only the expected hardware action 02 replies to controller-originated writes, using the matching parameter, count and 75 ms guard. Editor-originated requests and their replies pass in both directions.
- The first controller acceptance test must alternate edits on hardware, editor and dial for each of the eight controls, including both tone layouts. Check dial graphics and confirm the next detent starts from the latest actual value.

The Windows bridge, the existing JavaScript router tests, and the future Stream Deck plugin have different acceptance criteria. The plugin UI and controller-write path follow the transport tests.

## Paired AM4-Edit video and SysEx capture, December 1, 2026

Bridge 0.2.0 logged 14,307 complete SysEx messages in each direction and zero missing log entries. The video showed WAH, AMP, DLY, REV on the first preset and WAH, AMP, DLY, PHR on the second. Hardware replies to descriptor reads (address bytes `5D 0F 0D 00` following the block ID) contained the full names WahWah, Amp, Delay, Reverb and Phaser plus their short labels. In these replies the unpacked payload contains the full name at byte offset 4 and the short label at offset 36. The sequence of those four descriptors matched the visible chain on both presets. A same-preset block reorder is still needed to verify slot tracking independently of block identity.

On the JMPre-1 Clean1 Amp page, AM4-Edit requested these parameters of block `3A 00`. Hardware replies with operation `0D 00` carried the following display text at offset 8 of the unpacked payload. To unpack, concatenate the seven low bits of each payload byte most significant bit first, then read successive eight-bit bytes. The payload starts at SysEx byte offset 16 and excludes the checksum and terminator.

| Edit label (from video) | Parameter address bytes | Hardware display text |
| --- | --- | --- |
| Gain | `0B 00` | `3.55` |
| Bass | `3E 00` | `-1.92` |
| Mid | `3F 00` | `-1.68` |
| Treble | `40 00` | `9.60` |

The recorded Gain sweep ended at 3.02. For this model the bridge can obtain the displayed values directly from hardware replies. The capture does not establish a general source for parameter labels, page order, or a command to select the editor's active panel from an external button.

## Same-preset block reorder, December 1, 2026

In X1 Cleans, the video shows Delay moving from slot 3 to slot 2 and back. The bridge recorded 8,097 complete SysEx messages toward hardware and 8,096 toward Edit, with zero missing log entries. The four effect descriptors in each completed polling cycle followed the visible chain.

| State | Effect descriptor IDs in order (hex) | Visible chain |
| --- | --- | --- |
| Before moving Delay | 5E 3A 46 5A | WAH, AMP, DLY, PHR |
| Delay moved left | 5E 46 3A 5A | WAH, DLY, AMP, PHR |
| Delay restored | 5E 3A 46 5A | WAH, AMP, DLY, PHR |

Edit wrote to address bytes `4E 01 10 00 01 00` on the first move and `4E 01 11 00 01 00` on the return. Both hardware responses included the display text `70` (Delay ID 0x46 in decimal). The reordered descriptor cycle began at 15:49:44.499 UTC and the restored cycle at 15:49:50.248 UTC. A cycle just after the second write still showed the previous order. For a passive display, collect a complete cycle before updating the four buttons and exclude the trailing Control descriptor (ID 0x02). This test verified the middle-slot swap with Edit open. Stream Deck + hardware testing remains pending.

## Editor block selection, December 1, 2026

The video starts on Delay in X1 Cleans. With the chain unchanged, the operator selected Amp, Delay, then Amp. Bridge 0.2.0 recorded 5,496 complete SysEx messages each way with zero missing log entries.

| Visible selection | UTC of first matching Edit request | Block ID | Following address and operation bytes |
| --- | --- | --- | --- |
| Amp | 15:52:43.457 | `3A 00` | `01 7D 17 00` |
| Delay | 15:52:47.998 | `46 00` | `01 7D 17 00` |
| Amp | 15:52:52.939 | `3A 00` | `01 7D 17 00` |

Each event was followed by reads for the selected block. Both Amp events also included the same operation for ID `4E 01` during setup. For a passive display, use the following block-specific parameter reads to confirm the panel. The preceding reorder test also produced this operation during refresh. It is evidence of panel activity, and its effect when sent by an external controller remains untested.

On Delay selection, the hardware returned Digital Mono and formatted values including Time `500 ms` (parameter `0C 00`), Feedback `10.0 %` (`0E 00`), and Mix `30.0 %` (`01 00`). These were initial reads during panel selection. Encoder writes to these Delay parameters were outside this test.

## External Delay request while Edit displayed Amp

On December 1, 2026, a Code 2 button press (`90 04 40`) triggered Bome to send the captured Delay request to AM4 Control (A). The bridge trace shows two requests during initial Delay activity, followed by a switch to Amp polling. At 16:08:01.250 UTC, while Amp polling was active, the bridge forwarded one isolated Delay request. The AM4 returned a matching response about 5.5 ms later. Edit continued polling Amp Gain, Bass and Mid through the end of the capture, and the operator observed no panel change. Bome displayed four sends without timestamps, so individual presses cannot all be matched to this trace.

The single request successfully elicited a hardware reply. It did not switch the visible editor panel in this test. A Deck key can select a local parameter page independently. External control of Edit’s visible panel remains unverified.

## Desktop slot selection via Windows UI Automation

On December 1, 2026, the operator confirmed that running [Test-EditSlot.ps1](../bridge/Test-EditSlot.ps1) with `-Slot 2` opened the Amp panel on X1 Cleans. The probe locates the radio button whose accessible name starts with `Grid row 0 column 1:` in the AM4-Edit window and calls its selection action. The lookup uses the slot index and requires no stored mouse coordinates. The operator then moved AM4-Edit to a different screen position and ran the probe with `-Slot 3`. The lower panel switched from Amp to Delay and displayed Digital Mono. Triggering the same selection from a physical Stream Deck + key remains untested.
