// A fake Azure Blob endpoint for page tests: serves the built page and trackvice-live from memory,
// checks service SAS like Azure (HMAC over the 2022-11-02 string-to-sign, st/se against a controllable clock,
// stored policies, permission per operation, sr=b resource match), answers Azure-shaped errors, ETag/304,
// gzip bodies and List Blobs XML with metadata and NextMarker. No dependencies.
import https from 'node:https';
import { createHmac, createHash } from 'node:crypto';
import { gzipSync } from 'node:zlib';
import { execFileSync } from 'node:child_process';
import { mkdtempSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';

export const ACCOUNT = 'contosotrackvice';
export const KEY = 'VHJhY2tWaWNlIExpdmUgdGVzdCBrZXkgLSBub3QgYSByZWFsIGtleSEh';
const PAGE_PATHS = ['/trackvice-web/live/index.html', '/devstoreaccount1/trackvice-web/live/index.html'];

function selfSigned() {
  const dir = mkdtempSync(join(tmpdir(), 'tvlive-'));
  try {
    execFileSync('openssl', ['req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-keyout', join(dir, 'k'), '-out', join(dir, 'c'), '-days', '2', '-subj', '/CN=127.0.0.1',
      '-addext', 'subjectAltName=IP:127.0.0.1,DNS:localhost'], { stdio: 'ignore' });
    return { key: readFileSync(join(dir, 'k')), cert: readFileSync(join(dir, 'c')) };
  } finally { rmSync(dir, { recursive: true, force: true }); }
}

export function sign(fields, key = KEY) {
  // 2022-11-02 service SAS: sp st se resource si sip spr sv sr snapshot encryptionScope rscc rscd rsce rscl rsct
  const sts = ['', fields.st, fields.se, fields.resource, fields.si, '', fields.spr || 'https', fields.sv || '2022-11-02', fields.sr, '', '', '', fields.rscd || '', '', '', fields.rsct || ''].join('\n');
  return createHmac('sha256', Buffer.from(key, 'base64')).update(sts, 'utf8').digest('base64');
}
export function sasQuery({ st, se, si, sr, did, rs = true }, key = KEY) {
  const resource = sr === 'b' ? `/blob/${ACCOUNT}/trackvice-live/d/${did}.json` : `/blob/${ACCOUNT}/trackvice-live`;
  const extra = rs ? { rscd: 'attachment', rsct: 'application/json' } : {};
  const sig = sign({ st, se, si, sr, resource, ...extra }, key);
  return `sv=2022-11-02&st=${encodeURIComponent(st)}&se=${encodeURIComponent(se)}&sr=${sr}&si=${si}&spr=https` +
    (rs ? '&rscd=attachment&rsct=application%2Fjson' : '') + `&sig=${encodeURIComponent(sig)}`;
}
// The signature a link carries (n) for names.json in trackvice-web: the same fields, for that blob, sr=b.
export function namesSig({ st, se, si }, key = KEY) {
  return sign({ st, se, si, sr: 'b', resource: `/blob/${ACCOUNT}/trackvice-web/live/names.json`, rscd: 'attachment', rsct: 'application/json' }, key);
}
export function fragment(o) {
  return 'tvl1.' + Buffer.from(JSON.stringify(o)).toString('base64url');
}
// Azure sets Last-Modified when the agent writes; fixtures carry that moment in `written`.
function writtenOf(text) { const m = /"written"\s*:\s*"([0-9TZ:-]{20})"/.exec(text); return m ? Date.parse(m[1]) : null; }
const httpDate = ms => new Date(ms).toUTCString();
const xmlEsc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

export class FakeBlob {
  constructor(pageHtml) {
    this.page = pageHtml;
    this.reset();
  }
  reset() {
    this.now = Date.parse('2026-12-10T09:15:00Z');
    this.clockBase = null;
    this.policies = new Map([['live-dev-1', 'r'], ['live-cust-a-1', 'rl'], ['live-cust-b-1', 'rl']]);
    // trackvice-web: its own stored policies, the readers TrackVice mirrors for names.json (read only).
    this.webPolicies = new Map([['live-dev-1', 'r'], ['live-cust-a-1', 'r'], ['live-cust-b-1', 'r']]);
    this.blobs = new Map();
    this.lists = null;
    this.fails = [];
    this.log = [];
    this.container = true;
    this.listGzip = false;
    this.names = null;
  }
  clock() { return this.now + (this.clockBase === null ? 0 : Date.now() - this.clockBase); }
  setClock(iso, running = false) { this.now = Date.parse(iso); this.clockBase = running ? Date.now() : null; }
  advance(ms) { this.now += ms; }
  put(did, body, o = {}) {
    const text = typeof body === 'string' ? body : JSON.stringify(body);
    const raw = Buffer.from(text, 'utf8');
    const gz = o.gzip === false ? raw : gzipSync(raw);
    const n = (this.blobs.get(did)?.n || 0) + 1;
    this.blobs.set(did, { raw, gz, gzip: o.gzip !== false, etag: '"0x8DD' + createHash('sha1').update(raw).digest('hex').slice(0, 10).toUpperCase() + n + '"', n,
      lastModified: o.lastModified ?? writtenOf(text) ?? this.clock(), contentType: o.contentType ?? 'application/json; charset=utf-8', forceType: o.forceType || null, metadata: o.metadata || null });
  }
  remove(did) { this.blobs.delete(did); }
  fail(o) { this.fails.push({ times: 1, ...o }); }
  requests(filter) { return this.log.filter(filter || (() => true)); }

  async start() {
    const { key, cert } = selfSigned();
    this.server = https.createServer({ key, cert }, (req, res) => this.handle(req, res));
    await new Promise(r => this.server.listen(0, '127.0.0.1', r));
    this.port = this.server.address().port;
    this.origin = `https://127.0.0.1:${this.port}`;
    return this;
  }
  stop() { return new Promise(r => { this.server.closeAllConnections?.(); this.server.close(r); }); }

  send(res, status, headers, body) {
    const h = { 'Date': httpDate(this.clock()), 'x-ms-request-id': 'fake', 'x-ms-version': '2022-11-02', 'Server': 'Windows-Azure-Blob/1.0', ...headers };
    if (body !== undefined && h['Content-Length'] === undefined) h['Content-Length'] = Buffer.byteLength(body);
    res.writeHead(status, h);
    res.end(body);
  }
  error(res, status, code, message) {
    const body = `<?xml version="1.0" encoding="utf-8"?><Error><Code>${code}</Code><Message>${xmlEsc(message || code)}\nRequestId:fake\nTime:${new Date(this.clock()).toISOString()}</Message></Error>`;
    this.send(res, status, { 'Content-Type': 'application/xml', 'x-ms-error-code': code }, body);
  }

  // Returns null when allowed, else [status, code].
  checkSas(q, op, path, web = false) {
    const need = ['sv', 'st', 'se', 'sr', 'si', 'spr', 'sig'];
    for (const k of need) if (!q.has(k)) return [403, 'AuthenticationFailed'];
    const st = Date.parse(q.get('st')), se = Date.parse(q.get('se'));
    const now = this.clock();
    if (isNaN(st) || isNaN(se)) return [403, 'AuthenticationFailed'];
    if (now < st || now >= se) return [403, 'AuthenticationFailed'];
    const si = q.get('si');
    const policies = web ? this.webPolicies : this.policies;
    if (!policies.has(si)) return [403, 'AuthenticationFailed'];
    const sr = q.get('sr');
    if (web && sr !== 'b') return [403, 'AuthenticationFailed'];
    const resource = sr === 'b' ? `/blob/${ACCOUNT}${path}` : `/blob/${ACCOUNT}/trackvice-live`;
    if (sr === 'b' && !(web ? /^\/trackvice-web\/live\/names\.json$/ : /^\/trackvice-live\/d\/[0-9a-f]{32}\.json$/).test(path)) return [403, 'AuthenticationFailed'];
    for (const k of q.keys()) if (!['sv', 'st', 'se', 'sr', 'si', 'spr', 'sig', 'rscd', 'rsct', 'restype', 'comp', 'prefix', 'include', 'maxresults', 'marker'].includes(k)) return [403, 'AuthenticationFailed'];
    const expect = sign({ st: q.get('st'), se: q.get('se'), si, sr, resource, spr: q.get('spr'), sv: q.get('sv'), rscd: q.get('rscd') || '', rsct: q.get('rsct') || '' });
    if (expect !== q.get('sig')) return [403, 'AuthenticationFailed'];
    const perm = policies.get(si);
    // Azure answers every refusal of a stored-policy SAS with AuthenticationFailed (verified on a real account).
    if (op === 'list' && (sr !== 'c' || !perm.includes('l'))) return [403, 'AuthenticationFailed'];
    if (op === 'read' && !perm.includes('r')) return [403, 'AuthenticationFailed'];
    return null;
  }

  takeFail(kind) {
    const i = this.fails.findIndex(f => f.on === kind || f.on === 'any');
    if (i < 0) return null;
    const f = this.fails[i];
    if (--f.times <= 0) this.fails.splice(i, 1);
    return f;
  }

  handle(req, res) {
    const url = new URL(req.url, this.origin);
    this.log.push({ t: this.clock(), method: req.method, url: req.url, host: req.headers.host, headers: { ...req.headers } });
    let path = url.pathname;
    if (req.method !== 'GET' && req.method !== 'HEAD') return this.error(res, 405, 'UnsupportedHttpVerb');
    if (path === '/_frame') {
      const target = url.searchParams.get('src') || '';
      return this.send(res, 200, { 'Content-Type': 'text/html; charset=utf-8' }, `<!DOCTYPE html><title>frame</title><iframe id="f" width="800" height="600" src="${xmlEsc(target)}"></iframe>`);
    }
    if (PAGE_PATHS.includes(path) || path === '/other/live/index.html') {
      return this.send(res, 200, { 'Content-Type': 'text/html; charset=utf-8', 'Cache-Control': 'no-cache', 'x-ms-meta-tvpage': '2.8.0', 'ETag': '"page"' }, this.page);
    }
    if (path.startsWith('/devstoreaccount1/')) path = path.slice('/devstoreaccount1'.length);
    if (path === '/trackvice-web/live/names.json') {
      const f = this.takeFail('names');
      if (f) {
        if (f.drop) { req.socket.destroy(); return; }
        return this.error(res, f.status, f.code);
      }
      const denied = this.checkSas(url.searchParams, 'read', path, true);
      if (denied) return this.error(res, denied[0], denied[1]);
      if (this.names === null) return this.error(res, 404, 'BlobNotFound');
      const body = typeof this.names === 'string' ? this.names : JSON.stringify(this.names);
      const h = { 'ETag': '"names"', 'Cache-Control': 'no-cache', 'Content-Type': url.searchParams.get('rsct') || 'application/json' };
      if (url.searchParams.get('rscd')) h['Content-Disposition'] = url.searchParams.get('rscd');
      return this.send(res, 200, h, body);
    }
    const isList = path === '/trackvice-live' && url.searchParams.get('comp') === 'list' && url.searchParams.get('restype') === 'container';
    const blobM = /^\/trackvice-live\/(.+)$/.exec(path);
    if (!isList && !blobM) return this.error(res, 400, 'InvalidUri');
    const f = this.takeFail(isList ? 'list' : 'blob');
    if (f) {
      if (f.drop) { req.socket.destroy(); return; }
      if (f.delayMs) { setTimeout(() => this.error(res, f.status, f.code), f.delayMs); return; }
      return this.error(res, f.status, f.code);
    }
    const denied = this.checkSas(url.searchParams, isList ? 'list' : 'read', path);
    if (denied) return this.error(res, denied[0], denied[1]);
    if (!this.container) return this.error(res, 404, 'ContainerNotFound');
    if (isList) return this.list(url, res);
    const did = /^d\/([0-9a-f]{32})\.json$/.exec(blobM[1]);
    const b = did && this.blobs.get(did[1]);
    if (!b) return this.error(res, 404, 'BlobNotFound');
    const common = { 'ETag': b.etag, 'Last-Modified': httpDate(b.lastModified), 'Cache-Control': 'no-cache', 'Accept-Ranges': 'bytes', 'x-ms-blob-type': 'BlockBlob' };
    if (req.headers['if-none-match'] && req.headers['if-none-match'] === b.etag) return this.send(res, 304, common);
    const headers = { ...common, 'Content-Type': b.forceType || url.searchParams.get('rsct') || b.contentType, 'Content-Length': b.gz.length };
    if (url.searchParams.get('rscd')) headers['Content-Disposition'] = url.searchParams.get('rscd');
    if (b.gzip) headers['Content-Encoding'] = 'gzip';
    this.send(res, 200, headers, b.gz);
  }

  list(url, res) {
    const marker = url.searchParams.get('marker') || '';
    let xml;
    if (this.lists) {
      xml = this.lists[marker];
      if (xml === undefined) return this.error(res, 400, 'InvalidQueryParameterValue');
    } else {
      const max = Math.min(5000, Number(url.searchParams.get('maxresults')) || 5000);
      const names = [...this.blobs.keys()].sort();
      const startIdx = marker ? names.findIndex(n => n > marker) : 0;
      const page = startIdx < 0 ? [] : names.slice(startIdx, startIdx + max);
      const next = startIdx >= 0 && startIdx + max < names.length ? page[page.length - 1] : '';
      const blobs = page.map(did => {
        const b = this.blobs.get(did);
        const md = b.metadata ? Object.entries(b.metadata).map(([k, v]) => `<${k}>${xmlEsc(v)}</${k}>`).join('') : '';
        return `<Blob><Name>d/${did}.json</Name><Properties><Last-Modified>${httpDate(b.lastModified)}</Last-Modified><Etag>${b.etag.replace(/"/g, '')}</Etag><Content-Length>${b.gz.length}</Content-Length></Properties><Metadata>${md}</Metadata></Blob>`;
      }).join('');
      xml = `<?xml version="1.0" encoding="utf-8"?><EnumerationResults ServiceEndpoint="${this.origin}/" ContainerName="trackvice-live"><Prefix>d/</Prefix><MaxResults>${max}</MaxResults><Blobs>${blobs}</Blobs><NextMarker>${next}</NextMarker></EnumerationResults>`;
    }
    this.send(res, 200, { 'Content-Type': 'application/xml' }, xml);
  }
}
