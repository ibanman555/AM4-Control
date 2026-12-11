# AM4 Control for Stream Deck + on Windows and macOS

Use a Stream Deck + with a Fractal AM4 and AM4-Edit. Choose a kit for your computer.

| Platform | What you can do | Download |
| --- | --- | --- |
| Windows 11 x64 PC | Select preset blocks, turn dials to edit mapped parameters and see their values on the touch strip. | [Windows controller beta 2](https://github.com/ibanman555/AM4-Control/releases/download/v0.2.53-beta.2/AM4-Control-0.2.53-Windows-Beta-2.zip) |
| Mac (macOS 13+ target) | Monitor MIDI traffic between AM4-Edit and the AM4. Test encoder input with a local tick counter. AM4 parameter editing from the Mac deck is in development. | [macOS diagnostic quick start 0.1.1](https://ibanman555.github.io/AM4-Control/downloads/AM4-Control-0.1.1-macOS-Diagnostic-Quick-Start.zip) |

Extract the complete ZIP and open **START-HERE.txt**. Each kit includes its Stream Deck plugin installer, router setup, testing instructions and removal steps. [Windows setup](https://ibanman555.github.io/AM4-Control/#setup) · [Mac setup](https://ibanman555.github.io/AM4-Control/#mac-setup)

## Using the Windows controller

Press **Open AM4 Control** to see the preset’s four blocks on the top row, in the same order as AM4-Edit.

Select a block and turn its four encoders. The touchscreen shows each parameter’s name, current value and meter above its encoder. Swipe left for the next four parameters, swipe right to go back, or press **Back** to return to your usual profile. Controls follow the selected amp model or effect automatically. Pitch (PIT) now has 38 addresses confirmed from actual editor writes, including voice controls, harmony, tempo, key, scale and tracking. NAM and some Pitch, Cab and other model-specific parameters remain unmapped or unverified.

Tap the left or right half of the strip for the previous or next parameter section. Press dials 1 and 2 for the previous and next block channel, or dials 3 and 4 for the previous and next scene. Parameter groups, sections, channels and scenes stop at their boundaries. Disabled parameters stay in their original encoder positions, are dimmed and ignore rotation. Hold a block key for one second to toggle bypass where supported.

### Change block TYPE

Hold encoder 1 for one second to enter full-screen TYPE selection. Release the encoder, then turn clockwise or counterclockwise to browse models. Press encoder 1 again to exit without changing the channel. The other three encoders are inactive while the TYPE display is active. Changing the type can reset parameters; save only intentional changes.

## Current Windows development baseline — 0.2.53

The developer confirmed immediate hardware response with the 0.2.53 encoder-priority build. The persistent router and mappings are unchanged from 0.2.51. This is development/prerelease software, not certification of every parameter. Windows beta 2 includes plugin 0.2.53.1 and an updated SD+ Bridge. At the start of each session, the Bridge replaces `%LOCALAPPDATA%\AM4-Control\Bridge-SDPlus\Bridge.log`. It records up to 500,000,000 bytes, then continues routing MIDI. Copy the log before restarting the Bridge if you want to keep it.

[Download the Windows 0.2.53 beta kit](https://github.com/ibanman555/AM4-Control/releases/download/v0.2.53-beta.2/AM4-Control-0.2.53-Windows-Beta-2.zip). Extract the entire ZIP and follow **START-HERE.txt**. The kit includes the Stream Deck plugin, AM4-Bridge-SDPlus.exe and Windows router setup. For a router installed from public beta 1, quit Edit and Stream Deck, run **Update-Router.cmd**, and type **UPDATE** to keep the existing port settings. Use **Install-Router.cmd** for a fresh installation.

[Windows beta controls and lifecycle checklist](windows/bridge-log/package/BETA-TEST-CHECKLIST.txt)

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
