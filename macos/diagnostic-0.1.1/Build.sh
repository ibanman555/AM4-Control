#!/bin/bash
# Compile locally for the architecture of this Mac; no sudo, no downloads.
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
mkdir -p build Results
if ! xcode-select -p >/dev/null 2>&1 || ! xcrun --find clang >/dev/null 2>&1; then
  printf '%s\n' 'Apple Command Line Tools are required. Run xcode-select --install, complete the Apple installer, then run this script again.'
  exit 1
fi
{
  echo 'AM4 Control Mac Beta 0.1.1 local build'
  sw_vers
  uname -m
  xcrun clang --version
  xcrun clang -std=gnu11 -O2 -Wall -Wextra -Wno-deprecated-declarations src/router.c -framework CoreMIDI -framework CoreFoundation -o build/am4-beta-router
  xcrun clang -fobjc-arc -O2 -Wall -Wextra src/ax-probe.m -framework Foundation -framework AppKit -framework ApplicationServices -o build/am4-beta-ax-probe
  file build/am4-beta-router build/am4-beta-ax-probe
  echo 'BUILD COMPLETE'
} 2>&1 | tee Results/build.log
