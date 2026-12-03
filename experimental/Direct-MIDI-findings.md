# Direct MIDI rig findings

The Windows rig opened the physical AM4 ports with Edit and the experimental Bridge simultaneously. The hardware screen followed Virtual Plus turns immediately in the owner's test. Edit followed hardware knob turns immediately but intermittently displayed old values after VP turns.

| Test | Change | Rig observation |
| --- | --- | --- |
| 1 | Periodic short Gain reads | Edit could blank while the hardware and Deck held the correct value. |
| 2–3 | Passive Gain feedback and relative turns | Stable values. Edit sometimes caught up seconds after the hardware and VP. |
| 4 | Request a display-format reply after a pending Deck turn | Fast hardware replies. Visible Edit lag persisted. |
| 5 | Absolute Gain writes during confirmed bursts | Visible Edit lag persisted with the absolute command active. |
| 6 | Full AM4 Control profile over the shared physical ports | All VP functions tried appeared to work. Hardware responded immediately to VP. Edit showed more lag than with the loopback Bridge. |

At 15 seconds in the test 5 video, VP reads 4.84 and Edit reads 4.90. In the available session log, all 47 absolute sends had a following same-action hardware reply, with a median interval of 1.25 ms and a maximum of 3.50 ms. Shared replies have no transaction ID. The log ends mid-frame before the video's final catch-up. It measures the Bridge's input, not Edit's receipt or redraw.

Test 6 was a hands-on functional check. Edit latency was compared by observation. The loopback Bridge remains the supported route, and the full-plugin direct build remains available for testing.
