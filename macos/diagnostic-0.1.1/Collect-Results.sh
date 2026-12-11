#!/bin/bash
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
mkdir -p Results
STATE="$HOME/Library/Application Support/AM4-Control-Mac-Beta"
{ echo 'AM4 Mac Beta 0.1.1'; sw_vers; uname -m; } > Results/system.txt
if [[ -f "$STATE/streamdeck-beta.log" ]]; then cp "$STATE/streamdeck-beta.log" Results/streamdeck-beta.log; fi
if [[ -f "$STATE/status.json" ]]; then cp "$STATE/status.json" Results/router-last-status.json; fi
for f in "$STATE"/encoder-beta-*.jsonl "$STATE"/service/router.log "$STATE"/service/router-error.log; do
  if [[ -f "$f" ]]; then cp "$f" Results/; fi
done
if [[ ! -f Results/Test-Report.txt ]]; then cp Test-Report-Template.txt Results/Test-Report.txt; fi
open Results
printf '\nReview all files in Results, fill Test-Report.txt and remove personal preset names or any unrelated files.\nNo automatic upload will occur.\n'
read -r -p 'Type ZIP after reviewing and editing the Results folder: ' choice
if [[ "$choice" != ZIP ]]; then echo 'Not archived. Run again when ready.'; exit 0; fi
OUT="$PWD/AM4-Mac-Beta-Results-$(date +%Y%m%d-%H%M%S).zip"
ditto -c -k --keepParent Results "$OUT"
echo "Send this file privately to the developer: $OUT"
