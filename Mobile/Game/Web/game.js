'use strict';
// Shows what the game sends, and tells the game what fingers do. The game itself knows nothing of HTML, and this page nothing of the rules.

// ============================================================ To and from the game
let port;
const send = (() => {
  if (window.webkit?.messageHandlers?.game) return m => webkit.messageHandlers.game.postMessage(JSON.stringify(m));
  if (location.protocol === 'file:') return m => port?.postMessage(JSON.stringify(m)); // Android
  let last = Promise.resolve(); // the preview in a browser
  return m => { const body = JSON.stringify(m); last = last.then(() => fetch('/in', { method: 'POST', body })).catch(() => { }); };
})();
const $ = id => document.getElementById(id);
const make = (tag, css, text) => { const e = document.createElement(tag); if (css) e.className = css; if (text !== undefined) e.textContent = text; return e; };

const all = new Map();       // the windows and controls, by number
const pictures = new Map();  // pictures and what waits for them
const drawings = new Map();
const canvases = new Set();
const dpr = Math.min(3, window.devicePixelRatio || 1);

const ICONS = {
  back: 'M15 4l-8 8 8 8', help: 'M9 9a3 3 0 1 1 4.5 2.6c-1 .6-1.5 1.2-1.5 2.4M12 17.6v.1M12 2.8a9.2 9.2 0 1 1 0 18.4 9.2 9.2 0 0 1 0-18.4z',
  again: 'M20 12a8 8 0 1 1-2.3-5.6M20 3v4.5h-4.5', auto: 'M5 9h14v10H5zM12 9V5M12 4.5v.1M9 13v1.5M15 13v1.5M2.5 12v4M21.5 12v4', speed: 'M4 5l8 7-8 7zM12 5l8 7-8 7z',
  film: 'M3 5h18v14H3zM7.5 5v14M16.5 5v14M3 9.7h4.5M3 14.3h4.5M16.5 9.7H21M16.5 14.3H21', play: 'M6 4l14 8-14 8z', people: 'M8.5 11a3.5 3.5 0 1 0 0-7 3.5 3.5 0 0 0 0 7zM2 20c0-4 3-6 6.500-6s6.500 2 6.500 6M16 4.500a3.300 3.300 0 0 1 0 6.300M18 14.500c2.500.700 4 2.500 4 5.500',
  army: 'M4 5h16M4 10h16M4 15h9M4 20h9M17.500 14v7M14 17.500h7', map: 'M3 6l6-2.500 6 2.500 6-2.500v15L15 21l-6-2.500L3 21zM9 3.500v15M15 6v15', symbols: 'M3 6h18v12H3zM3 6l18 12M21 6L3 18',
  settings: 'M4 7h9M17 7h3M4 17h3M11 17h9M15 4.800a2.200 2.200 0 1 0 0 4.400 2.200 2.200 0 0 0 0-4.400zM9 14.800a2.200 2.200 0 1 0 0 4.400 2.200 2.200 0 0 0 0-4.400z', files: 'M3 6h6l2 2.500h10V19H3z', about: 'M12 11v6M12 7.500v.1M12 2.800a9.200 9.200 0 1 1 0 18.400 9.200 9.200 0 0 1 0-18.400z',
  near: 'M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5',
  new: 'M6 3h8l4 4v14H6zM12 11v6M9 14h6', open: 'M3 19V5h6l2 2.500h8V10M3 19l3-9h16l-3 9z', import: 'M12 3v11M7.500 10l4.500 4.500 4.500-4.500M4 16v4h16v-4', save: 'M4 4h13l3 3v13H4zM8 4v5h7V4M8 20v-6h8v6', saveas: 'M4 4h12l3 3v4M4 4v16h7M8 4v5h6V4M14 20l6-6 1.500 1.500-6 6H14z',
  export: 'M12 15V4M7.500 8L12 3.500 16.500 8M4 14v6h16v-6', undo: 'M8 5L4 9l4 4M4 9h10a5.500 5.500 0 0 1 0 11H8', trash: 'M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v5M14 11v5'
};
const icon = name => `<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round"><path d="${ICONS[name] || ''}"/></svg>`;

