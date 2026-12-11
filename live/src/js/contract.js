/* contract: values from contract/contract.json, injected by build.mjs. */
const CONTRACT = deepFreeze(/*CONTRACT*/{});
const PAGE_VERSION = CONTRACT.pageVersion;
const RX = (() => {
  const o = {};
  for (const k of Object.keys(CONTRACT.regex)) o[k] = new RegExp(CONTRACT.regex[k]);
  o.schemaAccept = new RegExp(CONTRACT.schemaAccept);
  o.schemaMajor = new RegExp(CONTRACT.schemaMajor);
  return Object.freeze(o);
})();
const CAP = CONTRACT.caps;
const POLL = CONTRACT.polling;
const ENUM = (() => {
  const o = {};
  for (const k of Object.keys(CONTRACT.enums)) o[k] = new Set(CONTRACT.enums[k]);
  return Object.freeze(o);
})();

function deepFreeze(o) {
  if (o && typeof o === 'object') { Object.freeze(o); for (const k of Object.keys(o)) deepFreeze(o[k]); }
  return o;
}
