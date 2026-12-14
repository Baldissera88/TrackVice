// Shared helpers for the page tests: server, links, pages with outbound and CSP audit.
import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { FakeBlob, sasQuery, fragment, namesSig } from '../fakeblob.mjs';
import { build } from '../../build.mjs';

const here = dirname(fileURLToPath(import.meta.url));
export const LIVE = join(here, '..', '..');
export const NOW_ISO = '2026-12-10T09:15:00Z';
export const summary = name => JSON.parse(readFileSync(join(LIVE, 'fixtures', 'summaries', name + '.json'), 'utf8'));
export const summaryText = name => readFileSync(join(LIVE, 'fixtures', 'summaries', name + '.json'), 'utf8');
export const listFixture = name => readFileSync(join(LIVE, 'fixtures', 'lists', name + '.xml'), 'utf8');

export async function startServer() {
  const { html } = build();
  return new FakeBlob(html).start();
}

// A device or customer link to the fake server. Options override fragment fields.
export function link(srv, o = {}) {
  const scope = o.scope || 'd';
  const st = o.st || '2026-12-10T08:30:00Z';
  const se = o.se || (scope === 'd' ? '2026-12-11T08:45:00Z' : '2026-12-17T08:45:00Z');
  const si = o.si || (scope === 'd' ? 'live-dev-1' : 'live-cust-a-1');
  const q = sasQuery({ st, se, si, sr: scope === 'd' ? 'b' : 'c', did: o.did, rs: o.rs !== false });
  const frag = { s: scope, i: o.id || 'K3F7QW' };
  if (scope === 'd') frag.b = `d/${o.did}.json`;
  frag.q = q;
  if (o.w) frag.w = o.w;
  if (o.old) frag.o = 1;
  const token = fragment(frag);
  const n = o.names ? '&n=' + encodeURIComponent(typeof o.names === 'string' ? o.names : namesSig({ st, se, si })) : '';
  const path = o.path || '/trackvice-web/live/index.html';
  const pageQ = '?sv=2022-11-02&si=page-1&sr=b&spr=https&sig=cGFnZXNpZ25hdHVyZXBhZ2VzaWduYXR1cmVwYWdlc2k%3D';
  return { url: (o.origin || srv.origin) + path + pageQ + '#' + token + n + (o.params ? '&' + o.params : ''), token, sig: decodeURIComponent(q.split('sig=')[1]) };
}

// Opens a page with a fixed clock, a fixed zone and full request auditing.
export async function open(browser, url, o = {}) {
  const context = await browser.newContext({
    ignoreHTTPSErrors: true, viewport: o.viewport || { width: 1440, height: 900 }, locale: o.locale || 'en-GB', timezoneId: o.tz || 'Europe/Copenhagen',
    colorScheme: o.colorScheme || 'dark', reducedMotion: o.reducedMotion || 'reduce', deviceScaleFactor: o.dpr || 1, forcedColors: o.forcedColors || 'none',
    contrast: o.contrast || 'no-preference',
  });
  const page = await context.newPage();
  const audit = { requests: [], violations: [], errors: [], dialogs: 0, navigations: 0, loads: 0 };
  page.on('load', () => audit.loads++);
  page.on('request', r => audit.requests.push({ url: r.url(), headers: r.headers(), type: r.resourceType(), frame: r.frame() === page.mainFrame() }));
  page.on('pageerror', e => audit.errors.push(String(e)));
  page.on('console', m => { if (m.type() === 'error' && !/Failed to load resource/.test(m.text())) audit.errors.push(m.text()); });
  page.on('dialog', d => { audit.dialogs++; d.dismiss(); });
  page.on('framenavigated', f => { if (f === page.mainFrame()) audit.navigations++; });
  await page.addInitScript(() => {
    window.__csp = [];
    document.addEventListener('securitypolicyviolation', e => window.__csp.push(e.violatedDirective + ' ' + e.blockedURI));
  });
  // Jitter pinned to its middle so timing tests are exact; o.realRandom keeps Math.random.
  if (!o.realRandom) await page.addInitScript(() => { Math.random = () => 0.5; });
  if (o.clock !== false) await page.clock.install({ time: new Date(o.now || NOW_ISO) });
  if (o.beforeGoto) await o.beforeGoto(page);
  await page.goto(url, { waitUntil: 'domcontentloaded' });
  return { context, page, audit };
}
export const csp = page => page.evaluate(() => window.__csp);
export async function settle(page, ms = 50) { await page.waitForTimeout(ms); }
