# Direct MIDI Gain findings

The Windows rig opened the physical AM4 ports with Edit and the experimental Bridge simultaneously. The hardware screen followed Virtual Plus turns immediately in the owner's test. Edit followed hardware knob turns immediately but intermittently displayed old values after VP turns.

| Test | Change | Rig observation |
| --- | --- | --- |
| 1 | Periodic short Gain reads | Edit could blank while the hardware and Deck held the correct value. |
| 2–3 | Passive Gain feedback and relative turns | Stable values. Edit sometimes caught up seconds after the hardware and VP. |
| 4 | Request a display-format reply after a pending Deck turn | Fast hardware replies. Visible Edit lag persisted. |
| 5 | Absolute Gain writes during confirmed bursts | Visible Edit lag persisted with the absolute command active. |

At 15 seconds in the test 5 video, VP reads 4.84 and Edit reads 4.90. In the available session log, all 47 absolute sends had a following same-action hardware reply, with a median interval of 1.25 ms and a maximum of 3.50 ms. Shared replies have no transaction ID. The log ends mid-frame before the video's final catch-up. It measures the Bridge's input, not Edit's receipt or redraw.

Gain has not passed the three-way display synchronization test. Keep the loopback Bridge as the supported route. Other parameters remain behind the Gain acceptance test. The direct path would warrant further development if a capture identifies what tells Edit to refresh on a physical knob turn that it misses on a remote write.
