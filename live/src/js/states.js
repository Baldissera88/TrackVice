/* states: full-page states (no data), the skeleton and the banners. */
const STATE_PAGES = {
  framed: { icon: 'frame', title: 'framedTitle', text: 'framedText' },
  badlink: { icon: 'link', tone: 'err', title: 'badlinkTitle', text: 'badlinkText' },
  waiting: { ring: 'clock', title: 'waitingTitle', text: 'waitingText', steps: ['waitingStep1', 'waitingStep2'] },
  tooold: { ring: 'clock', title: 'tooOldTitle', text: 'tooOldText' },
  devgone: { icon: 'cloud', title: 'goneDeviceTitle', text: 'goneDeviceText' },
  expired: { icon: 'clock', title: 'expiredTitle', text: 'expiredText', note: 'expiredNote' },
  stopped: { icon: 'lock', title: 'stoppedTitle', text: 'stoppedText', note: 'stoppedNote' },
  denied: { icon: 'lock', title: 'deniedTitle', text: 'deniedText' },
  network: { icon: 'wifi', tone: 'warn', title: 'networkTitle', text: 'networkText', retry: true },
  gone: { icon: 'cloud', title: 'goneTitle', text: 'goneText' },
  unreadable: { icon: 'warn', tone: 'err', title: 'unreadableTitle', text: 'unreadableText', retry: true, copy: true },
  busy: { icon: 'warn', tone: 'warn', title: 'busyTitle', text: 'unreadableText', retry: true, copy: true },
  newer: { icon: 'restart', title: 'newerTitle', text: 'newerText' },
  offline: { icon: 'wifi', tone: 'warn', title: 'offlineTitle', text: 'offlineText', retry: true },
  empty: { icon: 'cloud', title: 'emptyTitle', text: 'emptyText' },
};

function statePage(id, o) {
  const d = STATE_PAGES[id];
  const kids = [];
  if (d.ring) {
    const r = makeRing(150, 10, false);
    r.update({ pct: 0, state: 'empty', center: d.ring, label: t('ringWaiting') });
    kids.push(r.el);
  } else kids.push(h('div', { class: 'big-ic' + (d.tone ? ' ' + d.tone : '') }, icon(d.icon)));
  kids.push(h('h1', { attrs: { id: 'h-main', tabindex: '-1' }, text: t(d.title) }));
  kids.push(h('p', { text: t(d.text, o.vars) }));
  if (d.steps) kids.push(h('ol', { class: 'steps' }, d.steps.map((sId, i) => h('li', null, h('span', { class: 'no', attrs: { 'aria-hidden': 'true' }, text: String(i + 1) }), h('span', { text: t(sId) })))));
  if (d.note) kids.push(h('p', { class: 't3', text: t(d.note) }));
  const acts = [];
  if (d.retry && o.onRetry && !o.tv) {
    const b = h('button', { class: 'btn primary', attrs: { type: 'button' }, text: t('tryAgain') });
    b.addEventListener('click', o.onRetry);
    acts.push(b);
  }
  if (d.copy && o.detail && !o.tv) {
    const b = h('button', { class: 'btn', attrs: { type: 'button' } }, icon('copy'), h('span', { class: 'lbl', text: t('copyError') }));
    b.addEventListener('click', () => copyText(o.detail, b));
    acts.push(b);
  }
  if (o.back) acts.push(o.back);
  if (acts.length) kids.push(h('div', { class: 'acts' }, acts));
  if (o.detail && d.copy) kids.push(h('div', { class: 'detail', text: o.detail }));
  return h('section', { class: 'card stpage st-' + id, attrs: { 'aria-labelledby': 'h-main' } }, kids);
}

function skeleton() {
  return h('div', { class: 'skel', attrs: { 'aria-hidden': 'true' } },
    h('div', { class: 'card sk-hero' }, h('div', { class: 'sk circle' }), h('div', { class: 'sk-lines' }, h('div', { class: 'sk l1' }), h('div', { class: 'sk l2' }), h('div', { class: 'sk l3' }), h('div', { class: 'sk l4' }))),
    h('div', { class: 'sk-phases' }, [1, 2, 3, 4, 5].map(() => h('div', { class: 'sk ph' }))));
}

// One banner: tone (info|warn|err|ok), icon, bold lead, rest, optional button.
function banner(tone, ic, lead, rest, btn) {
  return h('div', { class: 'banner ' + tone }, icon(ic), h('div', { class: 'bt' }, h('b', { text: lead }), rest ? ' ' : '', rest ? h('span', { class: 't2', text: rest }) : null), btn || null);
}
