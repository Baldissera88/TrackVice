/* customer: all devices of one customer, from List Blobs metadata. Tiles are keyed by did and patched in place. */
const TV_MAX_TILES = 8;
const FIN_SHOWN = 10;
const MAX_TILES = 400; // more than this: the last tile says how many more; search finds any device

function CustomerView(app) {
  const root = h('div', { class: 'custview' });
  const h1 = h('h1', { attrs: { id: 'h-main' } });
  const meta = h('span', { class: 'meta' });
  const head = h('div', { class: 'head' }, h1, meta);
  const stats = h('section', { class: 'stats', attrs: { 'aria-label': t('stTip') } });
  const attN = h('span', { class: 'n' }), depN = h('span', { class: 'n' }), finN = h('span', { class: 'n' });
  const attGrid = h('div', { class: 'grid att-grid' });
  const attSec = h('section', { attrs: { 'aria-labelledby': 'h-att' } }, h('div', { class: 'sec-h' }, h('h2', { attrs: { id: 'h-att' } }, t('sAttention'), attN), h('span', { class: 'sec-meta', text: t('sAttentionMeta') })), attGrid);
  const depMeta = h('span', { class: 'sec-meta' });
  const depGrid = h('div', { class: 'grid' });
  const quiet = h('div', { class: 'card stpage quiet' });
  const depSec = h('section', { attrs: { 'aria-labelledby': 'h-now' } }, h('div', { class: 'sec-h' }, h('h2', { attrs: { id: 'h-now' } }, t('sDeploying'), depN), depMeta), depGrid, quiet);
  const finMeta = h('span', { class: 'sec-meta' });
  const tbl = h('table', { class: 'tbl' });
  const finSec = h('section', { class: 'fin-sec', attrs: { 'aria-labelledby': 'h-fin' } }, h('div', { class: 'sec-h' }, h('h2', { attrs: { id: 'h-fin' } }, t('sFinished'), finN), finMeta), h('div', { class: 'card' }, tbl));
  finSec.lastChild.style.overflow = 'hidden';
  const noMatch = h('div', { class: 'empty-l', text: t('noMatchDevices') });
  const oldHint = h('p', { class: 'sec-meta old-hint', text: t('bOldAgentHint') });
  root.append(head, stats, attSec, depSec, finSec, noMatch, oldHint);
  const ticker = h('div', { class: 'ticker', attrs: { 'aria-hidden': 'true' } });

  const tiles = new Map();
  let ctx = null, showAllFin = false, quietRing = null, lastStatsKey = '', lastFinKey = '';

  function hiddenName(r) { return ctx.hideNames ? t('hiddenName', { code: r.did.slice(0, 4).toUpperCase() }) : r.name; }
  function kindLine(r) { return [t('kind_' + r.kind), r.profile].filter(Boolean).join(' · '); }

  function tile(entry, kind) {
    const r = entry.r;
    let e = tiles.get(r.did);
    if (!e) {
      const ringC = makeRing(ctx.tv ? 80 : 64, 6, false);
      // A tile is a link-like control without href: the customer key must not sit in any attribute.
      e = { a: h('div', { class: 'tile', attrs: { role: 'link', tabindex: '0' } }), ring: ringC, nm: h('span', { class: 'nm' }), pill: h('span', { class: 'pill' }), kind: h('div', { class: 'kind' }), cur: h('div', { class: 'cur' }), seg: h('div', { class: 'segcell' }), bl: h('span'), br: h('span'), next: h('div', { class: 'next' }), k: '', size: ctx.tv };
      e.a.append(ringC.el, h('div', { class: 'top' }, e.nm, e.pill), h('div', { class: 'txtcol' }, e.kind, e.cur), e.seg, h('div', { class: 'bot' }, e.bl, e.br), e.next);
      e.a.addEventListener('click', ev => { if (ev.button === 0 && !ev.metaKey && !ev.ctrlKey && !ev.shiftKey && !ev.altKey) app.openDevice(r.did); });
      e.a.addEventListener('keydown', ev => { if ((ev.key === 'Enter' || ev.key === ' ') && !ev.repeat) { ev.preventDefault(); app.openDevice(r.did); } });
      tiles.set(r.did, e);
    }
    const now = ctx.now;
    const cls = kind === 'failed' ? 'failed' : kind === 'stale' ? 'stale' : '';
    const key = JSON.stringify([r, kind, ctx.hideNames, ctx.compact, Math.floor(now / 10000)]);
    if (e.k === key) return e.a;
    e.k = key;
    setClass(e.a, 'tile' + (cls ? ' ' + cls : '') + (ctx.compact && !kind ? ' compact' : ''));
    const nt = r.noTotal && r.state !== 'done';
    e.ring.update({ pct: nt ? 0 : r.pct, count: r.done, state: kind === 'failed' ? 'err' : kind === 'stale' ? 'stale' : r.state === 'done' ? 'ok' : '', center: nt ? 'count' : 'pct', label: '' });
    attr(e.ring.el, 'role', null); attr(e.ring.el, 'aria-label', null); attr(e.ring.el, 'aria-hidden', 'true');
    txt(e.nm, hiddenName(r));
    e.pill.hidden = !kind;
    if (kind === 'failed') { setClass(e.pill, 'pill err'); txt(e.pill, t('failedPill')); }
    else if (kind === 'stale') { setClass(e.pill, 'pill warn'); txt(e.pill, t('quietPill', { t: durMin(entry.quiet) })); }
    txt(e.kind, kindLine(r));
    let curKids, bl, br = null, next = null, aria;
    if (kind === 'failed') {
      curKids = [h('b', { text: r.cur ? t('tileFailed', { item: r.cur }) + (r.code ? ' · ' + r.code : '') : t('failedPill') }), r.phase ? ' · ' + r.phase : ''];
      bl = t('tileFailedAgo', { ago: ago(entry.end, now), t: r.t0 !== null ? durMin((entry.end - r.t0) / 1000) : t('none') });
      br = ago(r.tw, now);
      if (r.todo) next = [h('b', { text: t('tileTodo') }), ' ', r.todo];
      aria = nt ? t('failedPill') + ', ' + t('ringNoTotal', { done: r.done }) : t('tileAriaFailed', { pct: r.pct });
    } else if (kind === 'stale') {
      curKids = [h('b', { text: t('tileNoUpload', { t: durMin(entry.quiet) }) }), r.cur ? ' · ' + t('tileLast', { item: r.cur }) : ''];
      bl = [r.phase, nt ? t('doneNoTotal', { done: r.done }) : r.total ? t('ofOnly', { done: r.done, total: r.total }) : null].filter(Boolean).join(' · ');
      br = h('span', { class: 'w', text: t('tileLastUpload', { time: fmtTime(r.tw) }) });
      next = [h('b', { text: t('tileLikely') }), ' ', t('tileLikelyText')];
      aria = nt ? t('tileNoUpload', { t: durMin(entry.quiet) }) + ', ' + t('ringNoTotal', { done: r.done }) : t('tileAriaStale', { t: durMin(entry.quiet), pct: r.pct });
    } else {
      curKids = [r.phase ? h('b', { text: r.phase }) : null, r.phase && r.cur ? ' · ' : '', r.cur || ''];
      if (r.left !== null && r.left > 0) bl = [h('b', { text: t('tileLeft', { t: r.left < 120 ? '1 min' : durMin(r.left) }) }), ' · ' + t('tileDoneAt', { time: fmtTime(r.tw + r.left * 1000) })];
      else bl = nt ? t('doneNoTotal', { done: r.done }) + ' · ' + t('noTotal') : r.pct < 5 ? t('tileJustStarted') : '';
      br = entry.still ? h('span', { class: 'still', text: t('tileNoChange', { t: durMin(entry.quiet) }) }) : ago(r.tw, now);
      aria = nt ? t('ringNoTotal', { done: r.done }) : t('tileAriaRun', { pct: r.pct, left: r.left ? ', ' + leftText(r.left).toLowerCase() : '' });
    }
    replaceKids(e.cur, curKids);
    replaceKids(e.bl, bl);
    replaceKids(e.br, br);
    e.next.hidden = !next;
    if (next) replaceKids(e.next, next);
    let staleAt = -1;
    if (kind === 'stale') staleAt = r.segs.findIndex(x => x.state === 'running');
    replaceKids(e.seg, segBar(r.segs.length ? r.segs : [{ state: 'waiting', n: 1 }], staleAt));
    e.seg.firstChild.classList.add('segwrap');
    attr(e.a, 'aria-label', t('tileAria', { name: hiddenName(r), state: aria }));
    return e.a;
  }

  // Places tiles in order. New tiles are made at most CHUNK per frame, so a big customer never blocks the page.
  const CHUNK = 20;
  const pending = new Map();
  function placeTiles(grid, list, kind, max) {
    const want = list.slice(0, list.length > max ? max - 1 : max);
    const gen = (pending.get(grid) || 0) + 1;
    pending.set(grid, gen);
    let made = 0, i = 0;
    const step = () => {
      if (gen !== pending.get(grid)) return;
      for (; i < want.length; i++) {
        const entry = want[i];
        if (!tiles.has(entry.r.did) && ++made > CHUNK) { made = 0; requestAnimationFrame(step); return; }
        const el = tile(entry, kind === 'att' ? entry.why : '');
        if (grid.children[i] !== el) grid.insertBefore(el, grid.children[i] || null);
      }
      while (grid.children.length > want.length) grid.lastChild.remove();
      if (list.length > max) grid.appendChild(h('div', { class: 'tile more-tile', text: t(ctx.tv ? 'moreTiles' : 'moreTilesFind', { n: list.length - want.length }) }));
    };
    step();
  }

  function stat(k, v, unit, d, chart) {
    return h('div', { class: 'stat', attrs: { title: t('stTip') } }, h('span', { class: 'k', text: k }), h('span', { class: 'v' }, v, unit ? h('small', { text: unit }) : null), chart || h('span'), h('span', { class: 'd' }, d));
  }
  function renderStats(dc) {
    const now = ctx.now;
    const key = JSON.stringify([dc.dep.length + dc.att.length, dc.conc, dc.perHour, dc.rate, dc.medianToday, dc.median7, dc.finishedToday, dc.failedToday, Math.floor(now / 60000)]);
    if (key === lastStatsKey) return;
    lastStatsKey = key;
    const running = dc.dep.length + dc.att.filter(a => a.why === 'stale').length;
    const concLabels = dc.conc.map((_, i) => fmtTime(dc.dayStart + i * 900000));
    const from = Math.max(0, Math.min(dc.conc.findIndex(v => v > 0) - 1, dc.conc.length - 8));
    const conc = dc.conc.slice(from), concL = concLabels.slice(from);
    const s1 = stat(t('stDeploying'), NUM.format(running), '', dc.peak ? t('stDeployingD', { n: dc.peak, time: fmtTime(dc.peakAt) }) : '', conc.length > 1 ? sparkSvg(conc, { w: 120, h: 38, labels: concL, unit: '' }) : null);
    const avg = NUM.format(Math.round(dc.avg7 * 10) / 10);
    const s2 = stat(t('stFinished'), NUM.format(dc.finishedToday), '', dc.failedToday ? [h('span', { class: 'dn', text: t('stFinishedD', { f: dc.failedToday, avg }).split(' · ')[0] }), ' · ' + t('stFinishedD0', { avg })] : t('stFinishedD0', { avg }),
      barsSvg(dc.perHour, { w: 120, h: 38, labels: dc.perHour.map((_, i) => fmtTime(dc.firstHour + i * 3600000)), cls: dc.perHourFail.map(f => f ? 'err' : '') }));
    const s3 = stat(t('stRate'), dc.rate === null ? t('none') : NUM.format(dc.rate), dc.rate === null ? '' : '%', dc.rate === null ? t('stRateNone') : t('stRateD', { ok: dc.ok7, n: dc.n7 }),
      dc.ratePerDay.length > 1 ? sparkSvg(dc.ratePerDay.map(x => x.v), { w: 120, h: 38, min: 80, max: 100, labels: dc.ratePerDay.map(x => fmtDay(x.start)), unit: ' %' }) : null);
    const parts = [];
    if (dc.median7 !== null) parts.push(t('stMedianD', { t: durMin(dc.median7) }));
    if (dc.medAutopilot !== null) parts.push(t('kind_autopilot') + ' ' + Math.round(dc.medAutopilot / 60));
    if (dc.medTs !== null) parts.push('TS ' + Math.round(dc.medTs / 60));
    const s4 = stat(t('stMedian'), dc.medianToday === null ? t('none') : NUM.format(Math.round(dc.medianToday / 60)), dc.medianToday === null ? '' : 'min', dc.medianToday === null ? t('stMedianNone') : parts.join(' · '), null);
    replaceKids(stats, s1, s2, s3, s4);
  }

  function renderFinished(dc) {
    const key = JSON.stringify([dc.fin.map(f => [f.r.did, f.r.state, f.end, f.r.total, f.r.failed]), showAllFin, ctx.hideNames]);
    txt(finN, NUM.format(dc.fin.length));
    txt(finMeta, t('sFinishedMeta', { d: dc.finishedToday - dc.failedToday, f: dc.failedToday }));
    finSec.hidden = !dc.fin.length;
    if (key === lastFinKey) return;
    lastFinKey = key;
    clear(tbl);
    tbl.appendChild(h('caption', { class: 'sr', text: t('sFinished') }));
    const th = (l, c) => h('th', { class: c || null, text: t(l), attrs: { scope: 'col' } });
    tbl.appendChild(h('thead', null, h('tr', null, th('thDevice'), th('thKind', 'hide-s'), th('thResult'), th('thTook', 'r hide-s'), th('thItems', 'r hide-s'), th('thFinished', 'r'))));
    const tb = h('tbody');
    const list = showAllFin ? dc.fin.slice(0, 500) : dc.fin.slice(0, FIN_SHOWN);
    for (const f of list) {
      const r = f.r;
      const pill = r.state === 'failed' ? h('span', { class: 'pill err', text: r.failed ? t('failedItemsN', { n: t('itemsN', { n: r.failed }) }) : t('failedPill') }) : h('span', { class: 'pill ok', text: t('doneWord') });
      const open = h('button', { class: 'linkbtn', attrs: { type: 'button', title: t('openFinished') }, text: hiddenName(r) });
      open.addEventListener('click', () => app.openDevice(r.did));
      tb.appendChild(h('tr', null, h('td', { class: 'dv' }, open), h('td', { class: 'hide-s t2', text: t('kind_' + r.kind) }), h('td', null, pill),
        h('td', { class: 'r hide-s', text: r.t0 !== null && r.t1 !== null ? durMin((r.t1 - r.t0) / 1000) : t('none') }), h('td', { class: 'r hide-s t3', text: r.total ? t('itemsN', { n: r.total }) : t('none') }), h('td', { class: 'r t2', text: fmtTime(f.end) })));
    }
    if (dc.fin.length > FIN_SHOWN) {
      const b = h('button', { class: 'btn sm', attrs: { type: 'button', 'aria-expanded': String(showAllFin) }, text: showAllFin ? t('fAll') : t('showAll') });
      b.addEventListener('click', () => { showAllFin = !showAllFin; lastFinKey = ''; app.rerender(); });
      tb.appendChild(h('tr', null, h('td', { class: 'morerow', attrs: { colspan: '6' } }, showAllFin ? '' : t('moreRows', { n: dc.fin.length - FIN_SHOWN }) + ' · ', b)));
    }
    tbl.appendChild(tb);
    // ticker (wall mode)
    clear(ticker);
    ticker.appendChild(h('span', { class: 'lbl', text: t('ticker') }));
    for (const f of dc.fin.slice(0, 30)) ticker.appendChild(h('span', null, icon(f.r.state === 'failed' ? 'err' : 'done', 'ic ' + (f.r.state === 'failed' ? 'ic-err' : 'ic-done')), [hiddenName(f.r), f.r.t0 !== null && f.r.t1 !== null ? durMin((f.r.t1 - f.r.t0) / 1000) : null, fmtTime(f.end)].filter(Boolean).join(' · ')));
  }

  function update(allRows, c) {
    ctx = c;
    const q = (c.find || '').toLowerCase();
    const rows = allRows.filter(r => (c.f === 'all' || (c.f === 'autopilot' ? r.kind === 'autopilot' : r.kind === 'ts' || r.kind === 'sccm'))
      && (!q || [r.name, r.cur, r.code, r.phase, r.profile].some(x => x && x.toLowerCase().includes(q))));
    const dc = deriveCustomer(rows, c.now);
    ctx.compact = dc.dep.length > 60;
    const nAtt = dc.att.length, nDep = dc.dep.length + dc.att.filter(a => a.why === 'stale').length;
    const quietNow = !nDep && !nAtt;
    clear(h1);
    if (quietNow) h1.append(t('allQuiet'));
    else {
      h1.append(t('deploying', { n: NUM.format(nDep) }));
      if (nAtt) h1.append(h('span', { class: 'dotsep', text: '·', attrs: { 'aria-hidden': 'true' } }), h('span', { class: 'att', text: t('needAttention', { n: NUM.format(nAtt) }) }));
    }
    txt(meta, t('custMeta', { date: fmtDay(c.now), zone: zoneName() }));
    renderStats(dc);
    txt(attN, NUM.format(nAtt));
    attSec.hidden = !nAtt;
    placeTiles(attGrid, dc.att, 'att', c.tv ? 3 : 1000);
    attGrid.style.gridTemplateColumns = c.tv && dc.att.length > 2 ? 'repeat(3, minmax(0, 1fr))' : '';
    txt(depN, NUM.format(dc.dep.length));
    txt(depMeta, dc.idle.length ? t('sDeployingMeta') + ' · ' + t('sIdle', { n: dc.idle.length }) : t('sDeployingMeta'));
    setClass(depGrid, 'grid' + (ctx.compact ? ' rows-grid' : ''));
    placeTiles(depGrid, dc.dep, '', c.tv ? TV_MAX_TILES : MAX_TILES);
    depGrid.hidden = !dc.dep.length;
    quiet.hidden = !!dc.dep.length;
    if (!dc.dep.length) {
      if (!quietRing) {
        quietRing = makeRing(96, 8, false);
        quiet.append(quietRing.el, h('h2', { text: t('quietTitle') }), h('p', { text: t('quietText') }), h('p', { class: 'quiet-today' }));
      }
      quietRing.update({ pct: 100, state: 'ok', center: 'tick', label: t('allQuiet') });
      txt(quiet.lastChild, t('quietToday', { n: dc.finishedToday, f: dc.failedToday }));
    }
    renderFinished(dc);
    noMatch.hidden = !!rows.length || !allRows.length;
    // forget tiles of devices that are gone
    const live = new Set(rows.map(r => r.did));
    for (const k of [...tiles.keys()]) if (!live.has(k)) tiles.delete(k);
    return { nDep, nAtt, quiet: quietNow, dc };
  }

  return { el: root, ticker, update };
}
