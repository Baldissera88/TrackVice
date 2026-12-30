/* main: reads the link, polls storage, picks the state, keeps the shell (top bar, banners, footer, title) in step. */
const TERMINAL = new Set(['badlink', 'expired', 'stopped', 'denied', 'gone', 'newer']);
const S = {
  token: null, tokenText: '', params: null, root: '',
  skew: 0, hideNames: false, lastInteraction: Date.now(), lastManual: 0,
  status: 'loading', paused: false, offline: false, busy: false, err: null, network: false, fails: 0,
  timer: 0, nextAt: 0, period: 0, inflight: false, gen: 0,
  dev: { did: null, etag: null, doc: null, raw: null, fix: 0, lastModified: null, firstMissing: null, finishedAt: null, newDeployAt: null, lastRead: null },
  list: { rows: null, raw: null, lastRead: null, capped: false },
  names: null, namesAt: 0, namesBusy: false,
  mounted: '', view: null, lastAnn: { phase: null, stale: null, mode: null, att: null },
};
const UI = {};
const ann = { say() {}, reset() {} };

function serverNow() { return Date.now() + S.skew; }
function noteDate(ms) { if (ms) S.skew = ms - Date.now(); }
function isDeviceMode() { return !!S.dev.did; }
function versionShort() { return PAGE_VERSION.split('.').slice(0, 2).join('.'); }
function effectiveTheme() { return S.params.theme || (window.matchMedia && window.matchMedia('(prefers-color-scheme: light)').matches ? 'light' : 'vice'); }

/* ---------- shell ---------- */
function buildShell() {
  const body = document.body;
  clear(body);
  const skip = h('a', { class: 'skiplink', href: '#main', text: t('skip') });
  skip.addEventListener('click', e => { e.preventDefault(); UI.main.focus(); });
  UI.backBtn = h('button', { class: 'btn sm back', attrs: { type: 'button' } }, icon('back'), h('span', { text: t('back') }));
  UI.backBtn.addEventListener('click', closeDevice);
  UI.org = h('span', { class: 'org' }); UI.sep = h('span', { class: 'sep', text: '/', attrs: { 'aria-hidden': 'true' } }); UI.dev = h('b');
  UI.crumb = h('nav', { class: 'crumb', attrs: { 'aria-label': t('where') } }, UI.backBtn, UI.org, UI.sep, UI.dev);
  UI.chips = h('div', { class: 'chips' });
  UI.lsTxt = h('span');
  UI.cdv = s('circle', { class: 'cdv', cx: 8, cy: 8, r: 6, fill: 'none', 'stroke-width': 2, 'stroke-dasharray': '37.7', 'stroke-dashoffset': '0', transform: 'rotate(-90 8 8)' });
  const cd = s('svg', { viewBox: '0 0 16 16', 'aria-hidden': 'true' }, s('circle', { class: 'cdt', cx: 8, cy: 8, r: 6, fill: 'none', 'stroke-width': 2 }), UI.cdv);
  UI.refresh = h('button', { class: 'refresh', attrs: { type: 'button', 'aria-label': t('refreshNow'), title: t('refreshNow') } }, cd);
  UI.refresh.addEventListener('click', manualRefresh);
  UI.live = h('div', { class: 'livestat none' }, h('span', { class: 'dot', attrs: { 'aria-hidden': 'true' } }), UI.lsTxt, UI.refresh);
  UI.findIn = h('input', { attrs: { type: 'search', id: 'find', placeholder: t('searchDevices'), 'aria-label': t('searchDevices'), maxlength: 40, autocomplete: 'off', spellcheck: 'false' } });
  UI.search = h('label', { class: 'search' }, icon('search'), UI.findIn);
  let findT = 0;
  UI.findIn.addEventListener('input', () => { clearTimeout(findT); findT = setTimeout(() => { S.params.find = clean(UI.findIn.value, 40) || ''; saveParams(); render(); }, 250); });
  UI.segView = h('div', { class: 'seg', attrs: { role: 'group', 'aria-label': t('detail') } });
  UI.vS = h('button', { attrs: { type: 'button', 'aria-pressed': 'true' }, text: t('simple') });
  UI.vT = h('button', { attrs: { type: 'button', 'aria-pressed': 'false' }, text: t('technical') });
  UI.vS.addEventListener('click', () => setView('s')); UI.vT.addEventListener('click', () => setView('t'));
  UI.segView.append(UI.vS, UI.vT);
  UI.segKind = h('div', { class: 'seg', attrs: { role: 'group', 'aria-label': t('filterKind') } });
  UI.kinds = {};
  for (const [k, l] of [['all', 'fAll'], ['autopilot', 'kind_autopilot'], ['ts', 'fTs']]) {
    const b = h('button', { attrs: { type: 'button', 'aria-pressed': 'false' }, text: t(l) });
    b.addEventListener('click', () => { S.params.f = k; saveParams(); render(); });
    UI.kinds[k] = b; UI.segKind.appendChild(b);
  }
  UI.tvBtn = h('button', { class: 'iconbtn', attrs: { type: 'button', id: 'tvbtn', 'aria-label': t('wallBtn'), title: t('wallBtn') } }, icon('tv'));
  UI.tvBtn.addEventListener('click', () => toggleWall(true));
  UI.themeBtn = h('button', { class: 'iconbtn theme', attrs: { type: 'button' } });
  UI.themeBtn.addEventListener('click', cycleTheme);
  UI.clock = h('div', { class: 'clock', attrs: { 'aria-hidden': 'true' } });
  UI.top = h('header', { class: 'topbar' }, h('div', { class: 'brand' }, logo(), h('span', { class: 'word', text: 'TrackVice' }), h('span', { class: 'tag', text: 'Live' })),
    UI.crumb, UI.chips, h('div', { class: 'spacer' }), UI.live, UI.search, UI.segView, UI.segKind, UI.tvBtn, UI.themeBtn, UI.clock);
  UI.banners = h('div', { class: 'banners' });
  UI.viewBox = h('div', { class: 'viewbox' });
  UI.main = h('main', { attrs: { id: 'main', tabindex: '-1' } }, UI.banners, UI.viewBox);
  UI.tickerBox = h('div');
  UI.foot = h('footer', { class: 'foot' });
  UI.polite = h('div', { class: 'sr', attrs: { 'aria-live': 'polite', 'aria-atomic': 'true' } });
  UI.alert = h('div', { class: 'sr', attrs: { role: 'alert', 'aria-atomic': 'true' } });
  body.append(skip, UI.top, UI.main, UI.tickerBox, UI.foot, UI.polite, UI.alert);
  Object.assign(ann, Announcer(UI.polite, UI.alert));
}

