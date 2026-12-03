# Direct MIDI full-plugin test · AMP refresh comparison

Requires the installed AM4 Control 0.2.14.0 plugin. Start AM4-Edit, set its input/output to AM4 MIDI In / AM4 MIDI Out, select a test preset and open FX Edit. Stop any other AM4 Bridge with Ctrl+C. Leave your saved loopback endpoints available for rollback.

Extract the full-test ZIP into its own folder. Open the folder, type powershell in the Explorer address bar and press Enter. Run:

    .\AM4-Bridge-Direct-Full.exe --streamdeck --direct

Select the physical AM4 input and output by name on first launch. Add --setup to change them later. Preset Program Changes default to channel 1. If needed, append --midi-channel 2 (or your AM4 channel, 1–16).

Open the original AM4 Control launcher on the Deck or Virtual Plus. The test 3 standalone dial also works, but the launcher provides the full profile. No plugin installation is required.

1. Verify the top row matches Edit, including block order and empty slots. Select each occupied block. Compare encoder labels, values and meters with Edit.
2. Turn a continuous parameter in each direction from VP, Edit and the AM4. Repeat on another page, then test a model-specific control, an on/off control and bypass. Swipe to another parameter page and tap left/right to change sections.
3. Press encoders 1/2 to change channels and 3/4 to change scenes. Try preset up/down, the tuner twice and Back. Reopen the launcher and check another preset with different or empty slots.
4. Unplug/reconnect AM4 USB. After Edit and the Bridge reconnect, repeat a parameter change. When reporting a mismatch include preset, block/model, parameter, control you moved and which displays followed it. Ctrl+C flushes the full-*.log under %LOCALAPPDATA%\AM4-Control\Experimental\Direct-Full.

Test 5 Gain behavior is retained. Direct mode may still show delayed values in Edit. This build accepts the existing plugin's mapped commands; model discovery, labels, profile navigation and Edit UI actions remain the installed plugin's responsibility. The full live rig test is pending.

Rollback: stop this executable, restore both Edit ports to AM4 Control (A), and run .\AM4-Bridge.exe --streamdeck from your original Bridge 0.3.5 folder with the original AM4 Control plugin.

## Compare the Direct Gain pause

Use the same Amp panel and VP encoder as the previous paired captures. With the v3 latency probe running in direct mode, complete both phases. During the VP phase turn Gain steadily for about six seconds, then stop. Close the Bridge with Ctrl+C and keep its full-*.log alongside the direct-*.tsv. PANEL_READ records a trial read of the AMP address 66 0F after a 250 ms gap during VP turns. A quiet panel alone does not send MIDI. This trial tests a correlation and requires a rig measurement. The previous loopback capture remains the reference. To return to test 6, run its EXE from its own folder.
