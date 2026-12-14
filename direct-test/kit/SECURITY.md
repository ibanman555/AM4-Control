# Security hold and submission notes

**Reported detection** Microsoft Defender flagged the entire last Windows ZIP as a Trojan. Keep the ZIP quarantined. Do not extract it, restore it, override a warning or create exclusions. The threat family, detection ID, signature version and affected nested path are unknown. Neither AM4 diagnostic stream contains Defender history. A report against a container does not identify a particular executable. No false-positive conclusion has been reached.

The public notice at 4a766b58f37ca0604b8f4339db170766ece5dade remains in effect. Windows 0.2.53 Beta 2 remains the production option. The previous Direct Test archive is for investigation only, including any surviving old links. This experimental workflow has no binary upload or release job.

## Static inspection of the preserved 0.2.54.1 copy

No code from the flagged archive was run. SHA-256 matched the existing delivery records. These values identify the archived build. No hash was obtained from the user's quarantined download.

| File | SHA-256 |
| --- | --- |
| AM4-Control-Direct-Test-0.2.54.1-Windows-x64.zip (35,839,971 bytes) | e08692b1cea370475f83221e9f7da82af3f67bc099f000459987047b4041ba95 |
| AM4-Control-Direct-Test-0.2.54.1.streamDeckPlugin | 99af0d7f3e8ac4d14df530a31f726f7b0a2205b37698534e7b67e4bb60dfb253 |
| AM4-Direct-Engine.exe (92,962,409 bytes) | c209fb9c4a34f0d70213faeed2eac2f0820fe505deb05058dbdf3f40b0dfbd5e |
| Embedded AM4-Direct-Engine.dll | 2237bb7a3572e6c1221b1a4f035764825f4e32cfd8cdf8ec6316ee88e5f87243 |

Archive CRC, unique paths and internal hashes were checked. There were 13 outer entries, 34 installer files, 61 source files and 33 profile entries. The only direct PE file found in those archives was the engine. Its .NET v6 bundle format contains 173 uncompressed entries. SHA-256 matched all 170 upstream runtime and SDK payloads against the signed Microsoft.NETCore.App.Runtime.win-x64 8.0.34 and Microsoft.Windows.SDK.NET.Ref 10.0.19041.57 NuGet packages. The other entries were the application assembly and two application JSON files. The apphost, custom code and archive still require independent assessment. The old build log used Windows Server 2022 and SDK 11.0.100. Internal checksums and matching vendor components cannot provide a malware verdict. See ARCHIVED-INVENTORY.txt for component hashes.

The prior design used a self-extracting .NET apphost, hidden child processes, PowerShell execution policy Bypass and runtime C# compilation for a scoped Edit helper. The script operates on the editor process through accessibility, scoped window messages and owner monitoring. The Node host connects to the local Stream Deck WebSocket. The engine opens physical MIDI ports and uses inherited standard streams. The diagnostic commands read local files, create an opt-out flag and export a ZIP. No external sample submission or remote control is part of the application. There is no basis to say which pattern triggered the detection.

## Replacement build

New assemblies were compiled from source with Microsoft .NET SDK 8.0.428 verified against its published SHA-512. Runtime, apphost, Windows SDK reference 10.0.19041.56 and .NET Framework 4.8 build references 1.0.3 were checked using dotnet nuget verify. Restore uses NuGet.org and package locks, with no npm module installation. Each app deploys separate runtime files with a SHA-256 inventory. The apphost is no longer a self-extracting single-file bundle. The editor DLL is built in advance. The launcher uses a fixed system PowerShell path with NoProfile, NonInteractive and process-local RemoteSigned. Machine and user policy are never changed. An enforced policy, untrusted file mark or blocked script may stop execution. Respect the block.

The 0.2.54.3 helper adds one asynchronous read from the existing input pipe during optional scans. No extra application, port or service is installed. Both new applications are unsigned. Neither has been cleared by Defender or Microsoft. Static checks and simulated tests do not replace OS scanning. No application or setup script disables security, creates an exclusion, schedules a task or changes MIDI preferences. The new mapper sends only scoped Edit navigation and probes during a user-initiated session. Review those code paths separately.

## Evidence to collect and submit

In Windows Security, use Virus & threat protection, then Protection history. Record the full threat name, time, action, affected items and intelligence version if shown. An administrator can also inspect event 1116 (detection) and 1117 (action) in the Microsoft-Windows-Windows Defender/Operational log. Do not release any sample from quarantine to obtain these details. Redact private paths.

For authorized developer review, use https://www.microsoft.com/en-us/wdsi/filesubmission and the archived original in a controlled analysis environment. Request a determination on the exact container first. Attach only the affected component if requested by the analyst. Do not submit user logs, profiles, unrelated files or personal data. No sample was uploaded in this investigation.

Suggested case text

> Defender reported a Trojan against the entire 35,839,971-byte AM4 Control Direct Test 0.2.54.1 Windows x64 ZIP. Distribution is suspended. The package includes an unsigned self-contained MIDI helper used by an Elgato Stream Deck plugin, a local UI Automation worker and development sources. Please identify the detection, affected member and disposition. The SHA-256 values and bundle component comparison are in this report. Exact detection name and local sample hash are pending.

Before distribution, resolve the detection, review any remediation, perform updated Defender scans of each final container and installed files, and repeat clean-PC and hardware tests. For publisher identification evaluate Microsoft Artifact Signing or a trusted CA-issued Authenticode certificate with protected key storage. Sign and timestamp first-party executables, DLLs and PowerShell scripts before packaging. Recompute hashes on signed bytes. Signing is separate from malware analysis and user approval.

References
- https://learn.microsoft.com/en-us/defender-endpoint/troubleshoot-microsoft-defender-antivirus
- https://learn.microsoft.com/en-us/azure/artifact-signing/overview
