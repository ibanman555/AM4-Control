# AM4 Parameter Mapper 0.2.1 for Windows x64

Private development review. Windows downloads remain on hold. This directory builds the standalone mapper. The Stream Deck plugin, editor worker, router, production downloads and website have no runtime dependency on it.

## Why this exists

The 0.2.0 executable delegated its form to an unsigned PowerShell script. Its locally built smoke test missed the signature policy applied to downloaded files. 0.2.1 uses a compiled WinForms application, a dedicated MTA worker for UI Automation and the existing physical MIDI engine in one process. It ships no scripts or script runtime, has no PowerShell invocation and makes no changes to execution policy, security software or trust. The launcher in ../mapper/Program.cs and the scripts in that directory are retained solely for historical tests. The plugin still uses its own separate worker.

The shared Session.cs retains the port selection, USB guard, observation history, command lookup, gate for independent probes and async capture. The existing Evidence.cs, native sources and generated 13,572-entry catalog are used directly. Desktop starts with both physical ports closed. The mute and scratch-preset acknowledgement and firmware field must be set before a scan. Stop does not interrupt a restoration in progress. The app cannot rebuild scratch preset contents after changing blocks. Always reload without saving. See START-HERE.txt and ../kit/MAPPER.md.

The checkpoint directory is separate from 0.2.0. Resume and Retry validate the original scope including the model, page and channel. Review exports require a unique address and evidence of direct feedback and restoration. Missing controls, ambiguous menus or failed confirmation can stop discovery or leave gaps. No hardware acceptance is implied.

## Rebuild for review

From a clean checkout of this experimental branch, use .NET SDK 8.0.428, Node 24 and Python 3.11+ in direct-test. The frozen production plugin assets referenced by baseline.json must be present in the checkout. No previously compiled AM4 binary is an input.

```
python desktop/build.py
```

This rebuilds the catalog, verifies the pinned input hashes, restores the locked project and publishes a separate self-contained app. The archive in dist includes a list of file hashes. The build extracts the archive into a path containing spaces and checks its contents. Windows builds run offline self-tests of the exact extracted executable, including a real form with simulated acknowledgements, no editor selection and no MIDI open. Linux cross-builds report these Windows tests as pending. The CI job runs the older protocol and plugin regression suite before this test. It scans the distribution and extracted files with Defender when available. No releases or binary artifacts are uploaded by the workflow.

A CI pass cannot guarantee acceptance by SmartScreen, a local application control policy or antivirus. The package is unsigned. No browser download or Windows 11 hardware session is simulated. The earlier reported alert remains unresolved. Never override a block.
