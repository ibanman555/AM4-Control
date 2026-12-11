#!/bin/bash
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
if [[ ! -x build/am4-beta-ax-probe ]]; then echo 'Run bash Build.sh first.'; exit 1; fi
mkdir -p Results
LABEL="${1:-}"
if [[ -z "$LABEL" ]]; then read -r -p 'Label (e.g. AMP-Amp): ' LABEL; fi
if [[ ! "$LABEL" =~ ^[A-Za-z0-9_-]{1,40}$ ]]; then echo 'Use 1–40 letters, digits, hyphens or underscores only.'; exit 2; fi
OUTPUT="Results/ax-${LABEL}-$(date +%Y%m%d-%H%M%S).jsonl"
echo 'Select the requested AM4-Edit panel now. Leave Edit visible, then return to this Terminal without changing its selected panel.'
read -r -p 'Press Return to capture. ' unused
set +e
./build/am4-beta-ax-probe > "$OUTPUT"
rc=$?
set -e
head -n 2 "$OUTPUT"
tail -n 1 "$OUTPUT"
echo "Saved: $OUTPUT (exit $rc)"
exit "$rc"
