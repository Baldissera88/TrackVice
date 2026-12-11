/* a11y: one polite live region that never spams, one alert region for failures, keyboard shortcuts. */
function Announcer(polite, alert) {
  let last = 0, lastMsg = '';
  return {
    say(msg, o) {
      o = o || {};
      if (!msg || msg === lastMsg) return;
      const now = Date.now();
      if (!o.force && now - last < 60000) return;
      last = now; lastMsg = msg;
      const el = o.alert ? alert : polite;
      el.textContent = '';
      setTimeout(() => { el.textContent = msg; }, 50);
    },
    reset() { lastMsg = ''; },
  };
}

function inField(e) {
  const tgt = e.target;
  return tgt && (tgt.isContentEditable || /^(INPUT|TEXTAREA|SELECT)$/.test(tgt.tagName));
}
function shortcuts(map) {
  document.addEventListener('keydown', e => {
    if (e.ctrlKey || e.metaKey || e.altKey) return;
    if (e.key === 'Escape') { if (inField(e)) e.target.blur(); if (map.Escape) map.Escape(e); return; }
    if (inField(e)) return;
    const k = e.key === '/' ? '/' : e.key.toLowerCase();
    const f = map[k];
    if (f) { e.preventDefault(); f(e); }
  });
}
