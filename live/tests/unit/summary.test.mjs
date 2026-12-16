import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync, readdirSync } from 'node:fs';
import { load } from './load.mjs';
import { validate } from './schema-lite.mjs';

const P = load();
const dir = new URL('../../fixtures/summaries/', import.meta.url);
const schema = JSON.parse(readFileSync(new URL('../../contract/summary.schema.json', import.meta.url), 'utf8'));
const files = readdirSync(dir).filter(f => f.endsWith('.json'));
const text = f => readFileSync(new URL(f, dir), 'utf8');
const valid = files.filter(f => !f.startsWith('hostile-'));
const NOW = Date.parse('2026-12-10T09:15:00Z');

test('at least 12 valid fixtures and the hostile set', () => {
  assert.ok(valid.length >= 12, String(valid.length));
  for (const h of ['hostile-xss', 'hostile-numbers', 'hostile-wrongdid', 'hostile-newer', 'hostile-depth']) assert.ok(files.includes(h + '.json'), h);
});
for (const f of valid) {
  test(`schema: ${f} matches summary.schema.json`, () => {
    const doc = JSON.parse(text(f));
    if (f === 'minor-version.json') { delete doc.futureField; doc.schema = 'trackvice.live/1'; }
    assert.deepEqual(validate(schema, doc), []);
  });
  test(`page validator accepts ${f}`, () => {
    const raw = JSON.parse(text(f));
    const d = P.validateSummary(text(f), raw.did);
    assert.equal(d.did, raw.did);
    assert.ok(Object.isFrozen(d));
  });
}
const GOLDEN = new URL('../../../tests/live/golden/', import.meta.url);
const goldens = (() => { try { return readdirSync(GOLDEN).filter(x => x.endsWith('.json')); } catch (e) { return []; } })();
test('TrackVice writer goldens exist (tests/live/golden)', () => {
  assert.ok(goldens.length > 0, 'no goldens from the C# writer: run its tests with --write-golden');
});
for (const f of goldens) {
  test(`golden ${f}: matches the schema and the page reads it`, () => {
    const text2 = readFileSync(new URL(f, GOLDEN), 'utf8');
    const doc = JSON.parse(text2);
    assert.deepEqual(validate(schema, doc), [], f);
    const d = P.validateSummary(text2, doc.did);
    assert.equal(d.progress.pct, doc.progress.pct);
    assert.equal(d.phases.length, doc.phases.length);
    assert.equal(d.items.length, doc.items.length, 'no item dropped by the page validator');
    assert.equal(d.findings.length, doc.findings.length);
  });
}
test('wrong did, newer schema, bad schema, depth are refused', () => {
  const kind = (f, did) => { try { P.validateSummary(text(f), did); return 'accepted'; } catch (e) { return e.kind; } };
  assert.equal(kind('hostile-wrongdid.json', JSON.parse(text('running.json')).did.replace(/^./, 'f')), 'did');
  const nw = JSON.parse(text('hostile-newer.json'));
  assert.equal(kind('hostile-newer.json', nw.did), 'newer');
  assert.equal(kind('hostile-badschema.json', JSON.parse(text('hostile-badschema.json')).did), 'schema');
  assert.equal(kind('hostile-depth.json', 'x'), 'depth');
  assert.throws(() => P.validateSummary('[]', 'x'));
  assert.throws(() => P.validateSummary('not json', 'x'));
});
test('hostile strings are kept as cleaned, capped text', () => {
  const raw = JSON.parse(text('hostile-xss.json'));
  const d = P.validateSummary(text('hostile-xss.json'), raw.did);
  assert.equal(d.device, '<script>window.__pwned=1</script>CONTOSO');
  assert.ok(!/[\u202A-\u202E\u200B\u0000\u0007]/.test(d.os));
  assert.equal(d.user, '…@…');
  assert.ok(d.items.every(i => i.name.length <= 120 && (i.meta || '').length <= 80));
  assert.ok(!d.items.some(i => i.id === '__proto__'));
  assert.equal(d.items.find(i => i.name.startsWith('AAAA')).state, 'unknown');
  assert.equal(d.items.find(i => i.name.startsWith('AAAA')).kind, 'Other');
  assert.equal(d.items.find(i => i.name.startsWith('AAAA')).pct, null);
  assert.ok(!Object.keys(d.folded).includes('__proto__'));
  assert.ok(d.reference.length <= 24);
});
test('hostile numbers are clamped or dropped, never NaN', () => {
  const raw = JSON.parse(text('hostile-numbers.json'));
  const d = P.validateSummary(text('hostile-numbers.json'), raw.did);
  assert.equal(d.progress.pct, 100); assert.equal(d.progress.total, 0); assert.equal(d.progress.done, 0); assert.equal(d.progress.skipped, 100000);
  assert.equal(d.eta, null);
  assert.equal(d.started, null); assert.equal(d.ended, null);
  assert.equal(d.kind, 'none'); assert.equal(d.state, 'running');
  assert.deepEqual([...d.phases], []); assert.deepEqual([...d.items], []); assert.deepEqual([...d.uploads], []);
  assert.equal(d.refreshHintSec, 10); assert.equal(d.restarts, 100); assert.equal(d.seq, 1);
  assert.deepEqual([...d.activity.done], [10000, 0, 0]);
  assert.equal(d.privacy.user, 'hide'); assert.equal(d.user, null);
});
test('details off hides "what happened"', () => {
  const raw = JSON.parse(text('privacy-full.json'));
  raw.findings[0].happened = 'secret detail';
  const d = P.validateSummary(JSON.stringify(raw), raw.did);
  assert.equal(d.findings[0].happened, null);
  assert.equal(d.user, 'Anna Lindqvist');
});
test('a minor version with unknown fields is read', () => {
  const raw = JSON.parse(text('minor-version.json'));
  const d = P.validateSummary(text('minor-version.json'), raw.did);
  assert.equal(d.schema, 'trackvice.live/1.3');
  assert.equal(d.futureField, undefined);
});
test('quiet (no writes) vs no change (writes go on, nothing changes)', () => {
  const st = JSON.parse(text('stale.json'));
  const d = P.validateSummary(text('stale.json'), st.did);
  assert.equal(P.deriveDevice(d, NOW).mode, 'stale');
  assert.equal(P.deriveDevice(d, NOW, 0, NOW - 30000).mode, 'running', 'a fresh Last-Modified means the PC writes');
  assert.equal(P.deriveDevice(d, NOW - 5 * 60000).mode, 'running');
  const b = P.validateSummary(text('busy-nochange.json'), JSON.parse(text('busy-nochange.json')).did);
  const dv = P.deriveDevice(b, NOW);
  assert.equal(dv.mode, 'running'); assert.equal(dv.noChange, true); assert.ok(dv.stillSec >= 14 * 60);
  const r = P.validateSummary(text('restarting.json'), JSON.parse(text('restarting.json')).did);
  assert.equal(P.deriveDevice(r, NOW + 5 * 60000).mode, 'restarting', '2 x typical 180 s is 6 min, under the 10 min floor');
  assert.equal(P.deriveDevice(r, NOW + 12 * 60000).mode, 'stale');
  assert.equal(P.deriveDevice(r, NOW + 12 * 60000).noChange, false);
  const f = P.validateSummary(text('failed.json'), JSON.parse(text('failed.json')).did);
  assert.equal(P.deriveDevice(f, NOW + 3600000).mode, 'failed', 'finished never goes stale');
});
test('3.0.1 chip: read from a new agent, absent from an old one, cleaned and capped', () => {
  const doc = JSON.parse(text('verdict-chip.json'));
  const d = P.validateSummary(JSON.stringify(doc), doc.did);
  assert.equal(d.items.find(i => i.name === 'Microsoft 365 Apps for enterprise').chip, 'Installed · Intune waiting');
  assert.equal(d.items.find(i => i.name === 'Contoso Timesheet').chip, null);
  const old = JSON.parse(text('running.json'));
  const o = P.validateSummary(JSON.stringify(old), old.did);
  assert.ok(o.items.every(i => i.chip === null));
  doc.items[0].chip = '\u202E<b>' + 'x'.repeat(200);
  const h = P.validateSummary(JSON.stringify(doc), doc.did);
  assert.ok(h.items[0].chip.length <= 40 && !/\u202E/.test(h.items[0].chip));
});
