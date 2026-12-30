/* ring: the progress ring (main arc, leading dot at 12 o'clock, phase hairline), favicon and the small charts. */
const REDUCED = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : { matches: false };

function makeRing(size, stroke, withPhases) {
  const c = size / 2, r = c - stroke / 2 - (withPhases ? 10 : 0), C = 2 * Math.PI * r;
  const el = h('div', { class: 'ring', attrs: { role: 'img' } });
  el.style.width = size + 'px'; el.style.height = size + 'px';
  el.style.setProperty('--pct-size', Math.round(size * .24) + 'px');
  const svg = s('svg', { width: size, height: size, viewBox: `0 0 ${size} ${size}`, 'aria-hidden': 'true', focusable: 'false' });
  const segG = s('g');
  const track = s('circle', { class: 'track', cx: c, cy: c, r, fill: 'none', 'stroke-width': stroke });
  const arc = s('circle', { class: 'arc', cx: c, cy: c, r, fill: 'none', 'stroke-width': stroke, 'stroke-linecap': 'round', 'stroke-dasharray': C.toFixed(2), 'stroke-dashoffset': C.toFixed(2), transform: `rotate(-90 ${c} ${c})` });
  const lead = s('circle', { class: 'lead', cx: c, cy: c - r, r: (stroke * .62).toFixed(2) });
  svg.append(segG, track, arc, lead);
  const center = h('div', { class: 'center', attrs: { 'aria-hidden': 'true' } });
  const pctEl = h('div', { class: 'pct' }), pctNum = document.createTextNode('0');
  const pctSign = h('sup', { text: '%' });
  pctEl.append(pctNum, pctSign);
  const sub = h('div', { class: 'sub' });
  const inner = h('div', null, pctEl, sub);
  center.appendChild(inner);
  el.append(svg, center);
  let shown = null, mode = null, segKey = '', anim = 0;

  function setPct(p) {
    arc.setAttribute('stroke-dashoffset', (C * (1 - clamp(p, 0, 100) / 100)).toFixed(2));
    if (shown === null || REDUCED.matches || document.hidden || shown === p) { pctNum.nodeValue = pctFmt(p); shown = p; return; }
    const from = shown, t0 = performance.now(), id = ++anim;
    shown = p;
    const step = now => {
      if (id !== anim) return;
      const k = Math.min(1, (now - t0) / 600), e = 1 - Math.pow(1 - k, 3);
      pctNum.nodeValue = pctFmt(from + (p - from) * e);
      if (k < 1) requestAnimationFrame(step);
    };
    requestAnimationFrame(step);
  }
  function setCenter(m) {
    if (m === mode) return;
    mode = m;
    clear(center);
    pctSign.hidden = m === 'count';
    if (m === 'pct' || m === 'count') center.appendChild(inner);
    else if (m === 'tick') {
      const t2 = s('svg', { viewBox: '0 0 40 40', class: 'bigic', 'aria-hidden': 'true' });
      t2.appendChild(s('path', { class: 'tick check-draw', d: 'M11 21l6 6 13-14', 'stroke-width': 4.2 }));
      center.appendChild(t2);
    } else if (m === 'clock') center.appendChild(icon('clock', 'clockic'));
  }
  function setPhases(phases, failedAt) {
    if (!withPhases) return;
    const key = phases.map(p => p.state + p.total).join('|');
    if (key === segKey) return;
    segKey = key;
    clear(segG);
    const R = c - 2, CC = 2 * Math.PI * R, gap = 6;
    const tot = phases.reduce((a, p) => a + Math.max(1, p.total), 0);
    if (!tot || phases.length > 40) return;
    let off = 0;
    for (const p of phases) {
      const w = Math.max(1, p.total) / tot * CC, len = Math.max(0.5, w - gap);
      segG.appendChild(s('circle', { class: 'sg ' + p.state, cx: c, cy: c, r: R, 'stroke-dasharray': `${len.toFixed(2)} ${CC.toFixed(2)}`, 'stroke-dashoffset': (-off - gap / 2).toFixed(2), transform: `rotate(-90 ${c} ${c})` }));
      off += w;
    }
  }
  return {
    el,
    update(o) {
      setClass(el, 'ring' + (o.state ? ' ' + o.state : ''));
      setCenter(o.center || 'pct');
      setPct(o.pct);
      if (o.center === 'count') { anim++; shown = null; pctNum.nodeValue = NUM.format(o.count || 0); }
      txt(sub, o.sub || '');
      sub.hidden = !o.sub;
      setPhases(o.phases || [], o.failedAt);
      attr(el, 'aria-label', o.label || t('ringLabel', { pct: Math.round(o.pct) }));
    },
  };
}

