import test from 'node:test';
import assert from 'node:assert/strict';
import { load } from './load.mjs';
const P = load();
const U = (...c) => String.fromCodePoint(...c);

test('clean removes controls, bidi, zero-width and line separators', () => {
  assert.equal(P.clean('a' + U(0x202E) + 'b' + U(0x200B) + 'c' + U(0) + U(7) + U(0x2028) + 'd' + U(0x2066) + U(0xFEFF)), 'abc d');
  assert.equal(P.clean('  x\n\ty  '), 'x y');
});
test('clean replaces e-mail-like tokens', () => {
  assert.equal(P.clean('mail anna.lind@contoso.com now'), 'mail …@… now');
  assert.equal(P.clean('a@b'), 'a@b');
});
test('clean caps with an ellipsis that counts, never splitting a surrogate pair', () => {
  assert.equal(P.clean('abcdefghij', 5), 'abcd…');
  assert.equal(P.clean('abcdefghij', 10), 'abcdefghij');
  const s = P.clean('abc' + U(0x1F600) + 'def', 5);
  assert.ok(s.length <= 5);
  const last = s.charCodeAt(s.length - 2); assert.ok(!(last >= 0xD800 && last <= 0xDBFF));
  assert.equal(P.clean(U(0xD800) + 'x'), U(0xFFFD) + 'x');
});
test('clean keeps markup as plain text (rendering is text-only)', () => {
  assert.equal(P.clean('<script>x</script>'), '<script>x</script>');
});
test('clean refuses non-strings', () => {
  for (const v of [null, undefined, 5, {}, [], true]) assert.equal(P.clean(v), null);
});
test('iso accepts only UTC seconds in 2000..2100 and real dates', () => {
  assert.equal(P.iso('2026-12-10T09:15:00Z'), Date.UTC(2026, 11, 10, 9, 15));
  for (const v of ['2026-12-10T09:15:00.000Z', '2026-12-10T09:15:00+01:00', '2026-02-31T00:00:00Z', '1999-12-31T23:59:59Z', '2101-01-01T00:00:00Z', '2026-13-01T00:00:00Z', 'x', 5, null])
    assert.equal(P.iso(v), null, String(v));
});
test('int and intClamp', () => {
  assert.equal(P.int(5, 0, 10), 5); assert.equal(P.int(5.5, 0, 10), null); assert.equal(P.int(11, 0, 10), null); assert.equal(P.int('5', 0, 10), null);
  assert.equal(P.intClamp(1e308, 0, 100, 0), 100); assert.equal(P.intClamp(-3, 0, 100, 0), 0); assert.equal(P.intClamp(NaN, 0, 100, 7), 7);
});
test('JSON depth pre-check', () => {
  assert.ok(P.jsonDepthOk('{"a":[1,{"b":2}]}', 8));
  assert.ok(!P.jsonDepthOk('['.repeat(9) + ']'.repeat(9), 8));
  assert.ok(P.jsonDepthOk('{"a":"[[[[[[[[[[[["}', 8), 'brackets in strings do not count');
  assert.ok(P.jsonDepthOk('{"a":"\\"[[[[[[[[[[[["}', 8), 'escaped quotes');
});
test('strings: plurals and formatting', () => {
  assert.equal(P.t('itemsN', { n: 1 }), '1 item');
  assert.equal(P.t('itemsN', { n: 3 }), '3 items');
  assert.equal(P.t('aAttention', { n: 2 }), '2 devices need attention.');
  assert.equal(P.t('findingsMeta', { e: 0, w: 1, i: 1 }), '1 warning · 1 note');
  assert.equal(P.dur(48), '48 s'); assert.equal(P.dur(130), '2 min 10 s'); assert.equal(P.dur(960), '16 min'); assert.equal(P.dur(3840), '1 h 04 min'); assert.equal(P.dur(3 * 86400), '3 days');
  assert.equal(P.leftText(90), 'Almost done'); assert.equal(P.leftText(540), 'About 9 min left'); assert.equal(P.leftText(4200), 'About 1 h 10 min left');
  assert.equal(P.initials('Contoso Timesheet'), 'CT'); assert.equal(P.initials('<script>'), 'SC'); assert.equal(P.initials(''), '·');
});
