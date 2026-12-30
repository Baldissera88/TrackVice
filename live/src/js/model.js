/* model: validates a summary (trackvice.live/1) into a clean, frozen object. Hostile input degrades, never breaks. */
class DocError extends Error { constructor(kind) { super(kind); this.kind = kind; } }
const RUNNING_ITEM = new Set(['downloading', 'installing', 'detecting', 'restart']);

function validateSummary(text, expectDid) {
  if (typeof text !== 'string') throw new DocError('unreadable');
  if (!jsonDepthOk(text, CAP.jsonDepth)) throw new DocError('depth');
  let o;
  try { o = JSON.parse(text); } catch (e) { throw new DocError('json'); }
  if (!isObj(o)) throw new DocError('shape');
  const schema = own(o, 'schema');
  if (typeof schema !== 'string') throw new DocError('schema');
  if (!RX.schemaAccept.test(schema)) {
    const m = RX.schemaMajor.exec(schema);
    throw new DocError(m && m[1] !== '1' ? 'newer' : 'schema');
  }
  const did = own(o, 'did');
  if (typeof did !== 'string' || !RX.did.test(did) || did !== expectDid) throw new DocError('did');
  const sid = own(o, 'sid');
  if (typeof sid !== 'string' || !RX.sid.test(sid)) throw new DocError('sid');
  const written = iso(own(o, 'written'));
  let lastNews = iso(own(o, 'lastNews'));
  if (written === null && lastNews === null) throw new DocError('time');
  if (lastNews === null) lastNews = written;
  const pr = isObj(own(o, 'progress')) ? o.progress : {};
  const cnt = k => intClamp(own(pr, k), 0, CAP.count, 0);
  const progress = { pct: intClamp(own(pr, 'pct'), 0, 100, 0), total: cnt('total'), done: cnt('done'), running: cnt('running'), waiting: cnt('waiting'), failed: cnt('failed'), skipped: cnt('skipped'), noTotal: own(pr, 'noTotal') === true };

  const ag = isObj(own(o, 'agent')) ? o.agent : {};
  const privacy = isObj(own(o, 'privacy')) ? o.privacy : {};
  const pv = { user: oneOf(own(privacy, 'user'), ENUM.privacyUser, 'hide'), device: oneOf(own(privacy, 'device'), ENUM.privacyDevice, 'show'), details: bool(own(privacy, 'details')) };

  const phases = [], keys = new Set();
  for (const p of arr(own(o, 'phases'), CAP.phases)) {
    if (!isObj(p)) continue;
    const key = own(p, 'key');
    if (typeof key !== 'string' || !RX.phaseKey.test(key) || keys.has(key)) continue;
    keys.add(key);
    const total = intClamp(own(p, 'total'), 0, CAP.count, 0);
    phases.push(Object.freeze({
      key, name: cleanReq(own(p, 'name'), CAP.phaseName, key), simple: clean(own(p, 'simple'), CAP.phaseSimple),
      state: oneOf(own(p, 'state'), ENUM.phaseState, 'waiting'), done: Math.min(intClamp(own(p, 'done'), 0, CAP.count, 0), total || CAP.count), total,
      started: iso(own(p, 'started')), ended: iso(own(p, 'ended')),
    }));
  }

  const items = [], ids = new Set();
  for (const it of arr(own(o, 'items'), CAP.items)) {
    if (!isObj(it)) continue;
    const id = own(it, 'id');
    if (typeof id !== 'string' || !RX.itemId.test(id) || ids.has(id)) continue;
    ids.add(id);
    const ph = own(it, 'phase');
    items.push(Object.freeze({
      id, phase: typeof ph === 'string' && RX.phaseKey.test(ph) ? ph : '',
      name: cleanReq(own(it, 'name'), CAP.itemName, '(no name)'),
      kind: oneOf(own(it, 'kind'), ENUM.itemKind, 'Other'),
      meta: clean(own(it, 'meta'), CAP.itemMeta),
      state: oneOf(own(it, 'state'), ENUM.itemState, 'unknown'),
      pct: int(own(it, 'pct'), 0, 100),
      started: iso(own(it, 'started')), ended: iso(own(it, 'ended')),
      tries: intClamp(own(it, 'tries'), 0, CAP.tries, 0),
      code: clean(own(it, 'code'), CAP.itemCode),
      // 3.0.1 agents: the chip of the reconciled state, such as "Installed · Intune waiting". Absent from older agents.
      chip: clean(own(it, 'chip'), CAP.itemChip || 40),
    }));
  }

  let current = null;
  const cu = own(o, 'current');
  if (isObj(cu)) {
    const name = clean(own(cu, 'name'), CAP.currentName);
    if (name) current = Object.freeze({ id: typeof cu.id === 'string' && RX.itemId.test(cu.id) ? cu.id : null, name, state: oneOf(own(cu, 'state'), ENUM.itemState, 'unknown'), pct: int(own(cu, 'pct'), 0, 100), since: iso(own(cu, 'since')) });
  }

  const folded = Object.create(null);
  const fo = own(o, 'folded');
  if (isObj(fo)) {
    let n = 0;
    for (const k of Object.keys(fo)) {
      if (n >= CAP.folded) break;
      if (!RX.phaseKey.test(k) || !isObj(fo[k])) continue;
      const d = intClamp(own(fo[k], 'done'), 0, CAP.count, 0);
      if (d > 0) { folded[k] = Object.freeze({ done: d, label: clean(own(fo[k], 'label'), CAP.foldedLabel) }); n++; }
    }
  }

  const recentDone = [];
  for (const r of arr(own(o, 'recentDone'), CAP.recentDone)) {
    if (!isObj(r)) continue;
    const name = clean(own(r, 'name'), CAP.recentName), ended = iso(own(r, 'ended'));
    if (name && ended !== null) recentDone.push(Object.freeze({ name, ended }));
  }

  const findings = [];
  for (const f of arr(own(o, 'findings'), CAP.findings)) {
    if (!isObj(f)) continue;
    const title = clean(own(f, 'title'), CAP.findingTitle);
    if (!title) continue;
    findings.push(Object.freeze({
      severity: oneOf(own(f, 'severity'), ENUM.severity, 'info'), kind: clean(own(f, 'kind'), CAP.findingKind) || '',
      item: typeof f.item === 'string' && RX.itemId.test(f.item) ? f.item : null, title,
      happened: pv.details ? clean(own(f, 'happened'), CAP.findingHappened) : null,
      todo: clean(own(f, 'todo'), CAP.findingTodo), simpleTodo: clean(own(f, 'simpleTodo'), CAP.findingSimpleTodo), time: iso(own(f, 'time')),
    }));
  }

  const uploads = arr(own(o, 'uploads'), CAP.uploads).map(iso).filter(x => x !== null).sort((a, b) => a - b);
  const offline = [];
  for (const x of arr(own(o, 'offline'), CAP.offline)) {
    if (!isObj(x)) continue;
    const from = iso(own(x, 'from'));
    if (from !== null) offline.push({ from, to: iso(own(x, 'to')) });
  }

  let activity = null;
  const ac = own(o, 'activity');
  if (isObj(ac) && Array.isArray(ac.done)) {
    const done = ac.done.slice(0, CAP.activity).map(v => intClamp(v, 0, CAP.activityValue, 0));
    if (done.length) activity = Object.freeze({ bucketSec: intClamp(own(ac, 'bucketSec'), 30, 3600, 120), done });
  }

  let eta = null;
  const et = own(o, 'eta');
  if (isObj(et)) {
    const left = int(own(et, 'leftSec'), 0, CAP.sec);
    if (left !== null) {
      let low = int(own(et, 'lowSec'), 0, CAP.sec), high = int(own(et, 'highSec'), 0, CAP.sec);
      if (low === null || low > left) low = left;
      if (high === null || high < left) high = left;
      eta = Object.freeze({ leftSec: left, lowSec: low, highSec: high, finish: iso(own(et, 'finish')), rough: bool(own(et, 'rough')), usualSec: int(own(et, 'usualSec'), 60, CAP.sec), runs: intClamp(own(et, 'runs'), 0, CAP.count, 0), verdict: oneOf(own(et, 'verdict'), ENUM.verdict, null) });
    }
  }

  let restart = null;
  const rs = own(o, 'restart');
  if (isObj(rs)) {
    const st = iso(own(rs, 'started'));
    if (st !== null) restart = Object.freeze({ n: intClamp(own(rs, 'n'), 0, 100, 1), of: int(own(rs, 'of'), 1, 100), started: st, typicalSec: intClamp(own(rs, 'typicalSec'), 10, 3600, 120) });
  }

  let result = null;
  const re = own(o, 'result');
  if (isObj(re)) {
    const outcome = oneOf(own(re, 'outcome'), ENUM.outcome, null);
    if (outcome) result = Object.freeze({ outcome, stoppedAtPct: int(own(re, 'stoppedAtPct'), 0, 100), summary: clean(own(re, 'summary'), CAP.resultSummary), simpleTodo: clean(own(re, 'simpleTodo'), CAP.resultSimpleTodo) });
  }

  let state = oneOf(own(o, 'state'), ENUM.state, 'running');
  const doc = {
    schema, did, sid, seq: intClamp(own(o, 'seq'), 1, CAP.seq, 1), written: written === null ? lastNews : written,
    agent: Object.freeze({ version: clean(own(ag, 'version'), CAP.agentVersion) || '', uploadEverySec: intClamp(own(ag, 'uploadEverySec'), 3, 600, 30), liveEverySec: intClamp(own(ag, 'liveEverySec'), 10, 120, 15) }),
    org: clean(own(o, 'org'), CAP.org), sharedBy: clean(own(o, 'sharedBy'), CAP.sharedBy), privacy: Object.freeze(pv),
    device: cleanReq(own(o, 'device'), CAP.device, 'Device'),
    user: pv.user === 'hide' ? null : clean(own(o, 'user'), CAP.user),
    kind: oneOf(own(o, 'kind'), ENUM.kind, 'none'), profile: clean(own(o, 'profile'), CAP.profile), os: clean(own(o, 'os'), CAP.os),
    state, started: iso(own(o, 'started')), ended: iso(own(o, 'ended')), lastNews,
    progress: Object.freeze(progress), eta, restart, restarts: intClamp(own(o, 'restarts'), 0, CAP.restarts, 0),
    refreshHintSec: intClamp(own(o, 'refreshHintSec'), POLL.hintMin, POLL.hintMax, POLL.deviceDefaultSec),
    phases: Object.freeze(phases), current, items: Object.freeze(items), folded: Object.freeze(folded), recentDone: Object.freeze(recentDone),
    findings: Object.freeze(findings), uploads: Object.freeze(uploads), offline: Object.freeze(offline), activity, result,
    reference: clean(own(o, 'reference'), CAP.reference) || '', truncated: bool(own(o, 'truncated')),
  };
  return Object.freeze(doc);
}