function setView(v) { S.params.view = v; saveParams(); render(); }
function toggleHideNames() { S.hideNames = !S.hideNames; render(); }
function toggleWall(full) {
  S.params.tv = !S.params.tv;
  saveParams();
  if (full && S.params.tv && document.documentElement.requestFullscreen) document.documentElement.requestFullscreen().catch(() => {});
  if (!S.params.tv && document.fullscreenElement && document.exitFullscreen) document.exitFullscreen().catch(() => {});
  S.mounted = ''; render();
}
function cycleTheme() {
  const order = ['vice', 'dark', 'light'];
  S.params.theme = order[(order.indexOf(effectiveTheme()) + 1) % 3];
  saveParams(); applyTheme();
}
function applyTheme() {
  if (S.params.theme) document.documentElement.dataset.theme = S.params.theme; else delete document.documentElement.dataset.theme;
  const th = effectiveTheme();
  replaceKids(UI.themeBtn, icon(th === 'light' ? 'sun' : th === 'dark' ? 'half' : 'moon'));
  attr(UI.themeBtn, 'aria-label', t('themeBtn', { name: t('theme' + th[0].toUpperCase() + th.slice(1)) }));
  attr(UI.themeBtn, 'title', UI.themeBtn.getAttribute('aria-label'));
}
function saveParams() { history.replaceState(null, '', buildHash(S.tokenText, S.params)); }
function openDevice(did) {
  S.params.d = did;
  history.pushState(null, '', buildHash(S.tokenText, S.params));
  route();
  window.scrollTo(0, 0);
}
function closeDevice() {
  if (S.token.scope !== 'c' || !S.params.d) return;
  S.params.d = null;
  history.pushState(null, '', buildHash(S.tokenText, S.params));
  route();
}

