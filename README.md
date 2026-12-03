# AM4 Control for Stream Deck +

Control a Fractal Audio AM4 from one Stream Deck + key on Windows. Press **Open AM4 Control** to see the preset’s four blocks on the top row, in the same order as AM4-Edit.

Select a block and turn its four encoders. The touchscreen shows each parameter’s name, current value and meter above its encoder. Swipe left for the next four parameters, swipe right to go back, or press **Back** to return to your usual profile. Controls follow the selected amp model or effect automatically. Direct control of NAM and Pitch parameters is still in development.

## Setup

1. Install [AM4 Control 0.2.7](https://github.com/ibanman555/AM4-Control/raw/refs/heads/main/downloads/AM4-Control-0.2.7.streamDeckPlugin) in Stream Deck 7.1 or later.
2. Connect the AM4 by USB. Create the Windows MIDI Services loopback pair. Use **AM4 Control (A)** for both MIDI ports in AM4-Edit. In the bridge, select the physical AM4 for the hardware ports and **AM4 Control (B)** for the editor ports. [First-time MIDI setup](bridge/TESTING.md#connect-once)
3. Extract [AM4 Bridge 0.3.4](https://github.com/ibanman555/AM4-Control/releases/tag/bridge-v0.3.4). From its folder, run `.\AM4-Bridge.exe --streamdeck` in PowerShell. Open **FX Edit** in AM4-Edit and keep its window restored.
4. Drag **Open AM4 Control** onto a key in your Stream Deck + profile. Press it and accept the profile installation when prompted.
