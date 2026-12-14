// names.json (2.9.1): the link's access to it, validation of hostile files, and names put on a summary.
import test from 'node:test';
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { load } from './load.mjs';
import { sasQuery, fragment, namesSig } from '../fakeblob.mjs';

const P = load();
const DID = '3f2a9c0d1e4b5a6978f0e1d2c3b4a596';
const SCRIPT = 'bd9d626e-1a2b-4c3d-8e4f-5a6b7c8d9e0f';
const st = '2026-12-10T08:30:00Z', se = '2026-12-11T08:45:00Z';
const itemId = key => createHash('sha256').update(key, 'utf8').digest('hex').slice(0, 12);
const qd = sasQuery({ st, se, si: 'live-dev-1', sr: 'b', did: DID });
const qc = sasQuery({ st, se: '2026-12-17T08:45:00Z', si: 'live-cust-a-1', sr: 'c' });
const sig = namesSig({ st, se, si: 'live-dev-1' });
const dev = (o = {}) => fragment({ s: 'd', i: 'K3F7QW', b: `d/${DID}.json`, q: qd, w: 's', ...o });
const ROOT = 'https://contosotrackvice.blob.core.windows.net';

const sigC = namesSig({ st, se: '2026-12-17T08:45:00Z', si: 'live-cust-a-1' });
const N = v => '&n=' + encodeURIComponent(v);

test('n is a viewer parameter after the token, on device and customer links', () => {
  const r = P.parseFragment('#' + dev() + N(sig));
  assert.ok(r.ok, JSON.stringify(r.reason));
  assert.equal(r.params.n, sig);
  assert.equal(P.parseFragment('#' + dev()).params.n, null, 'links from before 2.9.1 have none');
  assert.equal(P.parseFragment('#' + fragment({ s: 'c', i: 'M4PQ2Z', q: qc }) + N(sigC)).params.n, sigC);
});
test('n in the token is refused, as a page before 2.9.1 refuses it; a bad n parameter is left out', () => {
  assert.equal(P.parseFragment('#' + dev({ n: sig })).ok, false);
  for (const bad of ['', 'x', sig.slice(1), 'https://evil.example/', '42']) {
    const r = P.parseFragment('#' + dev() + N(bad));
    assert.ok(r.ok, bad);
    assert.equal(r.params.n, null, bad);
  }
});
test('n stays in the address when the page rewrites it', () => {
  const r = P.parseFragment('#' + dev() + N(sig) + '&theme=light');
  const h = P.buildHash(r.tokenText, r.params);
  assert.equal(P.parseFragment(h).params.n, sig);
  assert.equal(P.buildHash(r.tokenText, { ...r.params, n: null }).includes('n='), false);
});
test('names URL: trackvice-web/live/names.json with n in place of sig and sr=b; without n there is none', () => {
  const d = P.parseFragment('#' + dev()).token;
  const u = P.namesUrl(ROOT, d, sig);
  assert.ok(u.startsWith(ROOT + '/trackvice-web/live/names.json?sv=2022-11-02&'), u);
  assert.ok(u.endsWith('&sig=' + encodeURIComponent(sig)));
  assert.ok(!u.includes(encodeURIComponent(d.sas.query.split('sig=')[1])), 'not the summary signature');
  assert.equal(u.split('?')[1].split('&').map(x => x.split('=')[0]).join(','), 'sv,st,se,sr,si,spr,rscd,rsct,sig');
  const c = P.parseFragment('#' + fragment({ s: 'c', i: 'M4PQ2Z', q: qc })).token;
  const uc = P.namesUrl(ROOT, c, sigC);
  assert.ok(uc.includes('&sr=b&si=live-cust-a-1&'), 'a customer link reads the one blob, sr=b: ' + uc);
  assert.ok(!uc.includes('/trackvice-live/'));
  assert.equal(P.namesUrl(ROOT, c, null), null, 'a customer link without n reads nothing');
  assert.equal(P.namesUrl(ROOT, d, null), null);
  assert.equal(P.namesUrl(ROOT, d, 'abc'), null);
  assert.equal(P.namesUrl(null, d, sig), null);
});

const good = () => ({ schema: 'trackvice.live.names/1', written: '2026-12-10T09:00:00Z', items: { [itemId('script:' + SCRIPT)]: 'Contoso - Set time zone' }, labels: { 'Platform script bd9d626e': 'Contoso - Set time zone', 'Remediation 3d8b4e5f': 'Clear the Teams cache' } });

