# Direct MIDI Gain test 5 · Windows x64

Keep the AM4-Direct-Gain.streamDeckPlugin from test 3 and assign AM4 Direct Gain → AMP Gain to your test encoder. The original plugin can stay installed. Keep the loopback endpoints and the original Bridge folder for rollback. Start with a preset that has an Amp with Gain. Use the standalone **AMP Gain** dial on a spare encoder/page for this test. Its numeric feedback comes directly from the Bridge. The AM4 Blocks view can also display values obtained from Edit.

1. Press Ctrl+C in the working Bridge window. In AM4-Edit, select **AM4 MIDI In** for input and **AM4 MIDI Out** for output. Verify an Edit Gain change reaches the hardware before starting the experiment.
2. Extract the experimental ZIP into a new folder. In File Explorer open that folder, type powershell in the address bar, and press Enter. Run:
   
       .\AM4-Bridge-Direct-Gain.exe --streamdeck --direct

3. At first launch select the same two physical ports by name. Wait for “Physical AM4 ports open.” If the ports cannot open with Edit connected, record the message and revert. To reselect ports later append --setup.
4. At startup the experimental dial shows a dash until a Gain change arrives. During turns it holds the last confirmed number. Move hardware Gain one tick to seed it. Rotate Gain in Edit, then on the hardware, then on Virtual Plus or the SD+. Make one move at a time. After each move check the other two values, including whether Edit goes blank a few seconds later. On the Deck try a single tick in each direction, then several quick turns. Note any lag, jumps or missed turns.
5. Alternate Edit and Deck turns quickly. Leave all three idle for 30 seconds and watch for drift or blank values. Switch to another preset with Amp Gain and compare the three displays before turning again. Unplug/replug AM4 USB, wait for Edit and Bridge to reconnect, and repeat one adjustment from each.
6. Stop the experimental Bridge with Ctrl+C. Send the gain-*.log printed at startup with the order of your moves and which display disagreed. The UTC log distinguishes Bridge transmissions from AM4 Gain traffic. A shared reply carries no client ID. Deck GET requests now use the last confirmed hardware value. After a Deck adjustment, if display feedback is pending, the Bridge can send Edit’s captured Gain display request (0x0D), capped at one per 300 ms. It does not retry in the absence of another turn. If a preset change produces no Gain feedback the old value may remain visible until the next Gain move. Replies to Bridge requests may also reach Edit. Hardware compatibility, timing, and editor stability require this rig test.

## Compare VP turns with test 4

Keep the test 3 plugin and existing direct port selections. Turn VP repeatedly in one direction at roughly five clicks per second, then stop. After a pause the first click uses a relative step. Once a single step is confirmed, subsequent turns within 500 ms use the absolute Gain command captured from Edit. Compare Edit’s final display and check that the hardware and VP agree. The log identifies absolute writes as action 02. To compare directly, stop this process and launch test 4 from its own folder.

## Return to the working setup

Stop the experimental process. Restore both AM4-Edit ports to AM4 Control (A). Open PowerShell in the original extracted Bridge 0.3.5 folder and run .\AM4-Bridge.exe --streamdeck. Check one Gain change in each direction. The experimental config/logs are under %LOCALAPPDATA%\AM4-Control\Experimental\Direct-Gain. The original Bridge uses its own saved configuration. The same installed plugin serves both.
