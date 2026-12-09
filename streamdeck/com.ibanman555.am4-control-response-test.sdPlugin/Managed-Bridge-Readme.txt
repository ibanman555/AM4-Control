AM4 Control 0.2.51 persistent router test

Install after pressing Back in 0.2.50. Keep Edit on AM4 Control (A) for both ports.
Run AM4-Control-Router-Setup.ps1 once as the logged-in user. The script copies
the embedded Bridge (same binary as 0.2.50) to LocalAppData and registers a
per-user interactive logon task. It starts immediately. No port names are changed.
Back and Stream Deck exit do not stop the router. Existing block/parameter code
and mappings are unchanged. Router must be running for Edit to communicate.
Use setup -Mode Remove to stop/remove the task, then restore physical ports
if reverting to 0.2.48. Do not start a second Bridge.
Logs: LocalAppData\AM4-Control\Persistent-Plugin.log and Bridge-SDPlus\bridge-*.log
