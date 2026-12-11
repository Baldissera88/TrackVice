/* sanitize: every string from the data goes through clean(); every number through int(); every time through iso(). */
const RX_CTRL_WS = /[\t\n\r\v\f\u0085\u2028\u2029]/g;
const RX_BAD = /[\u0000-\u001F\u007F-\u009F\u00AD\u061C\u180E\u200B-\u200F\u202A-\u202E\u2060-\u206F\uFEFF\uFFF9-\uFFFB]/g;
const RX_LONE = /[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?<![\uD800-\uDBFF])[\uDC00-\uDFFF]/g;
const RX_MAIL = /[\p{L}\p{N}._%+\-]+@[\p{L}\p{N}\-]+(\.[\p{L}\p{N}\-]+)+/gu;
const RX_SPACES = /\s{2,}/g;

function clean(v, cap) {
  if (typeof v !== 'string') return null;
  if (v.length > 4096) v = v.slice(0, 4096);
  let x = v.replace(RX_LONE, '�').replace(RX_CTRL_WS, ' ').replace(RX_BAD, '').replace(RX_MAIL, '…@…').replace(RX_SPACES, ' ').trim();
  if (cap && x.length > cap) {
    let cut = cap - 1;
    const c = x.charCodeAt(cut - 1);
    if (c >= 0xD800 && c <= 0xDBFF) cut--;
    x = x.slice(0, cut).trimEnd() + '…';
  }
  return x;
}
// Text that must exist; empty or invalid becomes the fallback.
function cleanReq(v, cap, fallback) { const x = clean(v, cap); return x ? x : fallback; }
function int(v, min, max) {
  if (typeof v !== 'number' || !Number.isInteger(v)) return null;
  return v < min || v > max ? null : v;
}
function intClamp(v, min, max, dflt) {
  if (typeof v !== 'number' || !isFinite(v)) return dflt;
  return Math.round(v < min ? min : v > max ? max : v);
}
const RX_ISO = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2}):(\d{2})Z$/;
// ISO UTC → ms, or null. Years 2000..2100 only; impossible dates refused.
function iso(v) {
  if (typeof v !== 'string' || v.length !== 20) return null;
  const m = RX_ISO.exec(v);
  if (!m) return null;
  const y = +m[1], mo = +m[2], d = +m[3], hh = +m[4], mi = +m[5], ss = +m[6];
  if (y < CONTRACT.isoYears[0] || y > CONTRACT.isoYears[1] || mo < 1 || mo > 12 || d < 1 || d > 31 || hh > 23 || mi > 59 || ss > 59) return null;
  const ms = Date.UTC(y, mo - 1, d, hh, mi, ss);
  const back = new Date(ms);
  if (back.getUTCDate() !== d) return null;
  return ms;
}
function oneOf(v, set, dflt) { return typeof v === 'string' && set.has(v) ? v : dflt; }
function isObj(v) { return v !== null && typeof v === 'object' && !Array.isArray(v); }
function arr(v, max) { return Array.isArray(v) ? v.slice(0, max) : []; }
function bool(v) { return v === true; }
function own(o, k) { return Object.prototype.hasOwnProperty.call(o, k) ? o[k] : undefined; }

// Depth and size pre-check on the raw text, before JSON.parse touches it.
function jsonDepthOk(text, maxDepth) {
  let depth = 0, inStr = false;
  for (let i = 0; i < text.length; i++) {
    const c = text.charCodeAt(i);
    if (inStr) { if (c === 92) i++; else if (c === 34) inStr = false; continue; }
    if (c === 34) inStr = true;
    else if (c === 123 || c === 91) { if (++depth > maxDepth) return false; }
    else if (c === 125 || c === 93) depth--;
  }
  return true;
}