/* ---------- start and routing ---------- */
function start() {
  buildShell();
  const f = parseFragment(location.hash);
  const root = storageRoot(location);
  if (!f.ok || !root) {
    S.params = { theme: null, view: null, tv: false, f: 'all', find: '' };
    applyTheme();
    setState('badlink');
    return;
  }
  S.token = f.token; S.tokenText = f.tokenText; S.params = f.params; S.root = root;
  applyTheme();
  ['pointerdown', 'keydown', 'wheel', 'touchstart'].forEach(e => window.addEventListener(e, () => { S.lastInteraction = Date.now(); }, { passive: true }));
  document.addEventListener('visibilitychange', onVisibility);
  window.addEventListener('online', () => { S.offline = false; tick(); });
  window.addEventListener('offline', () => { S.offline = true; render(); });
  window.addEventListener('popstate', reparse);
  window.addEventListener('hashchange', reparse);
  if (window.matchMedia) window.matchMedia('(prefers-color-scheme: light)').addEventListener('change', applyTheme);
  shortcuts({
    t: () => { if (isDeviceMode()) setView(viewOf() === 's' ? 't' : 's'); },
    w: () => toggleWall(false),
    '/': () => { const el = isDeviceMode() ? byId('filter') : UI.findIn; if (el && el.offsetParent) el.focus(); },
    Escape: () => { if (S.token.scope === 'c' && S.params.d) closeDevice(); else if (S.params.tv) toggleWall(false); },
  });
  setInterval(everySecond, 1000);
  route();
}
function reparse() {
  const f = parseFragment(location.hash);
  if (!f.ok) { S.gen++; wipe(); setState('badlink'); return; }
  if (f.tokenText !== S.tokenText) { location.reload(); return; }
  const tvBefore = S.params.tv;
  S.params = f.params;
  applyTheme();
  if (tvBefore !== S.params.tv) S.mounted = '';
  route();
}
function route() {
  const did = S.token.scope === 'd' ? S.token.did : S.params.d;
  if (did !== S.dev.did) {
    S.gen++;
    S.dev = { did, etag: null, doc: null, raw: null, fix: 0, lastModified: null, firstMissing: null, finishedAt: null, newDeployAt: null, lastRead: null };
    S.lastAnn = { phase: null, stale: null, mode: null, att: null };
    S.mounted = '';
    S.err = null; S.busy = false; S.network = false; S.fails = 0;
    if (!TERMINAL.has(S.status)) S.status = 'loading';
  }
  render();
  tick();
}
function viewOf() { return S.params.view || (S.token && S.token.scope === 'c' ? 't' : S.token ? S.token.view : 's'); }

/* ---------- reading ---------- */
async function tick() {
  if (!S.token || TERMINAL.has(S.status) || S.inflight) return;
  clearTimeout(S.timer); S.timer = 0;
  if (navigator.onLine === false) { S.offline = true; render(); schedule(); return; }
  S.inflight = true;
  const gen = S.gen;
  try {
    if (isDeviceMode()) await readDevice(gen); else await readList(gen);
  } finally {
    S.inflight = false;
    if (gen === S.gen) { render(); schedule(); } else tick();
  }
}
function manualRefresh() {
  if (Date.now() - S.lastManual < POLL.manualMinSec * 1000) return;
  S.lastManual = Date.now();
  S.paused = false; S.lastInteraction = Date.now();
  tick();
}

async function readDevice(gen) {
  const did = S.dev.did;
  try {
    const r = await storageGet(blobUrl(S.root, S.token, did), { etag: S.dev.doc ? S.dev.etag : null, types: ['application/json'], maxWire: CAP.contentLength, maxBytes: CAP.decodedBytes });
    if (gen !== S.gen) return;
    noteDate(r.dateMs);
    okRead();
    S.dev.lastRead = serverNow();
    if (r.status === 304) return;
    let doc;
    try { doc = validateSummary(r.text, did); } catch (e) { onDocError(e); return; }
    acceptDoc(doc, r);
  } catch (e) {
    if (gen !== S.gen) return;
    if (e instanceof ReadError) onReadError(e); else onDocError(new DocError('unreadable'));
  }
}
function okRead() { S.offline = false; S.busy = false; S.err = null; S.network = false; S.fails = 0; }
function acceptDoc(doc, r) {
  const old = S.dev.doc;
  if (old && old.sid === doc.sid && old.started === doc.started && doc.seq < old.seq) { S.dev.etag = r.etag; return; }
  if (old && (old.sid !== doc.sid || old.started !== doc.started)) {
    S.dev.newDeployAt = doc.started !== null ? doc.started : doc.written;
    S.lastAnn = { phase: null, stale: null, mode: null, att: null };
    ann.say(t('bNewDeploy', { time: fmtTime(S.dev.newDeployAt) }), { force: true });
  }
  S.dev.raw = doc;
  S.dev.doc = applyNames(doc, S.names);
  S.dev.etag = r.etag;
  S.dev.lastModified = r.lastModified;
  S.dev.fix = r.lastModified !== null && Math.abs(doc.written - r.lastModified) > POLL.staleClockDiffSec * 1000 ? r.lastModified - doc.written : 0;
  S.dev.firstMissing = null;
  if ((doc.state === 'done' || doc.state === 'failed')) { if (S.dev.finishedAt === null) S.dev.finishedAt = doc.ended !== null ? doc.ended + S.dev.fix : serverNow(); } else S.dev.finishedAt = null;
  if (S.params.reload) { S.params.reload = false; saveParams(); }
  S.status = 'device';
  if (docNeedsNames(doc)) readNames();
}
function onDocError(e) {
  S.dev.etag = null;
  if (e.kind === 'newer') {
    if (!S.params.reload) { S.params.reload = true; saveParams(); setState('newer'); setTimeout(() => location.reload(), 600); return; }
  }
  S.fails++;
  S.err = { status: 200, code: e.kind || 'unreadable', at: serverNow() };
  if (!S.dev.doc && !S.list.rows) S.status = 'unreadable';
}
function onReadError(e) {
  const now = e.dateMs || serverNow();
  if (e.dateMs) noteDate(e.dateMs);
  if (e.kind === 'offline') { S.offline = true; S.fails++; return; }
  if (e.kind !== 'http') { S.fails++; S.dev.etag = null; S.err = { status: e.status, code: e.kind, at: now }; if (!S.dev.doc && !S.list.rows) S.status = 'unreadable'; return; }
  const st = e.status, code = e.code;
  S.offline = false;
  // Azure gives the same AuthenticationFailed for expired, replaced and removed policies; only time tells them apart.
  // Server time (Date header) with a small slack, so a link that ends just now is not called "turned off".
  if (st === 403 && code === 'AuthenticationFailed') { wipe(); setState(now >= S.token.sas.se - CONTRACT.refusal.expiredSlackSec * 1000 ? 'expired' : 'stopped'); return; }
  if (st === 403 && code === 'AuthorizationPermissionMismatch') { wipe(); setState('denied'); return; }
  if (st === 404 && code === 'ContainerNotFound') { wipe(); setState('gone'); return; }
  if (st === 403 && code === 'AuthorizationFailure') { S.fails++; S.network = true; if (!S.dev.doc && !S.list.rows) S.status = 'network'; return; }
  if (st === 404 && isDeviceMode()) {
    S.busy = false; S.err = null; S.network = false; S.fails = 0;
    S.dev.doc = null; S.dev.etag = null; S.mounted = '';
    if (S.dev.firstMissing === null) S.dev.firstMissing = now;
    S.status = S.token.scope === 'c' ? 'devgone' : S.token.old ? 'tooold' : 'waiting';
    return;
  }
  S.fails++;
  if (st >= 500) { S.busy = true; S.err = { status: st, code: code || 'ServerError', at: now }; if (!S.dev.doc && !S.list.rows) S.status = 'busy'; return; }
  S.err = { status: st, code: code || 'Error', at: now };
  if (!S.dev.doc && !S.list.rows) S.status = 'unreadable';
}

