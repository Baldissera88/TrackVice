/* names: names.json from TrackVice (2.9.1), the names of scripts, remediations and apps a device only knows by ID.
   Untrusted like a summary: checked, capped, text only. Missing or bad, the page shows what the summary says. */
const NAMES = CONTRACT.names;
const RX_NAMES_SCHEMA = new RegExp(NAMES.schemaAccept);

// The URL of names.json with the link's own access: a customer link reads the container; a device link has a
// signature of its own for this one blob (n), else null.
function namesUrl(root, token) {
  if (!token || !root) return null;
  let q = token.sas.query;
  if (token.scope === 'd') {
    if (!token.namesSig) return null;
    q = q.split('&').map(p => p.startsWith('sig=') ? 'sig=' + encodeURIComponent(token.namesSig) : p).join('&');
  }
  return root + '/' + encodeURIComponent(CONTRACT.containers.live) + '/' + NAMES.blob + '?' + q;
}

// A name that carries an ID: a word of 8 lowercase hex digits (the label a device gives a script or remediation), a
// GUID, or an item key. Only then is names.json read, so a page without such names never asks for it.
const RX_ID_LIKE = /(^|[\s:])[0-9a-f]{8}($|[\s-])/;
function idLike(name) { return typeof name === 'string' && RX_ID_LIKE.test(name); }
function docNeedsNames(doc) {
  return !!doc && (doc.items.some(i => idLike(i.name)) || (!!doc.current && idLike(doc.current.name)) || doc.recentDone.some(r => idLike(r.name)));
}

// { items: Map(itemId -> name), labels: Map(label -> name) }, or null when the file is not one.
function validateNames(text) {
  if (typeof text !== 'string' || text.length > NAMES.maxBytes || !jsonDepthOk(text, 3)) return null;
  let o;
  try { o = JSON.parse(text); } catch (e) { return null; }
  if (!isObj(o)) return null;
  const schema = own(o, 'schema');
  if (typeof schema !== 'string' || !RX_NAMES_SCHEMA.test(schema)) return null;
  const items = new Map(), labels = new Map();
  let n = 0;
  const it = own(o, 'items');
  if (isObj(it)) {
    for (const k of Object.keys(it)) {
      if (n >= NAMES.maxEntries) break;
      if (!RX.itemId.test(k)) continue;
      const v = clean(it[k], CAP.itemName);
      if (v) { items.set(k, v); n++; }
    }
  }
  const lb = own(o, 'labels');
  if (isObj(lb)) {
    for (const k of Object.keys(lb)) {
      if (n >= NAMES.maxEntries) break;
      if (k.length > CAP.itemName || clean(k, CAP.itemName) !== k) continue;
      const v = clean(lb[k], CAP.itemName);
      if (v) { labels.set(k, v); n++; }
    }
  }
  if (!items.size && !labels.size) return null;
  return Object.freeze({ items, labels });
}

// The summary with the names put on items that carry only their ID: items by their ID, the current item, recent
// items and finding titles by the label the device gave them. The label stays on the item as `was`.
function applyNames(doc, names) {
  if (!doc || !names) return doc;
  const renamed = new Map();
  let changed = false;
  const items = doc.items.map(it => {
    const n = names.items.get(it.id) || names.labels.get(it.name);
    if (!n || n === it.name) return it;
    renamed.set(it.name, n);
    changed = true;
    return Object.freeze(Object.assign({}, it, { name: n, was: it.name }));
  });
  const pick = (id, label) => (id && names.items.get(id)) || names.labels.get(label) || renamed.get(label) || null;
  let current = doc.current;
  if (current) {
    const n = pick(current.id, current.name);
    if (n && n !== current.name) { current = Object.freeze(Object.assign({}, current, { name: clean(n, CAP.currentName) || current.name })); changed = true; }
  }
  const recentDone = doc.recentDone.map(r => {
    const n = pick(null, r.name);
    if (!n || n === r.name) return r;
    changed = true;
    return Object.freeze(Object.assign({}, r, { name: clean(n, CAP.recentName) || r.name }));
  });
  const byId = new Map(doc.items.map(i => [i.id, i.name]));
  const findings = doc.findings.map(f => {
    const old = f.item ? byId.get(f.item) : null;
    const n = old ? renamed.get(old) : null;
    if (!n || !f.title.includes(old)) return f;
    changed = true;
    return Object.freeze(Object.assign({}, f, { title: clean(f.title.split(old).join(n), CAP.findingTitle) || f.title }));
  });
  if (!changed) return doc;
  return Object.freeze(Object.assign({}, doc, { items: Object.freeze(items), current, recentDone: Object.freeze(recentDone), findings: Object.freeze(findings) }));
}

// A row of the customer list with the current item named, by its label.
function nameRow(row, names) {
  if (!row || !names || !row.cur) return row;
  const n = names.labels.get(row.cur);
  if (!n || n === row.cur) return row;
  return Object.freeze(Object.assign({}, row, { cur: clean(n, CONTRACT.metadata.caps.cu) || row.cur }));
}
