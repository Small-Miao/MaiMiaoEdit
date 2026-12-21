// 仅在本机提供静态发布目录，开发时可即时检验相对路径。
import { once } from 'node:events';
import { createServer } from 'node:http';
import { stat, realpath, readFile } from 'node:fs/promises';
import { createReadStream } from 'node:fs';
import { resolve, sep, extname } from 'node:path';
import { debugEntry } from './entry.mjs';

const port = Number(process.env.PORT || 56383);
const root = await realpath(resolve(process.argv[2] || 'MaiEditor.Web/bin/Release/net10.0/publish/wwwroot'));
const types = { '.html': 'text/html; charset=utf-8', '.js': 'text/javascript; charset=utf-8', '.css': 'text/css',
    '.wasm': 'application/wasm', '.json': 'application/json', '.png': 'image/png', '.wav': 'audio/wav',
    '.ttf': 'font/ttf', '.txt': 'text/plain; charset=utf-8' };
const server = createServer(async (req, res) => {
    try {
        const path = decodeURIComponent(new URL(req.url, 'http://localhost').pathname);
        const file = await realpath(resolve(root, '.' + (path.endsWith('/') ? path + 'index.html' : path)));
        if (!file.startsWith(root + sep) || !(await stat(file)).isFile()) throw Error();
        const entry = extname(file) === '.html' ? debugEntry(await readFile(file, 'utf8')) : null;
        res.writeHead(200, { 'Content-Type': types[extname(file)] || 'application/octet-stream', 'Cache-Control': 'no-cache' });
        if (entry) { res.end(entry); return; }
        createReadStream(file).on('error', () => res.destroy()).pipe(res);
    } catch { res.writeHead(404).end(); }
});
server.listen(port, '127.0.0.1');
await once(server, 'listening');
console.log('MaiEditor  http://127.0.0.1:' + server.address().port + '/');
await once(server, 'close');
