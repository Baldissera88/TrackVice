import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { load } from './load.mjs';

const P = load();
const NOW = Date.parse('2026-12-10T09:15:00Z');
// Minimal reading of the fixture XML (the page itself uses DOMParser; that path is covered in the browser tests).
function rowsOf(name) {
  const xml = readFileSync(new URL(`../../fixtures/lists/${name}.xml`, import.meta.url), 'utf8');
  return [...xml.matchAll(/<Blob><Name>([^<]*)<\/Name>.*?<Metadata>(.*?)<\/Metadata><\/Blob>/g)].map(m => {
    const meta = {};
    for (const x of m[2].matchAll(/<(\w+)>([^<]*)<\/\1>/g)) meta[x[1]] = x[2].replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&amp;/g, '&');
    return { name: m[1].replace(/&amp;/g, '&'), meta };
  });
}

test('metadata rows parse; legacy al=1 rows are skipped', () => {
  const raw = rowsOf('contoso');
  const rows = raw.map(r => P.parseRow(r.name, r.meta)).filter(Boolean);
  assert.equal(rows.length, raw.length - 1);
  assert.ok(!rows.some(r => r.name === 'CONTOSO-LT0417-OLD'));
  const r = rows.find(x => x.name === 'CONTOSO-LT0417');
  assert.equal(r.state, 'failed'); assert.equal(r.code, '1603'); assert.equal(r.pct, 82);
  assert.deepEqual(JSON.parse(JSON.stringify(r.segs.map(s => s.state))), ['done', 'done', 'done', 'failed', 'waiting', 'waiting']);
  assert.match(r.todo, /^A fatal error/);
});
test('hostile metadata rows are cleaned or dropped', () => {
  const rows = rowsOf('hostile').map(r => P.parseRow(r.name, r.meta));
  assert.equal(rows[0].name, '<img src=x onerror=window.__pwned=1>');
  assert.equal(rows[0].todo, null, 'bad percent escape is dropped');
  assert.ok(!/\u202E/.test(rows[0].profile));
  assert.equal(rows[1].name.length, 63); assert.equal(rows[1].kind, 'none'); assert.equal(rows[1].state, 'running'); assert.equal(rows[1].pct, 0); assert.equal(rows[1].left, null);
  assert.equal(rows[2], null, 'name outside d/<did>.json');
  assert.equal(rows[3], null, 'unknown metadata version');
  assert.equal(rows[4], null, 'no times');
});
test('customer statistics: groups, today, 7 days', () => {
  const rows = rowsOf('contoso').map(r => P.parseRow(r.name, r.meta)).filter(Boolean);
  const dc = P.deriveCustomer(rows, NOW);
  assert.deepEqual(JSON.parse(JSON.stringify(dc.att.map(a => a.r.name))), ['CONTOSO-LT0417', 'CONTOSO-PC181', 'CONTOSO-LT0429']);
  assert.equal(dc.dep[0].r.name, 'CONTOSO-LT0441', 'closest to done first');
  assert.equal(dc.dep.length, 7);
  assert.equal(dc.dep.find(x => x.r.name === 'CONTOSO-LT0452').still, true, 'writes go on, no change for 15 min');
  assert.equal(dc.dep.filter(x => x.still).length, 1);
  assert.equal(dc.idle.length, 1);
  assert.equal(dc.finishedToday, 11); assert.equal(dc.failedToday, 2);
  assert.ok(dc.rate > 80 && dc.rate < 100);
  assert.ok(dc.medianToday > 30 * 60 && dc.medianToday < 60 * 60);
});