async function readList(gen) {
  const rows = [], seen = new Set();
  let marker = null, pages = 0;
  try {
    do {
      const r = await storageGet(listUrl(S.root, S.token, marker), { types: ['application/xml'], maxWire: CAP.listBytes, maxBytes: CAP.listBytes });
      if (gen !== S.gen) return;
      noteDate(r.dateMs);
      let parsed;
      try { parsed = parseListXml(r.text); } catch (e) { onDocError(e); return; }
      for (const x of parsed.rows) {
        const row = parseRow(x.name, x.meta);
        if (row && !seen.has(row.did) && rows.length < CAP.rowsShown) { seen.add(row.did); rows.push(row); }
      }
      marker = parsed.next;
      pages++;
    } while (marker && pages < CAP.listPages && rows.length < CAP.rowsShown);
  } catch (e) {
    if (gen !== S.gen) return;
    if (e instanceof ReadError) onReadError(e); else onDocError(new DocError('xml'));
    return;
  }
  okRead();
  S.list.raw = rows;
  S.list.rows = S.names ? rows.map(r => nameRow(r, S.names)) : rows;
  if (rows.some(r => idLike(r.cur))) readNames();
  S.list.capped = rows.length >= CAP.rowsShown;
  S.list.lastRead = serverNow();
  S.status = rows.length ? 'customer' : 'empty';
}

// names.json: read only while something shows an ID, at most every refreshSec, on its own. Whatever goes wrong, the page keeps what it has and shows the IDs.
async function readNames() {
  if (S.namesBusy || Date.now() - S.namesAt < NAMES.refreshSec * 1000) return;
  const url = namesUrl(S.root, S.token, S.params.n);
  if (!url) return;
  S.namesBusy = true;
  S.namesAt = Date.now();
  try {
    const r = await storageGet(url, { types: ['application/json'], maxWire: NAMES.maxBytes, maxBytes: NAMES.maxBytes });
    const n = r.status === 200 ? validateNames(r.text) : null;
    if (n) { S.names = n; namesArrived(); }
  } catch (e) { /* no names: the IDs stay */ } finally { S.namesBusy = false; }
}
function namesArrived() {
  if (S.dev.doc && S.dev.raw && S.dev.raw.sid === S.dev.doc.sid && S.dev.raw.seq === S.dev.doc.seq) S.dev.doc = applyNames(S.dev.raw, S.names);
  if (S.list.rows && S.list.raw) S.list.rows = S.list.raw.map(r => nameRow(r, S.names));
  if (!TERMINAL.has(S.status)) render();
}

