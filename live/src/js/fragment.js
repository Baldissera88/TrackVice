/* fragment: #tvl1.<base64url(JSON)>[&param=value…]. Validated completely before any request. */
const FRAG_KEYS = new Set(CONTRACT.fragmentKeys);
const SAS_KEYS = CONTRACT.sasKeys;
const SAS_OPT = CONTRACT.sasKeysOptional;

function fail(reason) { return { ok: false, reason }; }

function b64urlDecode(str) {
  if (!/^[A-Za-z0-9_-]+$/.test(str) || str.length % 4 === 1) return null;
  if (str.length > Math.ceil(CONTRACT.fragmentMaxDecoded * 4 / 3) + 2) return null;
  const b = str.replace(/-/g, '+').replace(/_/g, '/') + '==='.slice((str.length + 3) % 4);
  let bin;
  try { bin = atob(b); } catch (e) { return null; }
  if (bin.length > CONTRACT.fragmentMaxDecoded) return null;
  const bytes = new Uint8Array(bin.length);
  for (let i = 0; i < bin.length; i++) bytes[i] = bin.charCodeAt(i);
  try { return new TextDecoder('utf-8', { fatal: true }).decode(bytes); } catch (e) { return null; }
}

function parseSas(q, scope) {
  if (typeof q !== 'string' || q.length < 20 || q.length > 1024) return null;
  const out = Object.create(null);
  for (const part of q.split('&')) {
    const eq = part.indexOf('=');
    if (eq < 1) return null;
    const k = part.slice(0, eq);
    if (!(SAS_KEYS.includes(k) || SAS_OPT.includes(k)) || k in out) return null;
    let v;
    try { v = decodeURIComponent(part.slice(eq + 1)); } catch (e) { return null; }
    out[k] = v;
  }
  for (const k of SAS_KEYS) if (!(k in out)) return null;
  if (!RX.sv.test(out.sv)) return null;
  const st = iso(out.st), se = iso(out.se);
  if (st === null || se === null || se <= st) return null;
  if (out.sr !== (scope === 'd' ? 'b' : 'c')) return null;
  if (!(scope === 'd' ? RX.siDevice : RX.siCustomer).test(out.si)) return null;
  if (out.spr !== 'https') return null;
  if (!RX.sig.test(out.sig)) return null;
  // rsct/rscd (response Content-Type and Content-Disposition) are signed into read links; when present, only these values.
  if ('rsct' in out && out.rsct !== CONTRACT.sasResponseHeaders.rsct) return null;
  if ('rscd' in out && out.rscd !== CONTRACT.sasResponseHeaders.rscd) return null;
  const query = CONTRACT.sasOrder.filter(k => k in out).map(k => k + '=' + encodeURIComponent(out[k])).join('&');
  return { sv: out.sv, st, se, sr: out.sr, si: out.si, rs: 'rsct' in out, query };
}

// Returns { ok, token, params, tokenText } or { ok:false, reason }.
function parseFragment(hash) {
  if (typeof hash !== 'string') return fail('none');
  if (hash[0] === '#') hash = hash.slice(1);
  if (!hash.startsWith(CONTRACT.fragmentPrefix)) return fail('prefix');
  if (hash.length > 8192) return fail('long');
  const amp = hash.indexOf('&');
  const tokenText = amp < 0 ? hash : hash.slice(0, amp);
  const json = b64urlDecode(tokenText.slice(CONTRACT.fragmentPrefix.length));
  if (json === null) return fail('base64');
  let o;
  try { o = JSON.parse(json); } catch (e) { return fail('json'); }
  if (!isObj(o) || Object.getPrototypeOf(o) !== Object.prototype) return fail('shape');
  for (const k of Object.keys(o)) if (!FRAG_KEYS.has(k)) return fail('key:' + k);
  const scope = o.s;
  if (scope !== 'd' && scope !== 'c') return fail('scope');
  if (typeof o.i !== 'string' || !RX.linkId.test(o.i)) return fail('id');
  if (scope === 'd') { if (typeof o.b !== 'string' || !RX.blob.test(o.b)) return fail('blob'); }
  else if (o.b !== undefined) return fail('blob');
  const sas = parseSas(o.q, scope);
  if (!sas) return fail('sas');
  let w = 's';
  if (o.w !== undefined) {
    if (o.w !== 's' && o.w !== 't') return fail('view');
    if (scope === 'c' && o.w !== 't') return fail('view');
    w = o.w;
  } else if (scope === 'c') w = 't';
  let old = false;
  if (o.o !== undefined) { if (o.o !== 1 || scope !== 'd') return fail('old'); old = true; }
  const token = Object.freeze({ scope, id: o.i, blob: scope === 'd' ? o.b : null, did: scope === 'd' ? o.b.slice(2, 34) : null, sas: Object.freeze(sas), view: w, old });
  return { ok: true, token, params: parseParams(amp < 0 ? '' : hash.slice(amp + 1), scope), tokenText };
}

