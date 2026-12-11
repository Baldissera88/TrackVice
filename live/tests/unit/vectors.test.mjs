import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { createHmac, createHash } from 'node:crypto';
import { sign } from '../fakeblob.mjs';

const V = JSON.parse(readFileSync(new URL('../../contract/vectors.json', import.meta.url), 'utf8'));
const C = JSON.parse(readFileSync(new URL('../../contract/contract.json', import.meta.url), 'utf8'));

test('SAS vectors (the fake server signs like Azure)', () => {
  for (const v of V.sas) assert.equal(sign(v, V.testKey), v.sig, v.name);
});
test('did vectors', () => {
  const salt = Buffer.from(V.did.salt, 'base64url');
  assert.equal(salt.length, 16);
  for (const c of V.did.cases) assert.equal(createHmac('sha256', salt).update(c.source, 'utf8').digest('hex').slice(0, 32), c.did);
});
test('reference vector', () => {
  const h = createHash('sha256').update('ref:' + V.reference.sid).digest();
  let n = h.readUInt32BE(0), out = '';
  for (let i = 0; i < 4; i++) { out += V.reference.alphabet[n % 30]; n = Math.floor(n / 30); }
  assert.equal(out, V.reference.code);
});
test('contract regexes accept the vectors', () => {
  assert.match(V.sas[0].si, new RegExp(C.regex.siDevice));
  assert.match(V.sas[1].si, new RegExp(C.regex.siCustomer));
  assert.ok(V.sas.some(v => v.rsct === C.sasResponseHeaders.rsct && v.rscd === C.sasResponseHeaders.rscd));
  assert.match(V.sas[0].sig, new RegExp(C.regex.sig));
  for (const c of V.did.cases) assert.match(c.did, new RegExp(C.regex.did));
  assert.match(JSON.parse(V.goldenFragment.json).i, new RegExp(C.regex.linkId));
});