function wipe() {
  S.dev.doc = null; S.dev.etag = null; S.list.rows = null;
  S.mounted = ''; S.view = null;
  clear(UI.viewBox); clear(UI.banners); clear(UI.tickerBox);
}
function setState(id) { S.status = id; clearTimeout(S.timer); S.timer = 0; render(); }

/* ---------- scheduling ---------- */
function backoffSec() { const b = POLL.backoffSec; return jitter(b[Math.min(Math.max(S.fails, 1), b.length) - 1], POLL.backoffJitter); }
function nextDelaySec() {
  if (!S.token || TERMINAL.has(S.status)) return null;
  if (!S.params.tv && Date.now() - S.lastInteraction > POLL.pauseAfterSec * 1000) { S.paused = true; return null; }
  if (S.offline) return backoffSec();
  if (S.busy || S.err || S.network) return backoffSec();
  if (isDeviceMode()) {
    if (document.hidden) return POLL.hiddenSec;
    const now = serverNow();
    if (S.status === 'waiting' || S.status === 'tooold' || S.status === 'devgone') return jitter(now - (S.dev.firstMissing || now) < POLL.waitingForSec * 1000 ? POLL.waitingSec : POLL.waitingLaterSec, POLL.deviceJitter);
    const d = S.dev.doc;
    if (!d) return POLL.deviceDefaultSec;
    if (d.state === 'done' || d.state === 'failed') return jitter(now - S.dev.finishedAt < POLL.finishedForSec * 1000 ? POLL.finishedSec : POLL.finishedLaterSec, POLL.deviceJitter);
    return jitter(d.state === 'restarting' ? Math.min(d.refreshHintSec, 15) : d.refreshHintSec, POLL.deviceJitter);
  }
  if (document.hidden) return null;
  const n = S.list.rows ? S.list.rows.length : 0;
  const base = POLL.customerSec.find(x => x[0] === null || n <= x[0])[1];
  return Math.max(10, base + (Math.random() * 2 - 1) * POLL.customerJitterSec);
}
function schedule() {
  clearTimeout(S.timer); S.timer = 0;
  const sec = nextDelaySec();
  if (sec === null) { S.nextAt = 0; render(); return; }
  S.period = sec * 1000; S.nextAt = Date.now() + S.period;
  S.timer = setTimeout(tick, S.period);
}
function onVisibility() {
  document.body.classList.toggle('hidden-tab', document.hidden);
  if (!document.hidden) { S.lastInteraction = Date.now(); S.paused = false; tick(); }
  else schedule();
}

/* ---------- rendering ---------- */
function mount(kind, make) {
  if (S.mounted === kind) return false;
  S.mounted = kind;
  clear(UI.viewBox); clear(UI.tickerBox);
  S.view = make ? make() : null;
  if (S.view) { UI.viewBox.appendChild(S.view.el); if (S.view.ticker) UI.tickerBox.appendChild(S.view.ticker); }
  return true;
}
const APP_API = { setView, toggleHideNames, openDevice, rerender: () => render() };

function render() {
  if (!UI.main) return;
  const t0 = performance.now();
  renderInner();
  try { performance.clearMeasures('tv-render'); performance.measure('tv-render', { start: t0 }); } catch (e) { /* old engines */ }
}
function renderInner() {
  const body = document.body;
  const scope = S.token ? S.token.scope : 'd';
  const dm = !S.token || isDeviceMode();
  setClass(body, (dm ? 'scope-d' : 'scope-c') + (S.params && S.params.tv ? ' tv' : '') + (document.hidden ? ' hidden-tab' : ''));
  body.dataset.view = dm ? viewOf() : 't';
  const now = serverNow();
  let dv = null, cust = null;
  const hasData = S.dev.doc || (!dm && S.list.rows && S.list.rows.length);

  if (S.status === 'loading' && !hasData) {
    if (mount('skeleton', null)) UI.viewBox.append(h('h1', { class: 'sr', attrs: { id: 'h-main' }, text: t('loading') }), skeleton());
  } else if (dm && S.dev.doc && !TERMINAL.has(S.status)) {
    mount('device', () => DeviceView(APP_API));
    dv = S.view.update(S.dev.doc, { now, fix: S.dev.fix, lastModified: S.dev.lastModified, view: viewOf(), hideNames: S.hideNames, se: S.token.sas.se, seKey: S.token.sas.se });
  } else if (!dm && S.list.rows && S.list.rows.length && !TERMINAL.has(S.status)) {
    mount('customer' + (S.params.tv ? '-tv' : ''), () => CustomerView(APP_API));
    cust = S.view.update(S.list.rows, { now, tv: S.params.tv, hideNames: S.hideNames, f: S.params.f, find: S.params.find });
  } else {
    const id = S.status === 'customer' || S.status === 'device' || S.status === 'loading' ? 'unreadable' : S.status;
    const key = 'state:' + id + (id === 'expired' ? S.token.sas.se : '');
    if (S.mounted !== key) {
      S.mounted = key; S.view = null;
      clear(UI.viewBox); clear(UI.tickerBox);
      const back = S.token && S.token.scope === 'c' && S.params.d ? backButton() : null;
      UI.viewBox.appendChild(statePage(id, { vars: { when: S.token ? fmtDate(S.token.sas.se) : '', id: S.token ? S.token.id : '' }, onRetry: manualRefresh, detail: errDetail(), tv: S.params.tv, back }));
    } else if (STATE_PAGES[id] && STATE_PAGES[id].copy) {
      const det = UI.viewBox.querySelector('.detail'); if (det) txt(det, errDetail());
    }
  }
  cls(UI.main, 'dim', !!(S.offline && hasData));
  if (S.params && S.params.tv) txt(UI.clock, fmtTime(Date.now()));
  renderTop(dm, dv, cust);
  renderBanners(dm, dv, cust);
  renderFooter(dm);
  renderTitle(dm, dv, cust);
  announce(dm, dv, cust);
  updateLive();
}
function backButton() {
  const b = h('button', { class: 'btn', attrs: { type: 'button' } }, icon('back'), h('span', { text: t('back') }));
  b.addEventListener('click', closeDevice);
  return b;
}
function errDetail() {
  if (!S.err || !S.token) return '';
  return t('errDetail', { status: S.err.status, code: S.err.code, time: fmtTimeS(S.err.at), n: S.fails, id: S.token.id, v: PAGE_VERSION });
}