// Favicon: brand ink square, ring track, arc (accent / teal with tick / red / amber). Redrawn only when it changes.
let favKey = '';
function setFavicon(pct, state) {
  const p = Math.round(clamp(pct, 0, 100));
  const key = p + state;
  if (key === favKey) return;
  favKey = key;
  const col = state === 'ok' ? '#2EE6D6' : state === 'err' ? '#FF6464' : state === 'stale' ? '#FFB36B' : state === 'none' ? '#B39CD6' : '#FF4FB4';
  const C = 2 * Math.PI * 12;
  const svg = '<svg xmlns="' + SVGNS + '" viewBox="0 0 32 32"><rect width="32" height="32" rx="8" fill="#00123A"/>' +
    '<circle cx="16" cy="16" r="12" fill="none" stroke="#3B2F6C" stroke-width="4"/>' +
    (state === 'none' ? '' : `<circle cx="16" cy="16" r="12" fill="none" stroke="${col}" stroke-width="4" stroke-linecap="round" stroke-dasharray="${C.toFixed(2)}" stroke-dashoffset="${(C * (1 - (state === 'ok' ? 100 : p) / 100)).toFixed(2)}" transform="rotate(-90 16 16)"/>`) +
    (state === 'ok' ? '<path d="M10.5 16.5l3.5 3.5 7-7.5" fill="none" stroke="#2EE6D6" stroke-width="3" stroke-linecap="round" stroke-linejoin="round"/>' : '') +
    (state === 'err' ? '<path d="M12 12l8 8M20 12l-8 8" stroke="#FF6464" stroke-width="3" stroke-linecap="round"/>' : '') + '</svg>';
  let l = document.querySelector('link[rel="icon"]');
  if (!l) { l = document.createElement('link'); l.rel = 'icon'; l.type = 'image/svg+xml'; document.head.appendChild(l); }
  l.href = 'data:image/svg+xml,' + encodeURIComponent(svg);
}

// Area sparkline: one series, 2 px line, end dot; a <title> per point for hover.
function sparkSvg(vals, o) {
  const w = o.w || 120, hh = o.h || 38, min = o.min || 0;
  const svg = s('svg', { class: 'spark', width: w, height: hh, viewBox: `0 0 ${w} ${hh}`, 'aria-hidden': 'true', focusable: 'false' });
  if (vals.length < 2) return svg;
  const max = Math.max(o.max || 0, ...vals, min + 1), n = vals.length;
  const x = i => i / (n - 1) * w, y = v => hh - 2 - (clamp(v, min, max) - min) / (max - min) * (hh - 6);
  const pts = vals.map((v, i) => x(i).toFixed(1) + ',' + y(v).toFixed(1)).join(' ');
  svg.appendChild(s('polygon', { class: 'ar', points: `0,${hh} ${pts} ${w},${hh}` }));
  svg.appendChild(s('polyline', { class: 'ln', points: pts }));
  svg.appendChild(s('circle', { class: 'nowdot', cx: x(n - 1).toFixed(1), cy: y(vals[n - 1]).toFixed(1), r: 3.5 }));
  vals.forEach((v, i) => {
    const r2 = s('rect', { x: (x(i) - w / n / 2).toFixed(1), y: 0, width: (w / n).toFixed(1), height: hh, fill: 'transparent' });
    r2.appendChild(s('title', null, (o.labels && o.labels[i] ? o.labels[i] + ': ' : '') + v + (o.unit || '')));
    svg.appendChild(r2);
  });
  return svg;
}
// Bars with 2 px gaps, rounded tops, anchored to the baseline.
function barsSvg(vals, o) {
  const w = o.w || 120, hh = o.h || 38, n = Math.max(1, vals.length);
  const gap = n > 40 ? 1 : 2, bw = Math.max(1, (w - (n - 1) * gap) / n), max = Math.max(1, ...vals);
  const svg = s('svg', { class: 'spark', width: w, height: hh, viewBox: `0 0 ${w} ${hh}`, 'aria-hidden': 'true', focusable: 'false' });
  vals.forEach((v, i) => {
    const bh = Math.max(v ? 3 : 1.5, v / max * (hh - 2)), x = i * (bw + gap), rr = Math.min(2, bw / 2);
    const d = `M${x.toFixed(1)},${hh} v${-(bh - rr).toFixed(1)} q0,${-rr} ${rr},${-rr} h${(bw - 2 * rr).toFixed(1)} q${rr},0 ${rr},${rr} v${(bh - rr).toFixed(1)} z`;
    const p = s('path', { class: 'bk' + (v ? '' : ' zero') + (o.cls && o.cls[i] ? ' ' + o.cls[i] : ''), d });
    p.appendChild(s('title', null, (o.labels && o.labels[i] ? o.labels[i] + ': ' : '') + v + (o.unit || '')));
    svg.appendChild(p);
  });
  return svg;
}
function segBar(segs, staleAt) {
  const el = h('div', { class: 'segbar', attrs: { 'aria-hidden': 'true' } });
  segs.forEach((sg, i) => {
    const st = staleAt === i ? 'stale' : sg.state;
    const it = h('i', { class: st });
    it.style.flex = String(Math.max(1, sg.n));
    el.appendChild(it);
  });
  return el;
}
