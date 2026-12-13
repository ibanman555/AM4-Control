# Direct Test 0.2.54.1 compared with Windows 0.2.53.0

The original encoder-priority plugin is the reference. Keep it installed for rollback. Direct Test is an instrumented experiment. Timing and control parity on a physical rig are open questions.

| Area | Confirmed 0.2.53.0 | Direct Test |
| --- | --- | --- |
| Edit ports | AM4 Control (A) in both directions | AM4 MIDI In and AM4 MIDI Out |
| Engine | Persistent SD+ router with physical and B ports | Hidden x64 engine sharing the two physical ports, no virtual endpoint access |
| Lifetime | Independent scheduled task | First Direct Test profile appearance through Back, last profile disappearance or host exit |
| Commands | Shared Gain pipe | Private child pipes with IDs, expiry and USB connection generation |
| Input validation | Live Edit layout and parameter checks | Retained, with scene/channel checks, token, transition, age and generation guards |
| Feedback | UI Automation discovery and values | Same displayed values, plus an independent physical response trace and qualified motion seeds |
| Amp acceleration | Private read, normalized write and local burst state | Same signed tick curve on confirmed samples. Unconfirmed turns use hardware-relative detents |
| TYPE | Focus, cursor and keystrokes | Latched strip, UI Automation invocation and adjacent row selection. No global input fallback |
| Logging | Development latency files | Two bounded per-session files, optional disable flag and local ZIP collector |

## Update from 0.2.54.0

[The timing report](TIMING.md) describes the previous session, the passive display sweep check, the extra identity validation for affected turns and the limits of the offline replay. The installer updates the experimental UUID only. Its profile and all 384 control identifiers are unchanged from 0.2.54.0.

## Reused work

The client starts from the exact 0.2.53.0 handoff. Its resolver, Amp models and choices, effect addresses, display catalog, discovery aliases, tiles, type strip, graphics, dial layouts and notices are reused. The profile generator changes identifiers in a copy of the supplied 32-page layout. It preserves all 384 positions, controls and settings. Direct Test has its own launcher, category and profile. It does not run the previous setup script. Both old and new plugin records can exist at once.

The 400 ms motion quiet period, 900 ms healthy and 450 ms recovery layout intervals, 16 ms idle loop, immediate work before idle scans, live identity checks, disabled positions and missing-sample recovery are retained. The client keeps the original control resolution, including 38 mapped Pitch labels and the existing restrictions for unknown Pitch, NAM, cabinet, GEQ and model-specific controls. This build adds no mappings. A block hold uses its slot's identity. Short Tuner uses the original process-scoped toolbar button-down/up messages or UIA window close. This does not move the pointer. SAVE remains an explicit hold and Invoke. Selection, scene, channel and section changes use the original accessibility path.

The following measurements came from the earlier Windows tests.

| Prior rig measurement | 0.2.53.0 |
| --- | ---: |
| Median eligible turn to command dispatch | 2.18 ms |
| p95 dispatch | 5.19 ms |
| Maximum dispatch | 78.30 ms |
| p95 queue wait | 2.60 ms |
| Median command reply | 0.20 ms |

## Why the transport changed

The original router could see both request sources and withhold replies to its own private requests from Edit. A shared input exposes responses without showing the other client's outgoing request stream. No usable transaction identifier was found in the available parameter samples. In the recovered latency capture, 597 full Gain frames (481 display and 116 write responses) all had zeros at byte offsets 11 through 13. Unpacking the first two data bytes as a normalized 0–65534 value agreed with the formatted Gain text at offset eight of the unpacked payload in all 597 cases. The short zero-filled status frame with action 0x26 is excluded.

Previous direct tests found a blank Edit readout during periodic short reads. Relative nudges and absolute writes both left occasional lag. Test 5 recorded 47 absolute sends with a following same-action frame at 1.25 ms median, 3.50 ms maximum. It did not establish that Edit accepted those responses. A trailing display request did not resolve the lag. The subsequent panel probe was also unproven. Under the original router, median Edit read intervals were 169.94 ms on Gain and 102.51 ms on Delay Time. Typical hardware read replies were under a millisecond. Delayed Edit requests, ignored shared replies and delayed UI updates remain plausible.

The test uses the WinRT MIDI interface already exercised with this hardware. Microsoft's Windows MIDI Services background describes WinRT and WinMM compatibility and shared access. A transport change alone has no demonstrated way to make Edit consume another client's reply. The test records callback and port-relative timestamps before considering a switch to a different API. There is no new MIDI SDK runtime requirement.

- [Microsoft on the Windows MIDI stack](https://devblogs.microsoft.com/windows-music-dev/troubleshooting-recent-midi-issues-in-windows-11/)
- [WinRT message timestamp semantics](https://learn.microsoft.com/en-us/uwp/api/windows.devices.midi.imidimessage)
- [Prior experiments and observations](https://github.com/ibanman555/AM4-Control/blob/27d711d06a26c05dddb03f605a0d978d084b5286/experimental/Direct-MIDI-findings.md)

## Motion and synchronization limits

Only explicit user actions can write. There are zero timer-driven MIDI reads, cold-start probes, post-turn queries or panel refresh messages. The engine never forwards or fabricates a reply. Display samples must pass header, length, padding, 7-bit data, XOR, address and action checks. The Deck continues to show Edit's verified captions and meters. A faster standalone hardware estimate would conceal the lag under investigation.

For the same Amp addresses as the SD+ Bridge, normalized steps use 1, 2, 5, 10 and 20 thousandths starting at detents 1, 3, 5, 8 and 12. A reversal or 110 ms gap resets the streak. A fresh physical sample has to agree with the validated caption or follow a single unambiguous burst in a short time window. Same-action correlation is provisional. With no usable sample, overlapping messages or lost feedback, the engine uses one existing relative command per detent. The first turn or a cold burst may therefore feel different. It does not extrapolate a value or perform a deferred write when a reply arrives. Other controls retain their mapped command class. Expired turns (100 ms), backpressure, an incomplete panel or a transition can drop input. Rejections are logged. Slow full scans already under way cannot be preempted.

TYPE requires the accessible current picker row and adjacent choice. Some versions or large model lists may hide them. The selection then stops and the picker may need manual dismissal. UIA discovery should start with Edit restored. Minimized Gain relies on the established live controls remaining readable. These are important hardware tests.

## Reading the evidence

The collector gathers the plugin's monotonic milliseconds and UTC along with native QPC ticks, frequency and UTC. Each process has its own clock origin. Join send/reply by ID and epoch, candidate frame by input index. A send result records a WinRT submission. The next same-action frame is a candidate only. The logs do not see inside Edit or capture pixels. An Edit observation timestamps when the accessible value was read. A Deck display send timestamps the host call.

For a developer with Python 3.11 or later, run the included analyse.py on the collected ZIP. It reports dispatch, the send call, candidate arrival, display-read cadence, isolated matching Edit observations and Deck send times. Continuous turns can coalesce. Test one detent per second for clean comparisons. If commands and native responses are quick while matching Edit captions are late, compare the 0x0D arrival cadence. A large gap before the next display response is evidence to investigate Edit polling. An updated display reply well ahead of a matching caption points to the Edit/UIA stage. If captions change promptly and the display send is late, investigate the plugin. Record video to separate actual repaint from sampling time.
