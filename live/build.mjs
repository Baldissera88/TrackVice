// Builds TrackVice.live.html from src/: one inline <style>, one inline <script> (a single IIFE), CSP hashes.
// Deterministic: same input, same bytes. No dependencies. Usage: node live/build.mjs [--check]
import { readFileSync, writeFileSync, existsSync } from 'node:fs';
import { createHash } from 'node:crypto';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = dirname(fileURLToPath(import.meta.url));
const rd = p => readFileSync(join(here, p), 'utf8').replace(/\r\n/g, '\n');
export const CSS_FILES = ['tokens', 'components', 'layout', 'states'];
export const JS_FILES = ['guard', 'contract', 'strings', 'util', 'sanitize', 'fragment', 'net', 'model', 'names', 'xml', 'ring', 'device', 'customer', 'states', 'a11y', 'main'];

export function contract() { return JSON.parse(rd('contract/contract.json')); }

// The version comes from contract.json; when src/AssemblyInfo.cs is 2.8 or newer it must match it.
export function version() {
  const c = contract();
  const asm = join(here, '..', 'src', 'AssemblyInfo.cs');
  if (existsSync(asm)) {
    const m = /AssemblyInformationalVersion\("([0-9.]+)"\)/.exec(readFileSync(asm, 'utf8'));
    if (m) {
      const [a, b] = m[1].split('.').map(Number);
      if ((a > 2 || (a === 2 && b >= 8)) && m[1] !== c.pageVersion) throw new Error(`contract pageVersion ${c.pageVersion} differs from AssemblyInfo ${m[1]}`);
    }
  }
  return c.pageVersion;
}

export function jsSource(files = JS_FILES) {
  const c = JSON.stringify(contract());
  return files.map(f => rd(`src/js/${f}.js`).replace('/*CONTRACT*/{}', c)).join('\n');
}
function minifyCss(css) {
  return css.replace(/\/\*[\s\S]*?\*\//g, '').replace(/\s*\n\s*/g, '\n').replace(/\n+/g, '\n').trim();
}
function stripJs(js) {
  // Only whole-line comments and leading indentation; nothing that could change meaning.
  return js.split('\n').filter(l => !/^\s*\/\/[^\n]*$/.test(l) && !/^\s*\/\*[^\n]*\*\/\s*$/.test(l)).map(l => l.replace(/^\s+/, '')).filter(l => l.length).join('\n');
}
const sha = s => "'sha256-" + createHash('sha256').update(s, 'utf8').digest('base64') + "'";

export function build() {
  const css = minifyCss(CSS_FILES.map(f => rd(`src/css/${f}.css`)).join('\n'));
  const js = "(function () {\n'use strict';\n" + stripJs(jsSource()) + '\n})();';
  if (js.includes('</script') || css.includes('</style')) throw new Error('closing tag inside inline code');
  const csp = `default-src 'none'; script-src ${sha(js)}; style-src ${sha(css)}; img-src data:; connect-src 'self'; base-uri 'none'; form-action 'none'; require-trusted-types-for 'script'; trusted-types tvlive-xml`;
  const html = rd('src/index.html')
    .replace('{{CSP}}', csp).replace('{{VERSION}}', version())
    .replace('/*CSS*/', () => css).replace('/*JS*/', () => js);
  return { html, css, js, csp };
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const out = join(here, 'TrackVice.live.html');
  const { html } = build();
  if (process.argv.includes('--check')) {
    const cur = existsSync(out) ? readFileSync(out, 'utf8') : '';
    if (cur !== html) { console.error('TrackVice.live.html is not up to date: run node live/build.mjs'); process.exit(1); }
    console.log('TrackVice.live.html is up to date');
  } else {
    writeFileSync(out, html);
    console.log(`TrackVice.live.html ${html.length} bytes`);
  }
}
