# AM4 Control

Dedicated Windows Stream Deck + plugin for Fractal AM4. Independent of MidiFire.

## Development status

Early prototype, not ready for hardware use. First milestone: verify bidirectional SysEx routing between AM4 and AM4-Edit using native Windows MIDI Services virtual endpoints. Existing Bome routing is the fallback; loopMIDI is not required or planned.

## Architecture

Stream Deck + → plugin → MIDI bridge → physical AM4 and virtual AM4-Edit endpoint. The bridge forwards editor traffic unchanged and observes replies for parameter synchronization. No automatic writes until the proven Bome baseline has been reviewed.

## Development

The initial routing core is transport-independent and can be tested with `node --test` (Node.js 20+). Native Windows transport and Stream Deck SDK integration are pending.
