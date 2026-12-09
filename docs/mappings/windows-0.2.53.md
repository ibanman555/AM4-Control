# Windows 0.2.53 mapping reconciliation

The exact five runtime catalogs are committed at [the current plugin source](../../streamdeck/com.ibanman555.am4-control-response-test.sdPlugin), together with the matching resolver and notices. All five are byte-identical to the 0.2.51 handoff.

## Current mapping documentation

- [0.2.53 runtime mapping audit workbook](AM4-0.2.53-Runtime-Mapping-Audit.xlsx): separate sheets for all five exact catalogs, prior/current values, change classification and provenance. This supersedes the two earlier reference workbooks for runtime data; the originals are retained as historical evidence.
- [Complete structural delta CSV](AM4-0.2.53-runtime-delta.csv): all 641 changed/added JSON leaves against the previous repository main commit `33ded0cabe24891142109e9ea05eae436c2c8a76`. Array paths are positional. A JSON leaf is not a unique parameter or an independent hardware test.
- Historical workbooks: [amp](AM4-Amp-Parameter-Map.xlsx) and [effects](AM4-Effects-Parameter-Map.xlsx). These have not been rewritten row by row; the new audit compares the exact runtime JSONs, not inferred workbook addresses.

| Catalog | Previous leaves | Current leaves | Changed | Added |
|---|---:|---:|---:|---:|
| amp-controls.json | 2079 | 2079 | 3 | 0 |
| amp-choices.json | 120 | 120 | 0 | 0 |
| effect-controls.json | 611 | 651 | 0 | 40 |
| display-catalog.json | 6855 | 6969 | 0 | 114 |
| discovery-mappings.json | absent | 484 | 0 | 484 |

Three amp mapping differences: Archean Bright 46 → 148; Hipower Jumped Normal Gain 81 → 11; Hipower Jumped Treble Gain 11 → 81. The effect delta includes Delay modulation depth and PIT block/parameter data. The display delta includes corresponding labels and selected ranges. The discovery catalog captures model-specific aliases and controls; it was absent in the previous repository. These are differences from the older repository, **not changes introduced by the 0.2.53 encoder scheduler**.

The resolver depends on model, block, slot, section, identity, enabled state and value kind. Do not infer addresses from generic labels or historical audit rows. Historical discovery contains 251 amp models; this is not a hardware-verified coverage count. NAM and some model-specific controls remain unmapped or unverified. Preserve disabled positions, CAB side and exclusions, PIT model/voice context, bipolar GEQ and fail-closed behavior. Raw private captures are not published.
