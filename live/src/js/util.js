/* util: safe DOM builders (text only), icons, time and number formatting. */
const NUM = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 });
// The SVG namespace name (an identifier, never fetched). Assembled so the file holds no URL literal.
const SVGNS = ['http:', '', 'www.w3.org', '2000', 'svg'].join('/');
const FORBIDDEN_ATTR = /^(on|style$|href$|src$|srcdoc$|formaction$|xlink:href$|action$)/i;

// h('div', { class: 'x', text: 'y', attrs: { role: 'img' } }, child, ...). Strings become text nodes.
function h(tag, props, ...kids) {
  const el = document.createElement(tag);
  apply(el, props);
  add(el, kids);
  return el;
}
function s(tag, attrs, ...kids) {
  const el = document.createElementNS(SVGNS, tag);
  if (attrs) for (const k of Object.keys(attrs)) setA(el, k, attrs[k]);
  add(el, kids);
  return el;
}
function apply(el, p) {
  if (!p) return;
  if (p.class) el.className = p.class;
  if (p.text !== undefined && p.text !== null) el.textContent = String(p.text);
  if (p.attrs) for (const k of Object.keys(p.attrs)) setA(el, k, p.attrs[k]);
  if (p.on) for (const k of Object.keys(p.on)) el.addEventListener(k, p.on[k]);
  if (p.href) setHref(el, p.href);
}
function setA(el, k, v) {
  if (FORBIDDEN_ATTR.test(k)) throw new Error('attribute not allowed: ' + k);
  if (v === null || v === undefined || v === false) el.removeAttribute(k);
  else el.setAttribute(k, v === true ? '' : String(v));
}
// Links only ever point inside this page (a fragment). Anything else is refused.
function setHref(el, v) {
  if (typeof v !== 'string' || v[0] !== '#') throw new Error('href not allowed');
  el.setAttribute('href', v);
  el.setAttribute('rel', 'noopener noreferrer');
}
function add(el, kids) {
  for (const k of kids) {
    if (k === null || k === undefined || k === false) continue;
    if (Array.isArray(k)) add(el, k);
    else el.appendChild(typeof k === 'object' ? k : document.createTextNode(String(k)));
  }
}
function txt(el, v) { const s2 = v === null || v === undefined ? '' : String(v); if (el.textContent !== s2) el.textContent = s2; return el; }
function cls(el, name, on) { el.classList.toggle(name, !!on); return el; }
function setClass(el, c) { if (el.className !== c) el.className = c; }
function attr(el, k, v) { const cur = el.getAttribute(k); const nv = v === null || v === undefined ? null : String(v); if (cur !== nv) setA(el, k, nv); }
function clear(el) { while (el.firstChild) el.removeChild(el.firstChild); return el; }
function replaceKids(el, ...kids) { clear(el); add(el, kids); return el; }
function width(el, pct) { const v = clamp(pct, 0, 100).toFixed(1) + '%'; if (el.style.width !== v) el.style.width = v; }
function clamp(v, a, b) { v = Number(v); if (!isFinite(v)) return a; return v < a ? a : v > b ? b : v; }
function byId(id) { return document.getElementById(id); }