function renderTop(dm, dv, cust) {
  const doc = S.dev.doc;
  const tok = S.token;
  const inCust = tok && tok.scope === 'c';
  UI.backBtn.hidden = !(inCust && S.params.d);
  const org = doc ? doc.org : !dm && S.list.rows && S.list.rows.length ? mostCommon(S.list.rows.map(r => r.org).filter(Boolean)) : null;
  const devName = doc ? (S.hideNames ? t('hiddenName', { code: doc.did.slice(0, 4).toUpperCase() }) : doc.device) : '';
  txt(UI.org, dm ? org || '' : '');
  UI.org.hidden = !(dm && org && devName);
  UI.sep.hidden = UI.org.hidden;
  txt(UI.dev, dm ? devName : org || '');
  UI.dev.hidden = !UI.dev.textContent;
  // chips
  const chipKey = doc ? doc.kind + '|' + (viewOf() === 't' ? doc.profile || '' : '') : !dm && S.list.rows ? 'helpdesk' : '';
  if (UI.chips.dataset.k !== chipKey) {
    UI.chips.dataset.k = chipKey;
    clear(UI.chips);
    if (doc) {
      UI.chips.appendChild(h('span', { class: 'chip', text: t('kind_' + doc.kind) }));
      if (viewOf() === 't' && doc.profile) UI.chips.appendChild(h('span', { class: 'chip', text: doc.profile, attrs: { title: doc.profile } }));
    } else if (chipKey === 'helpdesk') UI.chips.appendChild(h('span', { class: 'chip', text: t('helpdesk') }));
  }
  const showData = !!(S.token && !TERMINAL.has(S.status));
  UI.segView.hidden = !(dm && S.dev.doc && showData);
  attr(UI.vS, 'aria-pressed', String(viewOf() === 's')); attr(UI.vT, 'aria-pressed', String(viewOf() === 't'));
  UI.segKind.hidden = !(!dm && S.list.rows && S.list.rows.length && showData);
  for (const k of Object.keys(UI.kinds)) attr(UI.kinds[k], 'aria-pressed', String((S.params.f || 'all') === k));
  UI.search.hidden = UI.segKind.hidden;
  if (document.activeElement !== UI.findIn && UI.findIn.value !== (S.params.find || '')) UI.findIn.value = S.params.find || '';
  UI.tvBtn.hidden = !(!dm && showData);
}
function mostCommon(a) { const m = new Map(); let best = null, n = 0; for (const x of a) { const c = (m.get(x) || 0) + 1; m.set(x, c); if (c > n) { n = c; best = x; } } return best; }

