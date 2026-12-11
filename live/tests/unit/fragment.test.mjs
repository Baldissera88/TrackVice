import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { load } from './load.mjs';

const P = load();
const corpus = JSON.parse(readFileSync(new URL('../../contract/fragments.json', import.meta.url), 'utf8'));
const vectors = JSON.parse(readFileSync(new URL('../../contract/vectors.json', import.meta.url), 'utf8'));

test('corpus has at least 40 cases, valid and invalid', () => {
  assert.ok(corpus.length >= 40);
  assert.ok(corpus.some(c => c.valid) && corpus.some(c => !c.valid));
});
for (const c of corpus) {
  test(`fragment: ${c.name} -> ${c.valid ? 'valid' : 'invalid'}`, () => {
    const r = P.parseFragment('#' + c.fragment);
    assert.equal(r.ok, c.valid, JSON.stringify(r.reason));
  });
}
test('golden fragment (2.8 form, with rscd/rsct) decodes to the golden JSON', () => {
  const tok = 'tvl1.' + Buffer.from(vectors.goldenFragment.json).toString('base64url');
  assert.equal(tok.length, vectors.goldenFragment.length);
  const r = P.parseFragment('#' + tok);
  assert.ok(r.ok);
  assert.equal(r.token.did, '3f2a9c0d1e4b5a6978f0e1d2c3b4a596');
  assert.match(r.token.sas.query, new RegExp('sig=' + encodeURIComponent(vectors.sas.find(v => v.name === 'device with rscd/rsct').sig).replace(/[+/]/g, '\\$&') + '$'));
  assert.equal(r.token.sas.query.split('&').map(x => x.split('=')[0]).join(','), 'sv,st,se,sr,si,spr,rscd,rsct,sig');
});
test('rscd/rsct: both or neither, exact values, re-serialised in the contract order', () => {
  const r = P.parseFragment('#' + corpus.find(c => c.name.startsWith('device link with rscd')).fragment);
  assert.ok(r.ok);
  assert.equal(r.token.sas.query.split('&').map(x => x.split('=')[0]).join(','), 'sv,st,se,sr,si,spr,rscd,rsct,sig');
  assert.match(r.token.sas.query, /&rscd=attachment&rsct=application%2Fjson&sig=/);
});
test('viewer parameters: whitelisted values only, round trip keeps the token', () => {
  const tok = corpus[0].fragment;
  const r = P.parseFragment('#' + tok + '&view=t&theme=light&tv=1&d=' + 'a'.repeat(32) + '&f=ts&find=%3Cb%3Ex&reload=1&evil=1&theme=red');
  assert.ok(r.ok);
  assert.equal(r.params.view, 't'); assert.equal(r.params.theme, 'light'); assert.equal(r.params.tv, true);
  assert.equal(r.params.d, null, 'd= only for customer links');
  assert.equal(r.params.find, '<b>x');
  const back = P.buildHash(r.tokenText, r.params);
  assert.ok(back.startsWith('#' + tok + '&'));
  assert.deepEqual(P.parseFragment(back).params, r.params);
});
test('find is capped at 40 and cleaned', () => {
  const r = P.parseFragment('#' + corpus[0].fragment + '&find=' + 'x'.repeat(100));
  assert.ok(r.params.find.length <= 40);
});
test('storage root comes from the page path only', () => {
  const L = (href) => { const u = new URL(href); return { protocol: u.protocol, pathname: u.pathname, origin: u.origin }; };
  assert.equal(P.storageRoot(L('https://contosotrackvice.blob.core.windows.net/trackvice-web/live/index.html?sv=1')), 'https://contosotrackvice.blob.core.windows.net');
  assert.equal(P.storageRoot(L('https://127.0.0.1:10000/devstoreaccount1/trackvice-web/live/index.html')), 'https://127.0.0.1:10000/devstoreaccount1');
  assert.equal(P.storageRoot(L('http://contosotrackvice.blob.core.windows.net/trackvice-web/live/index.html')), null);
  assert.equal(P.storageRoot(L('https://x.example/trackvice/live/index.html')), null);
  assert.equal(P.storageRoot(L('https://x.example/a/b/trackvice-web/live/index.html')), null);
  assert.equal(P.storageRoot(L('https://x.example/trackvice-web/live/index.html.evil')), null);
});
test('blob and list URLs are built from validated parts', () => {
  const r = P.parseFragment('#' + corpus[0].fragment);
  assert.equal(P.blobUrl('https://a.example', r.token, r.token.did), 'https://a.example/trackvice-live/d/3f2a9c0d1e4b5a6978f0e1d2c3b4a596.json?' + r.token.sas.query);
  assert.match(P.listUrl('https://a.example', r.token, 'm/1'), /\?restype=container&comp=list&prefix=d%2F&include=metadata&maxresults=250&marker=m%2F1&sv=/);
});
