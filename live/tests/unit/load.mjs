// Loads the page's pure modules into a VM context, the way build.mjs concatenates them.
import vm from 'node:vm';
import { jsSource } from '../../build.mjs';

export const PURE = ['contract', 'strings', 'util', 'sanitize', 'fragment', 'model', 'names'];
export function load(extra = {}) {
  const ctx = vm.createContext({ atob, btoa, TextDecoder, TextEncoder, Intl, URL, console, Date, Math, JSON, Error, TypeError, Object, Array, Set, Map, Number, String, RegExp, Symbol, ...extra });
  const exportsList = ['CONTRACT', 'RX', 'CAP', 'POLL', 'ENUM', 't', 'fmt', 'clean', 'int', 'intClamp', 'iso', 'jsonDepthOk', 'parseFragment', 'parseParams', 'buildHash', 'storageRoot', 'blobUrl', 'listUrl', 'b64urlDecode',
    'validateSummary', 'namesUrl', 'validateNames', 'applyNames', 'nameRow', 'idLike', 'docNeedsNames', 'deriveDevice', 'parseRow', 'deriveCustomer', 'DocError', 'dur', 'durMin', 'leftText', 'initials', 'jitter', 'median'];
  const code = jsSource(PURE) + '\n;globalThis.__x = {' + exportsList.join(',') + '};';
  vm.runInContext(code, ctx, { filename: 'page.js' });
  return ctx.__x;
}
