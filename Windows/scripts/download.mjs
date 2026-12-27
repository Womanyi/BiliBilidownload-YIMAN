// 涟音 BiliDown build helper — multi-segment downloader (Node.js 18+).
// Usage: node download.mjs <url> <dest> [segments=8] [mirrors,comma,separated]
// Downloads into <dest>.parts and atomically promotes on success. Retries transient failures.
import fs from 'node:fs';
import path from 'node:path';
import crypto from 'node:crypto';
import { pipeline } from 'node:stream/promises';
import { Readable } from 'node:stream';

const [url, dest, segArg = '8', mirrorsArg = ''] = process.argv.slice(2);
if (!url || !dest) { console.error('usage: node download.mjs <url> <dest> [segments] [mirrors]'); process.exit(2); }
const urls = [url, ...mirrorsArg.split(',').map(s => s.trim()).filter(Boolean)];
const sleep = ms => new Promise(r => setTimeout(r, ms));

async function probe(u) {
  for (let i = 0; i < 5; i++) {
    try {
      const r = await fetch(u, { headers: { Range: 'bytes=0-0', 'User-Agent': 'LianyinBiliDown-Build/1.0' } });
      if (!r.ok && r.status !== 206) throw new Error('HTTP ' + r.status);
      const cr = r.headers.get('content-range') || '';
      const total = Number(cr.split('/').pop() || r.headers.get('content-length') || 0);
      const range = r.status === 206 && /^bytes 0-0\//.test(cr);
      await r.body?.cancel();
      return { total, range, finalUrl: r.url || u };
    } catch (e) { console.log(`probe retry ${i + 1}: ${e.message}`); await sleep(1200 * (i + 1)); }
  }
  throw new Error('probe failed');
}

const p = await probe(urls[0]);
console.log(`probe: total=${p.total} bytes, range=${p.range}`);
const destFull = path.resolve(dest);
fs.mkdirSync(path.dirname(destFull), { recursive: true });
if (fs.existsSync(destFull) && fs.statSync(destFull).size === p.total && p.total > 0) {
  console.log(`exists: ${destFull} (${p.total} bytes) — skipped`);
  process.exit(0);
}
const total = p.total;
const segCount = total > 0 ? Math.max(1, Math.min(Number(segArg) || 8, 64, Math.ceil(total / (256 * 1024)))) : 1;
const partsDir = destFull + '.parts';
fs.mkdirSync(partsDir, { recursive: true });
const rangeSize = Math.ceil(total / segCount);
let doneBytes = 0;
const start = Date.now();

async function fetchSegment(i) {
  let from = i * rangeSize;
  const to = Math.min(total - 1, from + rangeSize - 1);
  if (from > to) return;
  const partPath = path.join(partsDir, `part-${String(i).padStart(3, '0')}`);
  let attempts = 0, lastErr = null;
  while (attempts < 8) {
    attempts++;
    try {
      let cur = fs.existsSync(partPath) ? fs.statSync(partPath).size : 0;
      if (cur > to - from + 1) { fs.rmSync(partPath); cur = 0; }
      if (cur === to - from + 1) { doneBytes += cur; return; }
      const u = attempts <= 4 ? urls[0] : (urls[(attempts - 1) % urls.length] || urls[0]);
      const r = await fetch(u, { headers: { Range: `bytes=${from + cur}-${to}`, 'User-Agent': 'LianyinBiliDown-Build/1.0' }, signal: AbortSignal.timeout(90000) });
      if (r.status !== 206 && total > 0) throw new Error('expected 206, got ' + r.status);
      if (!r.body) throw new Error('empty body');
      const ws = fs.createWriteStream(partPath, { flags: cur ? 'a' : 'w' });
      let seen = cur;
      const reader = r.body.getReader();
      while (true) {
        const { done, value } = await reader.read();
        if (done) break;
        ws.write(Buffer.from(value));
        doneBytes += value.length; seen += value.length;
      }
      await new Promise((res, rej) => ws.end(err => err ? rej(err) : res()));
      if (seen !== to - from + 1) throw new Error(`short segment ${seen}/${to - from + 1}`);
      return;
    } catch (e) { lastErr = e; console.log(`seg ${i + 1}/${segCount} attempt ${attempts}: ${e.message}`); await sleep(Math.min(8000, 700 * attempts)); }
  }
  throw new Error(`segment ${i} failed: ${lastErr?.message}`);
}

const ticker = setInterval(() => {
  const sec = (Date.now() - start) / 1000;
  const mbps = (doneBytes * 8 / 1e6 / sec).toFixed(1);
  process.stdout.write(`\r[${(doneBytes / 1024 / 1024).toFixed(1)}/${(total / 1024 / 1024).toFixed(1)} MiB] ${mbps} Mbps `);
}, 1000);
let tmpOut = destFull + '.merging';
try {
  const tasks = [];
  for (let i = 0; i < segCount; i++) tasks.push(fetchSegment(i));
  await Promise.all(tasks);
  const out = fs.createWriteStream(tmpOut);
  for (let i = 0; i < segCount; i++) {
    const pp = path.join(partsDir, `part-${String(i).padStart(3, '0')}`);
    if (fs.existsSync(pp)) await pipeline(fs.createReadStream(pp), out, { end: false });
  }
  await new Promise((res, rej) => out.end(err => err ? rej(err) : res()));
  clearInterval(ticker);
  const size = fs.statSync(tmpOut).size;
  if (total > 0 && size !== total) throw new Error(`size mismatch ${size} != ${total}`);
  fs.renameSync(tmpOut, destFull);
  const hash = crypto.createHash('sha256').update(fs.readFileSync(destFull)).digest('hex');
  const sec = (Date.now() - start) / 1000;
  console.log(`\nOK ${destFull} | ${size} bytes | ${sec.toFixed(1)}s | ${(size * 8 / 1e6 / sec).toFixed(1)} Mbps | sha256=${hash}`);
  fs.rmSync(partsDir, { recursive: true, force: true });
} catch (e) { clearInterval(ticker); console.error('\nFAILED ' + e.message); process.exit(1); }