function parseParams(str, scope) {
  const p = { view: null, theme: null, tv: false, d: null, f: 'all', find: '', reload: false, n: null };
  if (!str) return p;
  for (const part of str.split('&').slice(0, 20)) {
    const eq = part.indexOf('=');
    if (eq < 1) continue;
    const k = part.slice(0, eq);
    let v;
    try { v = decodeURIComponent(part.slice(eq + 1)); } catch (e) { continue; }
    if (k === 'view' && (v === 's' || v === 't')) p.view = v;
    else if (k === 'theme' && (v === 'vice' || v === 'dark' || v === 'light')) p.theme = v;
    else if (k === 'tv' && v === '1') p.tv = true;
    else if (k === 'd' && scope === 'c' && RX.did.test(v)) p.d = v;
    else if (k === 'f' && (v === 'all' || v === 'autopilot' || v === 'ts')) p.f = v;
    else if (k === 'find') p.find = clean(v, CONTRACT.viewerParams.find) || '';
    else if (k === 'reload' && v === '1') p.reload = true;
    // n (2.9.1): the link's signature for names.json. A parameter, so a page before 2.9.1 ignores it.
    else if (k === CONTRACT.names.param && RX.sig.test(v)) p.n = v;
  }
  return p;
}

function buildHash(tokenText, p) {
  const out = [tokenText];
  if (p.n) out.push(CONTRACT.names.param + '=' + encodeURIComponent(p.n));
  if (p.view) out.push('view=' + p.view);
  if (p.theme) out.push('theme=' + p.theme);
  if (p.tv) out.push('tv=1');
  if (p.d) out.push('d=' + p.d);
  if (p.f && p.f !== 'all') out.push('f=' + p.f);
  if (p.find) out.push('find=' + encodeURIComponent(p.find));
  if (p.reload) out.push('reload=1');
  return '#' + out.join('&');
}

// The storage root comes from the page's own address, never from the fragment.
function storageRoot(loc) {
  if (loc.protocol !== 'https:') return null;
  const suffix = CONTRACT.pagePath;
  const path = loc.pathname;
  if (!path.endsWith(suffix)) return null;
  const prefix = path.slice(0, path.length - suffix.length);
  if (prefix && !/^\/[A-Za-z0-9-]{1,63}$/.test(prefix)) return null;
  return loc.origin + prefix;
}
function blobUrl(root, token, did) {
  return root + '/' + encodeURIComponent(CONTRACT.containers.live) + '/d/' + encodeURIComponent(did) + '.json?' + token.sas.query;
}
function listUrl(root, token, marker) {
  let u = root + '/' + encodeURIComponent(CONTRACT.containers.live) + '?restype=container&comp=list&prefix=d%2F&include=metadata&maxresults=' + CAP.listMaxResults;
  if (marker) u += '&marker=' + encodeURIComponent(marker);
  return u + '&' + token.sas.query;
}
