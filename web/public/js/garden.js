// The living parts of Salus that need measuring or a finger: vines around cards, dragging along the day,
// the opening flower, answers that blow away, and the page turn.
// painted.js paints the garden's vines and leaves. The drawn ones here are for the ocean, and for when a picture doesn't load.
// With reduced motion, vines and page turns never start, and the flower opens without swaying.
(() => {
  const svgNs = 'http://www.w3.org/2000/svg';
  const still = matchMedia('(prefers-reduced-motion: reduce)');
  const round = n => n.toFixed(1);

  // The full entrance plays once a day. The class shortens it from then on.
  const today = new Date().toDateString();
  const grown = () => document.documentElement.classList.add('grown');
  try { if (localStorage.getItem('salus.grownOn') === today) grown(); } catch { /* storage is blocked: play it each time */ }
  function finishedGrowing() {
    grown();
    try { localStorage.setItem('salus.grownOn', today); } catch { }
  }

  function add(parent, name, attributes) {
    const el = document.createElementNS(svgNs, name);
    for (const [k, v] of Object.entries(attributes)) el.setAttribute(k, v);
    parent.append(el);
    return el;
  }

  // ---------- The look (theme.css, ocean.css) ----------

  const root = document.documentElement;
  const look = () => root.dataset.look ?? null;
  const ocean = () => look() === 'ocean';
  function wear(name) {
    if (name === 'garden') delete root.dataset.look; else root.dataset.look = name;
    try { if (name === 'garden') localStorage.removeItem('salus.look'); else localStorage.setItem('salus.look', name); } catch { /* storage is blocked: it arrives with the first answer instead */ }
    document.querySelector('meta[name=theme-color]').content = getComputedStyle(root).getPropertyValue('--page').trim();
  }

  // ---------- Vines ----------

  // What grows along a stem: leaves and petals, or seaweed and shells.
  const garlands = {
    garden: ['M0 0C4 -9 14 -9 21 0C14 8 4 7 0 0Z', 'M0 0C2 -9 13 -10 14 -2C20 -1 18 9 11 7C6 11 -1 6 0 0Z'],
    ocean: ['M0 0C5 -7 10 -5 14 -3C19 -1 23 -5 28 -4C25 2 19 5 14 4C8 3 4 5 0 0Z', 'M0 0L5 -8A9 9 0 1 1 6 8Z']
  };

  /** A point and direction for any distance along the outline of a rounded box, clockwise from its bottom-left corner. */
  function outline(w, h, r) {
    const quarter = r * Math.PI / 2, turn = Math.PI / 2;
    const corner = (cx, cy, from) => u => [cx + r * Math.cos(from + u / r), cy + r * Math.sin(from + u / r)];
    const parts = [
      [h - 2 * r, u => [0, h - r - u]], [quarter, corner(r, r, 2 * turn)],
      [w - 2 * r, u => [r + u, 0]], [quarter, corner(w - r, r, 3 * turn)],
      [h - 2 * r, u => [w, r + u]], [quarter, corner(w - r, h - r, 0)],
      [w - 2 * r, u => [w - r - u, h]], [quarter, corner(r, h - r, turn)]
    ];
    const length = parts.reduce((sum, [size]) => sum + size, 0);
    const at = s => {
      s = ((s % length) + length) % length;
      for (const [size, point] of parts) { if (s <= size) return point(s); s -= size; }
      return parts[0][1](0);
    };
    return { length, at };
  }

  /** Two stems leave the bottom-left corner in opposite directions and meet at the top right. */
  function growVine(host) {
    const w = host.clientWidth, h = host.clientHeight;
    if (!w || !h) return;
    if (salusPaint.on()) { salusPaint.around(host, outline, finishedGrowing); return; }
    const svg = document.createElementNS(svgNs, 'svg');
    svg.setAttribute('aria-hidden', 'true');
    const { length, at } = outline(w, h, Math.min(28, h / 2));
    const end = length * 0.505, [leaf, flower] = garlands[ocean() ? 'ocean' : 'garden'];
    for (const way of [1, -1]) {
      const along = s => {
        const a = at(way * s), b = at(way * (s + 1)), dx = b[0] - a[0], dy = b[1] - a[1], wander = 3.2 * Math.sin(s / 17);
        return [a[0] - dy * wander, a[1] + dx * wander, Math.atan2(dy, dx) * 180 / Math.PI];
      };
      let d = '';
      for (let s = 0; s <= end; s += 5) { const [x, y] = along(s); d += `${s ? 'L' : 'M'}${round(x)} ${round(y)}`; }
      add(svg, 'path', { d, class: 'stem', pathLength: 1 });
      const gap = Math.max(27, end / 40); // big cards get wider gaps, not more leaves
      for (let s = 16, i = 0; s < end; s += gap, i++) {
        const [x, y, angle] = along(s), petal = i % 5 === 3, size = 0.8 + 0.35 * Math.abs(Math.sin(i * 2.3 + way));
        const g = add(svg, 'g', { transform: `translate(${round(x)} ${round(y)}) rotate(${round(angle + (i % 2 ? 48 : -48))}) scale(${round(size)})` });
        const wait = `${(0.05 + s / end * 0.8).toFixed(2)}s`;
        add(g, 'path', {
          d: petal ? flower : leaf,
          class: `leaf ${petal ? 'petal' : i % 2 ? 'leaf-2' : 'leaf-1'}`, style: `--wait:${wait};animation-delay:${wait}`
        });
      }
    }
    svg.addEventListener('animationend', e => {
      if (e.target !== svg) return;
      svg.remove();
      finishedGrowing();
    });
    host.replaceChildren(svg);
  }

  customElements.define('leaf-border', class extends HTMLElement {
    // Waits a frame so the card has its real size.
    connectedCallback() { if (!still.matches) requestAnimationFrame(() => { if (this.isConnected && !this.closest('.turn-stage')) growVine(this); }); }
  });

  // ---------- Dragging along the day, or a flower open ----------

  // A phone's own slider only moves when its small handle is touched. This lets a finger start anywhere on the picture,
  // while a vertical swipe still scrolls the page.
  class DragArea extends HTMLElement {
    connectedCallback() {
      if (this.ready) return;
      this.ready = true;
      let from = null, dragging = false;
      this.addEventListener('pointerdown', e => { if (e.button === 0) { from = e.clientX; dragging = false; } });
      this.addEventListener('pointermove', e => {
        if (from === null) return;
        if (!dragging && Math.abs(e.clientX - from) > 4) { dragging = true; this.setPointerCapture(e.pointerId); }
        if (dragging) this.moveTo(e.clientX);
      });
      this.addEventListener('pointerup', e => { if (from !== null && !dragging) this.moveTo(e.clientX); from = null; });
      this.addEventListener('pointercancel', () => { from = null; });
    }
    moveTo(x) {
      const input = this.querySelector('input'), box = this.getBoundingClientRect();
      const share = Math.min(1, Math.max(0, (x - box.left) / box.width)), before = input.value;
      input.value = String(+input.min + share * (input.max - input.min)); // the browser snaps it to the slider's steps
      if (input.value !== before) input.dispatchEvent(new Event('input', { bubbles: true }));
    }
  }
  customElements.define('day-drag', class extends DragArea { });
  customElements.define('flower-drag', class extends DragArea { });

  // ---------- The opening flower ----------

  const point = (length, degrees, cy) => {
    const a = degrees * Math.PI / 180;
    return `${round(Math.cos(a) * length)} ${round(cy + Math.sin(a) * length)}`;
  };

  function petal(length, width, degrees, cy) {
    const a = degrees * Math.PI / 180, cos = Math.cos(a), sin = Math.sin(a);
    const at = (x, y) => `${round(x * cos - y * sin)} ${round(cy + x * sin + y * cos)}`;
    return `M${at(0, 0)}C${at(length * 0.3, -width * 1.25)} ${at(length * 0.85, -width * 1.2)} ${at(length, 0)}C${at(length * 0.85, width * 1.2)} ${at(length * 0.3, width * 1.25)} ${at(0, 0)}Z`;
  }

  /** A bud at level 0 that is fully open at 10. It springs to each new level, sways a little, then holds still. */
  customElements.define('craving-flower', class extends HTMLElement {
    static observedAttributes = ['level'];
    get level() { return Number(this.getAttribute('level')) || 0; }

    connectedCallback() {
      if (this.firstChild) return; // the page turn's copy already has its drawing
      if (salusPaint.on()) { this.painted = salusPaint.flower(this, this.level / 10); return; }
      const svg = document.createElementNS(svgNs, 'svg');
      svg.setAttribute('viewBox', '-171 -165 342 290');
      const gradient = add(add(svg, 'defs', {}), 'radialGradient', { id: 'petal', gradientUnits: 'userSpaceOnUse', cx: 0, cy: -38, r: 122 });
      for (const [offset, color] of [[0.08, 'deep'], [0.55, 'color'], [1, 'tip']]) add(gradient, 'stop', { offset, class: color });
      add(svg, 'path', { class: 'stem', pathLength: 1, d: 'M4 122C-6 70 8 30 0 -38' });
      add(svg, 'path', { class: 'leaf-1', d: 'M2 84C-14 48 -44 42 -66 52C-50 80 -24 92 2 84Z' });
      add(svg, 'path', { class: 'leaf-2', d: 'M2 72C14 42 40 36 60 44C48 70 26 80 2 72Z' });
      add(svg, 'path', { class: 'ribs', d: 'M2 84C-20 72 -44 60 -62 54M-14 74L-20 60M-28 67L-36 55M-16 73L-30 74M-32 65L-46 64M2 72C20 62 40 52 56 46M18 63L22 51M32 56L40 46M20 62L34 62' });
      this.back = add(svg, 'path', { class: 'back' });
      this.front = add(svg, 'path', { class: 'front', fill: 'url(#petal)' });
      this.veins = add(svg, 'path', { class: 'veins' });
      this.heart = add(svg, 'circle', { class: 'heart', cy: -38 });
      this.pollen = add(svg, 'path', { class: 'pollen' });
      this.append(svg);
      this.size = this.level;
      this.speed = 0;
      this.draw(0);
    }
    disconnectedCallback() { this.painted?.stop(); cancelAnimationFrame(this.frame); this.frame = 0; }

    attributeChangedCallback() {
      if (this.painted) { this.painted.set(this.level / 10); return; }
      if (!this.front) return;
      if (still.matches) { this.size = this.level; this.draw(0); return; }
      this.until = performance.now() + 3000;
      if (this.frame) return;
      let last = performance.now();
      const start = last;
      const tick = now => {
        const dt = Math.min(0.04, Math.max(0, now - last) / 1000);
        last = now;
        this.speed += ((this.level - this.size) * 90 - this.speed * 11) * dt;
        this.size += this.speed * dt;
        const left = Math.max(0, this.until - now);
        if (!left) { this.size = this.level; this.speed = 0; }
        this.draw(2 * Math.sin((now - start) / 700) * Math.min(1, left / 1500));
        this.frame = left ? requestAnimationFrame(tick) : 0;
      };
      this.frame = requestAnimationFrame(tick);
    }

    draw(sway) {
      const full = Math.min(1.04, Math.max(0, this.size / 10)), open = Math.min(1, 0.06 + full * 1.1), cy = -38;
      const spread = 9 + 36 * open; // eight petals: folded together as a bud, evenly round the center when open
      const angle = (i, off) => -90 + (i - 3.5) * spread + off * open + sway;
      const ring = (off, length, width) => Array.from({ length: 8 }, (_, i) => petal(length, width, angle(i, off), cy)).join('');
      const long = 52 + full * 68;
      this.back.setAttribute('d', ring(22.5, 48 + full * 62, 12 + full * 13));
      this.front.setAttribute('d', ring(0, long, 13 + full * 15));
      this.veins.setAttribute('d', Array.from({ length: 8 }, (_, i) => [-7, 0, 7].map(k =>
        `M${point(long * 0.2, angle(i, 0), cy)}Q${point(long * 0.5, angle(i, 0) + k, cy)} ${point(long * (k ? 0.74 : 0.86), angle(i, 0) + k * 0.55, cy)}`).join('')).join(''));
      this.heart.setAttribute('r', round(full * 21));
      let pollen = '';
      if (full > 0.25) [[14, 1.02, 2.3], [9, 0.62, 1.9], [4, 0.26, 1.7]].forEach(([count, out, dot], ringNumber) => {
        const r = round(dot * (0.4 + full * 0.6));
        for (let i = 0; i < count; i++) pollen += `M${point(full * 21 * out, i / count * 360 + ringNumber * 57, cy)}m-${r} 0a${r} ${r} 0 1 0 ${2 * r} 0a${r} ${r} 0 1 0 ${-2 * r} 0Z`;
      });
      this.pollen.setAttribute('d', pollen);
      this.style.setProperty('--open', Math.min(1, full).toFixed(3));
    }
  });

  /** The painted flower's petals leave before the wave. The drawn one stays as it is. */
  function letGo() {
    const flower = document.querySelector('.shell > main craving-flower')?.painted;
    if (!flower || still.matches) return Promise.resolve();
    document.querySelector('.shell > main .pull')?.classList.add('leaving');
    return flower.letGo();
  }

  // ---------- Answers that blow away ----------

  /** Sends every answer off on the same breeze, the picked one last, and resolves once they're gone. */
  function blowAway(host, picked) {
    if (!host || still.matches) return Promise.resolve();
    const plant = host.classList.contains('painted') && host.querySelector('answer-art');
    host.querySelectorAll('.choice')[picked]?.classList.add('picked');
    host.classList.add('blown');
    if (plant) return plant.blow(picked);
    const gone = [...host.querySelectorAll('.choice')].flatMap(c => c.getAnimations()).map(a => a.finished.catch(() => { }));
    // A hidden tab can hold animations still, so never wait longer than the breeze takes.
    return Promise.race([Promise.all(gone), new Promise(done => setTimeout(done, 900))]).then(() => { });
  }

  // ---------- Page turn ----------

  const order = ['today', 'insights', 'checkin', 'checkin/unsure', 'checkin/eat', 'checkin/pull', 'checkin/wave', 'checkin/done'];
  const placeOf = url => order.indexOf(new URL(url, document.baseURI).pathname.replace(/^\/|\/$/g, ''));

  /** The edge of the page turn in the garden: a vine with leaves on both sides. */
  function vineEdge(svg, way, height) {
    const sway = y => 9 * Math.sin(y / 46);
    let d = `M0 ${height}`;
    for (let y = height - 10; y >= -40; y -= 14) d += `L${round(sway(y))} ${y}`;
    add(svg, 'path', { d, class: 'stem' });
    const count = Math.ceil(height / 34) + 2;
    for (let i = 0; i < count; i++) {
      // Most leaves lead the way; every third trails over the new page.
      const y = height + 6 - i * 34, leads = i % 3 !== 2, kind = i % 5 + 1;
      const angle = (leads === way > 0 ? 180 : 0) + (i % 2 ? 1 : -1) * (22 + (i * 17) % 26);
      const size = (0.75 + ((i * 29) % 50) / 100) * (leads ? 1 : 0.7);
      const g = add(svg, 'g', { transform: `translate(${round(sway(y))} ${y}) rotate(${angle}) scale(${size.toFixed(2)})`, style: `--rib:var(--leaf-${kind % 4 + 1})` });
      add(g, 'path', { d: 'M0 0C16 -34 58 -38 92 0C60 32 18 28 0 0Z', class: `leaf-${kind}` });
      add(g, 'path', { d: 'M0 0C18 28 60 32 92 0Q46 -4 0 0Z', class: 'shadow' });
      add(g, 'path', { d: 'M4 0Q40 -5 78 0', class: 'rib', 'stroke-width': 2 });
      add(g, 'path', { d: 'M16 -1L26 -17M30 -2L43 -22M46 -2L59 -20M61 -2L71 -13M20 0L31 15M35 0L48 18M50 0L63 15', class: 'rib', 'stroke-width': 1.1, opacity: 0.75 });
    }
  }

  /** And on the ocean: a wave that breaks both ways, so it hides the seam whichever side it comes from. */
  function waveEdge(svg, height) {
    const edge = (side, reach, lift) => {
      let d = `M0 ${height + 60}`;
      for (let y = height + 60; y >= -60; y -= 6) d += `L${round(side * (reach + 13 * Math.sin(y / 61 + side) + lift * Math.abs(Math.sin(y / 23 + side))))} ${y}`;
      return `${d}L0 -60Z`;
    };
    for (const [kind, reach, lift] of [['foam', 78, 13], ['wave-2', 66, 11], ['foam', 47, 8], ['wave-3', 41, 8]])
      for (const side of [-1, 1]) add(svg, 'path', { d: edge(side, reach, lift), class: kind });
    for (let i = 0; i < height / 21; i++) {
      const side = i % 2 ? 1 : -1;
      add(svg, 'circle', { class: 'foam', cx: round(side * (92 + (i * 37) % 26)), cy: i * 21, r: round(1.5 + (i * 13) % 5) });
    }
  }

  /** Called just before the app moves to another screen: keeps a picture of the old one and pulls the new one in over it. */
  function turnPage(target) {
    const main = document.querySelector('.shell > main'), stage = document.querySelector('.turn-stage');
    const from = placeOf(location.href), to = placeOf(target);
    if (!main || !stage || from < 0 || to < 0 || from === to || still.matches || document.hidden) return;
    const way = to > from ? 1 : -1, width = innerWidth, height = innerHeight;

    const old = main.cloneNode(true);
    old.setAttribute('inert', '');
    old.style.top = `${-scrollY}px`;
    salusPaint.copyPictures(main, old);
    stage.replaceChildren(old);
    if (salusPaint.rising() && target.endsWith('/checkin/wave')) { salusPaint.melt(stage, old).then(() => old.remove()); return; }
    if (salusPaint.on()) { salusPaint.turn(stage, old, main, way).then(() => old.remove()); return; }

    const svg = document.createElementNS(svgNs, 'svg');
    svg.setAttribute('class', 'turn-edge');
    svg.setAttribute('aria-hidden', 'true');
    if (ocean()) waveEdge(svg, height); else vineEdge(svg, way, height);
    stage.after(svg);

    const timing = { duration: 950, easing: 'cubic-bezier(.65, 0, .35, 1)' };
    const start = way * width * 1.12, edge = way > 0 ? 0 : width;
    svg.style.transformOrigin = '0 100%';
    old.animate([{ transform: 'none' }, { transform: `translateX(${-way * 70}px)` }], timing);
    svg.animate([
      { transform: `translateX(${edge + start}px)` },
      { transform: `translateX(${edge + start / 2}px) rotate(${way * 5}deg)` },
      { transform: `translateX(${edge - way * 60}px)` }
    ], timing);
    main.animate([{ transform: `translateX(${start}px)` }, { transform: 'none' }], timing).finished
      .catch(() => { })
      .then(() => { svg.remove(); old.remove(); });
  }

  // ---------- Coming back to an open app ----------

  let layout = null;
  /** Tells the app when someone returns to it. Each new layout replaces the last, so only one is ever told. */
  function onReturn(target) { layout = target; }
  // The app reads the time zone once, as it starts. After a flight it starts again, except in the middle of a check-in or a chat.
  const zone = () => Intl.DateTimeFormat().resolvedOptions().timeZone;
  const startedIn = zone();
  document.addEventListener('visibilitychange', () => {
    if (document.hidden) return;
    if (layout && zone() !== startedIn && !/^\/(checkin|week|vesta)/.test(location.pathname)) location.reload();
    else if (typeof layout === 'function') Promise.resolve(layout()).catch(() => { });
    else layout?.invokeMethodAsync?.('OnReturn').catch(() => { });
  });

  /** Shows the newest line of a chat. */
  const toEnd = el => { if (el) el.scrollTop = el.scrollHeight; };

  window.salusGarden = { look, wear, turnPage, blowAway, letGo, onReturn, toEnd, still: () => still.matches };
})();
