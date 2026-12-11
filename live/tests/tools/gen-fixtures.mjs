// Writes live/fixtures/summaries/*.json and live/fixtures/lists/*.xml. Made-up data only. Run: node live/tests/tools/gen-fixtures.mjs
import { writeFileSync, mkdirSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const FIX = join(here, '..', '..', 'fixtures');
export const NOW = Date.parse('2026-12-10T09:15:00Z');
const iso = ms => new Date(ms).toISOString().replace(/\.\d{3}Z$/, 'Z');
const at = min => iso(NOW + min * 60000);
import { didOf, sidOf } from './ids.mjs';
const idOf = name => createHash('sha256').update('item:' + name).digest('hex').slice(0, 12);

function base(name, o = {}) {
  const started = o.started ?? at(-26);
  return {
    schema: 'trackvice.live/1', did: didOf(name), sid: o.sid ?? sidOf(name), seq: o.seq ?? 412, written: o.written ?? at(-0.2),
    agent: { version: '2.8.0', uploadEverySec: 3, liveEverySec: 15 },
    org: 'Contoso', sharedBy: 'Contoso IT Service Desk', privacy: { user: 'hide', device: 'show', details: true },
    device: o.device ?? 'CONTOSO-LT0433', user: null, kind: 'autopilot', profile: 'Contoso standard user-driven', os: 'Windows 11 Enterprise 24H2 (26100.7171)',
    state: 'running', started, ended: null, lastNews: o.lastNews ?? at(-0.3),
    progress: { pct: 62, total: 27, done: 18, running: 2, waiting: 7, failed: 0, skipped: 0 },
    eta: { leftSec: 540, lowSec: 420, highSec: 900, finish: at(9), rough: false, usualSec: 2280, runs: 14, verdict: 'onTrack' },
    restart: null, restarts: 1, refreshHintSec: 30,
    phases: [
      { key: 'esp:deviceprep', name: 'Device preparation', simple: 'Getting ready', state: 'done', done: 4, total: 4, started: at(-26), ended: at(-24) },
      { key: 'esp:device', name: 'Device setup', simple: 'Device setup', state: 'done', done: 10, total: 10, started: at(-24), ended: at(-8) },
      { key: 'esp:account', name: 'Account setup', simple: 'Your account', state: 'running', done: 4, total: 7, started: at(-7), ended: null },
      { key: 'intune:apps', name: 'Apps', simple: 'Your apps', state: 'waiting', done: 0, total: 5, started: null, ended: null },
      { key: 'win:restarts', name: 'Restarts', simple: 'Restarts', state: 'done', done: 1, total: 1, started: at(-17), ended: at(-16) },
    ],
    current: { id: idOf('timesheet'), name: 'Contoso Timesheet', state: 'installing', pct: 64, since: at(-2.2) },
    items: [
      item('timesheet', 'esp:account', 'Contoso Timesheet', 'Win32 app', 'User · Required', 'installing', 64, at(-2.2), null),
      item('acrobat', 'esp:account', 'Adobe Acrobat Reader', 'Win32 app', 'User · Required', 'downloading', 38, at(-0.8), null),
      item('teams', 'esp:account', 'Microsoft Teams', 'Win32 app', 'User · Required', 'done', null, at(-6.5), at(-3)),
      item('onedrive', 'esp:account', 'OneDrive settings', 'Policy', 'User · Required', 'done', null, at(-4), at(-3.95)),
      item('expenses', 'esp:account', 'Contoso Expenses', 'Win32 app', 'User · Required', 'waiting', null, null, null),
      item('m365', 'esp:device', 'Microsoft 365 Apps for enterprise', 'Office', 'Device · Required', 'done', null, at(-18), at(-8.8)),
      item('vpn', 'esp:device', 'Contoso VPN Client 5.2', 'Win32 app', 'Device · Required', 'done', null, at(-14), at(-12.3)),
      item('portal', 'esp:device', 'Company Portal', 'Store app', 'Device · Required', 'done', null, at(-11), at(-10.4)),
      item('wifi', 'esp:device', 'Contoso Wi-Fi profile', 'Profile', 'Device · Required', 'done', null, at(-9), at(-8.9)),
    ],
    folded: { 'esp:account': { done: 2, label: null }, 'esp:device': { done: 7, label: 'policies, certificates, network' } },
    recentDone: [{ name: 'Microsoft Teams', ended: at(-2) }, { name: 'Contoso Wi-Fi profile', ended: at(-4) }, { name: 'OneDrive settings', ended: at(-6) }, { name: 'Microsoft 365 Apps', ended: at(-9) }, { name: 'Contoso VPN Client', ended: at(-13) }],
    findings: [
      { severity: 'warning', kind: 'SlowDownload', item: idOf('m365'), title: 'Microsoft 365 Apps downloaded slowly', happened: '290 MB took 8 min 48 s, an average of 4.6 Mbit/s. Usual for this profile: 2 min.', todo: 'Nothing for this device. If it repeats, check the proxy or firewall in front of the Intune content servers, and Delivery Optimization.', simpleTodo: null, time: at(-9) },
      { severity: 'info', kind: 'Restart', item: null, title: 'The device restarted once', happened: 'A planned restart after Device setup. No upload for 2 min, then it went on.', todo: null, simpleTodo: null, time: at(-17) },
    ],
    uploads: uploads(-30, 0, [[-17.5, -15.5]]),
    offline: [{ from: at(-17.5), to: at(-15.5) }],
    activity: { bucketSec: 120, done: [1, 2, 1, 0, 0, 3, 2, 1, 0, 2, 3, 2, 1] },
    result: null, reference: 'LT0433 · 4K7Q', truncated: false,
    ...o.patch,
  };
}
function item(key, phase, name, kind, meta, state, pct, started, ended, extra = {}) {
  return { id: idOf(key), phase, name, kind, meta, state, pct, started, ended, tries: 1, code: null, ...extra };
}
// 60 upload times spread over a window, with gaps.
function uploads(fromMin, toMin, gaps = []) {
  const out = [];
  const step = (toMin - fromMin) / 59;
  for (let i = 0; i < 60; i++) {
    const m = fromMin + i * step;
    if (gaps.some(([a, b]) => m >= a && m <= b)) continue;
    out.push(at(m));
  }
  return out;
}

const S = {};
S['running'] = base('running');
S['running-simple-noeta'] = base('running-simple-noeta', { device: 'CONTOSO-LT0450', patch: { eta: null, progress: { pct: 12, total: 27, done: 3, running: 1, waiting: 23, failed: 0, skipped: 0 } } });
S['waiting-state'] = base('waiting-state', { device: 'CONTOSO-LT0460', started: at(-1), patch: { state: 'waiting', progress: { pct: 0, total: 0, done: 0, running: 0, waiting: 0, failed: 0, skipped: 0 }, eta: null, phases: [], items: [], current: null, recentDone: [], findings: [], folded: {}, activity: null, uploads: uploads(-1, 0), offline: [], restarts: 0 } });
S['restarting'] = base('restarting', { lastNews: at(-1), patch: { state: 'restarting', progress: { pct: 48, total: 27, done: 13, running: 0, waiting: 14, failed: 0, skipped: 0 }, restart: { n: 1, of: 2, started: at(-1), typicalSec: 180 }, refreshHintSec: 15, uploads: uploads(-17, -1) } });
S['stale'] = base('stale', { device: 'CONTOSO-LT0429', lastNews: at(-12), written: at(-12), patch: {
  progress: { pct: 58, total: 26, done: 15, running: 1, waiting: 10, failed: 0, skipped: 0 },
  current: { id: idOf('vpn'), name: 'Contoso VPN Client', state: 'installing', pct: null, since: at(-13) },
  uploads: uploads(-30, -12) } });
S['busy-nochange'] = base('busy-nochange', { device: 'CONTOSO-LT0455', written: at(-0.5), lastNews: at(-14), patch: {
  progress: { pct: 71, total: 27, done: 19, running: 1, waiting: 7, failed: 0, skipped: 0 },
  current: { id: idOf('m365big'), name: 'Microsoft 365 Apps for enterprise', state: 'installing', pct: null, since: at(-16) } } });
S['idle'] = base('idle', { device: 'CONTOSO-LT0391', patch: { state: 'idle', refreshHintSec: 300, progress: { pct: 100, total: 25, done: 25, running: 0, waiting: 0, failed: 0, skipped: 0 }, eta: null, current: null } });
const donePhases = base('x').phases.map(p => ({ ...p, state: 'done', done: p.total, started: p.started ?? at(-6), ended: p.ended ?? at(-1) }));
S['ready'] = base('ready', { started: at(-42), patch: { state: 'done', ended: at(-1), refreshHintSec: 60, progress: { pct: 100, total: 27, done: 27, running: 0, waiting: 0, failed: 0, skipped: 0 }, eta: { leftSec: 0, lowSec: 0, highSec: 0, finish: at(-1), rough: false, usualSec: 2640, runs: 14, verdict: 'onTrack' }, phases: donePhases, current: null, items: base('x').items.map(i => ({ ...i, state: 'done', pct: null, started: i.started ?? at(-5), ended: i.ended ?? at(-1.5) })), result: { outcome: 'done', stoppedAtPct: null, summary: 'Your PC is ready', simpleTodo: null } } });
S['failed'] = base('failed', { device: 'CONTOSO-LT0417', started: at(-37), patch: {
  state: 'failed', ended: at(-3), refreshHintSec: 60, progress: { pct: 82, total: 27, done: 21, running: 0, waiting: 5, failed: 1, skipped: 0 }, eta: null, current: null,
  phases: [{ ...base('x').phases[0] }, { ...base('x').phases[1] }, { key: 'esp:account', name: 'Account setup', simple: 'Your account', state: 'failed', done: 6, total: 7, started: at(-7), ended: at(-3) }, { ...base('x').phases[3] }, { ...base('x').phases[4] }],
  items: [item('timesheet', 'esp:account', 'Contoso Timesheet', 'Win32 app', 'User · Required', 'failed', null, at(-6), at(-3), { code: '1603', tries: 2 }), ...base('x').items.slice(2)],
  findings: [{ severity: 'error', kind: 'InstallFailed', item: idOf('timesheet'), title: 'Contoso Timesheet could not be installed (1603)', happened: 'The installer ended with 1603, a fatal error inside the installer, twice.', todo: 'A fatal error inside the installer. Add /l*v to the msiexec command line and look for "return value 3" in the MSI log.', simpleTodo: "Call the Contoso service desk and give them LT0417 · 9QX2. Don't reset the PC: they can often fix this remotely.", time: at(-3) }, ...base('x').findings],
  result: { outcome: 'failed', stoppedAtPct: 82, summary: 'One app could not be installed', simpleTodo: "Call the Contoso service desk and give them LT0417 · 9QX2. Don't reset the PC: they can often fix this remotely." },
  reference: 'LT0417 · 9QX2' } });
// Task sequence, 300 items, folded and truncated.
{
  const items = [];
  const phases = [
    { key: 'ts:winpe', name: 'Windows PE', simple: 'Preparing', state: 'done', done: 22, total: 22, started: at(-50), ended: at(-38) },
    { key: 'ts:full', name: 'Full Windows', simple: 'Windows', state: 'running', done: 214, total: 280, started: at(-38), ended: null },
    { key: 'ts:apps', name: 'Applications', simple: 'Your apps', state: 'waiting', done: 0, total: 30, started: null, ended: null },
    { key: 'ts:updates', name: 'Updates', simple: 'Updates', state: 'waiting', done: 0, total: 12, started: null, ended: null },
  ];
  for (let i = 0; i < 200; i++) items.push(item('ts' + i, 'ts:full', `Step ${i + 1}: Apply driver package ${['Fabrikam', 'Adatum', 'Northwind'][i % 3]} ${1000 + i}`, 'Step', null, i < 150 ? 'done' : i === 150 ? 'installing' : 'waiting', i === 150 ? 40 : null, i <= 150 ? at(-38 + i * 0.2) : null, i < 150 ? at(-38 + i * 0.2 + 0.15) : null));
  for (let i = 0; i < 5; i++) items.push(item('pe' + i, 'ts:winpe', ['Partition Disk 0 - UEFI', 'Apply Operating System', 'Apply Windows Settings', 'Apply Network Settings', 'Setup Windows and ConfigMgr'][i], 'Step', null, 'done', null, at(-50 + i * 2), at(-49 + i * 2)));
  for (let i = 0; i < 95; i++) items.push(item('up' + i, i < 60 ? 'ts:apps' : 'ts:updates', i < 60 ? `Contoso Line-of-business app ${i + 1}` : `2026-11 Cumulative Update part ${i - 59}`, i < 60 ? 'Application' : 'Update', null, 'waiting', null, null, null));
  S['ts-big'] = base('ts-big', { device: 'CONTOSO-PC117', started: at(-50), patch: {
    kind: 'ts', profile: 'Windows 11 24H2 Standard', progress: { pct: 75, total: 344, done: 236, running: 1, waiting: 107, failed: 0, skipped: 0 },
    eta: { leftSec: 480, lowSec: 300, highSec: 900, finish: at(8), rough: true, usualSec: null, runs: 0, verdict: null },
    phases, items, current: { id: idOf('ts150'), name: 'Step 151: Install Microsoft 365 Apps', state: 'installing', pct: 40, since: at(-8) },
    folded: { 'ts:full': { done: 64, label: 'driver packages' }, 'ts:winpe': { done: 17, label: null } }, findings: [], truncated: true, reference: 'PC117 · M2RT' } });
}
// SCCM, 120 updates
{
  const items = [];
  for (let i = 0; i < 120; i++) items.push(item('kb' + i, 'sccm:updates', `Security Update KB50${String(30000 + i * 7)}`, 'Update', 'Device · Required', i < 80 ? 'done' : i < 82 ? 'installing' : 'waiting', i < 80 ? null : i < 82 ? i - 20 : null, i < 82 ? at(-40 + i * 0.4) : null, i < 80 ? at(-40 + i * 0.4 + 0.3) : null));
  S['sccm-updates'] = base('sccm-updates', { device: 'FABRIKAM-SRV12', patch: {
    org: 'Fabrikam', sharedBy: 'Fabrikam Server Team', kind: 'sccm', profile: 'Monthly patching', progress: { pct: 67, total: 120, done: 80, running: 2, waiting: 38, failed: 0, skipped: 0 },
    phases: [{ key: 'sccm:apps', name: 'Applications', simple: 'Apps', state: 'done', done: 0, total: 0, started: null, ended: null }, { key: 'sccm:updates', name: 'Updates', simple: 'Updates', state: 'running', done: 80, total: 120, started: at(-40), ended: null }],
    items, folded: {}, current: { id: idOf('kb80'), name: 'Security Update KB5030560', state: 'installing', pct: 100, since: at(-8) }, findings: [], reference: 'SRV12 · 7HKD' } });
}
S['newdeploy'] = base('running', { sid: sidOf('reinstall'), started: at(-2), patch: { progress: { pct: 4, total: 27, done: 1, running: 1, waiting: 25, failed: 0, skipped: 0 }, phases: base('x').phases.map((p, i) => ({ ...p, state: i === 0 ? 'running' : 'waiting', done: i === 0 ? 1 : 0, started: i === 0 ? at(-2) : null, ended: null })), current: { id: idOf('enroll'), name: 'Registering for management', state: 'installing', pct: null, since: at(-1) }, items: [item('enroll', 'esp:deviceprep', 'Registering for management', 'Enrollment', null, 'installing', null, at(-1), null)], recentDone: [], findings: [], activity: null, folded: {}, eta: { leftSec: 2400, lowSec: 1800, highSec: 3000, finish: at(40), rough: true, usualSec: 2280, runs: 14, verdict: null } } });
S['privacy-full'] = base('privacy-full', { device: 'Device 7F3A', patch: { privacy: { user: 'full', device: 'hash', details: false }, user: 'Anna Lindqvist', findings: base('x').findings.map(f => ({ ...f, happened: null })) } });
S['minor-version'] = { ...base('minor-version', { device: 'ADATUM-LT0007' }), schema: 'trackvice.live/1.3', futureField: { anything: [1, 2, 3] }, org: 'Adatum', sharedBy: 'Adatum Helpdesk' };
S['big-numbers'] = base('big-numbers', { device: 'NORTHWIND-PC0001', patch: { org: 'Northwind', sharedBy: 'Northwind IT Services', progress: { pct: 99, total: 100000, done: 99999, running: 1, waiting: 0, failed: 0, skipped: 0 }, eta: { leftSec: 604800, lowSec: 0, highSec: 604800, finish: at(10080), rough: true, usualSec: null, runs: 100000, verdict: 'muchSlower' } } });

// Hostile documents (every string and number is an attack or a mistake).
const XSS = '<img src=x onerror="window.__pwned=1">';
S['hostile-xss'] = base('hostile-xss', { device: '<script>window.__pwned=1</script>CONTOSO', patch: {
  org: XSS + 'Contoso', sharedBy: 'javascript:alert(1)', profile: '<iframe src="https://example.invalid/">', os: '‮evil‬ Windows​ 11\u0000\u0007',
  user: 'anna@contoso.com', privacy: { user: 'full', device: 'show', details: true },
  phases: [{ key: 'esp:deviceprep', name: '<b onmouseover=alert(1)>Device</b>', simple: '"><svg onload=alert(1)>', state: 'running', done: 1, total: 4, started: at(-5), ended: null }],
  current: { id: idOf('x1'), name: '</script><script>window.__pwned=1</script>', state: 'installing', pct: 50, since: at(-1) },
  items: [
    item('x1', 'esp:deviceprep', '</script><script>window.__pwned=1</script>', 'Win32 app', '<a href="javascript:alert(1)">x</a>', 'installing', 50, at(-1), null, { code: '<b>1</b>' }),
    item('x2', 'esp:deviceprep', 'A'.repeat(5000), 'Hacker app', 'm'.repeat(500), 'pwned', 999, 'not a date', '9999-99-99T99:99:99Z', { tries: -5 }),
    item('x3', 'nope phase!', '{{constructor.constructor("window.__pwned=1")()}}', 'Other', null, 'done', null, at(-2), at(-1)),
    { id: '__proto__', phase: 'x', name: 'proto', kind: 'Other', meta: null, state: 'done', pct: null, started: null, ended: null, tries: 0, code: null },
  ],
  findings: [{ severity: 'error', kind: '<x>', item: null, title: '<img src=x onerror=alert(1)> contact admin@contoso.com', happened: XSS, todo: 'javascript:void(0)', simpleTodo: XSS, time: at(-1) }],
  recentDone: [{ name: XSS, ended: at(-1) }], reference: '<b>REF</b> · 1234567890123456789', folded: { '__proto__': { done: 5, label: XSS }, 'esp:x': { done: 1e9, label: 'x' } },
} });
S['hostile-numbers'] = base('hostile-numbers', { device: 'CONTOSO-NUM', patch: {
  seq: -5, progress: { pct: 1e308, total: -1, done: 'many', running: 1.5, waiting: null, failed: -3, skipped: 9e99 }, eta: { leftSec: -1, lowSec: 'x', highSec: 1e12, finish: '2026-02-31T00:00:00Z', rough: 'yes', usualSec: -2, runs: -1, verdict: 'great' },
  started: '1970-01-01T00:00:00Z', ended: '2200-01-01T00:00:00Z', restarts: 1e6, refreshHintSec: 0, phases: 'not an array', items: { a: 1 }, uploads: ['x', 5, null], activity: { bucketSec: -1, done: [1e9, -1, 'a'] }, findings: [null, 1, 'x'], recentDone: 'x',
  agent: { version: 12, uploadEverySec: 0, liveEverySec: 1e9 }, privacy: 'x', kind: 'rocket', state: 'exploding' } });
S['hostile-wrongdid'] = { ...base('hostile-wrongdid'), did: didOf('someone-else') };
S['hostile-newer'] = { ...base('hostile-newer'), schema: 'trackvice.live/2' };
S['hostile-badschema'] = { ...base('hostile-badschema'), schema: 'something.else/1' };
S['hostile-depth'] = null; // generated as text below

mkdirSync(join(FIX, 'summaries'), { recursive: true });
for (const [name, doc] of Object.entries(S)) {
  if (!doc) continue;
  if (name === 'newdeploy') doc.did = didOf('running');
  writeFileSync(join(FIX, 'summaries', name + '.json'), JSON.stringify(doc, null, 1) + '\n');
}
{
  let deep = '{"x":1}';
  for (let i = 0; i < 50; i++) deep = '{"a":' + deep + '}';
  const d = JSON.stringify({ ...base('hostile-depth'), deep: '@@' }).replace('"@@"', deep);
  writeFileSync(join(FIX, 'summaries', 'hostile-depth.json'), d + '\n');
}

/* ---- customer lists ---- */
function meta(r) {
  const m = { v: '1', sid: sidOf(r.n), n: r.n, o: r.o ?? 'Contoso', k: r.k ?? 'autopilot', s: r.s, p: String(r.p), c: r.c ?? `${Math.round(r.p / 100 * 27)}.27.${r.s === 'failed' ? 1 : 0}.${r.s === 'running' ? 1 : 0}`,
    t0: r.t0 ?? '-', t1: r.t1 ?? '-', tn: r.tn ?? at(-0.2), tw: r.tw ?? r.tn ?? at(-0.2), l: r.l === undefined ? '-' : String(r.l), ph: r.ph ?? '', cu: r.cu ?? '', cd: r.cd ?? '-', sg: r.sg ?? '', pr: r.pr ?? 'Contoso standard user-driven', a: '2.8.0', q: '10' };
  if (r.td) m.td = r.td;
  if (r.u) m.u = r.u;
  if (r.al) m.al = '1';
  return m;
}
const xmlEsc = s => String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
export function listXml(rows, next = '', raw = false) {
  const blobs = rows.map(r => {
    const m = raw ? r.meta : meta(r);
    const name = raw ? r.name : 'd/' + didOf(r.n) + '.json';
    return `<Blob><Name>${xmlEsc(name)}</Name><Properties><Last-Modified>Thu, 10 Dec 2026 09:14:50 GMT</Last-Modified><Etag>0x8DD1</Etag><Content-Length>2048</Content-Length><Content-Type>application/json; charset=utf-8</Content-Type><Content-Encoding>gzip</Content-Encoding><BlobType>BlockBlob</BlobType></Properties><Metadata>${Object.entries(m).map(([k, v]) => `<${k}>${xmlEsc(raw ? v : encodeURIComponent(v))}</${k}>`).join('')}</Metadata></Blob>`;
  }).join('');
  return `<?xml version="1.0" encoding="utf-8"?><EnumerationResults ServiceEndpoint="https://contosotrackvice.blob.core.windows.net/" ContainerName="trackvice-live"><Prefix>d/</Prefix><MaxResults>1000</MaxResults><Blobs>${blobs}</Blobs><NextMarker>${xmlEsc(next)}</NextMarker></EnumerationResults>`;
}
export const CONTOSO_ROWS = [
  { n: 'CONTOSO-LT0417', s: 'failed', p: 82, t0: at(-37), t1: at(-3), tn: at(-3), tw: at(-0.3), ph: 'Account setup', cu: 'Contoso Timesheet', cd: '1603', sg: 'd4.d10.d5.f1.w2.w5', td: 'A fatal error inside the installer. Add /l*v to the msiexec command line and look for "return value 3" in the MSI log.' },
  { n: 'CONTOSO-LT0429', s: 'running', p: 58, t0: at(-40), tn: at(-12), tw: at(-12), ph: 'Device setup', cu: 'Installing Contoso VPN Client', sg: 'd4.d7.r1.w2.w12', c: '7.12.0.1' },
  { n: 'CONTOSO-LT0441', s: 'running', p: 88, t0: at(-30), l: 240, ph: 'Apps', cu: 'Installing Adobe Acrobat Reader', sg: 'd4.d10.d7.r3.w2', tw: at(-0.2) },
  { n: 'CONTOSO-PC117', k: 'ts', s: 'running', p: 75, t0: at(-50), l: 480, ph: 'Full Windows', cu: 'Install Microsoft 365 Apps', sg: 'd6.d9.r1.w4', pr: 'Windows 11 24H2 Standard', tw: at(-0.1) },
  { n: 'CONTOSO-LT0433', s: 'running', p: 62, t0: at(-26), l: 540, ph: 'Account setup', cu: 'Installing Contoso Timesheet', sg: 'd4.d10.d4.r2.w7', tw: at(-0.2) },
  { n: 'CONTOSO-LT0452', s: 'running', p: 46, t0: at(-20), l: 840, ph: 'Device setup', cu: 'Contoso Wi-Fi certificate', sg: 'd3.d5.r1.w9', pr: 'Contoso kiosk self-deploying', tn: at(-15), tw: at(-0.5) },
  { n: 'CONTOSO-PC204', k: 'ts', s: 'running', p: 31, t0: at(-18), l: 1320, ph: 'Windows PE', cu: 'Apply Operating System', sg: 'd3.r1.w16', pr: 'Windows 11 24H2 Standard', tw: at(-0.07) },
  { n: 'CONTOSO-LT0450', s: 'restarting', p: 12, t0: at(-6), l: 1980, ph: 'Device preparation', cu: 'Registering for management', sg: 'd2.r1.w24', tw: at(-0.3) },
  { n: 'CONTOSO-PC121', k: 'ts', s: 'running', p: 4, t0: at(-2), ph: 'Windows PE', cu: 'Partition Disk 0 - UEFI', sg: 'r1.w19', pr: 'Windows 11 24H2 Standard', tw: at(-0.15) },
  { n: 'CONTOSO-LT0391', s: 'idle', p: 100, t0: at(-200), tn: at(-30), tw: at(-5), sg: 'd4.d10.d7' },
  { n: 'CONTOSO-LT0371', s: 'done', p: 100, t0: at(-110), t1: at(-63), sg: 'd4.d10.d7.d5', c: '26.26.0.0' },
  { n: 'CONTOSO-LT0362', s: 'done', p: 100, t0: at(-147), t1: at(-95), sg: 'd4.d10.d7.d5', c: '26.26.0.0' },
  { n: 'CONTOSO-PC181', k: 'ts', s: 'failed', p: 91, t0: at(-163), t1: at(-104), sg: 'd6.d9.f2.d4', c: '20.22.2.0', pr: 'Windows 11 24H2 Standard', cu: 'Contoso CAD 2026', cd: '0x80070643' },
  { n: 'CONTOSO-LT0398', s: 'done', p: 100, t0: at(-154), t1: at(-113), sg: 'd4.d10.d7.d6', c: '27.27.0.0' },
  { n: 'CONTOSO-LT0405', s: 'done', p: 100, t0: at(-166), t1: at(-130), sg: 'd4.d10.d6.d5', c: '25.25.0.0' },
  { n: 'CONTOSO-PC110', k: 'ts', s: 'done', p: 100, t0: at(-211), t1: at(-147), sg: 'd6.d9.d5', c: '20.20.0.0', pr: 'Windows 11 24H2 Standard' },
  { n: 'CONTOSO-LT0350', s: 'done', p: 100, t0: at(-1500), t1: at(-1460), sg: 'd4.d10', c: '26.26.0.0' },
  { n: 'CONTOSO-LT0344', s: 'done', p: 100, t0: at(-2900), t1: at(-2860), sg: 'd4.d10', c: '26.26.0.0' },
  { n: 'CONTOSO-LT0340', s: 'failed', p: 70, t0: at(-4300), t1: at(-4250), sg: 'd4.f1', c: '18.26.1.0' },
  { n: 'CONTOSO-LT0333', s: 'done', p: 100, t0: at(-5800), t1: at(-5750), sg: 'd4.d10', c: '26.26.0.0' },
  { n: 'CONTOSO-LT0417-OLD', s: 'running', p: 50, t0: at(-20), al: true, sg: 'd1.r1' },
];
// History: finished deployments of the last 6 days, so the 7-day statistics have something to say.
for (let d = 1; d <= 6; d++) {
  const n = [9, 11, 8, 10, 12, 9][d - 1];
  for (let i = 0; i < n; i++) {
    const end = -d * 1440 + 8 * 60 - 555 + i * 47;
    const took = 32 + ((i * 7 + d * 3) % 25);
    const failed = (i + d) % 13 === 0;
    CONTOSO_ROWS.push({ n: `CONTOSO-LT0${String(200 + d * 20 + i).padStart(3, '0')}`, k: i % 4 === 3 ? 'ts' : 'autopilot', s: failed ? 'failed' : 'done', p: failed ? 76 : 100,
      t0: at(end - took), t1: at(end), tn: at(end), tw: at(end), sg: failed ? 'd4.d10.f1' : 'd4.d10.d7.d5', c: failed ? '20.26.1.0' : '26.26.0.0', pr: i % 4 === 3 ? 'Windows 11 24H2 Standard' : undefined });
  }
}
// Earlier today.
for (let i = 0; i < 4; i++) CONTOSO_ROWS.push({ n: `CONTOSO-LT05${10 + i}`, s: 'done', p: 100, t0: at(-300 + i * 25), t1: at(-258 + i * 25), sg: 'd4.d10.d7.d5', c: '26.26.0.0' });
mkdirSync(join(FIX, 'lists'), { recursive: true });
writeFileSync(join(FIX, 'lists', 'contoso.xml'), listXml(CONTOSO_ROWS) + '\n');
writeFileSync(join(FIX, 'lists', 'quiet.xml'), listXml(CONTOSO_ROWS.filter(r => !['running', 'restarting', 'waiting'].includes(r.s) && r.s !== 'failed')) + '\n');
writeFileSync(join(FIX, 'lists', 'empty.xml'), listXml([]) + '\n');
writeFileSync(join(FIX, 'lists', 'page1.xml'), listXml(CONTOSO_ROWS.slice(0, 8), 'MARKER-2') + '\n');
writeFileSync(join(FIX, 'lists', 'page2.xml'), listXml(CONTOSO_ROWS.slice(8)) + '\n');
const hostileRows = [
  { name: 'd/' + didOf('h1') + '.json', meta: { v: '1', sid: sidOf('h1'), n: encodeURIComponent('<img src=x onerror=window.__pwned=1>'), o: encodeURIComponent('<script>window.__pwned=1</script>'), k: 'autopilot', s: 'running', p: '55', c: '1.2.0.1', t0: at(-10), t1: '-', tn: at(-0.1), tw: at(-0.1), l: '600', ph: encodeURIComponent('<b>phase</b>'), cu: encodeURIComponent('javascript:alert(1)'), cd: '-', sg: 'd1.r1', pr: encodeURIComponent('‮evil'), td: '%E0%A4%A' } },
  { name: 'd/' + didOf('h2') + '.json', meta: { v: '1', sid: 'x', n: 'A'.repeat(2000), k: 'rocket', s: 'exploding', p: '999', c: 'a.b.c', t0: 'yesterday', tn: at(-0.2), tw: at(-0.2), l: '-99', sg: 'z9.d99999999.r1' } },
  { name: '../../etc/passwd', meta: { v: '1', n: 'bad name', s: 'running', tn: at(-0.1) } },
  { name: 'd/' + didOf('h3') + '.json', meta: { v: '2', n: 'future', s: 'running', tn: at(-0.1) } },
  { name: 'd/' + didOf('h4') + '.json', meta: { v: '1', n: 'no times', s: 'running' } },
];
writeFileSync(join(FIX, 'lists', 'hostile.xml'), listXml(hostileRows, '', true) + '\n');
writeFileSync(join(FIX, 'lists', 'hostile-doctype.xml'), '<?xml version="1.0"?><!DOCTYPE x [<!ENTITY a "aaaaaaaaaa">]><EnumerationResults><Blobs><Blob><Name>&a;</Name></Blob></Blobs></EnumerationResults>\n');
console.log('fixtures written:', Object.keys(S).length, 'summaries');