// ============================================================ Windows and controls
const KINDS = {
  div: { make: () => make('div'), set: (e, d) => { if (d.x !== undefined && !d.k) e.textContent = d.x; } },
  window: {
    make: (id) => {
      const e = make('section'), head = make('header'), back = make('button'), title = make('h2'), help = make('button');
      back.innerHTML = icon('back'); help.innerHTML = icon('help'); back.setAttribute('aria-label', 'Back'); help.setAttribute('aria-label', 'Help');
      back.onclick = () => send({ k: 'back' }); help.onclick = () => send({ k: 'help' });
      head.append(back, title, help); e.append(head, e.body = make('div', 'body')); Object.assign(e, { head, title2: title, help });
      return e;
    },
    set: (e, d) => { e.title2.textContent = d.title; e.head.toggleAttribute('gone', !!d.first); e.help.toggleAttribute('gone', !!d.nohelp); },
    css: d => 'window' + (d.box ? ' box' : ''), room: e => e.body
  },
  tabs: {
    make: id => { const e = make('div'); e.names = make('div', 'names'); e.append(e.names); return e; },
    css: () => 'tabs',
    set: (e, d) => {
      const foot = (d.c || '').split(' ').includes('pages');
      e.names.className = 'names' + (foot ? ' foot' : '');
      while (e.names.children.length < d.names.length) { const n = e.names.children.length, b = make('button'); b.onclick = () => send({ k: 'pick', i: e.no, n }); e.names.append(b); }
      d.names.forEach((n, i) => { const b = e.names.children[i]; b.textContent = n; b.classList.toggle('on', i === d.on); });
    },
    after: (e, d) => {
      (d.k || []).forEach((k, i) => all.get(k)?.toggleAttribute('off', i !== d.on));
      if (e.on !== d.on) { e.on = d.on; const log = all.get((d.k || [])[d.on])?.querySelector('.log'); if (log) log.scrollTop = log.scrollHeight; } // the newest is what counts
    }, skip: 1
  },
  text: {
    make: () => make('div'), css: () => 'text',
    set: (e, d) => {
      if (!d.r) { if (e.textContent !== (d.x || '')) e.textContent = d.x || ''; return; }
      e.replaceChildren(...d.r.map(([t, colour, bold, link], n) => {
        const s = make(link ? 'a' : 'span', '', t);
        if (colour) s.style.color = colour; if (bold) s.style.fontWeight = 650;
        if (link) s.onclick = () => send({ k: 'link', i: e.no, n });
        return s;
      }));
    }
  },
  button: {
    make: () => { const e = make('button'); e.onclick = () => { if (e.held) { e.held = false; return; } send({ k: 'click', i: e.no }); }; return e; }, css: () => 'button',
    set: (e, d) => {
      const name = d.x === '\uE74D' ? 'trash' : d.icon;
      if (d.x === undefined) return;
      e.innerHTML = name ? icon(name) : '';
      if (d.x !== '\uE74D') e.append(make('span', '', d.x)); else e.setAttribute('aria-label', d.tip || 'Remove');
    }
  },
  file: {
    make: () => {
      const e = make('label'), i = make('input'); i.type = 'file'; e.words = make('span'); e.append(e.words, i);
      i.onchange = () => { const f = i.files[0]; if (!f) return; const r = new FileReader(); r.onload = () => send({ k: 'file', i: e.no, name: f.name, data: r.result.slice(r.result.indexOf(',') + 1) }); r.readAsDataURL(f); i.value = ''; };
      return e;
    }, css: () => 'button file', set: (e, d) => { e.words.textContent = d.x; if (window.webkit?.messageHandlers?.game && d.accept) e.querySelector('input').accept = d.accept; } // an iPhone would offer the camera as well; on Android every file can be chosen: phones know few types, and the game says so when it cannot read one
  },
  check: {
    make: () => { const e = make('label'), i = e.input = make('input'); i.type = 'checkbox'; e.words = make('span'); e.append(i, e.words); i.onchange = () => send({ k: 'set', i: e.no, on: i.checked }); return e; },
    css: () => 'check', set: (e, d) => { e.words.textContent = d.x || ''; e.input.checked = !!d.on; e.input.disabled = !!d.d; }
  },
  range: {
    make: () => { const e = make('input'); e.type = 'range'; e.step = 'any'; e.oninput = () => { e.busy = 1; send({ k: 'set', i: e.no, n: +e.value }); }; e.onchange = () => { e.busy = 0; }; return e; }, css: () => 'range',
    set: (e, d) => { e.min = d.min; e.max = d.max; if (!e.busy) e.value = d.n; }
  },
  bar: { make: () => { const e = make('div'); e.append(make('i')); return e; }, css: () => 'bar', set: (e, d) => { e.firstChild.style.width = 100 * d.n + '%'; } },
  image: { make: () => make('canvas'), css: () => '', set: (e, d) => symbol(e, d.n, 48) },
  input: { make: () => field('input'), css: () => 'field', set: setField },
  area: { make: () => field('textarea'), css: () => 'field', set: setField },
  select: {
    make: () => { const e = make('select'); e.onchange = () => send({ k: 'pick', i: e.no, n: e.selectedIndex }); return e; }, css: () => 'field',
    set: (e, d) => { const now = JSON.stringify(d.o); if (e.had !== now) { e.had = now; e.replaceChildren(...d.o.map(o => make('option', '', o))); } e.selectedIndex = d.n; }
  },
  list: { make: () => { const e = make('div'); e.onclick = ev => { const l = ev.target.closest('.line'); if (l) send({ k: 'pick', i: e.no, n: [...e.children].indexOf(l) }); }; return e; }, css: () => 'list' },
  details: { make: () => { const e = make('details'); e.append(make('summary')); return e; }, set: (e, d) => { e.firstChild.textContent = d.head; }, skip: 1 },
  canvas: { make: () => surface(make('div')), css: () => 'canvas' },
  film: { make: () => { const e = make('div'); e.append(e.glass = make('canvas')); surface(e); return filmFingers(e); }, css: () => 'screen' }
};

