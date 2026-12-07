# AM4 Control for Stream Deck +

[Plugin website, downloads, and setup](https://ibanman555.github.io/AM4-Control/)

Control a Fractal Audio AM4 from one Stream Deck + key on Windows. Press **Open AM4 Control** to see the preset’s four blocks on the top row, in the same order as AM4-Edit.

Select a block and turn its four encoders. The touchscreen shows each parameter’s name, current value and meter above its encoder. Swipe left for the next four parameters, swipe right to go back, or press **Back** to return to your usual profile. Controls follow the selected amp model or effect automatically. Pitch (PIT) now has 38 addresses confirmed from actual editor writes, including voice controls, harmony, tempo, key, scale and tracking. NAM and some Pitch, Cab and other model-specific parameters remain unmapped or unverified.

Tap the left or right half of the strip for the previous or next parameter section. Press dials 1 and 2 for the previous and next block channel, or dials 3 and 4 for the previous and next scene. Parameter groups, sections, channels and scenes stop at their boundaries. Disabled parameters stay in their original encoder positions, are dimmed and ignore rotation. Hold a block key for one second to toggle bypass where supported.

### Change block TYPE

Hold encoder 1 for one second to enter full-screen TYPE selection. Release the encoder, then turn clockwise or counterclockwise to browse models. Press encoder 1 again to exit without changing the channel. The other three encoders are inactive while the TYPE display is active. Changing the type can reset parameters; save only intentional changes.

## Current development build — 0.2.42

The developer has confirmed the latched full-screen TYPE mode works on the physical Stream Deck +. This is still development software; the full parameter catalog has not been verified on hardware. The prepared package uses the archived SD+ Bridge 0.3.5 executable (`AM4-Bridge-SDPlus.exe`) and includes optional Windows sign-in startup scripts.

**Release upload pending:** the 0.2.42 installer and Windows x64 bundle have been prepared but are not yet hosted on GitHub. See [0.2.42 release notes](docs/release-0.2.42.md) for changes, package contents and checksums. The setup links below are retained for the previously published builds; they are not 0.2.42 downloads. For the prepared 0.2.42 bundle, extract the entire ZIP and follow `Start-Here.txt`. Existing users with a working SD+ Bridge do not need to replace it.

## Setup — previously published builds

1. Install [AM4 Control 0.2.14](https://github.com/ibanman555/AM4-Control/raw/refs/heads/main/downloads/AM4-Control-0.2.14.streamDeckPlugin) in Stream Deck 7.1 or later.
2. Connect the AM4 by USB. Create and activate a Windows MIDI Services configuration profile, then create a persistent bidirectional loopback pair named **AM4 Control** using the [saved MIDI loopback setup](#save-the-midi-loopback-across-reboots) below. Use **AM4 Control (A)** for both MIDI ports in AM4-Edit. In the bridge, select the physical AM4 for the hardware ports and **AM4 Control (B)** for the editor ports. [First-time MIDI setup](bridge/TESTING.md#connect-once)
3. Download the [AM4 Bridge ZIP](https://github.com/ibanman555/AM4-Control/releases/tag/bridge-v0.3.7). In File Explorer, right-click the ZIP and choose **Extract All…**, then **Extract**. Open the extracted folder containing `AM4-Bridge.exe`. Click the File Explorer **address bar**, type `powershell`, and press **Enter**. In the PowerShell window that opens, type `.\AM4-Bridge.exe --streamdeck` and press **Enter**. Leave PowerShell running. Open **FX Edit** in AM4-Edit and keep its window restored.
4. Drag **Open AM4 Control** onto a key in your Stream Deck + profile. The plugin installs its block profile automatically. Press the key to reopen it from your usual profile.

**Preset Up** and **Preset Down** step from the preset shown in AM4-Edit, stopping at A1 and Z4. Enable **Receive MIDI PC** on the AM4. The bridge sends on channel 1 by default. For another receive channel, add e.g. `--midi-channel 3` to the bridge command.

Press **Tuner** on the bottom-right key to open the tuner in AM4-Edit. Press it again to close it. In 0.2.42, hold Tuner for one second to invoke SAVE in AM4-Edit.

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

Keep the same saved loopback pair and active profile. Recreating the pair can change its Windows device IDs even when its name stays the same. If you previously used temporary endpoints and the bridge waits for saved ports, reconfigure the bridge once using `.\AM4-Bridge.exe --setup --streamdeck` from the extracted bridge folder, then select the ports above. After future reboots, power on the AM4, start the bridge with `.\AM4-Bridge.exe --streamdeck`, and open AM4-Edit and Stream Deck. The loopback ports should already be available; saving them does not automatically launch these applications.

Microsoft references: [MIDI Settings configurations](https://microsoft.github.io/MIDI/tools/settings/#configurations) and [MIDI loopback setup](https://microsoft.github.io/MIDI/tools/midiloopbacksetup/).
