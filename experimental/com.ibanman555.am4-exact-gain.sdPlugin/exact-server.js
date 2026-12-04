const http = require('node:http');
const origin = 'http://127.0.0.1:17423';
module.exports = function serve(layout, write) {
  const server = http.createServer(async (req, res) => {
    if (req.headers.host !== '127.0.0.1:17424' || req.headers.origin !== origin) {
      res.writeHead(403).end(); return;
    }
    res.setHeader('Access-Control-Allow-Origin', origin);
    res.setHeader('Cache-Control','no-store');
    if (req.method === 'GET' && req.url === '/layout') {
      res.setHeader('Content-Type','application/json');
      res.end(JSON.stringify(layout())); return;
    }
    // Require a non-simple header on every write, even from loopback.
    if (req.method === 'OPTIONS') {
      res.setHeader('Access-Control-Allow-Methods','POST');
      res.setHeader('Access-Control-Allow-Headers','X-Virtual-Plus');
      res.setHeader('Access-Control-Max-Age','600');
      res.writeHead(204).end(); return;
    }
    const match = /^\/gain\/([a-f0-9]{32})\/(\d{1,4})$/.exec(req.url);
    if (req.method !== 'POST' || req.headers['x-virtual-plus'] !== '1' || !match || +match[2]>1000) {
      res.writeHead(400).end(); return;
    }
    try { res.writeHead(await write(match[1],+match[2]) ? 204 : 409).end(); }
    catch { res.writeHead(503).end(); }
  });
  server.on('error',err=>console.error('Exact Gain panel:',err.message));
  server.listen(17424,'127.0.0.1');
  return server;
};