function field(tag) {
  const e = make(tag);
  e.autocomplete = 'off'; e.setAttribute('autocorrect', 'off'); e.spellcheck = false;
  e.oninput = () => send({ k: 'text', i: e.no, x: e.value });
  e.onblur = () => send({ k: 'blur', i: e.no });
  e.onkeydown = ev => { if (ev.key === 'Enter' && tag === 'input') e.blur(); };
  return e;
}
function setField(e, d) {
  if (e.ver !== d.ver) { e.ver = d.ver; if (e.value !== d.x) e.value = d.x; }
  e.placeholder = d.ph || ''; e.readOnly = !!d.fixed;
  if (d.digits) e.inputMode = 'numeric'; else if (d.number) e.inputMode = 'decimal';
  e.autocapitalize = d.caps ? 'characters' : 'sentences';
  if (d.most) e.maxLength = d.most;
}

function setKids(room, kids, skip) {
  let at = room.children[skip] || null;
  for (const k of kids) if (k === at) at = at.nextSibling; else room.insertBefore(k, at);
  while (at) { const next = at.nextSibling; at.remove(); at = next; }
}

function element(id, d) {
  const kind = KINDS[d.t];
  let e = all.get(id);
  if (!e) { e = kind.make(id); e.no = id; all.set(id, e); }
  e.d = d;
  e.className = ((kind.css ? kind.css(d) : '') + ' ' + (d.c || '')).trim();
  if (e.styled !== (d.s || '')) e.style.cssText = e.styled = d.s || '';
  e.toggleAttribute('gone', !!d.h); e.toggleAttribute('unseen', !!d.v);
  if ('disabled' in e) e.disabled = !!d.d; else e.toggleAttribute('disabled', !!d.d);
  if (d.tip && !d.x) e.setAttribute('aria-label', d.tip);
  kind.set?.(e, d);
  if (d.k || kind.room || d.t === 'div' && d.x === undefined) {
    let kids = (d.k || []).map(k => all.get(k)).filter(Boolean);
    if (d.cells) kids = kids.map((k, i) => { const c = make('div', 'cell' + (d.cells[i]?.[1] ? ' wide' : '')); if (d.cells[i]?.[0]) c.append(make('small', '', d.cells[i][0])); c.append(k); return c; });
    setKids(kind.room ? kind.room(e) : e, kids, kind.skip || 0);
  }
  kind.after?.(e, d);
}

