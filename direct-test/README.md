# AM4 Control Direct Test 0.2.54.3

**Security hold.** A user reported a Microsoft Defender Trojan detection on the complete 0.2.54.1 Windows ZIP. Keep that package quarantined. The specific detection is unresolved. This branch is for source review and tests. It has no release or artifact publishing step. No production installer, router, README or website is changed.

The 0.2.54.3 change is specific to encoder freezes. See kit/COMPARISON.md. The source at dea0ce6594f98ab284811b9f96b9179cf89d54a3 remains the 0.2.54.2 baseline. The standalone mapper is built for regression testing only. There is no new mapper release.

Only use a reviewed build after clearance. Direct Test keeps the 0.2.54.1 experimental identity and its separate profile. It starts a private Windows MIDI engine with the profile, reads AM4-Edit through its accessibility interface and releases the engine on Back. The independent Mapper uses its own folder and local reports. It cannot be run alongside an active Direct Test profile or Bridge.

## Reproduce privately

Use a fresh checkout of this revision or extract the included source ZIP. From the direct-test directory, use Python 3.11 or newer, Node.js 24 and Microsoft .NET SDK 8.0.428 x64. Use the normal trusted NuGet.org feed. The exact SDK is pinned and package restores use lock files. No npm packages or global CLI installs are used.

Run the following in a developer shell with the above tools available.

```powershell
python verify.py
```

The build checks the frozen production inputs listed in baseline.json before overlaying the experimental code. It regenerates the audit, derives a hash-bound mapper command table, compiles the shared MIDI code, publishes folder-based win-x64 builds, precompiles the UI helper and tests the result. It checks ZIP members and SHA-256 manifests. Output stays in dist. The source ZIP includes the production assets and this workflow. No test requires the flagged binary.

On Windows the build additionally runs the packaged native self-test, real child-process lifecycle tests with simulated ports, PowerShell 5.1 and helper tests. On Linux it cross-compiles and runs the portable frame, logging, scheduling, mapper evidence and manifest tests. A successful build does not establish physical support or malware clearance. Use the same OS, SDK, Node, Python and zlib to compare bytes. The host test log in dist contains timings and is separate from the archives. Package metadata, line endings, runtime manifests and archive entry order are canonicalized.

The original 0.2.53 discovery CSVs can regenerate audit/panels.json via python audit/import.py PATH_TO_RAW_DIRECTORY. The included fixtures contain no preset values, device IDs or raw MIDI. Optional private session summaries use python audit/session.py PATH_TO_PLUGIN_JSONL. For human review of mapper candidates use python tests/validate-export.py PATH_TO_VERIFIED_JSON. Nothing is imported into the live catalog without review.

See kit/SECURITY.md, kit/COMPARISON.md, kit/AUDIT.md and kit/TEST-AND-RESTORE.txt. The utility has separate operating instructions in mapper/START-HERE.txt and kit/MAPPER.md.
