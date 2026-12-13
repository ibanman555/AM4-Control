# Direct Test 0.2.54.1 timing experiment

## What the 0.2.54.0 recording showed

The 83-second recording contains 425 Gain turns and 114 Delay Mix turns. The engine submitted all 539 commands, including 550 MIDI frames because some relative turns have multiple steps. Each frame had a subsequent same-address, same-action candidate. All 402 absolute Gain candidates were within one normalized unit of the command. There were no reported dropped log rows, command rejections, unexpected USB disconnects or command timeouts. The engine exited with code 0 after Back.

| Stage | Median | 95th percentile | Maximum |
| --- | ---: | ---: | ---: |
| Initial turn queue | 0.02 ms | 3.63 ms | 22.80 ms |
| Accessibility validation | 2.41 ms | 4.79 ms | 12.13 ms |
| Eligible turn to engine dispatch | 3.23 ms | 6.74 ms | 25.69 ms |
| Dispatch to local engine reply | 0.18 ms | 0.31 ms | 4.37 ms |
| WinRT submission call | 0.08 ms | 0.11 ms | 2.59 ms |
| Start of native send to candidate input | 1.04 ms | 2.84 ms | 4.75 ms |

For comparison, the confirmed 0.2.53.0 handoff measured 2.18 ms median and 5.19 ms p95 to dispatch. The extra millisecond in the Direct Test median cannot explain a pause of several seconds.

In a stable view, the usual interval between formatted parameter replies (0x0D) had a median of 102.41 ms for Gain and 103.72 ms for Delay Mix. Six Gain gaps and two Mix gaps lasted 3.11 to 3.21 seconds. Other incoming MIDI continued during those gaps. Each of the eight gaps started in a display sweep that also contained a Deck write. Other overlapping writes completed without a long gap. This association justifies testing timing. It does not establish causation.

For nine isolated Gain changes that could be matched by caption, the median from a candidate input to the accessible value in Edit was 478 ms. The slowest took 2.18 seconds. For three isolated Mix matches the median was 151 ms. Four isolated cases had no matching changed caption before the next turn, reset or three-second limit. The median from observing a matched change in Edit to sending it to Stream Deck was 0.11 ms for both controls. These measurements exclude physical display repaint time. Overlapping turns may coalesce.

## What changes in 0.2.54.1

The test listens for an incoming display sequence also present in the earlier two-sided router captures. In 751 qualifying sweeps the first 206/2022 response followed 2/2022 within 12 ms. The client recognizes that first occurrence only. It ends the window on 62/2022, 1/2022, 206/63, or the next cycle. These pairs refer only to observed block and field numbers in validated 0x0D frames. The test never transmits a request to those markers.

If a validated turn would write during that window, the plugin returns the turn to the head of its own queue. It resumes validation when the sweep ends. A missing end marker has a 24 ms fallback from receipt of the opening marker. Windows scheduling, IPC and validation can add time. The 100 ms original event deadline stays in force. No target value or MIDI command is prepared before the second identity check. Navigation, a stale view, Back or lost USB can still cancel the turn. Non-encoder operations keep their existing paths. No new MIDI reads, retries, synthetic feedback or changes to sensitivity, mappings, graphics or MIDI preferences were introduced.

Offline replay using native first-send timestamps selected 50 of 539 commands, including all eight overlap cases. The remaining time to the end marker was 4.21 ms median and 18.37 ms maximum for those 50. The other 489 fell outside the window. This is a retrospective simulation on the same capture used to choose the timing rule. It cannot predict the actual new dispatch times, subsequent MIDI traffic or the response of Edit. IPC can miss the beginning of a sweep. The new logs capture both realized waits and remaining native overlaps.

## How to decide

Repeat the same Gain and Delay Mix movements on the same preset. Include single detents and rapid reversals. Stop for four seconds after a burst. Press Back and collect before reopening. Check the hardware, Edit and touch strip together. Verify the interactions in TEST-AND-RESTORE.txt.

The included analyse.py accepts either log version. It skips observations without a resolved address, pairs batched transmit frames by command and order, and excludes view resets from the display intervals. It uses monotonic clocks for durations and UTC to align view boundaries. Compare refresh waits, timeouts, residual overlaps, gaps of three seconds or more, matching caption delay and p95 dispatch. If gaps continue with no overlap, this timing rule is insufficient. If the gaps disappear but Edit still lags, compare the returned captions and accessibility timestamps. Always compare with physical controls on the same rig.

Shared-port traces do not show Edit's outgoing queries or a transaction identifier. A matching input is provisional. The software cannot measure Edit's internal acceptance or when either screen actually repainted. No improvement on real hardware has been verified for 0.2.54.1. Keep 0.2.53 as the supported setup.