function renderBanners(dm, dv, cust) {
  const list = [];
  const doc = S.dev.doc;
  const hasData = !!(doc || (!dm && S.list.rows && S.list.rows.length));
  if (TERMINAL.has(S.status) || !S.token) { if (UI.banners.dataset.k) { UI.banners.dataset.k = ''; clear(UI.banners); } return; }
  const inSec = Math.max(0, Math.round((S.nextAt - Date.now()) / 1000));
  if (S.paused) list.push(['info', 'pause', t('bPaused'), t('bPausedMore'), 'resume']);
  if (hasData && S.offline) list.push(['warn', 'wifi', t('bOffline'), t('bOfflineMore', { time: fmtTime((dm ? S.dev.lastRead : S.list.lastRead) || serverNow()) })]);
  else if (hasData && S.busy) list.push(['warn', 'warn', t('bBusy', { t: dur(inSec) }), '']);
  else if (hasData && S.network) list.push(['warn', 'wifi', t('networkTitle'), t('networkText')]);
  else if (hasData && S.err) list.push(['err', 'warn', t('bUnreadable'), t('bUnreadableMore', { time: fmtTime((dm ? S.dev.lastRead : S.list.lastRead) || serverNow()), t: dur(inSec) }), 'retry']);
  if (dm && doc && dv) {
    if (S.dev.newDeployAt !== null) list.push(['info', 'restart', t('bNewDeploy', { time: fmtTime(S.dev.newDeployAt) }), '']);
    if (dv.mode === 'restarting' && doc.restart) list.push(['info', 'restart', doc.restart.of ? t('bRestart', { n: doc.restart.n, of: doc.restart.of }) : t('bRestartN', { n: doc.restart.n }), t('bRestartMore', { time: fmtTime(doc.restart.started) })]);
    if (dv.mode === 'stale') list.push(['warn', 'warn', t('bStale', { time: fmtTime(dv.lastWrite) }), t('bStaleMore')]);
    if (dv.noChange) list.push(['info', 'clock', t('bNoChange'), doc.current ? t('bNoChangeMore', { what: doc.current.name, t: durMin(dv.stillSec) }) : t('bNoChangeAny', { t: durMin(dv.stillSec) })]);
    if (doc.truncated && viewOf() === 't') list.push(['info', 'info', t('bTruncated'), t('bTruncatedMore')]);
  }
  if (!dm && S.list.capped) list.push(['info', 'info', t('bRows', { n: NUM.format(CAP.rowsShown) }), '']);
  const key = JSON.stringify(list);
  if (UI.banners.dataset.k === key) return;
  UI.banners.dataset.k = key;
  clear(UI.banners);
  for (const [tone, ic, lead, rest, act] of list) {
    let btn = null;
    if (act === 'resume') { btn = h('button', { class: 'btn sm', attrs: { type: 'button' }, text: t('resume') }); btn.addEventListener('click', manualRefresh); }
    if (act === 'retry' && !S.params.tv) { btn = h('button', { class: 'btn sm', attrs: { type: 'button' }, text: t('tryAgain') }); btn.addEventListener('click', manualRefresh); }
    UI.banners.appendChild(banner(tone, ic, lead, rest, btn));
  }
}

function renderFooter(dm) {
  const tok = S.token;
  const doc = S.dev.doc;
  const now = serverNow();
  const parts = [];
  if (tok && !['badlink'].includes(S.status)) {
    const se = tok.sas.se;
    const soon = se - now < 86400000;
    const share = [];
    const by = doc && doc.sharedBy;
    if (by) share.push(t('sharedBy') + ' ', h('b', { text: by }), ' · ');
    const ends = h('span', { class: soon ? 'soon' : null, text: t('linkEnds', { when: fmtDate(se) }) });
    share.push(ends);
    parts.push(h('span', null, icon('lock'), share));
    if (!TERMINAL.has(S.status)) {
      const shown = doc ? !!doc.user : !dm && S.list.rows ? S.list.rows.some(r => r.user) : false;
      parts.push(h('span', null, icon(shown ? 'eyeOpen' : 'eye'), t(shown ? 'usersShown' : 'usersHidden')));
    }
  }
  parts.push(h('span', { class: 'sp' }));
  parts.push(h('span', { text: t('noTracking') + ' · ' + t('timesZone', { zone: zoneName() }) }));
  parts.push(h('span', { text: t('footerVersion', { v: versionShort() }) }));
  const key = JSON.stringify(parts.map(p => p.textContent + p.className + (p.querySelector('.soon') ? 's' : '')));
  if (UI.foot.dataset.k === key) return;
  UI.foot.dataset.k = key;
  replaceKids(UI.foot, parts);
}

