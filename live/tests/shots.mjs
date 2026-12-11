// Renders the built page against fixtures and writes review screenshots (P16).
// Usage: node live/tests/shots.mjs [outDir]   (default: live/tests/out/shots)
import { chromium } from 'playwright';
import { mkdirSync, readFileSync, writeFileSync, readdirSync } from 'node:fs';
import { join } from 'node:path';
import { startServer, link, open, summary, listFixture, LIVE } from './e2e/helpers.mjs';
import { didOf } from './tools/ids.mjs';

const OUT = process.argv[2] || join(LIVE, 'tests', 'out', 'shots');
mkdirSync(join(OUT, 'states'), { recursive: true });
const srv = await startServer();
const browser = await chromium.launch();
const errors = [];

async function shot(file, { fixture, scope = 'd', w = 's', vp = [1440, 900], full = true, params, theme, colorScheme, setup, after, list, old, st, se, now, did: forceDid, wait = 900 }) {
  srv.reset();
  const did = forceDid || didOf(fixture || 'none');
  if (fixture) srv.put(did, summary(fixture));
  if (list) srv.lists = typeof list === 'string' ? { '': listFixture(list) } : list;
  if (setup) setup(did);
  const l = link(srv, { did, scope, w: scope === 'd' ? w : 't', old, st, se, params: [params, theme ? 'theme=' + theme : null].filter(Boolean).join('&') || undefined });
  const { context, page, audit } = await open(browser, l.url, { viewport: { width: vp[0], height: vp[1] }, colorScheme: colorScheme || 'dark', now });
  await page.waitForTimeout(wait);
  if (after) await after(page, did);
  await page.screenshot({ path: join(OUT, file), fullPage: full });
  if (audit.errors.length) errors.push(file + ': ' + audit.errors.join(' | '));
  const v = await page.evaluate(() => window.__csp);
  if (v.length) errors.push(file + ': CSP ' + v.join(', '));
  await context.close();
  return file;
}

const main = [
  ['device-simple-1440.png', { fixture: 'running' }],
  ['device-tech-1440.png', { fixture: 'running', w: 't' }],
  ['device-simple-390.png', { fixture: 'running', vp: [390, 844] }],
  ['device-tech-390.png', { fixture: 'running', w: 't', vp: [390, 844] }],
  ['device-simple-820.png', { fixture: 'running', vp: [820, 1180] }],
  ['device-light-1440.png', { fixture: 'running', w: 't', theme: 'light' }],
  ['device-dark-1440.png', { fixture: 'running', w: 't', theme: 'dark' }],
  ['device-light-simple-390.png', { fixture: 'running', vp: [390, 844], colorScheme: 'light' }],
  ['device-tv-1920.png', { fixture: 'running', vp: [1920, 1080], params: 'tv=1', full: false }],
  ['device-tsbig-tech-1440.png', { fixture: 'ts-big', w: 't' }],
  ['customer-1440.png', { scope: 'c', list: 'contoso' }],
  ['customer-390.png', { scope: 'c', list: 'contoso', vp: [390, 844] }],
  ['customer-tv-1920.png', { scope: 'c', list: 'contoso', vp: [1920, 1080], params: 'tv=1', full: false }],
  ['customer-light-1440.png', { scope: 'c', list: 'contoso', theme: 'light' }],
  ['customer-device-1440.png', { scope: 'c', list: 'contoso', fixture: 'failed', did: didOf('CONTOSO-LT0417-c'), params: 'd=' + didOf('failed'), setup: () => srv.put(didOf('failed'), summary('failed')) }],
];
for (const [f, o] of main) await shot(f, o);

// The C# writer's goldens (tests/live/golden), as the page shows them.
const GOLD = join(LIVE, '..', 'tests', 'live', 'golden');
let goldFiles = [];
try { goldFiles = readdirSync(GOLD).filter(f => f.endsWith('.json')).sort(); } catch (e) { /* none */ }
for (const f of goldFiles) {
  const doc = JSON.parse(readFileSync(join(GOLD, f), 'utf8'));
  const name = f.replace(/\.json$/, '');
  // Shown 20 s after the writer wrote it, as a viewer would see it live.
  const at = Date.parse(doc.written) + 20000, iso = ms => new Date(ms).toISOString().replace(/\.\d{3}Z$/, 'Z');
  const setup = () => { srv.setClock(iso(at)); srv.put(doc.did, doc); };
  const when = { now: iso(at), st: iso(at - 900000), se: iso(at + 86400000) };
  await shot(`golden-${name}-simple-1440.png`, { did: doc.did, setup, full: false, ...when });
  await shot(`golden-${name}-tech-1440.png`, { did: doc.did, setup, w: 't', ...when });
  await shot(`golden-${name}-simple-390.png`, { did: doc.did, setup, vp: [390, 844], ...when });
}
if (!goldFiles.length) errors.push('no goldens in tests/live/golden');

