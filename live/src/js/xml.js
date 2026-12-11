/* xml: List Blobs answers. The only Trusted Types policy, used only for DOMParser on application/xml. */
let TT_POLICY = null;
function xmlPolicy() {
  if (TT_POLICY) return TT_POLICY;
  const check = str => {
    if (typeof str !== 'string' || str.length > CAP.listBytes) throw new TypeError('xml refused');
    const head = str.replace(/^\uFEFF/, '').slice(0, 64).trimStart();
    if (!(head.startsWith('<?xml') || head.startsWith('<EnumerationResults'))) throw new TypeError('xml refused');
    return str;
  };
  if (window.trustedTypes && window.trustedTypes.createPolicy) TT_POLICY = window.trustedTypes.createPolicy('tvlive-xml', { createHTML: check });
  else TT_POLICY = { createHTML: check };
  return TT_POLICY;
}

// Returns { rows: [{ name, meta }], next } or throws DocError.
function parseListXml(text) {
  if (typeof text !== 'string') throw new DocError('xml');
  if (/<!DOCTYPE|<!ENTITY/i.test(text)) throw new DocError('xml');
  let doc;
  try { doc = new DOMParser().parseFromString(xmlPolicy().createHTML(text), 'application/xml'); } catch (e) { throw new DocError('xml'); }
  if (!doc || doc.getElementsByTagName('parsererror').length || doc.doctype) throw new DocError('xml');
  const root = doc.documentElement;
  if (!root || root.nodeName !== 'EnumerationResults') throw new DocError('xml');
  const rows = [];
  const blobs = root.getElementsByTagName('Blob');
  for (let i = 0; i < blobs.length && i < CAP.listMaxResults; i++) {
    const b = blobs[i];
    const nm = childText(b, 'Name');
    const md = child(b, 'Metadata');
    const meta = Object.create(null);
    if (md) {
      let n = 0;
      for (const m of md.children) {
        if (++n > 40) break;
        const k = m.nodeName;
        if (CONTRACT.metadata.keys.includes(k)) meta[k] = (m.textContent || '').slice(0, 2048);
      }
    }
    rows.push({ name: nm, meta });
  }
  const next = childText(root, 'NextMarker');
  return { rows, next: next && next.length <= 1024 ? next : null };
}
function child(el, name) { for (const c of el.children) if (c.nodeName === name) return c; return null; }
function childText(el, name) { const c = child(el, name); return c ? (c.textContent || '').slice(0, 1024) : ''; }
