#!/bin/bash
set -euo pipefail
umask 077
cd -- "$(dirname -- "$0")"
mkdir -p build
xcrun clang -std=gnu11 -O2 -Wall -Wextra -Wno-deprecated-declarations router.c -framework CoreMIDI -framework CoreFoundation -o build/am4-dev-router
xcrun clang -fobjc-arc -O2 -Wall -Wextra ax-probe.m -framework Foundation -framework AppKit -framework ApplicationServices -o build/am4-dev-ax-probe
