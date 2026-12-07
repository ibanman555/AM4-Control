# AM4 Control 0.2.42 — Windows x64

Development build, December 7, 2026. The physical Stream Deck + latched TYPE selection workflow has been confirmed by the developer. Full parameter mapping and hardware verification are ongoing.

## Changes
- Full-screen latched TYPE selection: hold encoder 1 for 1000 ms, release, turn to browse, press again to exit.
- Parameter groups, sections, channels and scenes stop at boundaries.
- Disabled controls retain their encoder slots, are dimmed and ignore rotation.
- Pitch support includes 38 addresses confirmed through editor writes; some model-specific controls remain unmapped.
- Model-specific GEQ mapping and improved Cab, Delay, Drive, Compressor, Reverb and Chorus coverage.
- Hold block key to toggle bypass where mapped; hold Tuner for one second to save.
- Preserves the existing plugin UUID and profile. NAM is not yet mapped.

## Prepared release assets (upload pending)
| File | SHA-256 |
| --- | --- |
| AM4-Control-0.2.42.streamDeckPlugin | `d763c001169ea609bdbf10d6563090e15f2d27f750f4705f95740af434003666` |
| AM4-Bridge-SDPlus.exe | `b2012bf7530d3110d6216bc201e738be47999aae4513fb559ed5407b9ae1fb86` |
| AM4-Control-0.2.42-Windows-x64.zip | `4b01772ac4300d5c191f17867d3dd4711a38126a0f47046f459bcd412bfae363` |

The ZIP includes the installer, the archived SD+ Bridge 0.3.5.0 executable from the 0.2.20 bundle, Start-Here.txt and optional Windows sign-in startup scripts. The bridge binary is unchanged; the exact hash of the developer's installed copy has not been compared. Existing users with a working SD+ bridge need only install the new plugin. No bridge upgrade is required.

The release assets have not yet been uploaded to GitHub. The prepared bundle has passed archive-integrity and embedded-file checksum checks.

## Setup
Extract the entire ZIP into a permanent folder, install the plugin and follow Start-Here.txt. Keep the saved Windows MIDI Services loopback pair. AM4-Edit uses AM4 Control (A); the bridge uses AM4 Control (B) for editor ports and the physical AM4 for hardware ports. Use Enable-Bridge-Startup.cmd to start at Windows sign-in, or run `AM4-Bridge-SDPlus.exe --streamdeck` manually. Keep AM4-Edit restored and FX Edit open.

See [the README](../README.md#save-the-midi-loopback-across-reboots) for persistent loopback setup.
