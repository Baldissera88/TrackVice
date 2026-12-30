/* device: the device page. Built once, then patched in place on every update (keyed by phase key and item id). */
const ITEM_WINDOW = 60;
const PILL = { done: 'ok', installing: 'run', downloading: 'run', detecting: 'run', restart: 'warn', waiting: 'wait', failed: 'err', skipped: 'skip', na: 'skip', unknown: 'skip' };
const VERB = { installing: 'verbInstalling', downloading: 'verbDownloading', detecting: 'verbDetecting', restart: 'verbRestart', waiting: 'verbWaiting' };

function DeviceView(app) {
  const root = h('div', { class: 'devview' });

  /* hero */
  const ring = makeRing(236, 15, true);
  const burst = h('div', { class: 'burst', attrs: { 'aria-hidden': 'true' } });
  const ringWrap = h('div', { class: 'ringwrap' }, ring.el, burst);
  ringWrap.style.position = 'relative';
  const eyebrow = h('div', { class: 'eyebrow', attrs: { id: 'h-state' } });
  const h1 = h('h1', { class: 'big', attrs: { id: 'h-main' } });
  const when = h('div', { class: 'when' });
  const eta = h('div', { class: 'eta', attrs: { 'data-only': 't', role: 'img' } });
  const etaTrack = h('div', { class: 'eta-track', attrs: { 'aria-hidden': 'true' } });
  const etaEls = { rail: h('i', { class: 'rail' }), band: h('i', { class: 'band' }), done: h('i', { class: 'done' }), proj: h('i', { class: 'proj' }), mk: h('i', { class: 'mk' }) };
  etaTrack.append(etaEls.rail, etaEls.band, etaEls.done, etaEls.proj, etaEls.mk);
  const etaL = [h('span'), h('span'), h('span')];
  eta.append(etaTrack, h('div', { class: 'eta-lbl', attrs: { 'aria-hidden': 'true' } }, etaL));
  const spacer = null;
  const nowIc = h('span');
  const nowLbl = h('div', { class: 'lbl', text: t('now') }), nowIt = h('div', { class: 'it' });
  const nowBarI = h('i'), nowBar = h('div', { class: 'bar live' }, nowBarI), nowPc = h('span', { class: 'pc' });
  const nowCard = h('div', { class: 'now' }, nowIc, h('div', { class: 'grow' }, nowLbl, nowIt, nowBar), nowPc);
  const todoEy = h('div', { class: 'eyebrow', text: t('whatToDo') }), todoP = h('p');
  const todoBox = h('div', { class: 'todo-box todo' }, todoEy, todoP);
  const copyRefBtn = h('button', { class: 'btn primary', attrs: { type: 'button' } }, icon('copy'), h('span', { class: 'lbl', text: t('copyRef') }));
  const techBtn = h('button', { class: 'btn', attrs: { type: 'button', 'data-only': 's' }, text: t('showTech') });
  const acts = h('div', { class: 'acts' }, copyRefBtn, techBtn);
  const heroTxt = h('div', { class: 'hero-txt' }, eyebrow, h1, when, eta, spacer, nowCard, todoBox, acts);
  const heroMain = h('div', { class: 'card hero-main' }, ringWrap, heroTxt);

  const friendly = h('p', { class: 'friendly' });
  const tips = h('ul', { class: 'tips' });
  const simpleSide = h('div', { class: 'card glance', attrs: { 'data-only': 's' } }, friendly, tips);

  const counts = h('div', { class: 'counts' });
  const countEls = {};
  for (const [k, c, lbl] of [['done', 'c-ok', 'cDone'], ['running', 'c-run', 'cRunning'], ['waiting', 'c-wait', 'cWaiting'], ['failed', 'c-err', 'cFailed']]) {
    const b = h('b', { text: '0' });
    counts.appendChild(h('div', { class: c }, b, h('span', { text: t(lbl) })));
    countEls[k] = b;
  }
  const facts = h('dl', { class: 'facts' });
  const factEls = {};
  for (const k of ['fProfile', 'fUser', 'fWindows', 'fStarted', 'fAgent', 'fReference']) {
    const dd = h('dd');
    facts.append(h('dt', { text: t(k) }), dd);
    factEls[k] = dd;
  }
  const heart = h('div', { class: 'heart', attrs: { role: 'img' } });
  const heartL = [h('span'), h('span')];
  const heartBox = h('div', null, heart, h('div', { class: 'heart-l', attrs: { 'aria-hidden': 'true' } }, heartL));
  const ticketBtn = h('button', { class: 'btn sm', attrs: { type: 'button' } }, icon('copy'), h('span', { class: 'lbl', text: t('copyTicket') }));
  const hideBtn = h('button', { class: 'btn sm', attrs: { type: 'button', 'aria-pressed': 'false', title: t('hideNamesNote') } }, icon('eye'), h('span', { class: 'lbl', text: t('hideNames') }));
  const techSide = h('div', { class: 'card glance', attrs: { 'data-only': 't' } }, counts, facts, heartBox, h('div', { class: 'tech-acts' }, ticketBtn, hideBtn));
  const hero = h('section', { class: 'hero', attrs: { 'aria-labelledby': 'h-main' } }, heroMain, simpleSide, techSide);

  /* phases */
  const phMeta = h('span', { class: 'sec-meta', attrs: { 'data-only': 't' } });
  const phList = h('ol', { class: 'phases', attrs: { 'aria-labelledby': 'h-phases' } });
  const phSec = h('section', { attrs: { 'aria-labelledby': 'h-phases' } }, h('div', { class: 'sec-h' }, h('h2', { attrs: { id: 'h-phases' }, text: t('phases') }), phMeta), phList);
  const phEls = new Map();

  /* simple: just finished + help */
  const recMeta = h('span', { class: 'meta' });
  const recList = h('ul', { class: 'recent' });
  const recCard = h('section', { class: 'card', attrs: { 'aria-labelledby': 'h-rec' } }, h('div', { class: 'card-h' }, h('h2', { attrs: { id: 'h-rec' }, text: t('justFinished') }), recMeta), recList);
  const helpP = h('p'), refSpan = h('span');
  const copyBtn = h('button', { class: 'btn sm', attrs: { type: 'button' } }, h('span', { class: 'lbl', text: t('copy') }));
  const helpCard = h('section', { class: 'card helper', attrs: { 'aria-labelledby': 'h-help' } }, h('h2', { attrs: { id: 'h-help' }, text: t('needHelp') }), helpP, h('div', { class: 'ref' }, refSpan, copyBtn));
  const simpleGrid = h('div', { class: 'cols simple-grid', attrs: { 'data-only': 's' } }, recCard, helpCard);

  /* technical: items, findings, activity */
  const itMeta = h('span', { class: 'meta' });
  const filterIn = h('input', { attrs: { type: 'search', placeholder: t('filterItems'), 'aria-label': t('filterItems'), maxlength: 40, autocomplete: 'off', spellcheck: 'false', id: 'filter' } });
  const chips = {};
  const filt = h('div', { class: 'filt', attrs: { role: 'group', 'aria-label': t('filterItems') } });
  for (const [k, l] of [['all', 'fAll'], ['run', 'fRunning'], ['err', 'fFailed']]) {
    chips[k] = h('button', { class: 'chip', attrs: { type: 'button', 'aria-pressed': k === 'all' ? 'true' : 'false' }, text: t(l) });
    filt.appendChild(chips[k]);
  }
  const itList = h('ul', { class: 'items' });
  const moreBtn = h('button', { class: 'btn sm more-btn', attrs: { type: 'button' } });
  const itEmpty = h('div', { class: 'empty-l', text: t('noMatch') });
  const itCard = h('section', { class: 'card', attrs: { 'aria-labelledby': 'h-items' } },
    h('div', { class: 'card-h' }, h('h2', { attrs: { id: 'h-items' }, text: t('items') }), itMeta),
    h('div', { class: 'tools' }, h('label', { class: 'search' }, icon('search'), filterIn), filt), itList, itEmpty, moreBtn);
  const fMeta = h('span', { class: 'meta' }), fList = h('div', { class: 'findings' });
  const fCard = h('section', { class: 'card', attrs: { 'aria-labelledby': 'h-find' } }, h('div', { class: 'card-h' }, h('h2', { attrs: { id: 'h-find' }, text: t('findings') }), fMeta), fList);
  const aTitle = h('h2', { attrs: { id: 'h-act' } }), aMeta = h('span', { class: 'meta' });
  const aBig = h('div', { class: 'big' }), aChart = h('div', { attrs: { role: 'img' } });
  const aCard = h('section', { class: 'card', attrs: { 'aria-labelledby': 'h-act' } }, h('div', { class: 'card-h' }, aTitle, aMeta), h('div', { class: 'act' }, h('div', { class: 'act-row' }, aBig, aChart)));
  const side = h('div', { class: 'side' }, fCard, aCard);
  const techCols = h('div', { class: 'cols', attrs: { 'data-only': 't' } }, itCard, side);

  root.append(hero, phSec, simpleGrid, techCols);

  /* state kept between updates */
  let findAll = false;
  let doc = null, ctx = null, filterText = '', filterMode = 'all', windowN = ITEM_WINDOW, rowEls = new Map(), firstItems = true, fKey = '', aKey = '', hKey = '', lastMode = '', recKey = '';

  copyRefBtn.addEventListener('click', () => doc && copyText(doc.reference, copyRefBtn));
  copyBtn.addEventListener('click', () => doc && copyText(doc.reference, copyBtn));
  techBtn.addEventListener('click', () => app.setView('t'));
  ticketBtn.addEventListener('click', () => doc && copyText(ticketText(), ticketBtn));
  hideBtn.addEventListener('click', () => { app.toggleHideNames(); });
  filterIn.addEventListener('input', () => { filterText = filterIn.value.trim().toLowerCase().slice(0, 40); windowN = ITEM_WINDOW; renderItems(); });
  for (const k of Object.keys(chips)) chips[k].addEventListener('click', () => { filterMode = k; for (const j of Object.keys(chips)) chips[j].setAttribute('aria-pressed', String(j === k)); windowN = ITEM_WINDOW; renderItems(); });
  moreBtn.addEventListener('click', () => { windowN += ITEM_WINDOW; renderItems(); });

  function name() { return ctx.hideNames ? t('hiddenName', { code: doc.did.slice(0, 4).toUpperCase() }) : doc.device; }
  function ticketText() {
    const bad = doc.items.find(i => i.state === 'failed');
    return t(doc.progress.noTotal && doc.state !== 'done' ? 'ticketNoTotal' : 'ticket', { device: name(), state: doc.state, pct: doc.progress.pct, done: doc.progress.done, item: bad ? bad.name : t('none'), code: bad && bad.code ? bad.code : t('none'), ref: doc.reference || t('none'), time: fmtDate(ctx.now) + ' (' + zoneName() + ')' });
  }
  // The finish time from the summary (UTC), else the time of writing plus the time left.
  function finishAt() {
    const fix = ctx.fix || 0;
    return doc.eta.finish !== null ? doc.eta.finish + fix : doc.written + fix + doc.eta.leftSec * 1000;
  }
  function phaseName(p) { return ctx.view === 's' && p.simple ? p.simple : p.name; }

  function update(d, c) {
    doc = d; ctx = c;
    const dv = deriveDevice(d, c.now, c.fix, c.lastModified);
    const mode = dv.mode;
    renderHero(dv);
    renderSide(dv);
    renderPhases(dv);
    renderRecent(dv);
    renderItems();
    renderFindings();
    renderActivity();
    renderHeart(dv);
    if (mode === 'ready' && lastMode && lastMode !== 'ready' && !REDUCED.matches) playBurst();
    lastMode = mode;
    return dv;
  }

  function playBurst() {
    clear(burst);
    for (let i = 0; i < 14; i++) {
      const dot = h('i');
      dot.style.setProperty('--a', (i * 360 / 14 + (i % 2) * 9) + 'deg');
      dot.style.setProperty('--d', (120 + (i % 3) * 26) + 'px');
      burst.appendChild(dot);
    }
    setTimeout(() => clear(burst), 1800);
  }

  function renderHero(dv) {
    const mode = dv.mode, p = doc.progress, ph = dv.curPhaseIdx >= 0 ? doc.phases[dv.curPhaseIdx] : null;
    // The total is not known (a task sequence of which only the steps that started are known): no percent anywhere.
    const nt = p.noTotal && mode !== 'ready' && mode !== 'idle';
    const pctShown = mode === 'failed' && doc.result && doc.result.stoppedAtPct !== null ? doc.result.stoppedAtPct : mode === 'ready' ? 100 : p.pct;
    const stateCls = mode === 'ready' || mode === 'idle' ? 'ok' : mode === 'failed' ? 'err' : mode === 'stale' ? 'stale' : '';
    setClass(heroMain, 'card hero-main' + (stateCls ? ' ' + stateCls : ''));
    const left = doc.eta && !dv.stale && mode !== 'ready' && mode !== 'failed' ? leftText(doc.eta.leftSec) : '';
    const sub = nt ? t('subNoTotal') : p.total ? t('itemsOf', { done: NUM.format(p.done), total: NUM.format(p.total) }) : '';
    const label = mode === 'ready' ? t('ringReady') : nt ? t('ringNoTotal', { done: NUM.format(p.done) }) : mode === 'failed' ? t('ringFailed', { pct: pctShown }) : left ? t('ringLabelLeft', { pct: pctShown, left: left.toLowerCase() }) : t('ringLabel', { pct: pctShown });
    ring.update({ pct: nt ? 0 : pctShown, count: p.done, state: stateCls, center: mode === 'ready' ? 'tick' : nt ? 'count' : 'pct', sub, phases: nt ? [] : doc.phases, label });

    let ey = '', eyCls = 'eyebrow', head = '', whenParts = [], showNow = false, showTodo = false, showActs = false, todo = '', todoTitle = t('whatToDo');
    const stepTxt = ph ? (nt ? phaseName(ph) : t('stepOf', { phase: phaseName(ph), n: dv.curPhaseIdx + 1, of: doc.phases.length })) : '';
    if (mode === 'running' || mode === 'restarting') {
      if (mode === 'restarting' && doc.restart) {
        ey = t('restartingEyebrow');
        const rem = doc.restart.typicalSec - (ctx.now - doc.restart.started) / 1000;
        head = rem > 30 ? t('backIn', { t: durMin(Math.max(60, rem)) }) : t('backSoon');
        whenParts = [t('restartText')];
      } else {
        ey = stepTxt || (doc.state === 'waiting' ? t('startingUp') : '');
        head = left ? (doc.eta.rough ? t('roughLeft', { t: durMin(doc.eta.leftSec) }) : left) : (doc.state === 'waiting' ? t('startingUp') : t('workingOnIt'));
        if (doc.eta && doc.eta.leftSec >= 120) whenParts.push([t('doneAround') + ' ', h('b', { text: fmtTime(finishAt()) })]);
        if (doc.started !== null) whenParts.push({ cls: 'st', text: t('startedAt', { time: fmtTime(doc.started) }) });
        if (doc.eta && doc.eta.usualSec) whenParts.push(t('usually', { t: durMin(doc.eta.usualSec) }));
        if (dv.noChange) { ey = t('noChangeEyebrow', { t: durMin(dv.stillSec) }); eyCls = 'eyebrow calm'; }
      }
      showNow = !!doc.current;
    } else if (mode === 'stale') {
      ey = t('staleEyebrow', { t: durMin(dv.quietSec) }); eyCls = 'eyebrow warn';
      head = doc.current ? t('lastSeen', { what: t(VERB[doc.current.state] || 'verbOther', { name: doc.current.name }) }) : t('waitingNews');
      whenParts = [t('timePaused')];
    } else if (mode === 'idle') {
      ey = t('idleEyebrow'); eyCls = 'eyebrow ok'; head = t('idleTitle'); whenParts = [t('idleText')];
    } else if (mode === 'ready') {
      ey = t('readyEyebrow', { time: fmtTime(doc.ended !== null ? doc.ended : doc.lastNews) }); eyCls = 'eyebrow ok';
      head = ctx.view === 's' ? t('readyTitle') : t('readyTitleTech');
      const took = doc.started !== null && doc.ended !== null ? (doc.ended - doc.started) / 1000 : null;
      if (took !== null) {
        const u = doc.eta && doc.eta.usualSec;
        whenParts.push(u && took < u * .95 ? t('fasterThanUsual', { t: durMin(took) }) : u && took > u * 1.1 ? t('slowerThanUsual', { t: durMin(took) }) : t('took', { t: durMin(took) }));
      }
      if (p.done) whenParts.push(t('readyItems', { n: p.done }));
      showTodo = ctx.view === 's'; todoTitle = t('readyNote'); todo = t('readyNoteMore');
    } else if (mode === 'failed') {
      ey = nt ? t('failedEyebrowNoTotal') : t('failedEyebrow', { pct: pctShown }); eyCls = 'eyebrow err';
      head = (doc.result && doc.result.summary) || t('failedTitle');
      const bad = doc.items.find(i => i.state === 'failed');
      if (bad && !head.includes(bad.name)) whenParts.push(ctx.view === 't' && bad.code ? bad.name + ' · ' + bad.code : bad.name);
      const errF = doc.findings.find(f => f.severity === 'error');
      todo = ctx.view === 's' ? ((doc.result && doc.result.simpleTodo) || (errF && errF.simpleTodo) || t('genericTodo', { ref: doc.reference || t('none') }))
        : ((errF && errF.todo) || (doc.result && doc.result.simpleTodo) || t('genericTodo', { ref: doc.reference || t('none') }));
      showTodo = true; showActs = true;
    }
    setClass(eyebrow, eyCls); txt(eyebrow, ey); eyebrow.hidden = !ey;
    txt(h1, head);
    // Each part is a span that carries its own " · " separator as text, so the accessible text reads right
    // and a part hidden on phones takes its separator with it.
    const wk = JSON.stringify(whenParts.map(x => Array.isArray(x) ? x.map(y => typeof y === 'string' ? y : y.textContent) : typeof x === 'string' ? x : x.text));
    if (when.dataset.k !== wk) {
      when.dataset.k = wk;
      clear(when);
      whenParts.forEach((x, i) => {
        const sep = i ? ' · ' : '';
        if (Array.isArray(x)) when.appendChild(h('span', null, sep, x));
        else if (typeof x === 'string') when.appendChild(h('span', null, sep + x));
        else when.appendChild(h('span', { class: x.cls }, sep + x.text));
      });
    }
    when.hidden = !whenParts.length;
    // now card
    nowCard.hidden = !showNow;
    if (showNow) {
      const cu = doc.current;
      const ic = RUNNING_ITEM.has(cu.state) ? 'run' : cu.state === 'failed' ? 'err' : cu.state === 'done' ? 'done' : 'wait';
      if (nowIc.dataset.k !== ic) { nowIc.dataset.k = ic; replaceKids(nowIc, icon(ic === 'run' ? 'run' : ic === 'err' ? 'err' : ic === 'done' ? 'done' : 'wait', 'ic ' + (ic === 'run' ? 'ic-run' : ic === 'err' ? 'ic-err' : ic === 'done' ? 'ic-done' : 'ic-wait'))); }
      txt(nowIt, t(VERB[cu.state] || 'verbOther', { name: cu.name }));
      nowBar.hidden = cu.pct === null; if (cu.pct !== null) width(nowBarI, cu.pct);
      txt(nowPc, cu.pct === null ? '' : pctFmt(cu.pct) + ' %');
    }
    todoBox.hidden = !showTodo;
    if (showTodo) {
      txt(todoEy, todoTitle); txt(todoP, todo);
      setClass(todoBox, 'todo-box todo' + (mode === 'ready' ? ' okbox' : ''));
    }
    acts.hidden = !showActs;
    // eta band (technical)
    renderEta(dv);
  }

  function renderEta(dv) {
    const e = doc.eta;
    // The band compares with history; without history (no usual time, no runs) it says nothing, so it is hidden.
    const show = !!(e && doc.started !== null && (e.usualSec || e.runs > 0) && (dv.mode === 'running' || dv.mode === 'restarting'));
    eta.hidden = !show;
    if (!show) return;
    const el = Math.max(0, (ctx.now - doc.started) / 1000);
    const lo = el + e.lowSec, hi = el + e.highSec, pr = el + e.leftSec;
    const max = Math.max(hi * 1.15, (e.usualSec || 0) * 1.6, el + 60);
    const pc = v => clamp(v / max * 100, 0, 100);
    etaEls.band.style.left = pc(lo).toFixed(1) + '%'; etaEls.band.style.width = Math.max(1, pc(hi) - pc(lo)).toFixed(1) + '%';
    width(etaEls.done, pc(el));
    etaEls.proj.style.left = pc(el).toFixed(1) + '%'; etaEls.proj.style.width = Math.max(0, pc(pr) - pc(el)).toFixed(1) + '%';
    etaEls.mk.style.left = pc(el).toFixed(1) + '%';
    txt(etaL[0], '0');
    const v = e.verdict === 'onTrack' ? ['v-ok', t('vOnTrack')] : e.verdict === 'slower' ? ['v-slow', t('vSlower')] : e.verdict === 'muchSlower' ? ['v-slow', t('vMuchSlower')] : null;
    const range = durMin(lo) === durMin(hi) ? t('etaOne', { a: durMin(hi) }) : t('etaRange', { a: lo < 3600 && hi < 3600 ? String(Math.round(lo / 60)) : durMin(lo), b: durMin(hi) });
    const key = range + (v ? v[1] : '');
    if (etaL[1].dataset.k !== key) {
      etaL[1].dataset.k = key;
      replaceKids(etaL[1], range, v ? ' · ' : '', v ? h('span', { class: v[0], text: v[1] }) : null);
    }
    txt(etaL[2], durMin(max));
    attr(eta, 'aria-label', range + (v ? ', ' + v[1] : ''));
  }

  function renderSide(dv) {
    const mode = dv.mode;
    // simple reassurance
    const who = doc.sharedBy || doc.org || t('rWhoDefault');
    const fk = mode + who + doc.kind + ctx.seKey + (ctx.se - ctx.now > 86400000);
    if (friendly.dataset.k !== fk) {
      friendly.dataset.k = fk;
      clear(friendly); clear(tips);
      const tip = (ic, ...kids) => tips.appendChild(h('li', null, icon(ic), h('span', null, kids)));
      const linkLeft = ctx.se - ctx.now;
      const closeTip = linkLeft > 86400000 ? t('rClose', { t: dur(linkLeft / 1000, true) }) : t('rCloseSoon', { when: fmtDate(ctx.se) });
      if (mode === 'ready') { friendly.append(h('b', { text: t('rReady') }), ' ', t('rReadyMore')); tip('clock', closeTip); }
      else if (mode === 'stale') {
        friendly.append(h('b', { text: t('rQuiet') }), ' ', t('rQuietMore'));
        tip('info', t('rPlugged') + ' ', h('b', { text: t('rReadyWord') }), '.');
        tip('clock', closeTip);
      }
      else if (mode === 'failed') { friendly.append(h('b', { text: t('rFailed') }), ' ', t('rFailedMore')); tip('clock', closeTip); }
      else if (mode === 'idle') { friendly.append(h('b', { text: t('idleTitle') }), ' ', t('idleText')); tip('clock', closeTip); }
      else {
        friendly.append(h('b', { text: t(doc.kind === 'autopilot' ? 'rNewPc' : 'rThisPc', { who }) }), ' ', t('rMore'));
        tip('restart', t('rRestart'));
        tip('info', t('rPlugged') + ' ', h('b', { text: t('rReadyWord') }), '.');
        tip('clock', closeTip);
      }
    }
    // technical facts
    const p = doc.progress;
    txt(countEls.done, NUM.format(p.done)); txt(countEls.running, NUM.format(p.running)); txt(countEls.waiting, NUM.format(p.waiting)); txt(countEls.failed, NUM.format(p.failed));
    txt(factEls.fProfile, doc.profile || t('none')); attr(factEls.fProfile, 'title', doc.profile || null);
    const uk = (doc.user ? 'u' : 'h') + ctx.hideNames;
    if (factEls.fUser.dataset.k !== uk || (doc.user && !ctx.hideNames && factEls.fUser.textContent !== doc.user)) {
      factEls.fUser.dataset.k = uk;
      if (doc.user && !ctx.hideNames) replaceKids(factEls.fUser, doc.user);
      else replaceKids(factEls.fUser, h('span', { class: 'hid' }, icon('eye'), doc.user ? t('hiddenDisplay') : t('hiddenShared')));
    }
    txt(factEls.fWindows, doc.os ? doc.os.replace(/^Windows /, '') : t('none')); attr(factEls.fWindows, 'title', doc.os);
    txt(factEls.fStarted, doc.started === null ? t('none') : t(doc.ended !== null ? 'ranFor' : 'runningFor', { time: fmtTime(doc.started), t: durMin(((doc.ended !== null ? doc.ended : ctx.now) - doc.started) / 1000) }));
    txt(factEls.fAgent, doc.agent.version ? t('agentLine', { v: doc.agent.version, t: dur(doc.agent.liveEverySec) }) : t('none'));
    txt(factEls.fReference, doc.reference || t('none'));
    attr(hideBtn, 'aria-pressed', String(!!ctx.hideNames));
  }

  function renderHeart(dv) {
    const ups = doc.uploads;
    heartBox.hidden = ups.length < 2;
    if (ups.length < 2) return;
    const end = doc.ended !== null ? Math.min(doc.ended + 60000, ctx.now) : ctx.now;
    const start = Math.max(end - 1800000, ups[0]);
    const span = Math.max(60000, end - start);
    const bin = Math.max(span / 40, doc.agent.uploadEverySec * 1500);
    const n = Math.max(1, Math.min(60, Math.ceil(span / bin)));
    const key = n + ':' + ups[ups.length - 1] + ':' + Math.floor(end / bin) + dv.stale;
    if (key === hKey) return;
    hKey = key;
    const bins = new Array(n).fill('gap');
    for (const u of ups) { const i = Math.floor((u - start) / bin); if (i >= 0 && i < n) bins[i] = ''; }
    if (doc.restart) { const i = Math.floor((doc.restart.started - start) / bin); if (i >= 0 && i < n && bins[i] === 'gap') bins[i] = 'rb'; }
    const lastUp = ups[ups.length - 1];
    if (dv.stale) for (let i = 0; i < n; i++) if (start + i * bin > lastUp && bins[i] === 'gap') bins[i] = 'stale';
    clear(heart);
    let gaps = 0, longest = 0, longestAt = null, run = 0;
    bins.forEach((b, i) => {
      heart.appendChild(h('i', { class: b }));
      if (b === 'gap' || b === 'stale' || b === 'rb') { run++; if (run === 1) gaps++; if (run * bin > longest) { longest = run * bin; longestAt = start + (i - run + 1) * bin; } } else run = 0;
    });
    txt(heartL[0], t('uploadsLast', { t: durMin(span / 1000) }));
    txt(heartL[1], longestAt !== null && longest >= 60000 ? t('gapAt', { time: fmtTime(longestAt) }) : '');
    attr(heart, 'aria-label', t('heartLabel', { t: durMin(span / 1000), gaps }));
  }

  function renderPhases(dv) {
    const kindName = t('kind_' + doc.kind);
    txt(phMeta, t('phasesMeta', { kind: kindName, n: doc.progress.total }));
    phSec.hidden = !doc.phases.length;
    const seen = new Set();
    doc.phases.forEach((p, i) => {
      seen.add(p.key);
      let e = phEls.get(p.key);
      if (!e) {
        e = { li: h('li', { class: 'phase' }), ic: h('span'), nm: h('span'), pm: h('div', { class: 'pm' }), bi: h('i'), bar: null, sr: h('span', { class: 'sr' }), st: '' };
        e.bar = h('div', { class: 'bar' }, e.bi);
        e.li.append(h('div', { class: 'ph' }, e.ic, e.nm), e.pm, e.bar, e.sr);
        phEls.set(p.key, e);
      }
      const st = p.state === 'running' && dv.stale ? 'stale' : p.state;
      const cl = 'phase ' + p.state + (dv.stale && p.state === 'running' ? ' stale' : '');
      if (e.st !== st) {
        const was = e.st;
        replaceKids(e.ic, stateIcon(st));
        if (was && was !== 'done' && st === 'done') { e.li.classList.add('pop'); setTimeout(() => e.li.classList.remove('pop'), 400); }
        e.st = st;
      }
      if (!e.li.className.startsWith(cl)) e.li.className = cl;
      txt(e.nm, phaseName(p));
      const durTxt = p.started !== null ? durMin(((p.ended !== null ? p.ended : ctx.now) - p.started) / 1000) : '';
      let meta;
      if (p.state === 'done') meta = durTxt ? t('ofDur', { done: p.done, total: p.total, t: durTxt }) : t('ofOnly', { done: p.done, total: p.total });
      else if (p.state === 'running') meta = durTxt ? t('ofSoFar', { done: p.done, total: p.total, t: durTxt }) : t('ofOnly', { done: p.done, total: p.total });
      else if (p.state === 'failed') meta = t('stoppedPh', { done: p.done, total: p.total });
      else if (p.state === 'skipped') meta = t('skippedPh');
      else if (p.done > 0) meta = t('ofOnly', { done: p.done, total: p.total });
      else meta = ctx.view === 's' ? t('upNext') : t('nWaiting', { n: Math.max(0, p.total - p.done) });
      txt(e.pm, meta);
      setClass(e.bar, 'bar' + (p.state === 'done' ? ' ok' : p.state === 'failed' ? ' err' : dv.stale && p.state === 'running' ? ' warn' : p.state === 'running' ? '' : ' dim'));
      width(e.bi, p.total ? p.done / p.total * 100 : p.state === 'done' ? 100 : 0);
      txt(e.sr, ', ' + t({ done: 'phDone', running: 'phRunning', waiting: 'phWaiting', failed: 'phFailed', skipped: 'phSkipped', stale: 'phRunning' }[st]));
      if (phList.children[i] !== e.li) phList.insertBefore(e.li, phList.children[i] || null);
    });
    for (const [k, e] of phEls) if (!seen.has(k)) { e.li.remove(); phEls.delete(k); }
    phList.style.gridAutoFlow = doc.phases.length > 6 ? 'row' : '';
    phList.style.gridTemplateColumns = doc.phases.length > 6 ? 'repeat(auto-fill, minmax(200px, 1fr))' : '';
  }

  function renderRecent(dv) {
    const list = [];
    if (doc.current && (dv.mode === 'running' || dv.mode === 'restarting')) list.push({ run: true, name: doc.current.name, verb: t('st_' + doc.current.state).toLowerCase(), time: t('nowWord') });
    for (const r of doc.recentDone) list.push({ run: false, name: r.name, time: fmtTime(r.ended) });
    txt(recMeta, doc.progress.total ? t('nOfDone', { done: doc.progress.done, total: doc.progress.total }) : '');
    const key = JSON.stringify(list);
    if (key !== recKey) {
      recKey = key;
      clear(recList);
      for (const r of list) recList.appendChild(h('li', null, r.run ? icon('run', 'ic ic-run') : icon('done', 'ic ic-done'), r.run ? h('b', { class: 'nm', text: r.name }) : h('span', { class: 'nm', text: r.name }), r.verb ? h('span', { class: 't3', text: r.verb }) : null, h('time', { text: r.time })));
      if (!list.length) recList.appendChild(h('li', { class: 't3', text: t('none') }));
    }
    recCard.hidden = !list.length;
    const org = doc.org;
    txt(helpP, t('helpText', { who: org ? t('helpWho', { org }) : t('helpWhoDefault') }));
    txt(refSpan, doc.reference || t('none'));
    helpCard.hidden = !doc.reference;
  }

  function groupsOf() {
    const byPhase = new Map();
    for (const p of doc.phases) byPhase.set(p.key, []);
    const other = [];
    for (const it of doc.items) (byPhase.get(it.phase) || other).push(it);
    const curKey = doc.current && doc.current.id ? (doc.items.find(i => i.id === doc.current.id) || {}).phase : null;
    const runKey = (doc.phases.find(p => p.state === 'running') || {}).key;
    const first = curKey || runKey;
    const order = doc.phases.map(p => p.key);
    order.sort((a, b) => (b === first) - (a === first) || (byPhase.get(b).some(i => i.state === 'failed')) - (byPhase.get(a).some(i => i.state === 'failed')));
    const rank = it => it.state === 'failed' ? 0 : RUNNING_ITEM.has(it.state) ? 1 : it.state === 'done' ? 2 : it.state === 'waiting' ? 3 : 4;
    const sortItems = a => a.sort((x, y) => rank(x) - rank(y) || (rank(x) === 2 ? (y.ended || 0) - (x.ended || 0) : 0));
    const groups = order.map(k => ({ phase: doc.phases.find(p => p.key === k), items: sortItems(byPhase.get(k)) })).filter(g => g.items.length || doc.folded[g.phase.key]);
    if (other.length) groups.push({ phase: null, items: sortItems(other) });
    return groups;
  }
  function matches(it) {
    if (filterMode === 'run' && !RUNNING_ITEM.has(it.state)) return false;
    if (filterMode === 'err' && it.state !== 'failed') return false;
    if (filterText && !(it.name.toLowerCase().includes(filterText) || (it.meta || '').toLowerCase().includes(filterText) || (it.code || '').toLowerCase().includes(filterText) || it.kind.toLowerCase().includes(filterText))) return false;
    return true;
  }

  // Two-letter tiles must differ within the list: same initials get the next distinct letter or a digit.
  let avKey = '', avMap = new Map();
  function avatars() {
    const key = doc.items.map(i => i.id + i.name).join('|');
    if (key === avKey) return avMap;
    avKey = key; avMap = new Map();
    const used = new Set();
    for (const it of doc.items) {
      let code = initials(it.name);
      if (used.has(code)) {
        const chars = it.name.toUpperCase().replace(/[^\p{L}\p{N}]/gu, '');
        const first = code[0];
        let found = null;
        for (const c of chars.slice(1)) if (!used.has(first + c)) { found = first + c; break; }
        const ALNUM = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789';
        for (let k = 0; !found && k < ALNUM.length; k++) if (!used.has(first + ALNUM[k])) found = first + ALNUM[k];
        for (let a = 0; !found && a < ALNUM.length; a++) for (let b = 0; !found && b < ALNUM.length; b++) if (!used.has(ALNUM[a] + ALNUM[b])) found = ALNUM[a] + ALNUM[b];
        code = found || '··';
      }
      used.add(code); avMap.set(it.id, code);
    }
    return avMap;
  }
  function renderItems() {
    if (!doc) return;
    const p = doc.progress;
    txt(itMeta, t('itemsMeta', { done: p.done, running: p.running, waiting: p.waiting, failed: p.failed }));
    const groups = groupsOf();
    const want = [];
    let shown = 0, total = 0;
    for (const g of groups) {
      const items = g.items.filter(matches);
      total += items.length;
      const take = items.slice(0, Math.max(0, windowN - shown));
      shown += take.length;
      const fold = g.phase && !filterText && filterMode === 'all' ? doc.folded[g.phase.key] : null;
      if (!take.length && !fold) continue;
      want.push({ g, take, fold });
    }
    // Rebuild group shells cheaply; rows are reused by id so nothing flickers.
    const frag = document.createDocumentFragment();
    const seen = new Set();
    for (const { g, take, fold } of want) {
      const ph = g.phase;
      const gid = 'g-' + (ph ? ph.key : '_other').replace(/[^a-z0-9_-]/g, '_');
      const head = h('h3', { class: 'group-h', attrs: { id: gid } }, ph ? phaseName(ph) : t('otherPhase'), h('span', { class: 'gcount', text: ph ? groupCount(ph) : '' }));
      const ul = h('ul', { class: 'items', attrs: { 'aria-labelledby': gid } });
      for (const it of take) { seen.add(it.id); ul.appendChild(row(it)); }
      const li = h('li', null, head, ul);
      if (fold) li.appendChild(h('span', { class: 'more', text: fold.label ? t('moreDoneLabel', { n: fold.done, label: fold.label }) : t('moreDone', { n: fold.done }) }));
      frag.appendChild(li);
    }
    for (const id of [...rowEls.keys()]) if (!seen.has(id)) rowEls.delete(id);
    clear(itList); itList.appendChild(frag);
    itEmpty.hidden = !!want.length;
    moreBtn.hidden = total <= shown;
    txt(moreBtn, t('showMore', { n: Math.min(ITEM_WINDOW, total - shown), shown, total }));
    firstItems = false;
  }
  function groupCount(ph) {
    const d = ph.started !== null && ph.ended !== null ? durMin((ph.ended - ph.started) / 1000) : '';
    if (ph.state === 'running') return t('groupRunning', { done: ph.done, total: ph.total });
    if (ph.state === 'done' && d) return t('groupDone', { done: ph.done, total: ph.total, t: d });
    return t('groupOf', { done: ph.done, total: ph.total });
  }
  function row(it) {
    let e = rowEls.get(it.id);
    if (!e) {
      e = { li: h('li', { class: 'row' + (firstItems ? '' : ' new') }), av: h('span', { class: 'av', attrs: { 'aria-hidden': 'true' } }), nm: h('div', { class: 'nm' }), ds: h('div', { class: 'ds' }), pill: h('span', { class: 'pill' }), bar: h('div', { class: 'bar live' }, h('i')), du: h('span', { class: 'du' }), k: '' };
      e.li.append(e.av, h('div', { class: 'txtcol' }, e.nm, e.ds), h('div', { class: 'stack' }, e.pill, e.bar), e.du);
      rowEls.set(it.id, e);
      if (!firstItems) setTimeout(() => e.li.classList.remove('new'), 400);
    }
    const isCur = doc.current && doc.current.id === it.id;
    const durTxt = it.started !== null ? dur(((it.ended !== null ? it.ended : ctx.now) - it.started) / 1000) : '';
    const k = JSON.stringify([it, isCur, durTxt, avatars().get(it.id), ctx.view]);
    if (e.k === k) return e.li;
    const pillOld = e.pill.className;
    e.k = k;
    setClass(e.li, 'row' + (isCur ? ' cur' : '') + (it.state === 'failed' ? ' bad' : '') + (e.li.classList.contains('new') ? ' new' : ''));
    txt(e.av, avatars().get(it.id) || initials(it.name));
    txt(e.nm, it.name); attr(e.nm, 'title', it.name.length > 40 ? it.name : null);
    // Technical: an item named from names.json keeps the label the device gave it, with the start of its ID.
    txt(e.ds, [it.kind, it.meta, ctx.view === 't' && it.was ? it.was : null, it.tries > 1 ? t('tryN', { n: it.tries }) : null].filter(Boolean).join(' · '));
    let pl = t('st_' + it.state);
    if (it.chip) pl = it.chip;
    else {
      if (RUNNING_ITEM.has(it.state) && it.pct !== null && it.state !== 'restart') pl += ' · ' + pctFmt(it.pct) + ' %';
      if (it.state === 'failed' && it.code) pl += ' · ' + it.code;
    }
    txt(e.pill, pl);
    const pc = 'pill ' + (PILL[it.state] || 'skip');
    if (pillOld && pillOld !== 'pill' && pillOld !== pc && !pillOld.startsWith(pc)) { e.pill.className = pc + ' pop'; } else setClass(e.pill, pc);
    e.bar.hidden = !(RUNNING_ITEM.has(it.state) && it.pct !== null && it.state !== 'restart');
    if (!e.bar.hidden) width(e.bar.firstChild, it.pct);
    txt(e.du, it.state === 'waiting' ? '' : durTxt);
    return e.li;
  }

  function renderFindings() {
    const list = doc.findings.slice().sort((a, b) => ({ error: 0, warning: 1, info: 2 }[a.severity] - { error: 0, warning: 1, info: 2 }[b.severity]) || (b.time || 0) - (a.time || 0));
    const key = JSON.stringify(list) + findAll;
    if (key === fKey) return;
    fKey = key;
    const n = { error: 0, warning: 0, info: 0 };
    list.forEach(f => n[f.severity]++);
    txt(fMeta, t('findingsMeta', { e: n.error, w: n.warning, i: n.info }).replace(/ · $/, ''));
    clear(fList);
    if (!list.length) fList.appendChild(h('div', { class: 't3', text: t('noFindings') }));
    for (const f of findAll ? list : list.slice(0, 5)) {
      const dl = h('dl');
      if (f.happened) dl.appendChild(h('div', null, h('dt', { text: t('whatHappened') }), h('dd', { text: f.happened })));
      if (f.todo) dl.appendChild(h('div', null, h('dt', { class: 'do', text: t('whatToDo') }), h('dd', { text: f.todo })));
      fList.appendChild(h('article', { class: 'finding ' + f.severity },
        h('h3', { class: 'fh' }, h('span', { class: 'sev', text: t('sev_' + f.severity) }), h('span', { class: 'ttl', text: f.title }), f.time !== null ? h('time', { text: fmtTime(f.time) }) : null),
        dl.children.length ? dl : null));
    }
    if (list.length > 5) {
      const b = h('button', { class: 'btn sm more-btn', attrs: { type: 'button', 'aria-expanded': String(findAll) }, text: findAll ? t('showFewer') : t('showAllFindings', { n: list.length }) });
      b.addEventListener('click', () => { findAll = !findAll; renderFindings(); });
      fList.appendChild(b);
    }
  }

  function renderActivity() {
    const a = doc.activity;
    aCard.hidden = !a;
    if (!a) return;
    const key = JSON.stringify(a) + doc.written;
    if (key === aKey) return;
    aKey = key;
    const sum = a.done.reduce((x, y) => x + y, 0);
    const since = doc.written - a.done.length * a.bucketSec * 1000;
    txt(aTitle, t('activity', { t: dur(a.bucketSec, true) }));
    txt(aMeta, t('since', { time: fmtTime(since) }));
    const perMin = sum / Math.max(1, a.done.length * a.bucketSec / 60);
    replaceKids(aBig, NUM.format(sum), ' ', h('small', { text: t('perMin', { n: NUM.format(Math.round(perMin * 10) / 10) }) }));
    replaceKids(aChart, barsSvg(a.done, { w: 170, h: 40, unit: '', labels: a.done.map((_, i) => fmtTime(since + i * a.bucketSec * 1000)) }));
    attr(aChart, 'aria-label', t('actLabel', { n: sum, time: fmtTime(since) }));
  }

  return { el: root, update };
}