// Derived view of a summary at a given server time.
// Quiet (stale): no write for a while (Last-Modified, else `written`), so the PC may be off or offline.
// No change: writes keep coming (heartbeats) but `lastNews` is old: the PC is busy with one long step.
function deriveDevice(doc, nowMs, clockFix, lastModified) {
  const fix = clockFix || 0;
  const lastNews = doc.lastNews + fix;
  const lastWrite = typeof lastModified === 'number' && isFinite(lastModified) ? Math.max(lastModified, doc.written + fix) : doc.written + fix;
  const active = doc.state === 'running' || doc.state === 'waiting' || doc.state === 'restarting';
  const quietSec = Math.max(0, (nowMs - lastWrite) / 1000);
  const stillSec = Math.max(0, (nowMs - Math.min(lastNews, lastWrite)) / 1000);
  const limit = Math.max(POLL.quietSec, doc.restart ? 2 * doc.restart.typicalSec : 0);
  const stale = active && quietSec > limit;
  const noChange = active && !stale && doc.state !== 'restarting' && stillSec > POLL.noChangeSec;
  let mode = doc.state === 'done' ? 'ready' : doc.state === 'failed' ? 'failed' : doc.state === 'idle' ? 'idle' : doc.state === 'restarting' ? 'restarting' : 'running';
  if (stale) mode = 'stale';
  const curPhaseIdx = doc.phases.findIndex(p => p.state === 'running');
  const failedPhaseIdx = doc.phases.findIndex(p => p.state === 'failed');
  return { mode, stale, noChange, quietSec, stillSec, lastNews, lastWrite, curPhaseIdx, failedPhaseIdx, finished: doc.state === 'done' || doc.state === 'failed' };
}