function rows(id, count, changed, chosen, show) {
  const e = all.get(id); if (!e) return;
  const end = e.scrollHeight - e.scrollTop - e.clientHeight < 40;
  while (e.children.length > count) e.lastChild.remove();
  for (let i = 0; i < changed.length; i += 2) {
    const l = line(changed[i + 1]), old = e.children[changed[i]];
    if (old) old.replaceWith(l); else e.append(l);
  }
  if (e.chosen) e.chosen.classList.remove('on');
  e.chosen = e.children[chosen]; e.chosen?.classList.add('on');
  if (show >= 0 && (end || !e.classList.contains('log'))) e.children[show]?.scrollIntoView({ block: 'nearest' });
}
function line(r) {
  const l = make('div', 'line');
  if (r.o) l.style.opacity = r.o; if (r.x) l.style.paddingLeft = 12 + r.x + 'px';
  if (r.m) { const m = make('i', 'm'); m.style.background = r.m; l.append(m); }
  if (r.i) { const c = make('canvas'); symbol(c, r.i, 42); l.append(c); }
  const w = make('div', 'w'), n = make('span', r.t === undefined ? 'n' : '', r.t ?? r.n); if (r.nc) n.style.color = r.nc; if (r.b) n.style.fontWeight = 650; w.append(n);
  if (r.d) { const d = make('span', 'd', r.d); if (r.dc) d.style.color = r.dc; w.append(d); }
  l.append(w);
  if (r.s || r.p || r.r) { const s = make('span', 'e', r.s || r.r || ''); if (r.sc) s.style.color = r.sc; if (r.p) s.append(make('b', 'p', r.p)); l.append(s); }
  return l;
}

// ============================================================ Drawing
const colours = document.createElement('canvas').getContext('2d');
const patterns = new Map(), paths = new Map();
function path(text) { let p = paths.get(text); if (!p) { if (paths.size > 3000) paths.clear(); paths.set(text, p = new Path2D(text)); } return p; }
function bounds(text) { // of the corners, which is enough for a gradient
  const c = [...text.matchAll(/[ML]?(-?[\d.]+)[ ,](-?[\d.]+)/g)], x = c.map(m => +m[1]), y = c.map(m => +m[2]), l = Math.min(...x), t = Math.min(...y);
  return [l, t, Math.max(...x) - l, Math.max(...y) - t];
}
function ink(g, b, box) {
  if (typeof b === 'string') return b;
  if (b.i) {
    const p = pictures.get(b.i); if (!p?.ready) return 'transparent';
    const key = b.i + ':' + b.w + ':' + b.h; let made = patterns.get(key);
    if (!made) { // mirrored, so that no edge shows
      const w = p.width, h = p.height, c = make('canvas'); [c.width, c.height] = [2 * w, 2 * h]; const q = c.getContext('2d');
      for (const [x, y] of [[0, 0], [1, 0], [0, 1], [1, 1]]) { q.setTransform(x ? -1 : 1, 0, 0, y ? -1 : 1, 2 * w * x, 2 * h * y); q.drawImage(p.image, 0, 0); }
      made = g.createPattern(c, 'repeat'); made.setTransform(new DOMMatrix([b.w / w, 0, 0, b.h / h, 0, 0])); patterns.set(key, made);
    }
    return made;
  }
  const [x, y, w, h] = typeof box === 'string' ? bounds(box) : box; let made;
  if (b.r) made = g.createRadialGradient(x + w / 2, y + h / 2, 0, x + w / 2, y + h / 2, Math.max(w, h) / 2 || 1);
  else { const a = b.l * Math.PI / 180; made = g.createLinearGradient(x, y, x + w * Math.cos(a), y + h * Math.sin(a)); }
  for (const [o, c] of b.s) made.addColorStop(o, c);
  return made;
}
function stroke(g, pen, box, p) {
  if (!pen || !pen[0] || !(pen[1] > 0)) return;
  g.strokeStyle = ink(g, pen[0], box); g.lineWidth = pen[1]; g.lineCap = pen[2] ? 'round' : 'butt'; g.lineJoin = pen[2] ? 'round' : 'miter';
  g.setLineDash(pen.length > 3 ? [Math.max(.1, pen[3]), pen[4]] : []);
  p ? g.stroke(p) : g.stroke();
}
function draw(g, commands) {
  let depth = 0;
  for (const c of commands) switch (c[0]) {
    case 's': g.save(); depth++; g.transform(c[1], c[2], c[3], c[4], c[5], c[6]); break;
    case 'o': g.save(); depth++; g.globalAlpha *= c[1]; break;
    case 'c': g.save(); depth++; g.clip(path(c[1])); break;
    case 'p': if (depth > 0) { depth--; g.restore(); } break;
    case 'g': { const p = path(c[3]); if (c[1]) { g.fillStyle = ink(g, c[1], c[3]); g.fill(p, c[4] ? 'evenodd' : 'nonzero'); } stroke(g, c[2], c[3], p); break; }
    case 'e': { const box = [c[3] - c[5], c[4] - c[6], 2 * c[5], 2 * c[6]]; g.beginPath(); g.ellipse(c[3], c[4], c[5], c[6], 0, 0, 7); if (c[1]) { g.fillStyle = ink(g, c[1], box); g.fill(); } stroke(g, c[2], box); break; }
    case 'r': { const box = c.slice(3, 7); g.beginPath(); c[7] ? g.roundRect(...box, c[7]) : g.rect(...box); if (c[1]) { g.fillStyle = ink(g, c[1], box); g.fill(); } stroke(g, c[2], box); break; }
    case 'l': g.beginPath(); g.moveTo(c[2], c[3]); g.lineTo(c[4], c[5]); stroke(g, c[1], [c[2], c[3], c[4] - c[2], c[5] - c[3]]); break;
    case 't': g.font = `${c[5]} ${c[4]}px system-ui,-apple-system,Roboto,sans-serif`; g.textBaseline = 'alphabetic'; g.fillStyle = ink(g, c[6], [c[1], c[2], c[4] * 5, c[4]]); g.fillText(c[3], c[1], c[2] + c[4] * 1.06); break;
    case 'i': { const p = pictures.get(c[1]); if (p?.ready) g.drawImage(p.image, c[2], c[3], c[4], c[5]); break; }
    case 'd': { const d = drawings.get(c[1]); if (d) draw(g, d); break; }
  }
  while (depth-- > 0) g.restore();
}
function symbol(canvas, id, width) { // the sign of a unit: 32 by 20
  const k = width * dpr / 34; [canvas.width, canvas.height] = [Math.ceil(34 * k), Math.ceil(21.25 * k)];
  const g = canvas.getContext('2d'); g.setTransform(k, 0, 0, k, k, k * .6); const d = drawings.get(id); if (d) draw(g, d);
}

