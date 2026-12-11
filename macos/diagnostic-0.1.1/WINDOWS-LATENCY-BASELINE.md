# Encoder latency evidence — December 8, 2026

| Metric (ms) | 0.2.52 | 0.2.53 | Meaning |
|---|---:|---:|---|
| Encoder event to pipe send, median | 3.62 | 2.18 | Not physical detent-to-hardware latency |
| Encoder event to pipe send, p95 | 75.82 | 5.19 | 93% improvement; 95% below 10 ms target |
| Encoder event to pipe send, max | 209.84 | 78.30 | Rare full-scan blocking still possible |
| Queue wait, p95 | 73.65 | 2.60 | Before per-turn validation |
| Bridge pipe reply, median | 0.28 | 0.20 | Not a fresh hardware acknowledgement |

0.2.52 capture: 787 encoder events, 729 Bridge commands and replies. Full scans median 80 ms; ten slowest commands behind full scans. No Bridge MIDI log in this capture. 0.2.53 capture: 717 events, 715 commands/replies, two events combined, total signed ticks preserved. All 139 Delay Time commands matched outgoing SysEx; approximate median 0.8 ms, max 1.3 ms from plugin dispatch to logged outbound MIDI. Cross-process log timestamp alignment limits precision. This is not a measurement of physical screen or audio response. Edit request intervals observed: Gain median 169.94 ms; Delay Time median 102.51 ms. Hardware replies to those requests median 0.75/0.74 ms respectively. Earlier isolated display updates often 200–300 ms. Polling is a plausible source of residual feedback lag; no proof that forcing unsolicited responses is supported.

User report for .53: “Big improvement. hardware is responding immediately, edit is lagging the same with encoder or hardware. this is the new working plugin”. This is the acceptance of the new Windows baseline. The seven lifecycle checks passed on .51; byte-identical persistent-router code in .53, but no independent full rerun of those seven checks on .53 recorded here. Do not advertise every mapping or macOS as tested.

## Scheduling change to retain

0.2.52 instrumented .51 without intentionally changing encoder policy. 0.2.53 modifies blocks.js, latency.js and manifest.json relative to .52. Queue first; full layout scan deferred until 400 ms quiet after encoder motion; idle full layout interval 900 ms when valid live feedback exists (450 ms discovery/recovery). Keep live Active-Layout/parameter checks and visible feedback. If sample count falls short of requested controls, invalidate feedback view and request immediate discovery (`nextLayout=0`); invalid layout must not be reused. No change to tick sensitivity, mapping, MIDI writes, or Bridge binary. Full scans already running are not preempted. The pure `idleScanDecision` function is exported for isolated policy tests. Timing uses monotonic clock. Exact code and patches included.

## Future feedback investigation (NOT implemented)

Do not replace .53 with an untested faster-feedback build. Establish exact SD+ Bridge C# source provenance first. Instrument request, write, response, cache age, editor delivery and display render timestamps; distinguish cached command reply from confirmed hardware value. Prefer passive verified hardware responses; correlate block instance, parameter, preset, model and channel; invalidate on context changes/disconnect. Only test extra rate-limited queries or unsolicited reply handling on a separate branch after protocol verification. Avoid feeding a response to Edit that it cannot associate with its own request. Do not send guessed values, create duplicate writers or change the editor routing. Test hardware changes, Edit changes and Stream Deck turns including reversal/stop, preset/model/channel changes, USB reconnect and Edit restart. Preserve responsiveness p95 <10 ms goal; feedback <50 ms is a goal, not achieved. Record physical/video feedback separately from software timing. No promise of eliminating Edit polling lag.

## Reproduce measurements

Use exact Windows .53 with existing persistent router. On a test preset near middle Gain: ten isolated one-click turns one second apart; 5s slow CW; 5s fast CW; 5s fast CCW; 10s reversals; abrupt stop; hardware-only Gain 5s. Repeat continuous tests on Bass and Delay/Reverb; leave 3s between groups. Run supplied collector v2 immediately. Correlate `encoder event records`, `worker_start`, `worker_reply`, `pipe_send`, `pipe_reply`, `turn_result`, `display_send` by trace IDs; use actual event names in source. Measure first event to dispatch including coalesced turns, not just last event; report tick totals and dropped traces. Capture includes private logs; do not publish without review. Raw captures are included in Work handoff only; Mac handoff receives summary and analyzer.
