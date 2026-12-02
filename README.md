# AM4 Control

> [!IMPORTANT]
> **AM4 Control is in development.** Follow the [setup instructions](bridge/TESTING.md#connect-once) carefully. AM4-Edit must use **AM4 Control (A)** for both input and output. In the bridge, select the **physical AM4** for the hardware ports and **AM4 Control (B)** for the editor ports. Incorrect port assignments can prevent AM4-Edit from communicating with the AM4.

Dedicated Windows Stream Deck + control for the Fractal Audio AM4. The first milestone is a standalone bidirectional MIDI bridge for testing AM4-Edit on Windows 11 Pro 26H2 build 26300.9974.

## Install Windows MIDI Services Tools

Windows 11 25H2 and later includes the MIDI service and the bidirectional loopback transport. As of November 2026, the **Windows MIDI Services Tools** used to create the AM4 Control ports are a separate preview download and require manual installation.

1. Open the [Microsoft MIDI releases page](https://github.com/microsoft/MIDI/releases).
2. Find the latest Tools preview and expand **Assets** at the bottom of its release notes.
3. Download the **Windows MIDI Services Tools** installer for your PC (**x64** for Intel/AMD). Follow that release’s installation instructions, including any steps for upgrading an older preview.
4. Open **Windows MIDI Loopback Setup** and create the bidirectional pair named **AM4 Control**. Continue with the [bridge setup instructions](bridge/TESTING.md#connect-once).

## Windows bridge test

[Downloadable builds](https://github.com/ibanman555/AM4-Control/releases) · [Setup and hardware test](bridge/TESTING.md)

AM4-Edit uses side A of a native Windows MIDI Services loopback pair. The bridge connects side B to the physical AM4, forwards messages in both directions, logs SysEx and reconnects to the selected device IDs. The existing v2.10 Bome project is the fallback. The bridge runs independently of MidiFire, Stream Deck and loopMIDI.

## Livid Code 2 Gain test

Bridge 0.2.0 includes `Test-Code2-Gain.cmd` for testing one encoder and its LED ring through the Code 2 USB MIDI ports. Three-way Gain tracking and automatic USB reconnection passed on the test rig. [Test instructions](bridge/TESTING.md#code-2-gain-test)

## Stream Deck + AMP Gain test

[Install the AMP Gain plugin](https://github.com/ibanman555/AM4-Control/raw/refs/heads/main/downloads/AM4-Control-Gain-0.1.0.streamDeckPlugin) and use [AM4 Bridge 0.3.0](https://github.com/ibanman555/AM4-Control/releases/tag/bridge-v0.3.0) in `--streamdeck` mode. [Windows test instructions](bridge/TESTING.md#stream-deck--amp-gain). Live AM4 acceptance is pending.

## Parameter maps

- [Amp parameter map](docs/mappings/AM4-Amp-Parameter-Map.xlsx) — Amp-tab layouts and SysEx addresses for 251 models. The workbook identifies 21 assignments verified by individual edits and 2,058 inferred from the model sweep.
- [Effects parameter map](docs/mappings/AM4-Effects-Parameter-Map.xlsx) — 502 catalog entries across 16 effects blocks, including selector choices and hardware readbacks for Delay and Phaser. NAM and Pitch addresses remain open.

## Development

On Windows build 26300.9974, v0.1.0 passed editor discovery and two-way Gain tracking. USB reconnection required reopening the bridge. Version 0.1.1 monitors selected port removal and retries unanswered editor discovery. In the v0.1.1 hardware test, the bridge automatically reconnected after USB was unplugged and reinserted, and Gain tracking resumed. Model-specific pages and configurable keys are planned. [Synchronization rules and acceptance criteria](docs/virtual-midi-test.md)

Run the routing tests with `node --test`. On Windows, build the bridge with `dotnet publish bridge/AM4Bridge.csproj -c Release`. The release workflow tests the router and Windows executable before packaging a versioned prerelease.

## Virtual Stream Deck + for Windows

[Download Virtual Plus v3](downloads/AM4-Virtual-Plus-v3-Windows-x64.zip). Extract the ZIP and follow `Start-Here.txt`. It includes the executable and simulator source. Windows testing confirmed Elgato device recognition, key presses, dial rotation, touchscreen page swipes and display feedback.