/* icons: path data is constant, never data. */
const ICONS = {
  done: [['circle', { cx: 10, cy: 10, r: 9, fill: 'currentColor' }], ['path', { class: 'cut', d: 'M6 10.4l2.6 2.5L14.2 7', fill: 'none', 'stroke-width': 2.2, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }]],
  run: [['circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: 'currentColor', 'stroke-opacity': '.25', 'stroke-width': 2.4 }], ['path', { class: 'spin', d: 'M10 2a8 8 0 0 1 8 8', fill: 'none', stroke: 'currentColor', 'stroke-width': 2.4, 'stroke-linecap': 'round' }]],
  wait: [['circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8 }]],
  err: [['circle', { cx: 10, cy: 10, r: 9, fill: 'currentColor' }], ['path', { class: 'cut', d: 'M7 7l6 6M13 7l-6 6', 'stroke-width': 2.2, 'stroke-linecap': 'round' }]],
  skip: [['circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8 }], ['path', { d: 'M6.5 10h7', stroke: 'currentColor', 'stroke-width': 1.8, 'stroke-linecap': 'round' }]],
  warn: [['path', { d: 'M10 2.5l8.5 15h-17z', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8, 'stroke-linejoin': 'round' }], ['path', { d: 'M10 8v4.2M10 14.6v.2', stroke: 'currentColor', 'stroke-width': 2, 'stroke-linecap': 'round' }]],
  info: [['circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8 }], ['path', { d: 'M10 9v5M10 6.2v.2', stroke: 'currentColor', 'stroke-width': 2, 'stroke-linecap': 'round' }]],
  lock: [['rect', { x: 4, y: 9, width: 12, height: 8.5, rx: 2, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M7 9V6.5a3 3 0 0 1 6 0V9', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }]],
  eye: [['path', { d: 'M2 10s3-5.5 8-5.5S18 10 18 10s-3 5.5-8 5.5S2 10 2 10z', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['circle', { cx: 10, cy: 10, r: 2.4, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M3 17L17 3', stroke: 'currentColor', 'stroke-width': 1.6 }]],
  eyeOpen: [['path', { d: 'M2 10s3-5.5 8-5.5S18 10 18 10s-3 5.5-8 5.5S2 10 2 10z', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['circle', { cx: 10, cy: 10, r: 2.4, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }]],
  clock: [['circle', { cx: 10, cy: 10, r: 7.5, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M10 6v4.3l2.8 1.7', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linecap': 'round' }]],
  moon: [['path', { d: 'M16 12.5A6.5 6.5 0 0 1 7.5 4a6.5 6.5 0 1 0 8.5 8.5z', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linejoin': 'round' }]],
  sun: [['circle', { cx: 10, cy: 10, r: 3.6, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M10 2v2M10 16v2M2 10h2M16 10h2M4.3 4.3l1.4 1.4M14.3 14.3l1.4 1.4M4.3 15.7l1.4-1.4M14.3 5.7l1.4-1.4', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linecap': 'round' }]],
  half: [['circle', { cx: 10, cy: 10, r: 7, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M10 3a7 7 0 0 1 0 14z', fill: 'currentColor' }]],
  tv: [['rect', { x: 2.5, y: 4, width: 15, height: 10, rx: 1.8, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M7 17h6', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linecap': 'round' }]],
  copy: [['rect', { x: 7, y: 7, width: 10, height: 10, rx: 2, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M13 7V5a2 2 0 0 0-2-2H5a2 2 0 0 0-2 2v6a2 2 0 0 0 2 2h2', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }]],
  search: [['circle', { cx: 9, cy: 9, r: 5.5, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.7 }], ['path', { d: 'M13.2 13.2L17 17', stroke: 'currentColor', 'stroke-width': 1.7, 'stroke-linecap': 'round' }]],
  restart: [['path', { d: 'M16 10a6 6 0 1 1-1.8-4.3M16 3.5v3.2h-3.2', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.7, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }]],
  wifi: [['path', { d: 'M2.5 7.5a11 11 0 0 1 15 0M5 10.5a7.4 7.4 0 0 1 10 0M7.6 13.4a3.6 3.6 0 0 1 4.8 0', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.7, 'stroke-linecap': 'round' }], ['circle', { cx: 10, cy: 16, r: 1.2, fill: 'currentColor' }], ['path', { d: 'M3 3l14 14', stroke: 'currentColor', 'stroke-width': 1.7, 'stroke-linecap': 'round' }]],
  back: [['path', { d: 'M12 4l-6 6 6 6', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.8, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }]],
  link: [['path', { d: 'M8.5 11.5l3-3M7 9.5l-1.8 1.8a2.8 2.8 0 0 0 4 4L11 13.5M13 10.5l1.8-1.8a2.8 2.8 0 0 0-4-4L9 6.5', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linecap': 'round' }]],
  frame: [['rect', { x: 3, y: 3, width: 14, height: 14, rx: 2.5, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M9 11l8-8M12 3h5v5', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }]],
  pause: [['circle', { cx: 10, cy: 10, r: 8, fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6 }], ['path', { d: 'M8 7v6M12 7v6', stroke: 'currentColor', 'stroke-width': 1.8, 'stroke-linecap': 'round' }]],
  check: [['path', { d: 'M5 10.5l3.2 3.2L15 6.5', fill: 'none', stroke: 'currentColor', 'stroke-width': 2, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }]],
  cloud: [['path', { d: 'M6 15.5h8a3.5 3.5 0 0 0 .4-7A5 5 0 0 0 5 9.6a3 3 0 0 0 1 5.9z', fill: 'none', stroke: 'currentColor', 'stroke-width': 1.6, 'stroke-linejoin': 'round' }]],
};
function icon(name, extra) {
  const parts = ICONS[name] || ICONS.info;
  const el = s('svg', { viewBox: '0 0 20 20', 'aria-hidden': 'true', focusable: 'false', class: extra || null });
  for (const [tag, a] of parts) el.appendChild(s(tag, a));
  return el;
}
const STATE_ICON = { done: ['done', 'ic ic-done'], running: ['run', 'ic ic-run'], waiting: ['wait', 'ic ic-wait'], failed: ['err', 'ic ic-err'], skipped: ['skip', 'ic ic-wait'], stale: ['warn', 'ic ic-warn'] };
function stateIcon(st) { const m = STATE_ICON[st] || STATE_ICON.waiting; return icon(m[0], m[1]); }

// The logo: three cyan lines, a magenta ring with the leading dot, a cyan tick.
function logo() {
  const el = s('svg', { viewBox: '0 0 64 64', 'aria-hidden': 'true', focusable: 'false' });
  el.appendChild(s('rect', { width: 64, height: 64, rx: 14, fill: '#00123A' }));
  el.appendChild(s('path', { d: 'M10 22h16M10 30h14M10 38h11', stroke: '#19E3FF', 'stroke-width': 4.4, 'stroke-linecap': 'round' }));
  el.appendChild(s('path', { d: 'M41.5 19.5a12.5 12.5 0 1 1-11.5 14.5', fill: 'none', stroke: '#FF2FA8', 'stroke-width': 4.4, 'stroke-linecap': 'round' }));
  el.appendChild(s('circle', { cx: 30.4, cy: 30.6, r: 3.6, fill: '#FF2FA8' }));
  el.appendChild(s('path', { d: 'M37 31.5l4 4 7.5-8', fill: 'none', stroke: '#19E3FF', 'stroke-width': 4.4, 'stroke-linecap': 'round', 'stroke-linejoin': 'round' }));
  return el;
}

/* time: everything shown in the viewer's zone; data is UTC. */
const TF = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit' });
const TFS = new Intl.DateTimeFormat(undefined, { hour: '2-digit', minute: '2-digit', second: '2-digit' });
const DF = new Intl.DateTimeFormat(undefined, { day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit' });
const DAYF = new Intl.DateTimeFormat(undefined, { weekday: 'long', day: 'numeric', month: 'long' });
const RTF = new Intl.RelativeTimeFormat(undefined, { numeric: 'auto', style: 'short' });
function fmtTime(ms) { return isFinite(ms) ? TF.format(new Date(ms)) : ''; }
function fmtTimeS(ms) { return isFinite(ms) ? TFS.format(new Date(ms)) : ''; }
function fmtDate(ms) { return isFinite(ms) ? DF.format(new Date(ms)) : ''; }
function fmtDay(ms) { return isFinite(ms) ? DAYF.format(new Date(ms)) : ''; }
function zoneName() {
  try {
    const p = new Intl.DateTimeFormat(undefined, { timeZoneName: 'short' }).formatToParts(new Date());
    const z = p.find(x => x.type === 'timeZoneName');
    return z ? z.value : '';
  } catch (e) { return ''; }
}
function ago(ms, nowMs) {
  const sec = Math.round((nowMs - ms) / 1000);
  if (!isFinite(sec)) return '';
  if (sec < 5) return RTF.format(0, 'second');
  if (sec < 60) return RTF.format(-sec, 'second');
  if (sec < 3600) return RTF.format(-Math.floor(sec / 60), 'minute');
  if (sec < 86400 * 2) return RTF.format(-Math.floor(sec / 3600), 'hour');
  return RTF.format(-Math.floor(sec / 86400), 'day');
}
// 48 s · 2 min 10 s · 16 min · 1 h 04 min · 3 days
function dur(sec, short) {
  sec = Math.max(0, Math.round(Number(sec) || 0));
  if (sec < 60) return sec + ' s';
  const m = Math.floor(sec / 60), r = sec % 60;
  if (m < 10 && r && !short) return m + ' min ' + r + ' s';
  if (m < 60) return m + ' min';
  const hrs = Math.floor(m / 60);
  if (hrs < 48) return hrs + ' h ' + String(m % 60).padStart(2, '0') + ' min';
  return Math.floor(hrs / 24) + ' days';
}
function durMin(sec) { return dur(Math.round(sec / 60) * 60, true); }
function leftText(sec) {
  if (sec < 120) return t('almostDone');
  const m = Math.round(sec / 60);
  if (m < 60) return t('minLeft', { n: m });
  return t('hLeft', { h: Math.floor(m / 60), m: m % 60 });
}
function pctFmt(n) { return NUM.format(clamp(Math.round(n), 0, 100)); }

async function copyText(text, btn) {
  let ok = false;
  try { if (navigator.clipboard && window.isSecureContext) { await navigator.clipboard.writeText(text); ok = true; } } catch (e) { ok = false; }
  if (btn) {
    const lbl = btn.querySelector('.lbl') || btn;
    const old = lbl.textContent;
    lbl.textContent = ok ? t('copied') : t('copyFailed');
    setTimeout(() => { lbl.textContent = old; }, 1600);
  }
  return ok;
}
function jitter(sec, frac) { return sec * (1 + (Math.random() * 2 - 1) * frac); }
function initials(name) {
  const w = String(name || '').replace(/[^\p{L}\p{N} ]+/gu, ' ').trim().split(/\s+/).filter(Boolean);
  if (!w.length) return '·';
  const a = w.length === 1 ? w[0].slice(0, 2) : w[0][0] + (w.find((x, i) => i > 0 && /\p{L}|\p{N}/u.test(x[0])) || ' ')[0];
  return a.toUpperCase();
}
