# Windows 0.2.53 — confirmed development baseline

[Current Windows beta 2 with capped Bridge logging](https://github.com/ibanman555/AM4-Control/releases/download/v0.2.53-beta.2/AM4-Control-0.2.53-Windows-Beta-2.zip). Existing public beta 1 routers can use Update-Router.cmd. The original development and beta 1 records follow.

[Download the Windows 0.2.53 beta kit](https://github.com/ibanman555/AM4-Control/releases/download/v0.2.53-beta.1/AM4-Control-0.2.53-Windows-Beta-Quick-Start.zip). Extract the entire ZIP and follow **START-HERE.txt**. The kit includes the Stream Deck plugin, AM4-Bridge-SDPlus.exe and Windows router setup. For an existing router installation, follow the upgrade instructions in **DETAILED-INSTRUCTIONS.txt**.

[Download the expanded Windows beta test checklist](AM4-Control-0.2.53-BETA-TEST-CHECKLIST.txt). It adds 20 control checks for the published no-file-log beta, including encoder pushes, TYPE selection, bypass, preset stepping and tuner/save. The timings and diagnostic log paths below apply to the original instrumented development build.

The [published beta source and installer scripts](../windows/beta-0.2.53.1/) correspond to manifest 0.2.53.1. The [build notes](../windows/beta-0.2.53.1/Developer-Notes.txt) identify the Bridge source revision embedded in the original executable and document the beta logging changes. Use the complete release ZIP for installation.

The hashes and bootstrap procedure below document the earlier development package. The published beta kit has its own SHA256SUMS.txt and installation procedure.

## Exact artifacts (SHA-256)

| File | SHA-256 |
|---|---|
| AM4-Control-0.2.53-Encoder-Priority-Test.streamDeckPlugin | `e1aa03752ae730dd23afc6b632fae77dddbadb93dfff478bb97cca8e8f7a253e` |
| AM4-Control-0.2.51.streamDeckPlugin | `7e3cd9e7fdd30be376d11ed1b9568dc51d9d1137edc21bd2a4d04f046bcd9dc5` |
| Embedded AM4-Bridge-SDPlus.exe | `b2012bf7530d3110d6216bc201e738be47999aae4513fb559ed5407b9ae1fb86` |
| Original AM4-Control-Router-Setup.ps1 | `938f5e1647b4b2bcb6fa8b04c1f61b0b23a334680c3039b5a9d8bf8faa83a944` |

Manifest 0.2.53.0; UUID `com.ibanman555.am4-control-response-test`; profile `am4-control-layout-3`. Original diagnostic filename and inherited text retained deliberately. The embedded executable is the archived 0.3.5 SD+ candidate 1; matching C# revision is unresolved. Do not rebuild or substitute it from the historical Bridge workflow.

## Historical development installer

See [README](../README.md#current-windows-development-baseline--0253). The original script is locked to manifest 0.2.51.0. Existing configured 0.2.51 users upgrade in place without setup. New users install 0.2.51, create the persistent A/B pair, configure both Edit ports A, install and verify the original router task, then upgrade to 0.2.53. No one-step fresh 0.2.53 setup is claimed. Roll back to 0.2.51 using the same UUID without removing the router. Earlier standalone builds require removal of the persistent task and restoration of physical ports; do not mix architectures.

The per-user task `AM4 Control Router` launches the single hidden Bridge with `--streamdeck`. Plugin launcher requests the existing task; Back/quit only disconnects the plugin. Keep router active independently. No repeated Edit preferences switching.

## Encoder responsiveness

| Metric | 0.2.52 | 0.2.53 |
|---|---:|---:|
| Median dispatch (ms) | 3.62 | 2.18 |
| P95 dispatch (ms) | 75.82 | 5.19 |
| Maximum dispatch (ms) | 209.84 | 78.30 |
| P95 queue wait (ms) | 73.65 | 2.60 |
| Median pipe reply (ms) | 0.28 | 0.20 |

Queue turns before routine discovery, defer full layout scan until 400 ms motion quiet, use 900 ms idle interval when live feedback is valid and 450 ms discovery/recovery. Incomplete feedback invalidates the layout. Signed ticks preserved. No changes to MIDI writes or mappings. Measurements are software timing, not physical response or fresh hardware confirmation. Edit polling remains a plausible feedback bottleneck.

## Validation

Archive hashes, installer extraction and source byte parity (all 33 Git blob IDs verified), seven JavaScript syntax checks and seven isolated idle-policy tests passed locally. Seven lifecycle cases passed on 0.2.51; 0.2.53 confirmed responsive on the developer's rig, but no separate complete lifecycle rerun recorded. Fresh Windows installation, USB reconnection and reboot regression remain pending. macOS compatibility is not claimed.

Logs: `%LOCALAPPDATA%\AM4-Control\PersistentRouter\Router.log`, `Persistent-Plugin.log`, Bridge logs and `%TEMP%\AM4-Latency-<PID>.jsonl`. Trace buffering is bounded and may drop records; review captures for private data before sharing.
