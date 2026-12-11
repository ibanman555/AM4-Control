#!/bin/bash
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
if [[ ! -x build/am4-beta-router ]]; then echo 'Run bash Build.sh first.'; exit 1; fi
STATE="$HOME/Library/Application Support/AM4-Control-Mac-Beta"
mkdir -p "$STATE" Results
printf '\nClose AM4-Edit before proceeding. Disconnect other AM4 controllers and do not use a live performance preset.\n'
read -r -p 'Press Return to continue, or Control-C to cancel. ' unused
MODE="${1:-}"
if [[ -n "$MODE" && "$MODE" != --configure ]]; then echo 'Usage: bash Run-Router.sh [--configure]'; exit 2; fi
LOG="Results/router-$(date +%Y%m%d-%H%M%S).log"
# The native process stays in the foreground. Ctrl-C closes the route.
if [[ -n "$MODE" ]]; then ./build/am4-beta-router "$STATE" "$MODE" 2>&1 | tee "$LOG"; else ./build/am4-beta-router "$STATE" 2>&1 | tee "$LOG"; fi
