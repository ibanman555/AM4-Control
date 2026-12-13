# AM4 Control Direct Test 0.2.54.1

This branch is a Windows 11 x64 experiment. Use [START-HERE.txt](kit/START-HERE.txt), the [test and rollback guide](kit/TEST-AND-RESTORE.txt), and the [comparison and measurement notes](kit/COMPARISON.md). Physical USB, Edit timing and real Stream Deck host acceptance remain pending. The normal installation remains 0.2.53.

## Timing update

See [the session analysis and test design](kit/TIMING.md). 0.2.54.1 can defer a turn during a detected panel refresh, then validate its target again. The 0.2.54.0 package remains archived on this branch. Only the experimental installation is updated.

For a local comparison run `python analyse.py AM4-Direct-Test-Logs.zip`. To replay the timing rule on the complete 0.2.54.0 reference capture, extract engine.jsonl and run `node tests/window.cjs engine.jsonl`. That synchronous replay assumes complete marker pairs, one turn at a time and no IPC delay. It does not emulate the hardware. The source kit omits private logs.

## Reproduce the package

Use Windows x64 with .NET 8 SDK, Python 3.11+ and Node.js 24 for development only. Use a clean checkout of this exact commit or extract the included source ZIP. The adjacent streamdeck directory provides the original frozen assets. No npm install is required. Run these commands from the folder containing this README in Windows PowerShell. Stop if any command fails.

```powershell
dotnet publish native/Direct.csproj -c Release -o build/engine
.\build\engine\AM4-Direct-Engine.exe --self-test
python package.py
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tests\worker.ps1
node --test --test-concurrency=1 tests/core.cjs tests/windows.cjs
python tests/analysis.py
```

The result is dist/AM4-Control-Direct-Test-0.2.54.1.streamDeckPlugin. The Windows self-test and child process tests run without a physical MIDI device. Run the worker test with Edit closed. The fixture transport never opens a MIDI port. For cross-platform source checks, use python package.py --local and node --test tests/core.cjs. These checks do not make an installer. To reproduce the private historical replay with the original handoff, pass Plugin-Latency.jsonl from the 172303 capture to node tests/replay.cjs as the first argument.

The branch workflow records build tools, validates the extracted plugin, makes the source ZIP, hashes the files and creates the kit. Bundle timestamps and profile identifiers are reproducible. Compiler, framework-pack and compression revisions may change binary hashes. Verify a downloaded build against its published hashes.

## Source layout

- client contains the adapted 0.2.53 view, PowerShell accessibility worker, scoped tuner helper, owner lifecycle, motion selection, session trace and host entry point.
- native contains the .NET 8 WinRT engine, adapted DirectDial and port watcher, replay tests, logging and protocol. The starting Bridge source for wire operations is revision 187c26ed13329935ccb1476239ab0dde4a299652. Recorded frames came from the earlier shared-port experiment at 27d711d06a26c05dddb03f605a0d978d084b5286.
- baseline.json pins unchanged assets and the source profile from 5862b3a156455e0467140d11938b218bdd6c5955. Text inputs use LF normalization for Windows checkouts. package.py assembles a separate plugin and regenerates page and action IDs.
- tests contains offline integration and process tests. analyse.py reads a locally collected session. No private captures are included.