function keep(id, image, width, height) {
  const p = pictures.get(id) || {}; Object.assign(p, { image, width, height, ready: true }); pictures.set(id, p);
  p.waiting?.forEach(f => f(p)); p.waiting = null;
  canvases.forEach(repaint);
}
const whenReady = (id, f) => { let p = pictures.get(id); if (p?.ready) return f(p); if (!p) pictures.set(id, p = {}); (p.waiting ||= []).push(f); };

// A picture that is painted here once. It can need another picture that is still on its way.
function painted(id, w, h, scale, commands) {
  const needs = new Set(JSON.stringify(commands).match(/"i":\d+|"i",\d+/g)?.map(s => +s.slice(4)) || []);
  const go = () => {
    for (const n of needs) if (!pictures.get(n)?.ready) return whenReady(n, go);
    const c = make('canvas'); [c.width, c.height] = [w, h]; const g = c.getContext('2d'); g.scale(scale, scale); draw(g, commands); keep(id, c, w, h);
  };
  go();
}

// ============================================================ Pictures that fingers can move
const sizes = new ResizeObserver(list => list.forEach(x => tellSize(x.target)));
function tellSize(e) {
  const w = e.clientWidth, h = e.clientHeight; if (!w || !h) return;
  const v = e.view, u = e.unit || 1, now = [w * v.z / u, h * v.z / u];
  limit(e);
  if (e.told && Math.abs(e.told[0] - now[0]) < .5 && Math.abs(e.told[1] - now[1]) < .5) return repaint(e);
  e.told = now; send({ k: 'size', i: e.no, w: now[0], h: now[1] });
}
function surface(e) {
  e.append(e.canvas = make('canvas')); e.view = { z: 1, x: 0, y: 0 }; canvases.add(e); sizes.observe(e);
  if (!e.glass) tableFingers(e);
  return e;
}
function limit(e) { const v = e.view, w = e.clientWidth, h = e.clientHeight; v.z = Math.min(7, Math.max(1, v.z)); v.x = Math.min(w * (v.z - 1), Math.max(0, v.x)); v.y = Math.min(h * (v.z - 1) + (v.z > 1 && !e.extra?.edit ? 56 : 0), Math.max(0, v.y)); } // room for the buttons over the lower edge
function repaint(e) {
  if (e.soon) return;
  e.soon = true;
  requestAnimationFrame(() => {
    e.soon = false;
    const w = e.clientWidth, h = e.clientHeight; if (!w || !h || !e.commands) return;
    const c = e.canvas, W = Math.round(w * dpr), H = Math.round(h * dpr); if (c.width !== W || c.height !== H) [c.width, c.height] = [W, H];
    const g = c.getContext('2d'), k = w * e.view.z / e.drawn[0]; // the drawing can still be of the size before the pinch
    g.setTransform(1, 0, 0, 1, 0, 0); g.clearRect(0, 0, W, H);
    g.setTransform(k * dpr, 0, 0, k * dpr, -e.view.x * dpr, -e.view.y * dpr);
    draw(g, e.commands);
  });
}
function paintOn(id, commands, w, h, extra) {
  const e = all.get(id); if (!e) return;
  Object.assign(e, { commands, drawn: [w, h], extra: extra || {} });
  if (extra?.u && e.unit !== extra.u) { e.unit = extra.u; tellSize(e); }
  // A unit that moves is looked at from nearby, if the player has not done so already. Afterwards the whole table is shown again.
  const f = e.extra.f, v = e.view;
  if (f && e.near !== f[0]) {
    e.near = f[0];
    if (v.z < 1.05 && w < 620) { const z = v.z = 2.4, k = e.clientWidth / w; v.x = f[1] * k * z - e.clientWidth / 2; v.y = f[2] * k * z - e.clientHeight / 2; e.lent = true; tellSize(e); }
  } else if (!f && e.lent) { e.lent = false; v.z = 1; tellSize(e); }
  repaint(e);
}