/* customer rows from List Blobs metadata */
function metaVal(meta, k, cap) {
  const raw = own(meta, k);
  if (typeof raw !== 'string' || raw.length > 2048) return null;
  let v;
  try { v = decodeURIComponent(raw); } catch (e) { return null; }
  return clean(v, cap || 64);
}
function parseRow(name, meta) {
  if (typeof name !== 'string' || !RX.blob.test(name) || !isObj(meta)) return null;
  const mc = CONTRACT.metadata.caps;
  if (metaVal(meta, 'v') !== '1') return null;
  if (metaVal(meta, 'al') === '1') return null;
  const sid = metaVal(meta, 'sid', mc.sid);
  const tn = iso(metaVal(meta, 'tn')), tw = iso(metaVal(meta, 'tw'));
  if (tn === null && tw === null) return null;
  const c = (metaVal(meta, 'c') || '').split('.').map(x => /^\d{1,6}$/.test(x) ? Math.min(+x, CAP.count) : 0);
  const p = Number(metaVal(meta, 'p'));
  const l = metaVal(meta, 'l');
  const segs = [];
  for (const sgm of (metaVal(meta, 'sg', 200) || '').split('.').slice(0, CONTRACT.metadata.maxSegments)) {
    const m = /^([drwfs])(\d{1,6})$/.exec(sgm);
    if (m) segs.push({ state: CONTRACT.metadata.segmentLetters[m[1]], n: Math.min(+m[2], CAP.count) });
  }
  const cd = metaVal(meta, 'cd', mc.cd);
  return Object.freeze({
    did: name.slice(2, 34), sid: sid && RX.sid.test(sid) ? sid : null,
    name: cleanReq(metaVal(meta, 'n', mc.n), mc.n, 'Device'), org: metaVal(meta, 'o', mc.o),
    kind: oneOf(metaVal(meta, 'k'), ENUM.kind, 'none'), state: oneOf(metaVal(meta, 's'), ENUM.state, 'running'),
    pct: Number.isInteger(p) && p >= 0 && p <= 100 ? p : 0, noTotal: metaVal(meta, 'nt') === '1',
    done: c[0] || 0, total: c[1] || 0, failed: c[2] || 0, running: c[3] || 0,
    t0: iso(metaVal(meta, 't0')), t1: iso(metaVal(meta, 't1')), tn: tn === null ? tw : tn, tw: tw === null ? tn : tw,
    left: l && /^\d{1,6}$/.test(l) ? Math.min(+l, CAP.sec) : null,
    phase: metaVal(meta, 'ph', mc.ph), cur: metaVal(meta, 'cu', mc.cu), code: cd && cd !== '-' ? cd : null,
    segs: Object.freeze(segs), profile: metaVal(meta, 'pr', mc.pr), todo: metaVal(meta, 'td', mc.td), user: metaVal(meta, 'u', mc.u),
    agent: metaVal(meta, 'a', mc.a), seq: Number(metaVal(meta, 'q')) || 0,
  });
}

