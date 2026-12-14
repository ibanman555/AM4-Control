# Mapping audit

The automated audit uses the 0.2.53 production files verified against baseline.json and 24 historical discovery CSVs. It replays 1,410 panels, including controls hidden by the older duplicate filter. A control here means a distinct combination of family, model, section, caption, kind and Cab side. Shared controls repeated on multiple pages are separate test contexts. These counts do not estimate the total controls available on current hardware.

| Evidence category | Controls |
| --- | ---: |
| Verified on physical 0.2.54.2 hardware | 0 |
| Observed communication or targeting failure on 0.2.54.1 | 7 |
| Mapped, still unverified | 13,581 |
| Unmapped | 127 |
| Unavailable or intentionally excluded | 505 |
| **Total** | **14,220** |

The seven failures are counted separately even when a guard now blocks the mapping. Six retain a command for retesting. The excluded group contains 502 numbered Cab selectors and three Drive Tone switches. Other disabled controls are tested for write rejection. Actual enabled state is dynamic. The 127 unresolved controls exclude NAM, for which no usable historical panel was present.

## Findings and corrections

- Shiver Clean at preset W2 (zero-based 89) showed Bypass Off. All 12 encoder events failed to reach MIDI. Across Shiver Clean, Legend 100, JMPre-1 Clean1, SV Bass 1 and NoAmp Bass Pre there were 76 such Bypass events. Another 25 targeted Bright on SV Bass 1. The old hot path admitted knobs only. Full scans often took 200 to 310 ms, beyond the 100 ms deadline. The corrected path checks live toggle state and identity before sending. W2 retains DIRECT 58 3 7 1 with one state change at a time. Repeated and pending requests are recorded. Test both directions on real hardware.
- NoAmp Bass Pre sent 34 Drive commands toward 118/11. Incoming captions moved from 3.91 through 6.20 to 5.74 and the Edit Presence reading matched the start and end. Edit Drive stayed 2.41. The 104 matching observations at 118/49 are constant and cannot confirm a mapping. The cross-write is blocked. Presence remains unresolved. No new address was guessed.
- Of 25,524 source rows, 8 had malformed status and 11,296 were repeated observations. There were 4,059 historical hidden observations, included where structurally usable. No two distinct controls resolved to the same active address on the same reconstructed panel. No one control had multiple nonempty historical addresses. This does not rule out wrong targets.
- 523 historical address records differ from the working 0.2.53 resolver. They include 502 side-specific Cab Distance records, 15 layout-dependent GEQ bands, three Drive Tone switches and three ambiguous Reverb Time controls. Existing safeguards and corrected Cab addressing are retained. Only the NoAmp guard changes the 0.2.53 target result.
- The additional catalog parity tests evaluate all 251 amp maps (2,079 pairs) and 17 effect catalogs (634 labels). The historical panel matrix has 616 family/model combinations across 18 families. The native harness checks both directions for 13,587 writable contexts, including a physical-frame checksum and corruption rejection, action and address on every generated command. It checks signed meters at three values for 10,943 contexts with range metadata. That exercise tests code consistency, not the actual firmware endpoints, unit conversion or response latency.

Audit/catalog.csv lists each control, historical address, old and new resolver output, evidence category, available range and enum metadata, directional command and repeat count. Audit/coverage.json contains family totals. A blank address or range is unknown. The mapper independently measures supported hardware responses. Discoveries stay outside the production catalog.
