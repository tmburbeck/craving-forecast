// The living parts of Salus that need measuring or a finger: vines around cards, dragging along the day, and the page turn.
// None of it is needed to use the app. With reduced motion, vines and page turns never start.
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

  // ---------- Vines ----------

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
    const svg = document.createElementNS(svgNs, 'svg');
    svg.setAttribute('aria-hidden', 'true');
    const { length, at } = outline(w, h, Math.min(28, h / 2));
    const end = length * 0.505;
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
          d: petal ? 'M0 0C2 -9 13 -10 14 -2C20 -1 18 9 11 7C6 11 -1 6 0 0Z' : 'M0 0C4 -9 14 -9 21 0C14 8 4 7 0 0Z',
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

  // ---------- Dragging along the day ----------

  // A phone's own slider only moves when its small handle is touched. This lets a finger start anywhere on the hills,
  // while a vertical swipe still scrolls the page.
  customElements.define('day-drag', class extends HTMLElement {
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
  });

  // ---------- Page turn ----------

  const order = ['today', 'insights', 'checkin'];
  const placeOf = url => order.indexOf(new URL(url, document.baseURI).pathname.replace(/^\/|\/$/g, ''));

  /** Called just before the app moves to another screen: keeps a picture of the old one and pulls the new one in over it. */
  function turnPage(target) {
    const main = document.querySelector('.shell > main'), stage = document.querySelector('.turn-stage');
    const from = placeOf(location.href), to = placeOf(target);
    if (!main || !stage || from < 0 || to < 0 || from === to || still.matches || document.hidden) return;
    const way = to > from ? 1 : -1, width = innerWidth, height = innerHeight;

    const old = main.cloneNode(true);
    old.setAttribute('inert', '');
    old.style.top = `${-scrollY}px`;
    stage.replaceChildren(old);

    const svg = document.createElementNS(svgNs, 'svg');
    svg.setAttribute('class', 'turn-edge');
    svg.setAttribute('aria-hidden', 'true');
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

  window.salusGarden = { turnPage };
})();
