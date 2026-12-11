import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';
import { createHash } from 'node:crypto';
import { build } from '../../build.mjs';

const b = build();
const committed = readFileSync(new URL('../../TrackVice.live.html', import.meta.url), 'utf8');

test('the committed page equals a fresh build (deterministic)', () => {
  assert.equal(build().html, b.html);
  assert.equal(committed, b.html, 'run node live/build.mjs');
});
test('size budget: <= 220 KB raw, <= 60 KB gzip', () => {
  assert.ok(Buffer.byteLength(b.html) <= 220 * 1024, String(Buffer.byteLength(b.html)));
  assert.ok(gzipSync(b.html, { level: 9 }).length <= 60 * 1024, String(gzipSync(b.html, { level: 9 }).length));
});
test('head order and CSP exactly as specified, hashes match the inline code', () => {
  const h = b.html;
  assert.match(h, /^<!DOCTYPE html>\n<html lang="en">\n<head>\n<meta charset="utf-8">\n<meta http-equiv="Content-Security-Policy" content="/);
  const csp = /content="(default-src[^"]+)"/.exec(h)[1];
  const style = /<style>([\s\S]*?)<\/style>/.exec(h)[1], script = /<script>([\s\S]*?)<\/script>/.exec(h)[1];
  const sha = s => "'sha256-" + createHash('sha256').update(s, 'utf8').digest('base64') + "'";
  assert.equal(csp, `default-src 'none'; script-src ${sha(script)}; style-src ${sha(style)}; img-src data:; connect-src 'self'; base-uri 'none'; form-action 'none'; require-trusted-types-for 'script'; trusted-types tvlive-xml`);
  assert.ok(h.indexOf('<meta name="referrer" content="no-referrer">') > h.indexOf('Content-Security-Policy'));
  assert.equal(/<meta name="tv-page" content="([^"]+)">/.exec(h)[1], JSON.parse(readFileSync(new URL("../../contract/contract.json", import.meta.url), "utf8")).pageVersion);
  assert.match(h, /<meta name="robots" content="noindex, nofollow, noarchive">/);
  assert.equal((h.match(/<script/g) || []).length, 1);
  assert.equal((h.match(/<style/g) || []).length, 1);
});
test('no URLs, no forbidden APIs, no inline handlers', () => {
  const h = b.html;
  assert.ok(!/https?:\/\//.test(h), 'no http(s):// in the page');
  for (const tok of ['innerHTML', 'outerHTML', 'insertAdjacentHTML', 'document.write', 'eval(', 'new Function', 'localStorage', 'sessionStorage', 'indexedDB', 'document.cookie', 'window.name', 'postMessage', 'BroadcastChannel', 'serviceWorker', "setAttribute('style'", 'style="', 'onerror=', 'onclick=', 'onload=', 'console.log'])
    assert.ok(!h.includes(tok), tok);
  assert.ok(!/setTimeout\(\s*['"`]/.test(h), 'string setTimeout');
  assert.ok(!/[\u2028\u2029]/.test(b.js), 'no raw line separators');
});
test('first statement of the script is the frame check', () => {
  assert.match(b.js, /^\(function \(\) \{\n'use strict';\nif \(window\.top !== window\.self\) \{/);
});
