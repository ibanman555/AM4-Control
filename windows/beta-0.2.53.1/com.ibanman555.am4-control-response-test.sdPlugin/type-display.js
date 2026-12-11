// Render a continuous strip using the four standard SDK 200x100 pixmaps.
function escapeXml(value) {
  return String(value ?? '').replace(/[&<>"']/g, ch=>({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&apos;'}[ch]));
}
function typeStripTile(col,model,status) {
  const name=String(model || 'Unavailable');
  const size=Math.min(40,Math.max(14,Math.floor(744/Math.max(1,[...name].length)/0.88)));
  const footer=status==='Type mode'?'Turn to change  ·  Press to exit':status;
  const svg=`<svg xmlns="http://www.w3.org/2000/svg" width="200" height="100" viewBox="${col*200} 0 200 100" overflow="hidden">
  <rect x="0" y="0" width="800" height="100" fill="#101010"/>
  <g font-family="Arial, sans-serif" text-anchor="middle">
    <text x="400" y="21" font-size="17" font-weight="600" fill="#48d9c6">BLOCK TYPE</text>
    <text x="400" y="60" font-size="${size}" font-weight="bold" fill="#ffffff">${escapeXml(name)}</text>
    <text x="400" y="86" font-size="17" fill="#bcbcbc">${escapeXml(footer)}</text>
  </g></svg>`;
  return 'data:image/svg+xml;base64,'+Buffer.from(svg).toString('base64');
}
module.exports={typeStripTile};