function tableFingers(e) {
  const fingers = new Map(); let mode = '', start, before, last = { t: 0 };
  const here = ev => { const b = e.getBoundingClientRect(); return { x: ev.clientX - b.left, y: ev.clientY - b.top }; };
  const inside = p => { const k = e.drawn[0] / (e.clientWidth * e.view.z); return { x: (p.x + e.view.x) * k, y: (p.y + e.view.y) * k }; };
  const tell = (a, p, n) => { const q = inside(p); send({ k: 'touch', i: e.no, a, x: +q.x.toFixed(2), y: +q.y.toFixed(2), n }); };
  const far = (a, b) => Math.hypot(a.x - b.x, a.y - b.y);
  const live = () => e.classList.contains('table') && e.drawn;
  const pair = () => { const [a, b] = [...fingers.values()]; return { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2, d: Math.max(20, far(a, b)) }; };
  const times = p => { const now = performance.now(), n = now - last.t < 380 && far(p, last) < 26 ? 2 : 1; last = { t: n === 2 ? 0 : now, x: p.x, y: p.y }; return n; };
  const zoom = (at, k) => { const v = e.view, z = Math.min(7, Math.max(1, v.z * k)); v.x = (v.x + at.x) * z / v.z - at.x; v.y = (v.y + at.y) * z / v.z - at.y; v.z = z; limit(e); repaint(e); e.lent = false; };
  e.onpointerdown = ev => {
    if (!live()) return;
    e.setPointerCapture(ev.pointerId); const p = here(ev); fingers.set(ev.pointerId, p);
    if (fingers.size === 1) { start = p; mode = 'wait'; }
    else if (fingers.size === 2) { if (mode === 'draw') tell('up', before); mode = 'pinch'; start = pair(); }
    before = p;
  };
  e.onpointermove = ev => {
    if (!fingers.has(ev.pointerId)) return;
    const p = here(ev); fingers.set(ev.pointerId, p);
    if (mode === 'pinch' && fingers.size >= 2) { const now = pair(); e.view.x += start.x - now.x; e.view.y += start.y - now.y; zoom(now, now.d / start.d); start = now; return; }
    if (mode === 'wait' && far(p, start) > 7) {
      const a = e.extra.a, k = a && e.clientWidth * e.view.z / e.drawn[0];
      mode = e.extra.edit ? 'draw' : a && far(start, { x: a[0] * k - e.view.x, y: a[1] * k - e.view.y }) < 38 ? 'aim' : 'pan';
      if (mode === 'draw') tell('down', start, 1);
      before = start;
    }
    if (mode === 'draw') tell('move', p); else if (mode === 'aim') tell('aim', p);
    else if (mode === 'pan') { e.view.x += before.x - p.x; e.view.y += before.y - p.y; limit(e); repaint(e); }
    before = p;
  };
  e.onpointerup = e.onpointercancel = ev => {
    if (!fingers.delete(ev.pointerId)) return;
    if (mode === 'pinch') { if (fingers.size < 2) { tellSize(e); mode = fingers.size ? 'rest' : ''; } return; }
    if (fingers.size) return;
    if (mode === 'wait' && ev.type === 'pointerup') { if (e.extra.edit) { tell('down', start, times(start)); tell('up', start); } else tell('tap', start); }
    else if (mode === 'draw') tell('up', before);
    mode = '';
  };
  // A button for those who do not pinch: the whole table, or as much of it as fills the screen
  const look = e.look = make('button', 'look'); look.innerHTML = icon('near'); look.setAttribute('aria-label', 'Nearer, or the whole table'); e.append(look);
  look.onpointerdown = ev => ev.stopPropagation();
  look.onclick = () => {
    const v = e.view, middle = { x: e.clientWidth / 2, y: e.clientHeight / 2 };
    zoom(middle, v.z > 1.05 ? 1 / v.z : Math.max(2, Math.min(3, Math.max(e.clientHeight * 1.5 / e.clientWidth, e.clientWidth / e.clientHeight / 1.5)))); tellSize(e);
  };
  let settled;
  e.onwheel = ev => { if (!live()) return; ev.preventDefault(); zoom(here(ev), Math.exp(-ev.deltaY / 400)); clearTimeout(settled); settled = setTimeout(() => tellSize(e), 200); };
}