function renderTitle(dm, dv, cust) {
  let title = t('appName'), fav = ['', 'none'];
  const st = S.status;
  if (st === 'expired') title = t('tExpired');
  else if (st === 'stopped') title = t('tTurnedOff');
  else if (S.paused) title = t('tPaused');
  else if (st === 'waiting' || st === 'tooold') title = t('tWaiting');
  else if (dv) {
    const d = S.dev.doc, nt = d.progress.noTotal, pct = nt ? 0 : d.progress.pct;
    if (dv.mode === 'ready') { title = t('tReady'); fav = [100, 'ok']; }
    else if (dv.mode === 'failed') { title = t('tStopped'); fav = [nt ? 0 : d.result && d.result.stoppedAtPct !== null ? d.result.stoppedAtPct : pct, 'err']; }
    else if (dv.mode === 'stale') { title = nt ? t('tStaleNoTotal') : t('tStale', { pct }); fav = [pct, 'stale']; }
    else if (dv.mode === 'idle') { title = t('appName'); fav = [100, 'ok']; }
    else { title = nt ? t('tRunning') : t('tPct', { pct }); fav = [pct, 'run']; }
  } else if (cust) {
    if (cust.quiet) { title = t('tQuiet'); fav = [100, 'ok']; }
    else { title = t('tCust', { a: t('deploying', { n: NUM.format(cust.nDep) }), b: cust.nAtt ? ' · ' + t('needAttention', { n: NUM.format(cust.nAtt) }) : '' }); fav = [100, cust.nAtt ? 'err' : 'run']; }
  }
  if (document.title !== title) document.title = title;
  setFavicon(fav[0] || 0, fav[1]);
}

function announce(dm, dv, cust) {
  const A = S.lastAnn;
  if (dv) {
    const d = S.dev.doc;
    const ph = dv.curPhaseIdx >= 0 ? d.phases[dv.curPhaseIdx] : null;
    const phKey = ph ? ph.key : null;
    if (A.mode !== null) {
      if (dv.mode === 'ready' && A.mode !== 'ready') ann.say(t('aReady'), { force: true });
      else if (dv.mode === 'failed' && A.mode !== 'failed') ann.say(t('aFailed', { what: (d.result && d.result.summary) || t('failedTitle') }), { force: true, alert: true });
      else if (dv.stale !== A.stale) ann.say(dv.stale ? t('aStale', { t: durMin(dv.quietSec) }) : t('aBack'));
      else if (phKey && phKey !== A.phase) ann.say(t('aPhase', { phase: viewOf() === 's' && ph.simple ? ph.simple : ph.name }));
    }
    A.mode = dv.mode; A.stale = dv.stale; A.phase = phKey;
  } else if (cust) {
    if (A.att !== null && cust.nAtt > A.att) ann.say(t('aAttention', { n: cust.nAtt }));
    A.att = cust.nAtt;
  }
}

/* ---------- once a second: freshness line, countdown, clock ---------- */
let secCount = 0;
function everySecond() {
  updateLive();
  if (S.params && S.params.tv) txt(UI.clock, fmtTime(Date.now()));
  if (++secCount % 30 === 0 && !document.hidden) render();
  else if ((S.busy || S.err) && !document.hidden) renderBanners(isDeviceMode(), null, null);
}
function updateLive() {
  if (!UI.live) return;
  const now = serverNow();
  let c = 'livestat', text = '';
  const doc = S.dev.doc;
  const dm = isDeviceMode();
  const inSec = Math.max(0, Math.round((S.nextAt - Date.now()) / 1000));
  if (!S.token || TERMINAL.has(S.status) || S.status === 'loading') c += ' none';
  else if (S.paused) { c += ' off'; text = t('lsPaused'); }
  else if (S.offline) { c += ' off'; text = t('lsOffline'); }
  else if (S.busy || S.err || S.network) { c += ' err'; text = t('lsRetry', { t: dur(inSec) }); }
  else if (dm && (S.status === 'waiting' || S.status === 'tooold' || S.status === 'devgone')) text = t('lsChecking', { t: dur(Math.round(S.period / 1000 / 10) * 10 || 60) });
  else if (dm && doc) {
    const dv = deriveDevice(doc, now, S.dev.fix, S.dev.lastModified);
    if (dv.stale) { c += ' stale'; text = t('lsStale', { ago: ago(dv.lastWrite, now) }); }
    else if (dv.mode === 'ready') text = t('lsFinished');
    else if (dv.mode === 'failed') { c += ' err'; text = t('lsStopped', { time: fmtTime(doc.ended !== null ? doc.ended : doc.lastNews) }); }
    else if (dv.mode === 'idle') text = t('lsIdle', { ago: ago(doc.written + S.dev.fix, now) });
    else text = t('lsLive', { ago: ago(Math.min(now, doc.written + S.dev.fix), now) });
  } else if (!dm && S.list.lastRead) text = t('lsLive', { ago: ago(S.list.lastRead, now) });
  else c += ' none';
  setClass(UI.live, c);
  txt(UI.lsTxt, text);
  UI.refresh.hidden = c.includes('none') || !!(S.params && S.params.tv);
  const frac = S.nextAt && S.period ? clamp((S.nextAt - Date.now()) / S.period, 0, 1) : 0;
  attr(UI.cdv, 'stroke-dashoffset', (37.7 * (1 - frac)).toFixed(1));
}

start();
