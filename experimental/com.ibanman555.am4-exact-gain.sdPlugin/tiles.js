const colors = require('./colors.json');

// Symbols share a 64 × 32 drawing area.
const symbols = {
  AMP: 'M3 4H61V29H3Z M6 12H58 M9 8H12 M16 8H19 M23 8H26 M30 8H33 M37 8H40 M44 8H47 M51 8H54',
  CHO: 'M1 24Q4 24 7 15T13 6Q16 6 19 15T25 24Q28 24 31 15T37 6Q40 6 43 15T49 24Q52 24 55 15T61 6 M5 24Q8 24 11 15T17 6Q20 6 23 15T29 24Q32 24 35 15T41 6Q44 6 47 15T53 24',
  CMP: 'M4 16a6 8 0 1 0 12 0a6 8 0 1 0 -12 0 M26 16a6 8 0 1 0 12 0a6 8 0 1 0 -12 0 M48 16a6 8 0 1 0 12 0a6 8 0 1 0 -12 0 M19 8h4m-4 5h4m-4 5h4m-4 5h4 M41 8h4m-4 5h4m-4 5h4m-4 5h4',
  DLY: 'M4 5q12 11 0 22m12 -22q12 11 0 22m12 -22q12 11 0 22m12 -22q12 11 0 22m12 -22q12 11 0 22',
  DRV: 'M2 16a9 9 0 1 0 18 0a9 9 0 1 0 -18 0 M23 16a9 9 0 1 0 18 0a9 9 0 1 0 -18 0 M44 16a9 9 0 1 0 18 0a9 9 0 1 0 -18 0 M11 10v3m21 -3v3m21 -3v3',
  ENH: 'M2 16a18 9 0 1 0 36 0a18 9 0 1 0 -36 0 M26 16a18 9 0 1 0 36 0a18 9 0 1 0 -36 0',
  FIL: 'M2 18H37C43 18 42 4 48 4S56 20 62 28',
  FLG: 'M2 7l10 19L22 7l10 19L42 7l10 19L62 7 M7 7l10 19L27 7l10 19L47 7l10 19 M12 7l10 19L32 7l10 19L52 7',
  GTE: 'M3 6H61V27H3Z M10 26l5 -14h45',
  GEQ: 'M5 5v22m9 -22v22m9 -22v22m9 -22v22m9 -22v22m9 -22v22m9 -22v22 M3 11h4m5 4h4m5 -6h4m5 10h4m5 -3h4m5 -6h4m5 4h4',
  NAM: 'M3 10L32 4l29 6L32 26 3 19 32 4 61 19 32 26 3 10h58 M3 19h58',
  PEQ: 'M2 27Q4 10 23 10Q30 10 32 24Q34 5 38 9T50 16Q58 19 62 4',
  PHR: 'M2 8Q18 8 23 25Q29 8 36 8Q41 8 43 25Q45 8 49 8Q52 8 54 25Q55 8 58 8Q60 8 62 25',
  PIT: 'M18 5v18q-9 -2 -9 4q1 4 9 -3 M34 2v18q-9 -2 -9 4q1 4 9 -3 M50 6v18q-9 -2 -9 4q1 4 9 -3',
  REV: 'M2 16a30 9 0 1 0 60 0a30 9 0 1 0 -60 0 M14 16a18 5 0 1 0 36 0a18 5 0 1 0 -36 0 M26 16a6 2 0 1 0 12 0a6 2 0 1 0 -12 0',
  ROT: 'M32 20L11 9l1 6 20 5 20 -11 1 5Z M32 20v4 M9 25h46',
  TRM: 'M4 6h9v9H4Z M13 15h9v9h-9Z M22 6h9v9h-9Z M31 15h9v9h-9Z M40 6h9v9h-9Z M49 15h9v9h-9Z',
  VOL: 'M3 26Q41 23 60 5V26Z',
  WAH: 'M5 18L57 5l1 4L6 22Z M5 23h54v4H5Z'
};

function tint(hex, target, amount) {
  const channels = hex.slice(1).match(/../g).map(v => Math.round(parseInt(v, 16) * (1 - amount) + target * amount));
  return 'rgb(' + channels.join(',') + ')';
}

function lettering(text, baseline, size) {
  return '<g text-anchor="middle" font-family="Arial, sans-serif" font-weight="bold" font-size="' + size + '">' +
    '<text x="72" y="' + (baseline + 3) + '" fill="#101319" stroke="#13171c" stroke-width="2">' + text + '</text>' +
    '<text x="72" y="' + baseline + '" fill="url(#metal)" stroke="#f0f4fa" stroke-width=".55">' + text + '</text></g>';
}

function tile(name, selected, label = '') {
  const color = colors[name];
  let body = '<rect width="144" height="144" fill="#000"/>';
  if (Object.hasOwn(symbols, name)) {
    const channel = label.match(/\b\d+([A-D])\b/i)?.[1].toUpperCase();
    const bypassed = /\bbypassed\b/i.test(label);
    const top = name === 'NAM' ? '#314d9a' : tint(color, 0, .7);
    const rim = tint(color, 255, .54);
    body += `<defs>
      <linearGradient id="face" x2="0" y2="1"><stop stop-color="${top}"/><stop offset=".48" stop-color="${tint(color,0,.65)}"/><stop offset="1" stop-color="${color}"/></linearGradient>
      <linearGradient id="metal" x2="0" y2="1"><stop stop-color="white"/><stop offset=".52" stop-color="#fbfdff"/><stop offset="1" stop-color="#b4c0cf"/></linearGradient>
      <linearGradient id="shine" x2="0" y2="1"><stop stop-color="white" stop-opacity=".30"/><stop offset=".9" stop-color="white" stop-opacity="0"/></linearGradient>
      </defs><g opacity="${bypassed ? '.52' : '1'}">
      <rect x="5" y="5" width="134" height="134" rx="16" fill="url(#face)" stroke="${rim}" stroke-width="2"/>
      <rect x="7" y="7" width="130" height="41" rx="14" fill="url(#shine)"/>
      <path d="M18 9Q72 6 126 9" stroke="white" opacity=".68" fill="none"/>
      <g transform="translate(40 21)" fill="none" stroke-linejoin="round" stroke-linecap="round">
      <path transform="translate(0 2)" stroke="#101319" stroke-width="3" d="${symbols[name]}"/>
      <path stroke="${rim}" stroke-width="2" d="${symbols[name]}"/></g>
      ${lettering(name, channel ? 96 : 101, 41)}${channel ? lettering(channel, 123, 20) : ''}</g>`;
    if (selected) body += '<rect x="2.5" y="2.5" width="139" height="139" rx="18" fill="none" stroke="#ffbf26" stroke-width="4"/>';
  }
  return 'data:image/svg+xml;base64,' + Buffer.from('<svg xmlns="http://www.w3.org/2000/svg" width="144" height="144">' + body + '</svg>').toString('base64');
}
module.exports = { tile, symbols };