function filmFingers(e) {
  const fingers = new Map();
  const middle = () => { const f = [...fingers.values()], x = f.reduce((s, p) => s + p.x, 0) / f.length, y = f.reduce((s, p) => s + p.y, 0) / f.length; return { x, y, d: f.length > 1 ? Math.max(20, Math.hypot(f[0].x - f[1].x, f[0].y - f[1].y)) : 0 }; };
  let last, sum = null;
  const add = (turn, tilt, near, x, y) => { // once for every picture
    if (!sum) { sum = [0, 0, 1, 0, 0]; requestAnimationFrame(() => { const s = sum; sum = null; send({ k: 'look', i: e.no, turn: s[0], tilt: s[1], near: s[2], x: s[3], y: s[4] }); }); }
    sum[0] += turn; sum[1] += tilt; sum[2] *= near; sum[3] += x; sum[4] += y;
  };
  e.onpointerdown = ev => { e.setPointerCapture(ev.pointerId); fingers.set(ev.pointerId, { x: ev.clientX, y: ev.clientY }); last = middle(); };
  e.onpointermove = ev => {
    if (!fingers.has(ev.pointerId)) return;
    fingers.set(ev.pointerId, { x: ev.clientX, y: ev.clientY }); const now = middle();
    if (fingers.size > 1) add(0, 0, now.d / last.d, last.x - now.x, now.y - last.y); else add(now.x - last.x, now.y - last.y, 1, 0, 0);
    last = now;
  };
  e.onpointerup = e.onpointercancel = ev => { fingers.delete(ev.pointerId); if (fingers.size) last = middle(); };
  e.onwheel = ev => { ev.preventDefault(); add(0, 0, Math.exp(-ev.deltaY / 500), 0, 0); };
  return e;
}

// ============================================================ Sound
let sound; const samples = new Map(), playing = new Set();
const speaker = () => sound ||= new (window.AudioContext || window.webkitAudioContext)();
addEventListener('pointerup', () => { if (sound?.state !== 'running') speaker().resume?.(); }, true);
const bytes = text => Uint8Array.from(atob(text), c => c.charCodeAt(0));
function play(id, loud, side, wait, pitch) {
  const s = samples.get(id); if (!s || speaker().state !== 'running') return;
  const from = sound.createBufferSource(), gain = sound.createGain(); from.buffer = s; from.playbackRate.value = pitch; gain.gain.value = loud;
  let end = gain; if (sound.createStereoPanner) { end = sound.createStereoPanner(); end.pan.value = side; gain.connect(end); }
  from.connect(gain); end.connect(sound.destination); from.start(sound.currentTime + wait); playing.add(from); from.onended = () => playing.delete(from);
}