// Every state, 1440 and 390.
const S = {
  loading: { fixture: null, setup: () => srv.fail({ on: 'blob', delayMs: 4000, status: 503, code: 'ServerBusy' }), wait: 700 },
  waiting: {},
  tooold: { old: true },
  running: { fixture: 'running' },
  restarting: { fixture: 'restarting' },
  stale: { fixture: 'stale' },
  nochange: { fixture: 'busy-nochange' },
  idle: { fixture: 'idle' },
  ready: { fixture: 'ready' },
  failed: { fixture: 'failed' },
  'failed-tech': { fixture: 'failed', w: 't' },
  offline: { fixture: 'running', after: async page => { srv.fail({ on: 'blob', drop: true, times: 9 }); await page.clock.runFor(40000); await page.waitForTimeout(400); } },
  busy: { fixture: 'running', after: async page => { srv.fail({ on: 'blob', status: 503, code: 'ServerBusy', times: 9 }); await page.clock.runFor(40000); await page.waitForTimeout(400); } },
  newdeploy: { fixture: 'running', after: async (page, did) => { srv.put(did, summary('newdeploy')); await page.clock.runFor(40000); await page.waitForTimeout(400); } },
  truncated: { fixture: 'ts-big', w: 't' },
  unreadable: { setup: did => srv.put(did, '{"schema":"trackvice.live/1", broken') },
  newer: { fixture: 'hostile-newer', did: didOf('hostile-newer'), wait: 350 },
  expired: { fixture: 'running', setup: () => srv.setClock('2026-12-11T10:00:00Z') },
  stopped: { fixture: 'running', setup: () => srv.policies.delete('live-dev-1') },
  denied: { fixture: 'running', setup: () => srv.policies.set('live-dev-1', 'w') },
  network: { setup: () => srv.fail({ on: 'blob', status: 403, code: 'AuthorizationFailure', times: 9 }) },
  gone: { setup: () => { srv.container = false; } },
  paused: { fixture: 'running', after: async page => { await page.clock.fastForward(12 * 3600 * 1000 + 60000); await page.clock.runFor(2000); await page.waitForTimeout(400); } },
  quiet: { scope: 'c', list: 'quiet' },
  empty: { scope: 'c', list: 'empty' },
  badlink: { params: null, after: async page => { await page.evaluate(() => { location.hash = '#tvl1.broken'; }); await page.waitForTimeout(300); } },
};
const order = Object.keys(S);
for (const [name, o] of Object.entries(S)) {
  await shot(`states/${name}-1440.png`, { ...o, full: false });
  await shot(`states/${name}-390.png`, { ...o, vp: [390, 844], full: false });
}
// Framed.
{
  srv.reset();
  srv.put(didOf('running'), summary('running'));
  const l = link(srv, { did: didOf('running') });
  const frameUrl = `https://localhost:${srv.port}/_frame?src=${encodeURIComponent(l.url)}`;
  const { context, page } = await open(browser, frameUrl, { viewport: { width: 860, height: 640 } });
  await page.waitForTimeout(800);
  await page.screenshot({ path: join(OUT, 'states', 'framed-1440.png') });
  await context.close();
  order.push('framed');
}

// The sheet of states: a page made of the screenshots, rendered once more.
const cells = order.map(n => `<figure><img src="data:image/png;base64,${readFileSync(join(OUT, 'states', n + '-1440.png')).toString('base64')}"><figcaption>${n}</figcaption></figure>`).join('');
const sheet = `<!DOCTYPE html><style>body{margin:0;background:#0B0819;font:600 15px system-ui;color:#E6D5F7;padding:28px}h1{font-size:26px;margin:0 0 18px}div{display:grid;grid-template-columns:repeat(4,1fr);gap:18px}figure{margin:0}img{width:100%;border-radius:10px;border:1px solid #3B2F6C;display:block}figcaption{margin-top:6px;letter-spacing:.06em;text-transform:uppercase;font-size:12px;color:#B39CD6}</style><h1>TrackVice Live 2.8 · states (1440 × 900, Vice)</h1><div>${cells}</div>`;
writeFileSync(join(OUT, 'states-sheet.html'), sheet);
{
  const ctx = await browser.newContext({ viewport: { width: 2000, height: 1200 } });
  const p = await ctx.newPage();
  await p.setContent(sheet);
  await p.waitForTimeout(300);
  await p.screenshot({ path: join(OUT, 'states-sheet.png'), fullPage: true });
  await ctx.close();
}
await browser.close();
await srv.stop();
console.log(errors.length ? 'ERRORS\n' + errors.join('\n') : 'no page errors, no CSP violations');
console.log('screenshots in', OUT);
