// names.json in the page (2.9.1): names for items a device only knows by ID, read with the link's own access, shown
// as text, and the ID label whenever the file is missing, refused or bad.
import { test, describe, before, after, beforeEach } from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { chromium } from 'playwright';
import { startServer, link, open, summary } from './helpers.mjs';
import { didOf, sidOf } from '../tools/ids.mjs';

const SCRIPT = 'bd9d626e-1a2b-4c3d-8e4f-5a6b7c8d9e0f';
const LABEL = 'Platform script bd9d626e';
const itemId = key => createHash('sha256').update(key, 'utf8').digest('hex').slice(0, 12);
const ID = itemId('script:' + SCRIPT);
const NAMES = { schema: 'trackvice.live.names/1', written: '2026-12-10T09:00:00Z', items: { [ID]: 'Contoso - Set time zone' }, labels: { [LABEL]: 'Contoso - Set time zone' } };

let B, srv;
const pages = [];
before(async () => { B = await chromium.launch(); srv = await startServer(); });
after(async () => { for (const c of pages) await c.close().catch(() => {}); await B.close(); await srv.stop(); });
beforeEach(() => srv.reset());

const namesReads = () => srv.log.filter(x => /\/names\.json\?/.test(x.url));
const webReads = () => srv.log.filter(x => /^\/trackvice-web\/live\/names\.json\?/.test(x.url));
const body = page => page.evaluate(() => document.body.innerText);

// The running fixture with its current app as a platform script the device knows by ID only.
function scriptDoc() {
  const d = summary('running');
  d.items[0] = { ...d.items[0], id: ID, name: LABEL, kind: 'Script', meta: null };
  d.current = { ...d.current, id: ID, name: LABEL };
  return d;
}

async function go(o = {}) {
  const did = didOf('names');
  const d = o.doc || scriptDoc();
  d.did = did;
  srv.put(did, d);
  if (o.names !== undefined) srv.names = o.names;
  if (o.setup) o.setup();
  const l = link(srv, { did, scope: 'd', w: o.w || 't', names: o.sig === undefined ? true : o.sig });
  const r = await open(B, l.url, {});
  pages.push(r.context);
  await r.page.waitForSelector('.devview', { timeout: 5000 });
  await r.page.waitForTimeout(150);
  return r;
}

describe('names.json on a device link', () => {
  test('a script known by ID shows its name; Technical keeps the label', async () => {
    const r = await go({ names: NAMES });
    const t = await body(r.page);
    assert.ok(t.includes('Contoso - Set time zone'), 'the name is shown');
    const row = await r.page.locator('.items .row', { hasText: 'Contoso - Set time zone' }).first().innerText();
    assert.ok(row.includes(LABEL), 'Technical shows the label with the start of the ID');
    const reads = namesReads();
    assert.equal(reads.length, 1, 'read once');
    assert.equal(webReads().length, 1, 'from trackvice-web, where agents cannot write');
    assert.match(reads[0].url, /sr=b&si=live-dev-1/);
    assert.deepEqual(r.audit.errors, []);
  });
  test('Simple shows the name without the label', async () => {
    const r = await go({ names: NAMES, w: 's' });
    const t = await body(r.page);
    assert.ok(t.includes('Contoso - Set time zone'));
  });
  test('a name with markup is shown as text', async () => {
    const r = await go({ names: { ...NAMES, items: { [ID]: '<img src=x onerror="window.__pwned=1">' }, labels: {} } });
    assert.ok((await body(r.page)).includes('<img src=x onerror="window.__pwned=1">'));
    assert.equal(await r.page.evaluate(() => window.__pwned), undefined);
    assert.equal(await r.page.locator('.devview img').count(), 0);
  });
  test('no file: the label stays and the page works', async () => {
    const r = await go({ names: null });
    assert.ok((await body(r.page)).includes(LABEL));
    assert.equal(namesReads().length, 1);
    assert.ok(await r.page.isVisible('.devview'));
    assert.deepEqual(r.audit.errors, []);
  });
  test('a bad file: the label stays', async () => {
    const r = await go({ names: '{"schema":"trackvice.live.names/9","items":{}}' });
    assert.ok((await body(r.page)).includes(LABEL));
  });
  test('names.json refused (403) does not stop the link', async () => {
    const r = await go({ names: NAMES, setup: () => srv.fail({ on: 'names', status: 403, code: 'AuthenticationFailed', times: 5 }) });
    assert.ok(await r.page.isVisible('.devview'), 'still the device, not "turned off"');
    assert.ok((await body(r.page)).includes(LABEL));
  });
  test('a stopped reader on trackvice-web: refused, the label stays', async () => {
    const r = await go({ names: NAMES, setup: () => srv.webPolicies.delete('live-dev-1') });
    assert.equal(namesReads().length, 1);
    assert.ok((await body(r.page)).includes(LABEL));
    assert.ok(await r.page.isVisible('.devview'));
  });
  test('n stays in the address after the page rewrites it', async () => {
    const r = await go({ names: NAMES });
    await r.page.waitForTimeout(100);
    assert.match(await r.page.evaluate(() => location.hash), /&n=/);
  });
  test('a link without n (made before 2.9.1) never asks for names.json', async () => {
    const r = await go({ names: NAMES, sig: false });
    assert.equal(namesReads().length, 0);
    assert.ok((await body(r.page)).includes(LABEL));
  });
  test('a signature for another blob does not read it', async () => {
    const r = await go({ names: NAMES, sig: 'Yrt7ovAx66W8BX6dFp61fERE5xf7cc/sQI4B+2MUwU4=' });
    assert.equal(namesReads().length, 1);
    assert.ok((await body(r.page)).includes(LABEL), 'Azure refuses it, the label stays');
    assert.ok(await r.page.isVisible('.devview'));
  });
  test('a summary without IDs never asks for names.json', async () => {
    const r = await go({ names: NAMES, doc: summary('running') });
    assert.equal(namesReads().length, 0);
  });
});

describe('names.json on a customer link', () => {
  test('the current item of a tile is named by its label, read with the customer link', async () => {
    const iso = m => new Date(Date.parse('2026-12-10T09:15:00Z') + m * 60000).toISOString().replace(/\.\d{3}Z$/, 'Z');
    const m = { v: '1', sid: sidOf('n1'), n: 'FABRIKAM-PC0001', o: 'Fabrikam', k: 'autopilot', s: 'running', p: '40', c: '5.27.0.1', t0: iso(-40), t1: '-', tn: iso(-0.2), tw: iso(-0.2), l: '600', ph: 'Scripts', cu: LABEL, cd: '-', sg: 'd4.r1', a: '2.9.1', q: '3' };
    for (const k of Object.keys(m)) m[k] = encodeURIComponent(m[k]);
    srv.put(didOf('n1'), '{}', { metadata: m });
    srv.names = NAMES;
    const l = link(srv, { scope: 'c', names: true });
    const r = await open(B, l.url, {});
    pages.push(r.context);
    await r.page.waitForSelector('.custview', { timeout: 5000 });
    await r.page.waitForTimeout(150);
    assert.ok((await body(r.page)).includes('Contoso - Set time zone'));
    const reads = namesReads();
    assert.equal(reads.length, 1);
    assert.equal(webReads().length, 1, 'from trackvice-web');
    assert.match(reads[0].url, /sr=b&si=live-cust-a-1/);
    assert.equal(srv.log.filter(x => /\/trackvice-live\/d\//.test(x.url)).length, 0, 'no summary read for the overview');
  });
});