// ============================================================ Messages
let busy;
const ORDERS = {
  e: element, l: rows, cv: paintOn,
  w: ids => {
    const kids = ids.map(i => all.get(i)); setKids($('windows'), kids, 0);
    const lowest = kids.findLastIndex(k => !k.d.box); kids.forEach((k, i) => k.toggleAttribute('hidden', i < lowest));
    if (kids.length) $('splash').hidden = true;
    document.activeElement?.blur?.();
  },
  x: ids => ids.forEach(i => { const e = all.get(i); if (!e) return; if (canvases.delete(e)) sizes.unobserve(e); if (e.parentNode?.closest?.('#windows') && !ids.includes(e.parentNode.no)) e.remove(); all.delete(i); }),
  dd: (id, commands) => drawings.set(id, commands),
  dx: ids => ids.forEach(i => { drawings.delete(i); pictures.delete(i); for (const k of patterns.keys()) if (k.startsWith(i + ':')) patterns.delete(k); }),
  im: (id, url) => { const i = new Image(); i.onload = () => keep(id, i, i.naturalWidth, i.naturalHeight); i.src = url; if (!pictures.has(id)) pictures.set(id, {}); },
  ir: painted,
  fr: delay => delay ? setTimeout(() => send({ k: 'frame' }), delay) : requestAnimationFrame(() => send({ k: 'frame' })),
  top: id => { const e = all.get(id); if (e) e.scrollTop = 0; },
  busy: on => { clearTimeout(busy); if (on) busy = setTimeout(() => { $('busy').hidden = false; }, 250); else $('busy').hidden = true; },
  load: (text, n) => { $('status').textContent = text; $('progress').style.width = 100 * n + '%'; },
  snd: (id, rate, data) => { const s = new Int16Array(bytes(data).buffer), b = speaker().createBuffer(1, s.length, rate), to = b.getChannelData(0); for (let i = 0; i < s.length; i++) to[i] = s[i] / 32768; samples.set(id, b); },
  play, hush: () => { playing.forEach(p => { try { p.stop(); } catch { } }); playing.clear(); },
  ...filmOrders(id => all.get(id), whenReady, bytes, m => send(m))
};
window.receive = list => { for (const [name, ...rest] of list) try { ORDERS[name](...rest); } catch (ex) { console.error(name, ex); } };

// A long press tells what a button does
let press;
addEventListener('pointerdown', ev => {
  $('tip').hidden = true; clearTimeout(press);
  let e = ev.target; while (e && !e.d?.tip) e = e.parentElement; if (!e) return;
  press = setTimeout(() => { $('tip').textContent = e.d.tip; $('tip').hidden = false; if (e.d.t === 'button') e.held = true; }, 550);
}, true);
for (const n of ['pointerup', 'pointercancel', 'scroll']) addEventListener(n, () => { clearTimeout(press); if (!$('tip').hidden) setTimeout(() => { $('tip').hidden = true; document.querySelectorAll('button').forEach(b => { b.held = false; }); }, 1500); }, true);
addEventListener('pointermove', ev => { if (Math.abs(ev.movementX) + Math.abs(ev.movementY) > 6) clearTimeout(press); }, true);
addEventListener('contextmenu', ev => { if (!ev.target.closest('input,textarea,.text')) ev.preventDefault(); });

// The game lays out the words on its pictures itself, so it has to know how wide the letters are
{
  let letters = ''; for (let c = 32; c < 384; c++) if (c < 127 || c > 160) letters += String.fromCharCode(c);
  letters += '–—‘’“”„•…′″→−×½¼¾°·';
  const widths = [400, 600].map(w => { colours.font = `${w} 100px system-ui,-apple-system,Roboto,sans-serif`; return [...letters].map(l => +(colours.measureText(l).width / 100).toFixed(4)); });
  const ready = () => send({ k: 'ready', dpr, still: matchMedia('(prefers-reduced-motion:reduce)').matches, letters, widths });
  if (location.protocol.startsWith('http')) { const s = new EventSource('/out'); s.onmessage = m => receive(JSON.parse(m.data)); s.onopen = () => { if (!s.told) { s.told = 1; ready(); } }; }
  else if (window.webkit?.messageHandlers?.game) ready();
  else addEventListener('message', ev => { if (ev.data !== 'port' || !ev.ports[0]) return; port = ev.ports[0]; port.onmessage = m => receive(JSON.parse(m.data)); ready(); });
}
