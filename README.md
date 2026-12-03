# AM4 Control for Stream Deck +

[Plugin website, downloads, and setup](https://ibanman555.github.io/AM4-Control/)

Control a Fractal Audio AM4 from one Stream Deck + key on Windows. Press **Open AM4 Control** to see the preset’s four blocks on the top row, in the same order as AM4-Edit.

Select a block and turn its four encoders. The touchscreen shows each parameter’s name, current value and meter above its encoder. Swipe left for the next four parameters, swipe right to go back, or press **Back** to return to your usual profile. Controls follow the selected amp model or effect automatically. Direct control of NAM and Pitch parameters is still in development.

Tap the left or right half of the strip for the previous or next parameter section. Press dials 1 and 2 for the previous and next block channel, or dials 3 and 4 for the previous and next scene. These controls wrap at either end.

## Setup

1. Install [AM4 Control 0.2.14](https://github.com/ibanman555/AM4-Control/raw/refs/heads/main/downloads/AM4-Control-0.2.14.streamDeckPlugin) in Stream Deck 7.1 or later.
2. Connect the AM4 by USB. Create the Windows MIDI Services loopback pair. Use **AM4 Control (A)** for both MIDI ports in AM4-Edit. In the bridge, select the physical AM4 for the hardware ports and **AM4 Control (B)** for the editor ports. [First-time MIDI setup](bridge/TESTING.md#connect-once)
3. Download the [AM4 Bridge ZIP](https://github.com/ibanman555/AM4-Control/releases/tag/bridge-v0.3.7). In File Explorer, right-click the ZIP and choose **Extract All…**, then **Extract**. Open the extracted folder containing `AM4-Bridge.exe`. Click the File Explorer **address bar**, type `powershell`, and press **Enter**. In the PowerShell window that opens, type `.\AM4-Bridge.exe --streamdeck` and press **Enter**. Leave PowerShell running. Open **FX Edit** in AM4-Edit and keep its window restored.
4. Drag **Open AM4 Control** onto a key in your Stream Deck + profile. The plugin installs its block profile automatically. Press the key to reopen it from your usual profile.

**Preset Up** and **Preset Down** step from the preset shown in AM4-Edit, stopping at A1 and Z4. Enable **Receive MIDI PC** on the AM4. The bridge sends on channel 1 by default. For another receive channel, add e.g. `--midi-channel 3` to the bridge command.

Press **Tuner** on the bottom-right key to open the tuner in AM4-Edit. Press it again to close it.
