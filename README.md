# AM4 Control

Dedicated Windows Stream Deck + control for the Fractal Audio AM4. The first milestone is a standalone bidirectional MIDI bridge for testing AM4-Edit on Windows 11 Pro 26H2 build 26300.9974.

## Windows bridge test

[Downloadable builds](https://github.com/ibanman555/AM4-Control/releases) · [Setup and hardware test](bridge/TESTING.md)

AM4-Edit uses side A of a native Windows MIDI Services loopback pair. The bridge connects side B to the physical AM4, forwards messages in both directions, logs SysEx and reconnects to the selected device IDs. The existing v2.10 Bome project is the fallback. The bridge runs independently of MidiFire, Stream Deck and loopMIDI.

## Livid Code 2 Gain test

Bridge 0.2.0 includes `Test-Code2-Gain.cmd` for testing one encoder and its LED ring through the Code 2 USB MIDI ports. Three-way Gain tracking and automatic USB reconnection passed on the test rig. [Test instructions](bridge/TESTING.md#code-2-gain-test)

## Development

On Windows build 26300.9974, v0.1.0 passed editor discovery and two-way Gain tracking. USB reconnection required reopening the bridge. Version 0.1.1 monitors selected port removal and retries unanswered editor discovery. In the v0.1.1 hardware test, the bridge automatically reconnected after USB was unplugged and reinserted, and Gain tracking resumed. The dedicated Stream Deck + plugin, configurable keys, dials and touch actions, graphical feedback and controller writes are subsequent milestones. [Synchronization rules and acceptance criteria](docs/virtual-midi-test.md)

Run the routing tests with `node --test`. On Windows, build the bridge with `dotnet publish bridge/AM4Bridge.csproj -c Release`. The release workflow tests the router and Windows executable before packaging a versioned prerelease.