function median(a) {
  if (!a.length) return null;
  const s2 = a.slice().sort((x, y) => x - y), m = s2.length >> 1;
  return s2.length % 2 ? s2[m] : (s2[m - 1] + s2[m]) / 2;
}
function localMidnight(ms) { const d = new Date(ms); d.setHours(0, 0, 0, 0); return d.getTime(); }

// Groups and statistics for the customer view. By device, latest deployment.
function deriveCustomer(rows, nowMs) {
  const dayStart = localMidnight(nowMs);
  const att = [], dep = [], idle = [], fin = [];
  for (const r of rows) {
    const active = r.state === 'running' || r.state === 'waiting' || r.state === 'restarting';
    const quiet = Math.max(0, (nowMs - r.tn) / 1000);
    if (active) {
      const heard = Math.max(0, (nowMs - r.tw) / 1000);
      if (heard > POLL.quietSec) att.push({ r, why: 'stale', quiet: heard });
      else dep.push({ r, quiet, still: r.state !== 'restarting' && quiet > POLL.noChangeSec });
    } else if (r.state === 'idle') idle.push(r);
    else {
      const end = r.t1 !== null ? r.t1 : r.tn;
      if (r.state === 'failed' && nowMs - end < 86400000) att.push({ r, why: 'failed', quiet, end });
      if (end >= dayStart) fin.push({ r, end });
    }
  }
  att.sort((a, b) => (a.why === b.why ? (a.why === 'failed' ? b.end - a.end : b.quiet - a.quiet) : a.why === 'failed' ? -1 : 1));
  dep.sort((a, b) => (a.r.noTotal ? -1 : a.r.pct) < (b.r.noTotal ? -1 : b.r.pct) ? 1 : (a.r.noTotal ? -1 : a.r.pct) > (b.r.noTotal ? -1 : b.r.pct) ? -1 : a.r.name.localeCompare(b.r.name));
  fin.sort((a, b) => b.end - a.end);

  // Concurrent deployments per 15 min since local midnight.
  const slots = Math.max(1, Math.ceil((nowMs - dayStart) / 900000));
  const conc = new Array(slots).fill(0);
  for (const r of rows) {
    if (r.t0 === null) continue;
    const end = r.t1 !== null ? r.t1 : (r.state === 'running' || r.state === 'waiting' || r.state === 'restarting' ? nowMs : r.tn);
    if (end < dayStart) continue;
    const a = Math.max(0, Math.floor((r.t0 - dayStart) / 900000)), b = Math.min(slots - 1, Math.floor((end - dayStart) / 900000));
    for (let i = a; i <= b; i++) conc[i]++;
  }
  let peak = 0, peakAt = dayStart;
  conc.forEach((v, i) => { if (v >= peak && v > 0) { peak = v; peakAt = dayStart + i * 900000; } });

  // Finished per hour today (from the first hour with a finish).
  const hours = Math.max(1, Math.ceil((nowMs - dayStart) / 3600000));
  const perHour = new Array(hours).fill(0), perHourFail = new Array(hours).fill(0);
  for (const f of fin) { const i = Math.min(hours - 1, Math.floor((f.end - dayStart) / 3600000)); perHour[i]++; if (f.r.state === 'failed') perHourFail[i]++; }
  let firstH = perHour.findIndex(v => v > 0); if (firstH < 0) firstH = Math.max(0, hours - 4);
  firstH = Math.min(firstH, Math.max(0, hours - 4));

  // 7 days: success per day and medians.
  const week = [], durs = [], dursToday = [], byKind = { autopilot: [], ts: [] };
  let ok7 = 0, n7 = 0, fin7 = 0;
  for (let d = 6; d >= 0; d--) week.push({ start: dayStart - d * 86400000, ok: 0, n: 0 });
  for (const r of rows) {
    if (!(r.state === 'done' || r.state === 'failed')) continue;
    const end = r.t1 !== null ? r.t1 : r.tn;
    if (end < dayStart - 6 * 86400000) continue;
    n7++; if (r.state === 'done') ok7++;
    if (end < dayStart) fin7++;
    for (const w of week) if (end >= w.start && end < w.start + 86400000) { w.n++; if (r.state === 'done') w.ok++; }
    if (r.t0 !== null && r.t1 !== null && r.t1 > r.t0) {
      const sec = (r.t1 - r.t0) / 1000;
      durs.push(sec);
      if (end >= dayStart) dursToday.push(sec);
      if (r.kind === 'autopilot') byKind.autopilot.push(sec); else if (r.kind === 'ts' || r.kind === 'sccm') byKind.ts.push(sec);
    }
  }
  const finishedToday = fin.length, failedToday = fin.filter(f => f.r.state === 'failed').length;
  return {
    att, dep, idle, fin, dayStart, conc, peak, peakAt,
    perHour: perHour.slice(firstH), perHourFail: perHourFail.slice(firstH), firstHour: dayStart + firstH * 3600000,
    finishedToday, failedToday, avg7: fin7 / 6,
    rate: n7 ? Math.round(ok7 / n7 * 100) : null, ok7, n7,
    ratePerDay: week.filter(w => w.n).map(w => ({ start: w.start, v: Math.round(w.ok / w.n * 100) })),
    medianToday: median(dursToday), median7: median(durs), medAutopilot: median(byKind.autopilot), medTs: median(byKind.ts),
  };
}
