#!/bin/bash
# Optional user-level launchd test. No sudo. Does not change AM4-Edit preferences.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
STATE="$HOME/Library/Application Support/AM4-Control-Mac-Beta"
LABEL="com.ibanman555.am4-control-mac-beta.router"
DOMAIN="gui/$(id -u)"
PLIST="$HOME/Library/LaunchAgents/$LABEL.plist"
BIN="$STATE/service/am4-beta-router"
MODE="${1:-status}"
case "$MODE" in
  status)
    launchctl print "$DOMAIN/$LABEL" 2>/dev/null || echo 'Beta router LaunchAgent is not loaded.'
    if [[ -f "$STATE/status.json" ]]; then cat "$STATE/status.json"; fi
    ;;
  install)
    [[ -x build/am4-beta-router ]] || { echo 'Run bash Build.sh first.'; exit 2; }
    [[ ! -e "$PLIST" ]] || { echo 'Existing agent file; use status or remove first.'; exit 2; }
    if launchctl print "$DOMAIN/$LABEL" >/dev/null 2>&1; then echo 'Agent already loaded.'; exit 2; fi
    ./build/am4-beta-router "$STATE" --check
    echo 'Close Edit and stop the foreground router before installing. This starts a per-user login agent; it stays running when Stream Deck exits.'
    read -r -p 'Type INSTALL to continue: ' choice
    [[ "$choice" == INSTALL ]] || { echo 'Cancelled.'; exit 0; }
    mkdir -p "$STATE/service" "$HOME/Library/LaunchAgents"
    install -m 700 build/am4-beta-router "$BIN"
    TMP=$(mktemp "$HOME/Library/LaunchAgents/.am4-beta-router.XXXXXX")
    trap 'rm -f "$TMP"' EXIT
    plutil -create xml1 "$TMP"
    plutil -insert Label -string "$LABEL" "$TMP"
    plutil -insert ProgramArguments -json '[]' "$TMP"
    plutil -insert ProgramArguments.0 -string "$BIN" "$TMP"
    plutil -insert ProgramArguments.1 -string "$STATE" "$TMP"
    plutil -insert ProgramArguments.2 -string '--saved' "$TMP"
    plutil -insert RunAtLoad -bool YES "$TMP"
    plutil -insert KeepAlive -bool YES "$TMP"
    plutil -insert ThrottleInterval -integer 10 "$TMP"
    plutil -insert StandardOutPath -string "$STATE/service/router.log" "$TMP"
    plutil -insert StandardErrorPath -string "$STATE/service/router-error.log" "$TMP"
    plutil -lint "$TMP"
    # Never overwrite an existing plist, even if it appeared during setup.
    (set -o noclobber; cat "$TMP" > "$PLIST")
    if ! launchctl bootstrap "$DOMAIN" "$PLIST"; then rm -f "$PLIST"; echo 'Bootstrap failed; send exact error. No agent file retained.'; exit 1; fi
    echo 'LaunchAgent installed. Check status and Edit before using. No compatibility claim until tested.'
    ;;
  start)
    [[ -f "$PLIST" ]] || { echo 'Install first.'; exit 2; }
    launchctl kickstart "$DOMAIN/$LABEL"
    ;;
  remove)
    echo 'Close AM4-Edit before removing the router. Then restore its original physical MIDI ports.'
    read -r -p 'Type REMOVE to continue: ' choice
    [[ "$choice" == REMOVE ]] || { echo 'Cancelled.'; exit 0; }
    if launchctl print "$DOMAIN/$LABEL" >/dev/null 2>&1; then launchctl bootout "$DOMAIN/$LABEL"; fi
    rm -f "$PLIST"
    echo 'Agent removed. Saved ports, binaries and logs retained for diagnostics. Restore physical ports manually.'
    ;;
  *) echo 'Usage: bash Router-Service.sh [install|status|start|remove]'; exit 2;;
esac
