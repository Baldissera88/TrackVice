/* net: one place that talks to storage. Same origin only; no credentials, no referrer, no redirects. */
const FETCH_OPTS = Object.freeze({ method: 'GET', cache: 'no-store', credentials: 'omit', redirect: 'error', referrerPolicy: 'no-referrer', mode: 'same-origin' });

class ReadError extends Error {
  constructor(kind, status, code, dateMs) { super(kind); this.kind = kind; this.status = status || 0; this.code = code || ''; this.dateMs = dateMs || null; }
}

function headerDate(res) {
  const d = Date.parse(res.headers.get('Date') || '');
  return isFinite(d) ? d : null;
}
// Reads at most max bytes of the (already decoded) body; more is an error.
async function readCapped(res, max) {
  if (!res.body || !res.body.getReader) {
    const buf = new Uint8Array(await res.arrayBuffer());
    if (buf.length > max) throw new ReadError('toolarge', res.status);
    return buf;
  }
  const reader = res.body.getReader(), parts = [];
  let total = 0;
  for (;;) {
    const r = await reader.read();
    if (r.done) break;
    total += r.value.length;
    if (total > max) { try { reader.cancel(); } catch (e) { /* ignore */ } throw new ReadError('toolarge', res.status); }
    parts.push(r.value);
  }
  const out = new Uint8Array(total);
  let off = 0;
  for (const p of parts) { out.set(p, off); off += p.length; }
  return out;
}
function errorCode(res) {
  const c = res.headers.get('x-ms-error-code') || '';
  return /^[A-Za-z]{1,64}$/.test(c) ? c : '';
}

// GET a blob or a list. Resolves { status, text, etag, lastModified, dateMs } for 200/304; throws ReadError otherwise.
async function storageGet(url, opts) {
  const headers = {};
  if (opts.etag) headers['If-None-Match'] = opts.etag;
  let res;
  try {
    res = await fetch(url, Object.assign({}, FETCH_OPTS, { headers }));
  } catch (e) {
    throw new ReadError('offline');
  }
  const dateMs = headerDate(res);
  if (res.status === 304) { drain(res); return { status: 304, dateMs, etag: opts.etag, lastModified: null, text: null }; }
  if (res.status !== 200) { drain(res); throw new ReadError('http', res.status, errorCode(res), dateMs); }
  const ct = (res.headers.get('Content-Type') || '').toLowerCase();
  if (!opts.types.some(x => ct.startsWith(x))) { drain(res); throw new ReadError('type', 200, '', dateMs); }
  const len = Number(res.headers.get('Content-Length'));
  if (isFinite(len) && len > opts.maxWire) { drain(res); throw new ReadError('toolarge', 200, '', dateMs); }
  let bytes;
  try { bytes = await readCapped(res, opts.maxBytes); } catch (e) {
    if (e instanceof ReadError) { e.dateMs = dateMs; throw e; }
    throw new ReadError('offline');
  }
  let text;
  try { text = new TextDecoder('utf-8', { fatal: true }).decode(bytes); } catch (e) { throw new ReadError('encoding', 200, '', dateMs); }
  const etag = res.headers.get('ETag');
  const lm = Date.parse(res.headers.get('Last-Modified') || '');
  return { status: 200, text, etag: etag && etag.length < 100 ? etag : null, lastModified: isFinite(lm) ? lm : null, dateMs };
}
function drain(res) { try { if (res.body) res.body.cancel(); } catch (e) { /* ignore */ } }
