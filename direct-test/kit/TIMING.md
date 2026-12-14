# Evidence from the 0.2.54.1 recordings

Times are calculated within each process. The engine interval begins at its own start and ends at usb_connected. Helper intervals begin at plugin session start. Only visibleFeedback replies containing samples count as successful reads.

| Measurement | First fresh PC recording | Later recording |
| --- | ---: | ---: |
| Native MIDI connection | 0.587 s | 0.556 s |
| Plugin received online | 0.657 s | 0.658 s |
| Initial 5 s timeouts | 34 | 10 |
| First helper response | 178.312 s | 56.197 s |
| First successful request duration | 4,885.02 ms | 4,975.88 ms |
| Nonempty feedback reads | 882 | 4,055 |
| Median feedback read | 11.50 ms | 13.99 ms |
| Engine exit code observed by plugin | 0 | 0 |

The last attempt in the cold run came within 115 ms of another timeout. Repeating the same cold work is a credible amplifier. Neither log identifies a particular DLL, antivirus scan or UIA call as the initial cause. The second run initially said Open AM4-Edit. Its first panel appeared around 64.65 seconds. Four more worker timeouts occurred much later. The old native log filled around 433 seconds, so later events cannot all be correlated with raw MIDI. A zero exit code alone does not prove every shutdown callback ran.

The later log contains 474 eligible inputs, 12 merges, 77 stale turns, 34 rejected turns and 351 results. Of these, 338 reached the send path and 13 were unmapped. Sent does not certify the target changed. The missing channel observations include a roughly 1.94 second gap between coherent A readings. The older log did not retain every raw slot caption. It cannot establish whether the hardware itself changed channels.

A separate prior recording contained a Delay refresh sequence with a 37.59 ms lead and a 3.18 second display gap. Replaying 557 sends through the changed rule identified two candidates (228 and 230). The maximum simulated wait was 17.87 ms. Offline replay cannot establish whether the display freeze will disappear.

## Check a new recording

Look for helper_start, helper_stage, helper_first_result, helper_state, worker_timeout, helper_stderr and helper_exit. Compare the elapsed time before script with uia, helper and catalog, then the first UI read. Compare protection-history times separately if available. A gap before script does not identify antivirus as its cause. Compare channel_observation, channel_draw, uncertain_target, rejected_turn, stale_turn and turn_result to the Edit display. Use UTC to line up processes and monotonic intervals within one process. A matching response is a candidate association, not a transaction identifier.

The 0.2.53 handoff replay preserved all 715 eligible commands after two merges, covering 512 Gain, 64 Bass and 139 Delay Time with signed sum -23. This checks the pre-transport command stream only. The previous physical reference measured 2.18 ms median and 5.19 ms p95 encoder dispatch. No equivalent 0.2.54.2 physical measurement exists yet.
