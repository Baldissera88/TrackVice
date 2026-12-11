/* guard: first statement. Inside a frame the page shows one line and never reads the fragment. */
if (window.top !== window.self) {
  document.title = 'TrackVice Live';
  const m = document.createElement('main');
  m.className = 'framed';
  const sec = document.createElement('section');
  sec.className = 'card stpage st-framed';
  const h = document.createElement('h1');
  h.textContent = 'Open this page in its own tab';
  const p = document.createElement('p');
  p.textContent = 'For your safety this page does not work inside another page.';
  sec.append(h, p);
  m.appendChild(sec);
  document.body.appendChild(m);
  return;
}