test('a good file gives the names', () => {
  const n = P.validateNames(JSON.stringify(good()));
  assert.ok(n);
  assert.equal(n.items.get(itemId('script:' + SCRIPT)), 'Contoso - Set time zone');
  assert.equal(n.labels.get('Remediation 3d8b4e5f'), 'Clear the Teams cache');
  assert.ok(P.validateNames(JSON.stringify({ ...good(), schema: 'trackvice.live.names/1.2' })), 'a minor version is read');
});
test('a bad file gives nothing, and the page shows the IDs', () => {
  for (const t of [null, '', 'not json', '[]', '{}', JSON.stringify({ ...good(), schema: 'trackvice.live/1' }), JSON.stringify({ ...good(), schema: 'trackvice.live.names/2' }),
    JSON.stringify({ schema: 'trackvice.live.names/1', items: {}, labels: {} }), JSON.stringify({ schema: 'trackvice.live.names/1', items: { a: { b: { c: { d: 1 } } } } }),
    'x'.repeat(200000)]) assert.equal(P.validateNames(t), null, String(t).slice(0, 40));
});
test('hostile entries are left out or cleaned; markup stays text', () => {
  const o = good();
  o.items['not-an-id'] = 'X';
  o.items[itemId('a')] = 42;
  o.items[itemId('b')] = '<img src=x onerror=alert(1)>';
  o.items[itemId('c')] = 'A‮evil\u0000';
  o.items[itemId('d')] = 'y'.repeat(500);
  o.labels['x'.repeat(500)] = 'long label';
  o.labels['bad\u0007label'] = 'control';
  const text = JSON.stringify(o).replace('{"schema"', '{"__proto__":{"polluted":1},"schema"');
  const n = P.validateNames(text);
  assert.ok(n);
  assert.equal(n.items.has('not-an-id'), false);
  assert.equal(n.items.has(itemId('a')), false, 'not a string');
  assert.equal(n.items.get(itemId('b')), '<img src=x onerror=alert(1)>', 'kept as text; the page only sets text');
  assert.ok(!/[‮\u0000]/.test(n.items.get(itemId('c'))));
  assert.ok(n.items.get(itemId('d')).length <= 120);
  assert.equal(n.labels.has('x'.repeat(500)), false);
  assert.equal(n.labels.has('bad\u0007label'), false);
  assert.equal(({}).polluted, undefined);
});
test('at most maxEntries names are taken', () => {
  const o = { schema: 'trackvice.live.names/1', items: {}, labels: {} };
  for (let i = 0; i < 2100; i++) o.items[itemId('k' + i)] = 'n' + i;
  const n = P.validateNames(JSON.stringify(o));
  assert.equal(n.items.size, 2000);
});

function doc() {
  const id = itemId('script:' + SCRIPT);
  return Object.freeze({
    sid: 'a'.repeat(32), seq: 3,
    items: Object.freeze([Object.freeze({ id, name: 'Platform script bd9d626e', kind: 'Script', meta: null }), Object.freeze({ id: itemId('x'), name: 'Contoso VPN', kind: 'Win32 app', meta: null }), Object.freeze({ id: itemId('r'), name: 'Remediation 3d8b4e5f', kind: 'Other', meta: null })]),
    current: Object.freeze({ id, name: 'Platform script bd9d626e', state: 'installing' }),
    recentDone: Object.freeze([Object.freeze({ name: 'Remediation 3d8b4e5f', ended: 1 }), Object.freeze({ name: 'Contoso VPN', ended: 2 })]),
    findings: Object.freeze([Object.freeze({ item: id, title: 'Platform script bd9d626e failed', severity: 'error' }), Object.freeze({ item: null, title: 'The device restarted once', severity: 'info' })]),
  });
}
test('names go on items, the current item, recent items and finding titles; the label stays as was', () => {
  const d = doc();
  const n = P.validateNames(JSON.stringify(good()));
  const out = P.applyNames(d, n);
  assert.equal(out.items[0].name, 'Contoso - Set time zone');
  assert.equal(out.items[0].was, 'Platform script bd9d626e');
  assert.equal(out.items[1], d.items[1], 'an item with a name of its own is untouched');
  assert.equal(out.items[2].name, 'Clear the Teams cache', 'by label');
  assert.equal(out.current.name, 'Contoso - Set time zone');
  assert.equal(out.recentDone[0].name, 'Clear the Teams cache');
  assert.equal(out.findings[0].title, 'Contoso - Set time zone failed');
  assert.equal(out.findings[1], d.findings[1]);
  assert.equal(d.items[0].name, 'Platform script bd9d626e', 'the summary itself is not changed');
  assert.ok(Object.isFrozen(out) && Object.isFrozen(out.items[0]));
  assert.equal(P.applyNames(d, null), d);
  assert.equal(P.applyNames(null, n), null);
  const none = P.validateNames(JSON.stringify({ schema: 'trackvice.live.names/1', labels: { 'Something else': 'X' } }));
  assert.equal(P.applyNames(d, none), d, 'nothing to name: the same summary');
});
test('a customer row gets the name of its current item by label', () => {
  const n = P.validateNames(JSON.stringify(good()));
  const row = Object.freeze({ did: DID, cur: 'Platform script bd9d626e' });
  assert.equal(P.nameRow(row, n).cur, 'Contoso - Set time zone');
  const other = Object.freeze({ did: DID, cur: 'Contoso Timesheet' });
  assert.equal(P.nameRow(other, n), other);
  assert.equal(P.nameRow(row, null), row);
});
test('names are only asked for when something shows an ID', () => {
  assert.ok(P.idLike('Platform script bd9d626e'));
  assert.ok(P.idLike('Remediation 3d8b4e5f'));
  assert.ok(P.idLike('intune:1b6f2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d'));
  for (const s of ['Contoso Timesheet', 'Security Update KB5030560', 'AAAAAAAAAAAA', 'Partition Disk 0 - UEFI', '', null]) assert.equal(P.idLike(s), false, String(s));
  assert.ok(P.docNeedsNames(doc()));
  assert.equal(P.docNeedsNames({ items: [{ name: 'Contoso VPN' }], current: null, recentDone: [] }), false);
  assert.equal(P.docNeedsNames(null), false);
});
