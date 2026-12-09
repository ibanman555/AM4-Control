# AM4 Control for Stream Deck +

[Plugin website, downloads, and setup](https://ibanman555.github.io/AM4-Control/)

Control a Fractal Audio AM4 from one Stream Deck + key on Windows. Press **Open AM4 Control** to see the preset’s four blocks on the top row, in the same order as AM4-Edit.

Select a block and turn its four encoders. The touchscreen shows each parameter’s name, current value and meter above its encoder. Swipe left for the next four parameters, swipe right to go back, or press **Back** to return to your usual profile. Controls follow the selected amp model or effect automatically. Pitch (PIT) now has 38 addresses confirmed from actual editor writes, including voice controls, harmony, tempo, key, scale and tracking. NAM and some Pitch, Cab and other model-specific parameters remain unmapped or unverified.

Tap the left or right half of the strip for the previous or next parameter section. Press dials 1 and 2 for the previous and next block channel, or dials 3 and 4 for the previous and next scene. Parameter groups, sections, channels and scenes stop at their boundaries. Disabled parameters stay in their original encoder positions, are dimmed and ignore rotation. Hold a block key for one second to toggle bypass where supported.

### Change block TYPE

Hold encoder 1 for one second to enter full-screen TYPE selection. Release the encoder, then turn clockwise or counterclockwise to browse models. Press encoder 1 again to exit without changing the channel. The other three encoders are inactive while the TYPE display is active. Changing the type can reset parameters; save only intentional changes.

## Current Windows development baseline — 0.2.53

The developer confirmed immediate hardware response with the 0.2.53 encoder-priority build. The persistent router and mappings are unchanged from 0.2.51. This is development/prerelease software, not certification of every parameter. macOS development is separate and untested.

**Publication in progress:** the exact 0.2.53 installer and 0.2.51 bootstrap assets have been verified locally, but are not yet hosted in a GitHub release. The [exact 0.2.53 plugin source snapshot](streamdeck/com.ibanman555.am4-control-response-test.sdPlugin) is now committed, excluding the embedded executable. The older plugin directory, Bridge source and downloads are historical; the exact installer is still pending upload. Do not use a separately built Bridge as a replacement for the embedded SD+ executable.

[0.2.53 release and installation notes](docs/release-0.2.53.md) · [Mapping provenance and current audit workbook](docs/mappings/windows-0.2.53.md) · [Existing releases (historical)](https://github.com/ibanman555/AM4-Control/releases)

### Existing 0.2.51 persistent-router users

Install the exact 0.2.53 plugin over 0.2.51 when available. Do not rerun setup, recreate the MIDI loopback, delete the task, replace the Bridge or change Edit ports. The router stays running independently of Stream Deck.

### First-time installation (0.2.51 bootstrap required)

1. Use Windows 11, Stream Deck 7.1 or later and a USB-connected AM4. Create the persistent Windows MIDI Services A/B loopback as described below.
2. Install the exact 0.2.51 plugin first. Set both AM4-Edit MIDI ports to **AM4 Control (A)**.
3. Close any standalone Bridge, remove only its obsolete startup shortcut if present, then run the original 0.2.51 `AM4-Control-Router-Setup.ps1` in PowerShell. The script checks the installed manifest and embedded executable hash before installing the per-user `AM4 Control Router` logon task.
4. Confirm the task is running (`.\AM4-Control-Router-Setup.ps1 -Mode Status`) and that Edit and hardware communicate. The router's editor ports use B and its hardware ports use the physical AM4.
5. Install the exact 0.2.53 plugin over 0.2.51. Add **Open AM4 Control** to a Stream Deck + key. Back, profile switching and Stream Deck exit do not stop the router.

**Important:** the original setup script refuses an installed version other than 0.2.51.0. The bootstrap follows the confirmed 0.2.51 setup and 0.2.53 upgrade; a new clean-machine end-to-end test remains pending. Do not bypass the version check.

Enable Receive MIDI PC on the AM4 for preset stepping. Hold Tuner to invoke SAVE; press to toggle the tuner. Accessibility-dependent discovery/navigation may require a restored AM4-Edit window.

## Save the MIDI loopback across reboots

Windows MIDI Services must have an active configuration file (profile) to retain the loopback endpoints. Set this up once before configuring the bridge.

1. Install the [Windows MIDI Services tools](https://aka.ms/midireleases) if needed, and open **Windows MIDI Settings** from the Start menu. Close AM4-Edit and the bridge before restarting the MIDI service.
2. In **Global MIDI Settings → Configuration file**, choose **Create new**, name the profile `AM4 Control`, and select **Use this file**. In newer tools, open **Configurations → New configuration**, create the profile, and select **Use this one**. If you already have an active configuration, you may use it instead; preserve existing MIDI settings rather than replacing them with an empty profile. Approve administrator access and restart the MIDI service when prompted.
3. Open **MIDI 2.0 Loopback Endpoints** (or **Loopback Setup → MIDI 2.0 Loopbacks** in newer tools). Create a bidirectional pair with the base name `AM4 Control`. Leave the default unique identifier and A/B naming unchanged. Do not choose a single MIDI 1.0/basic loopback.
4. Enable **Retain this loopback pair across service restarts/reboots** (newer tools: **Keep this loopback after a restart**) before creating the pair. If this option is unavailable, check that the configuration profile is active. If a temporary AM4 Control pair already exists, close MIDI apps and replace it with a saved pair once, before selecting ports in the bridge.
5. In **Global MIDI Settings** or the MIDI Settings home page, ensure Windows MIDI Services is configured to start automatically at boot, if that option is available. Restart the PC and verify that both `AM4 Control (A)` and `AM4 Control (B)` return without opening MIDI Settings or creating them again.

| Application | MIDI input | MIDI output |
| --- | --- | --- |
| AM4-Edit | AM4 Control (A) | AM4 Control (A) |
| AM4 Bridge — editor ports | AM4 Control (B) | AM4 Control (B) |
| AM4 Bridge — hardware ports | Physical AM4 MIDI input | Physical AM4 MIDI output |

Keep the same saved loopback pair and active profile. Recreating the pair can change its Windows device IDs even when its name stays the same. For 0.2.53, use the persistent router setup above. Do not recreate a working pair or start a second Bridge. Historical standalone Bridge builds use a different installation path.

Microsoft references: [MIDI Settings configurations](https://microsoft.github.io/MIDI/tools/settings/#configurations) and [MIDI loopback setup](https://microsoft.github.io/MIDI/tools/midiloopbacksetup/).
