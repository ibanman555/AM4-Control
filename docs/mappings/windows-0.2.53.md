# Windows 0.2.53 mapping provenance

The exact five runtime JSON catalogs in the verified handoff are authoritative: amp-controls.json, amp-choices.json, effect-controls.json, display-catalog.json and discovery-mappings.json. They are byte-identical to 0.2.51. The resolver also depends on model, block, slot, section, identity, enabled state and value kind; spreadsheets alone do not establish valid writes.

The exact catalogs are now committed at [the current plugin source](../../streamdeck/com.ibanman555.am4-control-response-test.sdPlugin). The existing workbooks and older repository plugin remain historical until reconciled against those catalogs. Do not infer addresses from audit rows or generic labels. Historical discovery contains 251 amp models; this is not a hardware-verified coverage count. NAM and some model-specific controls remain unmapped or unverified. Preserve disabled positions, CAB side and exclusions, PIT model/voice context, bipolar GEQ and fail-closed behavior. Preserve third-party notices.

Source import is complete. Workbook reconciliation remains pending. No raw private captures are published.
