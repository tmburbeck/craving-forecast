// The painted garden: hills under a sky that follows the hour, and vines, leaves and clouds that all come from one painted petal.
// Everything here is decoration. Without WebGL or the pictures, theme.css's drawing of the same place stays (salus-scene in garden.css, the vines in garden.js).
// Nothing keeps moving: a scene settles a few seconds after it opens or changes. With reduced motion it's drawn once, already settled.
(() => {
  const still = matchMedia('(prefers-reduced-motion: reduce)');
  const clamp = (v, a, b) => Math.min(b, Math.max(a, v)), mix = (a, b, t) => a + (b - a) * t;
  const ocean = () => document.documentElement.dataset.look === 'ocean';
  const sharp = most => Math.min(devicePixelRatio || 1, most);
  const inTurn = el => !!el.closest('.turn-stage'); // a page turn's copy already has its drawing

  /** Colors from theme.css. Several in one name are read in order. */
  const colors = (name, el = document.documentElement) =>
    (getComputedStyle(el).getPropertyValue(name).match(/#[\da-f]{6}/gi) ?? []).map(c => [1, 3, 5].map(i => parseInt(c.slice(i, i + 2), 16)));
  const css = (rgb, alpha = 1) => `rgba(${rgb.join()},${alpha})`;

  class Spring {
    constructor(at, stiffness, damping) { Object.assign(this, { at, to: at, speed: 0, stiffness, damping }); }
    jump(to) { this.at = this.to = to; this.speed = 0; }
    step(dt) {
      for (let left = dt; left > 0; left -= .008) {
        const d = Math.min(left, .008);
        this.speed += ((this.to - this.at) * this.stiffness - this.speed * this.damping) * d;
        this.at += this.speed * d;
      }
    }
  }

  // ---------- Painted leaves ----------

  let leaves = [], shade = null, stemColors = [];
  const petal = new Image();
  const ready = new Promise(done => {
    petal.onload = () => { paintLeaves(); done(true); };
    petal.onerror = () => done(false);
    petal.src = 'art/petal.webp';
  });

  /** One gray petal, colored from its shadows to its light. */
  function paintLeaves() {
    const { width, height } = petal, c = document.createElement('canvas');
    c.width = width; c.height = height;
    const x = c.getContext('2d', { willReadFrequently: true });
    x.drawImage(petal, 0, 0);
    const gray = x.getImageData(0, 0, width, height).data;
    const paint = tones => {
      const out = document.createElement('canvas'), data = new ImageData(new Uint8ClampedArray(gray), width, height), a = data.data;
      out.width = width; out.height = height;
      for (let i = 0; i < a.length; i += 4) {
        const y = (i / 4 / width | 0) / height;
        const t = clamp((gray[i] / 255 - .22) / .7 * .88 - Math.max(0, y - .5) * .8 + (1 - y) * .05, 0, 1) * 2;
        const [from, to] = t < 1 ? [tones[0], tones[1]] : [tones[1], tones[2]];
        for (let k = 0; k < 3; k++) a[i + k] = mix(from[k], to[k], t < 1 ? t : t - 1);
      }
      out.getContext('2d').putImageData(data, 0, 0);
      return out;
    };
    const tones = colors('--painted-leaves'), dark = colors('--painted-shadow')[0];
    shade = paint([dark, dark, dark]);
    leaves = Array.from({ length: tones.length / 3 }, (_, i) => paint(tones.slice(i * 3, i * 3 + 3)));
    stemColors = colors('--painted-stem').map(c => css(c));
  }

  /** One leaf, lying flat, growing from its base at x, y. */
  function leaf(c, r, x, y, angle, long, wide, kind, grow = 1, shadow = .28) {
    if (grow <= .01) return;
    const l = long * grow, w = wide * grow;
    const put = (art, dx, dy, alpha) => {
      c.globalAlpha = alpha;
      c.setTransform(r, 0, 0, r, r * (x + dx), r * (y + dy));
      c.rotate(angle + Math.PI / 2);
      c.drawImage(art, -w / 2, -l, w, l);
    };
    if (shadow) put(shade, 2, 5 * Math.min(1, l / 60), shadow);
    put(leaves[kind % leaves.length], 0, 0, 1);
  }

  /** A round stem through a list of points: a dark edge, a green body, a thin line of light. */
  function stem(c, r, points, width) {
    if (points.length < 2) return;
    c.setTransform(r, 0, 0, r, 0, 0);
    c.globalAlpha = 1;
    c.lineCap = c.lineJoin = 'round';
    [[width, 0], [width * .72, -width * .05], [width * .2, -width * .2]].forEach(([w, dx], i) => {
      c.lineWidth = w;
      c.strokeStyle = stemColors[i];
      c.beginPath();
      for (const [x, y] of points) c.lineTo(x + dx, y);
      c.stroke();
    });
  }

  function blossom(c, r, x, y, size, grow, turn) {
    if (grow <= .01) return;
    for (let i = 0; i < 6; i++) leaf(c, r, x, y, turn + i * Math.PI / 3, size, size * .55, 4, grow, 0);
    c.setTransform(r, 0, 0, r, 0, 0);
    c.globalAlpha = 1;
    c.fillStyle = stemColors[3];
    c.beginPath(); c.arc(x, y, size * .24 * grow, 0, 7); c.fill();
  }

  /** A leaf that bends: the picture is laid along the points in strips, from its base to its tip. */
  function blade(c, r, points, widths, art, alpha) {
    const n = points.length - 1, { width: pw, height: ph } = art, h = ph / n;
    for (let i = 0; i < n; i++) {
      const a = points[i], b = points[i + 1], w = widths[i], sy = (n - 1 - i) * h, tall = Math.min(h + 5, ph - sy);
      c.setTransform(r * w[0] / pw, r * w[1] / pw, r * (a[0] - b[0]) / h, r * (a[1] - b[1]) / h, r * (b[0] - w[0] / 2), r * (b[1] - w[1] / 2));
      const put = (img, alpha) => { c.globalAlpha = alpha; c.drawImage(img, 0, sy, pw, tall, 0, 0, pw, tall); };
      put(art, alpha);
      put(shade, alpha * (.04 + .1 * (1 - i / n)));
    }
  }

  function clear(canvas) {
    const c = canvas.getContext('2d');
    c.setTransform(1, 0, 0, 1, 0, 0);
    c.globalAlpha = 1;
    c.clearRect(0, 0, canvas.width, canvas.height);
    return c;
  }

  // ---------- The hills and the sky, drawn by the graphics chip ----------

  const vertex = `#version 300 es
  in vec2 p; void main() { gl_Position = vec4(p, 0., 1.); }`;
  const fragment = `#version 300 es
  precision highp float;
  uniform vec2 size, sun;
  uniform float ratio, time, skyline, zoom, blur, night;
  uniform vec3 skyTop, skyLow, tint, sunColor, moonColor;
  uniform sampler2D hills;
  out vec4 color;
  float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
  float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3. - 2. * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
  }
  float clouds(vec2 p) { return noise(p) * .5 + noise(p * 2.1 + 7.) * .3 + noise(p * 4.3 + 3.) * .2; }
  void main() {
    vec2 p = vec2(gl_FragCoord.x, size.y * ratio - gl_FragCoord.y) / ratio;
    float k = clamp(p.y / (skyline * 1.12), 0., 1.);
    vec3 c = mix(skyTop, skyLow, k * k * (3. - 2. * k));
    // Thin high cloud, lit from below
    float veil = smoothstep(.42, .85, clouds(vec2(p.x / 380. + time * .006, p.y / 120.)));
    c = mix(c, mix(skyLow, vec3(1), .35) * (1. - night * .8), veil * .38 * (1. - night * .7) * smoothstep(0., .5, k));
    if (night > .01) {
      vec2 cell = floor(p / 9.), at = fract(p / 9.) - .5; float r = hash(cell);
      float twinkle = .65 + .35 * sin(time * 1.1 + r * 90.);
      c += moonColor * step(.955, r) * smoothstep(.16 * fract(r * 77.) + .05, 0., length(at)) * night * twinkle * (1. - k * .8);
      vec2 m = p - vec2(size.x * .5 + min(size.x * .3, 300.), skyline - 62.); float d = length(m);
      c += moonColor * exp(-d / 70.) * night * .32;
      c = mix(c, moonColor * (.74 + .3 * clouds(m * .07 + 4.)), smoothstep(24., 22.8, d) * smoothstep(.2, .6, night));
    }
    float far = length(p - sun), day = 1. - night;
    vec3 glow = sunColor * (exp(-far / (size.y * .17)) * .34 + exp(-far / (size.y * .045)) * .26);
    c = 1. - (1. - c) * (1. - glow * vec3(1., .93, .86));
    c = mix(c, mix(vec3(1., .985, .92), sunColor, clamp(.12 + (1. - tint.r) * .7, .12, .5)), smoothstep(28., 26., far) * day);
    // The painting. Things further down are nearer, so the breeze moves them more.
    float scale = max(size.x / 1024., (size.y - skyline) / 720.) * zoom;
    vec2 q = vec2((p.x - size.x * .5) / scale + 512., (p.y - skyline) / scale + 118.);
    float near = clamp((q.y - 120.) / 800., 0., 1.);
    q.x += sin(time * .9 + q.x * .013 + q.y * .006) * near * near * 3.2;
    vec2 uv = q / vec2(1024., 936.);
    if (size.x > 767.) uv.x = 1. - uv.x; // on wide screens the tall trees stand away from the words
    if (uv.y > 0.) {
      uv.y = min(uv.y, .995);
      vec4 h = textureLod(hills, uv, blur);
      if (blur > .4) {
        float s = exp2(blur) * .75; vec2 e = vec2(s / 1024., s / 936.);
        h = (h * 2. + textureLod(hills, uv + e * vec2(1, .4), blur) + textureLod(hills, uv + e * vec2(-1, -.4), blur) + textureLod(hills, uv + e * vec2(.4, -1), blur) + textureLod(hills, uv + e * vec2(-.4, 1), blur)) / 6.;
      }
      vec3 g = mix(h.rgb * tint, skyLow * (1. - night * .35), (1. - smoothstep(90., 470., q.y)) * .44);
      g += sunColor * exp(-far / (size.y * .2)) * (.1 + .5 * dot(h.rgb, vec3(.33))) * day * .62;
      float mist = clouds(vec2(q.x / 330. + time * .018, q.y / 75.)) * smoothstep(130., 200., q.y) * smoothstep(400., 260., q.y);
      g = mix(g, mix(skyLow, vec3(1), .25) * (1. - night * .45), mist * .55);
      c = mix(c, g, h.a);
    }
    color = vec4(c + (hash(gl_FragCoord.xy * .37) - .5) * .022, 1.);
  }`;

  // One painting for the whole app, handed to whichever scene is on screen.
  let brush = null;
  function makeBrush() {
    const canvas = document.createElement('canvas'), gl = canvas.getContext('webgl2', { alpha: false, antialias: false, powerPreference: 'low-power' });
    if (!gl) return { canvas: null };
    const program = gl.createProgram();
    for (const [type, text] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
      const s = gl.createShader(type);
      gl.shaderSource(s, text); gl.compileShader(s); gl.attachShader(program, s);
    }
    gl.linkProgram(program);
    if (!gl.getProgramParameter(program, gl.LINK_STATUS)) return { canvas: null };
    gl.useProgram(program);
    gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), gl.STATIC_DRAW);
    const corner = gl.getAttribLocation(program, 'p');
    gl.enableVertexAttribArray(corner);
    gl.vertexAttribPointer(corner, 2, gl.FLOAT, false, 0, 0);
    const places = {}, at = name => places[name] ??= gl.getUniformLocation(program, name);
    const made = { canvas, gl, at, owner: null, painted: false };
    const hills = new Image();
    hills.onload = () => {
      gl.bindTexture(gl.TEXTURE_2D, gl.createTexture());
      gl.texImage2D(gl.TEXTURE_2D, 0, gl.RGBA, gl.RGBA, gl.UNSIGNED_BYTE, hills);
      gl.generateMipmap(gl.TEXTURE_2D);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_MIN_FILTER, gl.LINEAR_MIPMAP_LINEAR);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_S, gl.MIRRORED_REPEAT);
      gl.texParameteri(gl.TEXTURE_2D, gl.TEXTURE_WRAP_T, gl.CLAMP_TO_EDGE);
      made.painted = true;
      made.owner?.wake();
    };
    hills.src = 'art/hills.webp';
    // The browser can take the graphics chip back. The plain drawing underneath shows until the next screen.
    canvas.addEventListener('webglcontextlost', () => { canvas.remove(); if (brush === made) brush = null; });
    return made;
  }

  // Clock hours, on a 24+ scale after midnight, and how far along the five lights in theme.css each one is.
  // The jump at 8 PM is where the words on top turn from dark to light (DayLandscape.LightAt).
  const clock = [[5, 0], [9, .8], [12, 1], [16.4, 2], [19.95, 2.3], [20, 3.5], [21, 4], [29, 4]];
  function lightAt(hour) {
    const h = hour < 5 ? hour + 24 : hour, i = clamp(clock.findIndex(c => c[0] >= h), 1, clock.length - 1), [a, b] = [clock[i - 1], clock[i]];
    return mix(a[1], b[1], clamp((h - a[0]) / (b[0] - a[0]), 0, 1));
  }

  /**
   * hour: the light. along: where the sun is, 0 to 1 across the picture. blur and zoom: for screens with something in front.
   * plants: young plants at both edges, taller as the day goes on. They follow the clock, never what someone did.
   */
  customElements.define('salus-scene', class extends HTMLElement {
    static observedAttributes = ['hour', 'along'];
    number(name, otherwise = 0) { return this.hasAttribute(name) ? Number(this.getAttribute(name)) : otherwise; }

    connectedCallback() {
      if (inTurn(this) || this.hasAttribute('plain')) return;
      brush ??= makeBrush();
      const light = lightAt(this.number('hour', 12));
      this.light = new Spring(light, 60, 15);
      this.along = new Spring(this.number('along', .5), 210, 26);
      this.tall = new Spring(still.matches ? this.height() : 0, 38, 11);
      this.tall.to = this.height();
      this.time = 40;
      if (brush.canvas) { brush.owner = this; brush.canvas.className = ''; this.prepend(brush.canvas); }
      if (this.hasAttribute('plants')) {
        this.plants = document.createElement('canvas');
        this.plants.className = 'young';
        this.append(this.plants);
        ready.then(ok => ok && this.wake());
      }
      this.sized = new ResizeObserver(() => this.fit());
      this.sized.observe(this);
      this.scrolled = () => { if (brush?.canvas?.parentNode === this && !still.matches) brush.canvas.style.transform = `translateY(${(Math.min(scrollY, this.clientHeight) * .22).toFixed(1)}px)`; };
      addEventListener('scroll', this.scrolled, { passive: true });
      this.scrolled();
    }
    disconnectedCallback() {
      cancelAnimationFrame(this.frame);
      this.frame = 0;
      this.sized?.disconnect();
      removeEventListener('scroll', this.scrolled);
      if (brush?.owner === this) brush.owner = null;
    }
    attributeChangedCallback(name) {
      if (!this.light) return;
      if (name === 'along') this.along.to = this.number('along', .5);
      else { this.light.to = lightAt(this.number('hour', 12)); this.tall.to = this.height(); }
      this.wake(2600);
    }
    height() { return mix(.42, 1, clamp(lightAt(this.number('hour', 12)) / 3, 0, 1)); }

    fit() {
      const w = this.clientWidth, h = this.clientHeight;
      if (!w || !h) return;
      this.lights = colors('--painted-light', this).map(c => c.map(v => v / 255));
      this.moon = colors('--painted-moon', this)[0].map(v => v / 255);
      // The far hills start just below the words, wherever the page ends them.
      this.skyline = parseFloat(getComputedStyle(this).getPropertyValue('--skyline')) || h * .44;
      if (brush?.owner === this) {
        this.ratio = sharp(w > 900 ? 1.25 : 1.75);
        brush.canvas.width = w * this.ratio; brush.canvas.height = h * this.ratio;
      }
      if (this.plants) { this.plants.width = w * sharp(2); this.plants.height = 280 * sharp(2); }
      this.wake();
    }

    /** Moves for a few seconds, then eases to rest. */
    wake(ms = 5000) {
      if (!this.light) return;
      if (still.matches) { for (const s of [this.light, this.along, this.tall]) s.jump(s.to); this.draw(); return; }
      this.until = Math.max(this.until ?? 0, performance.now() + ms);
      if (this.frame) return;
      let last = performance.now();
      const tick = now => {
        const dt = clamp((now - last) / 1000, 0, .05), left = this.until - now;
        last = now;
        this.time += dt * clamp(left / 2000, 0, 1);
        for (const s of [this.light, this.along, this.tall]) s.step(dt);
        this.draw();
        this.frame = left > 0 && this.isConnected ? requestAnimationFrame(tick) : 0;
      };
      this.frame = requestAnimationFrame(tick);
    }

    draw() {
      if (!this.lights?.length) return;
      const w = this.clientWidth, h = this.clientHeight, light = clamp(this.light.at, 0, 4), night = clamp((light - 3.1) / .9, 0, 1);
      if (this.plants && leaves.length) this.drawPlants(w, night);
      if (brush?.owner !== this || !brush.painted) return;
      const { gl, at, canvas } = brush, i = Math.min(3, light | 0);
      const [top, low, tint, sun] = [0, 1, 2, 3].map(k => this.lights[i * 4 + k].map((v, n) => mix(v, this.lights[i * 4 + 4 + k][n], light - i)));
      const set = values => { for (const [name, v] of Object.entries(values)) gl.uniform1f(at(name), v); };
      gl.viewport(0, 0, canvas.width, canvas.height);
      gl.uniform2f(at('size'), w, h);
      const day = clamp(light / 2.4, 0, 1), side = parseFloat(getComputedStyle(this).getPropertyValue('--side')) || 0;
      gl.uniform2f(at('sun'), clamp(side + this.along.at * (w - 2 * side), 34, w - 34), this.skyline + 4 - 80 * Math.sin((.08 + day * .84) * Math.PI) + Math.max(0, light - 2.4) * 130);
      set({ ratio: this.ratio, time: this.time, skyline: this.skyline, zoom: this.number('zoom', 1), blur: this.number('blur'), night });
      for (const [name, c] of Object.entries({ skyTop: top, skyLow: low, tint: tint.map(v => v * 1.1), sunColor: sun, moonColor: this.moon })) gl.uniform3f(at(name), ...c);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      canvas.className = 'ready';
    }

    drawPlants(w, night) {
      const c = clear(this.plants), r = sharp(2), size = w >= 768 ? 1.25 : 1, ground = 270, grow = this.tall.at;
      [[.045, 150, .1], [.115, 96, .16], [.965, 176, -.12], [.89, 104, -.18]].forEach(([fx, tall, bend], n) => {
        const tip = tall * size * grow, sway = Math.sin(this.time * .9 + n * 1.4) * .05, at = u => [w * fx + (bend + sway) * u * u * tip, ground - u * tip];
        stem(c, r, Array.from({ length: 21 }, (_, i) => at(i / 20)), 3.4 * size);
        for (let i = 1; i <= 9; i++) {
          const u = i / 9.4, [x, y] = at(u), open = clamp((grow - u * .34) * 1.9, 0, 1), long = (38 - u * 15) * size;
          leaf(c, r, x, y, -Math.PI / 2 + (i % 2 ? 1 : -1) * mix(.35, .95, open) + sway * 2, long, long * .42, (n + i) % 3, open, .2);
        }
        leaf(c, r, ...at(1), -Math.PI / 2 + bend + sway * 3, 25 * size, 10 * size, 1, clamp(grow * 1.4, 0, 1), 0);
      });
      if (!night) return;
      c.setTransform(1, 0, 0, 1, 0, 0);
      c.globalCompositeOperation = 'source-atop';
      c.globalAlpha = night * .68;
      c.fillStyle = css(colors('--painted-shadow')[0]);
      c.fillRect(0, 0, this.plants.width, this.plants.height);
      c.globalCompositeOperation = 'source-over';
    }
  });

  // ---------- Answers: three leaves on a plant, or clouds ----------

  customElements.define('answer-art', class extends HTMLElement {
    connectedCallback() {
      if (inTurn(this)) return;
      this.host = this.parentElement;
      this.buttons = [...this.host.querySelectorAll('.choice')];
      if (this.hasAttribute('clouds')) {
        requestAnimationFrame(() => this.isConnected && this.buttons.forEach(cloud));
        return;
      }
      new Image().src = 'art/table.webp'; // the screen after "Yes"
      if (ocean()) return;
      ready.then(ok => { if (ok && this.isConnected && !this.host.classList.contains('blown')) this.plant(); });
    }
    disconnectedCallback() { cancelAnimationFrame(this.frame); this.sized?.disconnect(); }

    plant() {
      this.host.classList.add('painted');
      this.canvas = document.createElement('canvas');
      this.append(this.canvas);
      this.open = this.buttons.map((_, i) => new Spring(0, 95 - i * 8, 10));
      this.age = 0;
      this.sized = new ResizeObserver(() => {
        const r = sharp(2);
        this.canvas.width = this.clientWidth * r; this.canvas.height = this.clientHeight * r;
        if (still.matches || !this.frame) this.draw();
      });
      this.sized.observe(this);
      if (still.matches) { this.age = 9; this.open.forEach(s => s.jump(1)); this.draw(); }
      else this.run();
    }
    run() {
      let last = performance.now();
      cancelAnimationFrame(this.frame);
      const tick = now => {
        const dt = clamp((now - last) / 1000, 0, .05);
        last = now;
        this.age += dt;
        if (this.left !== undefined) this.left += dt;
        this.open.forEach((s, i) => { if (this.age > .55 + i * .14) s.to = 1; s.step(dt); });
        this.draw();
        this.frame = this.age < 7 || this.left < 1.1 ? requestAnimationFrame(tick) : 0;
      };
      this.frame = requestAnimationFrame(tick);
    }
    /** Every leaf goes off on the same breeze, the picked one last. */
    blow(picked) {
      this.picked = picked;
      this.left = 0;
      this.run();
      return new Promise(done => setTimeout(done, 640));
    }

    draw() {
      const W = this.clientWidth, H = this.clientHeight, r = sharp(2), c = clear(this.canvas);
      if (!W) return;
      const grown = clamp(this.age / 1.15, 0, 1), g = 1 - (1 - grown) ** 2.4, sway = Math.sin(this.age * .8) * .02 * clamp((7 - this.age) / 2, 0, 1);
      const x0 = W / 2, base = H + 20, tall = base - 62, at = u => [x0 + 15 * Math.sin(u * 7.2 + .6) + u * u * sway * 500 + u * 10, base - u * tall];
      const long = Math.min(W * .455, 230), points = [];
      for (let u = 0; u <= g; u += .02) points.push(at(u));
      stem(c, r, points, 9);
      for (const [u, a, l, kind] of [[.86, -.75, 62, 1], [.6, Math.PI + .8, 46, 3], [.99, -1.95, 66, 0], [.985, -.95, 58, 3], [1, -1.4, 50, 1], [.2, -.5, 54, 2]])
        leaf(c, r, ...at(u), a + sway * 3, l, l * .46, kind, g > .995 ? 1 : clamp((g - u) * 6, 0, 1));
      [[.72, Math.PI + .3, 0], [.53, -.26, 4], [.35, Math.PI + .16, 1]].slice(0, this.buttons.length).forEach(([u, a, kind], i) => {
        const dir = Math.cos(a) > 0 ? 1 : -1, n = 22, open = this.open[i].at, wait = i === this.picked ? .24 : i * .05;
        const gone = clamp(((this.left ?? 0) - wait) / .75, 0, 1) ** 1.7, away = gone * gone;
        /** The leaf's middle line, bending as it goes. */
        const line = (start, first, length) => {
          const all = [start];
          for (let k = 0; k < n; k++) { const q = first + dir * k / n * .42; all.push([all[k][0] + Math.cos(q) * length / n, all[k][1] + Math.sin(q) * length / n]); }
          return all;
        };
        const [bx, by] = at(u), first = a + sway * (2 + i) + gone * (1.1 + i * .35) - dir * (1 - open) * .8, length = long * Math.max(0, open);
        const middle = line([bx + away * W * 1.25, by - away * (120 + i * 60) + Math.sin(gone * 6 + i) * 14 * gone], first, length);
        if (open > .02) blade(c, r, middle, middle.slice(1).map((_, k) => { const q = first + dir * k / n * .42; return [-Math.sin(q) * length * .5, Math.cos(q) * length * .5]; }), leaves[kind], clamp((1 - gone) * 4, 0, 1));
        // The button stays where the leaf comes to rest. Only its word moves with the leaf.
        const home = line([x0 + 15 * Math.sin(u * 7.2 + .6) + u * 10, by], a, long)[12], now = middle[12], b = this.buttons[i];
        b.style.left = `${Math.round(home[0])}px`;
        b.style.top = `${Math.round(home[1])}px`;
        b.firstElementChild.style.transform = `translate(${(now[0] - home[0]).toFixed(1)}px,${(now[1] - home[1]).toFixed(1)}px)`;
        b.firstElementChild.style.opacity = (clamp(open * 1.4 - .4, 0, 1) * clamp(1 - gone * 1.6, 0, 1)).toFixed(2);
      });
    }
  });

  /** Soft puffs of mist behind an answer, lit from above. */
  function cloud(button, seed) {
    const w = button.clientWidth, h = button.clientHeight, r = sharp(2), c = document.createElement('canvas'), x = c.getContext('2d');
    const tones = colors('--cloud-tones', button);
    if (!w || tones.length < 4) return;
    c.width = (w + 68) * r; c.height = (h + 60) * r;
    x.scale(r, r); x.translate(34, 30);
    const random = i => { const v = Math.sin(i * 127.1 + (seed + 1) * 311.7) * 43758.5; return v - Math.floor(v); };
    const row = (count, from, small, large, lift, tone, alpha) => {
      for (let i = 0; i < count; i++) {
        const u = (i + .5) / count, middle = Math.sin(u * Math.PI);
        const px = w * (.02 + .96 * u) + (random(i + from) - .5) * 18, py = h * .56 - middle * lift * (.55 + .6 * random(i + from + 9)), size = mix(small, large, middle * .7 + random(i + from + 5) * .3) * Math.max(1, h / 70);
        const g = x.createRadialGradient(px, py - size * .15, size * .1, px, py, size);
        g.addColorStop(0, css(tones[tone], alpha)); g.addColorStop(.55, css(tones[tone], alpha * .72)); g.addColorStop(1, css(tones[tone], 0));
        x.fillStyle = g;
        x.beginPath(); x.arc(px, py, size, 0, 7); x.fill();
      }
    };
    row(9, 1, 30, 46, -16, 0, .26); row(10, 30, 26, 40, 4, 1, .42); row(10, 60, 24, 38, 15, 2, .46); row(7, 90, 15, 30, 30, 3, .52); row(6, 120, 9, 17, 40, 3, .42);
    button.style.setProperty('--puffs', `url(${c.toDataURL()})`);
    button.classList.add('soft');
  }

  // ---------- Around a card ----------

  /** The same vine as garden.js draws, painted. The canvas's own CSS animation keeps the time, so a paused intro pauses it too. */
  function around(host, outline, done) {
    const w = host.clientWidth, h = host.clientHeight, r = sharp(2), pad = 34, canvas = document.createElement('canvas');
    canvas.width = (w + pad * 2) * r; canvas.height = (h + pad * 2) * r;
    host.replaceChildren(canvas);
    const { length, at } = outline(w, h, Math.min(28, h / 2)), end = length * .505, gap = Math.max(21, end / 46);
    const timer = canvas.getAnimations()[0];
    const paint = g => {
      const c = clear(canvas);
      for (const way of [1, -1]) {
        const along = s => {
          const a = at(way * s), b = at(way * (s + 1)), dx = b[0] - a[0], dy = b[1] - a[1], wander = 4 * Math.sin(s / 19);
          return [a[0] - dy * wander + pad, a[1] + dx * wander + pad, Math.atan2(dy, dx)];
        };
        const open = s => { const v = clamp((g * 1.25 * end - s) / (end * .2), 0, 1); return 1 - (1 - v) ** 3 + Math.sin(v * Math.PI) * .14; };
        const points = [];
        for (let s = 0; s <= end * g; s += 5) points.push(along(s));
        for (let s = 10, i = 0; s < end; s += gap, i++) {
          const [x, y, angle] = along(s);
          leaf(c, r, x, y, angle + (i % 2 ? .85 : -.85), 29 + i * 13 % 11, 15 + i * 7 % 5, [0, 1, 2, 1, 3, 0, 2, 4, 1, 0, 3][(i + (way > 0 ? 4 : 0)) % 11], open(s), .3);
        }
        stem(c, r, points, 3.6);
        for (let s = 10, i = 0; s < end; s += gap, i++) if (i % 9 === 5) { const [x, y] = along(s); blossom(c, r, x, y, 11, open(s), i); }
      }
    };
    const tick = () => {
      if (!canvas.isConnected) return;
      const t = clamp((timer?.currentTime ?? 0) / (timer?.effect.getComputedTiming().endTime || 1) / .5, 0, 1);
      paint(t * t * (3 - 2 * t));
      if (t < 1) requestAnimationFrame(tick);
    };
    canvas.addEventListener('animationend', () => { canvas.remove(); done(); });
    tick();
  }

  // ---------- The page turn ----------

  /** The old page lies on top. The vine crosses the screen and takes it along, cut along its stem so no edge shows between the leaves. */
  function turn(stage, old, main, way) {
    const W = innerWidth, H = innerHeight, r = sharp(2), canvas = document.createElement('canvas');
    canvas.className = 'turn-edge painted';
    canvas.setAttribute('aria-hidden', 'true');
    canvas.width = W * r; canvas.height = H * r;
    stage.after(canvas);
    stage.classList.add('painted');
    const from = way > 0 ? W + 190 : -190, to = way > 0 ? -190 : W + 190;
    const timer = canvas.animate([{ opacity: 1 }, { opacity: 1 }], { duration: 1150, easing: 'cubic-bezier(.62, 0, .3, 1)' });
    let last = from, speed = 0;
    const frame = () => {
      if (!canvas.isConnected) return;
      const x = mix(from, to, timer.effect.getComputedTiming().progress ?? 1), t = performance.now() / 1000;
      speed = mix(speed, x - last, .3);
      last = x;
      const tilt = clamp(speed * .0035, -.22, .22);
      const spine = y => x + 13 * Math.sin(y / 74 + t * .9) + 6 * Math.sin(y / 29) + (y / H - .5) * tilt * H * .5;
      const cut = [], far = way > 0 ? -400 : W + 400, gone = clamp(way > 0 ? 1 - x / W : x / W, 0, 1);
      for (let y = 0; y <= H + 20; y += 20) cut.push(`${spine(y).toFixed(1)}px ${y}px`);
      stage.style.clipPath = `polygon(${far}px 0,${cut.join()},${far}px ${H + 20}px)`;
      old.style.transform = `translateX(${-way * 90 * gone}px)`;
      main.style.transform = `translateX(${way * 110 * (1 - gone)}px)`;
      drawEdge(clear(canvas), r, x, way, H, spine, t, tilt);
      requestAnimationFrame(frame);
    };
    frame();
    return timer.finished.catch(() => { }).then(() => {
      canvas.remove();
      stage.classList.remove('painted');
      stage.style.clipPath = main.style.transform = '';
    });
  }

  function drawEdge(c, r, x, way, H, spine, t, tilt) {
    const dark = colors('--painted-shadow')[0], shadow = c.createLinearGradient(x, 0, x + way * 90, 0);
    shadow.addColorStop(0, css(dark, .42)); shadow.addColorStop(1, css(dark, 0));
    c.setTransform(r, 0, 0, r, 0, 0);
    c.fillStyle = shadow;
    c.fillRect(Math.min(x, x + way * 90), 0, 90, H);
    const gap = 27, count = Math.ceil(H / gap) + 6, line = f => { const all = []; for (let y = H + 60; y > -60; y -= 9) all.push([f(y), y]); return all; };
    const row = (i, back) => {
      const y = H + 50 - i * gap, side = (i % 2 ? 1 : -1) * (back ? -1 : 1), long = (back ? 74 : 92) + i * 29 % 48;
      const angle = (side > 0 ? 0 : Math.PI) + side * (-.42 - i * 17 % 26 / 60) + Math.sin(t * 5 + i * 1.7) * .05 + tilt * 1.6;
      leaf(c, r, spine(y), y, angle, long, long * .47, [0, 2, 1, 0, 3, 2, 1, 4][(i * 5 + (back ? 3 : 0)) % 8], 1, .3);
    };
    for (let i = 0; i < count; i++) row(i, true);
    stem(c, r, line(y => spine(y) + 15 * Math.sin(y / 38 + 2)), 4.5);
    stem(c, r, line(spine), 11);
    for (let i = 0; i < count; i++) if (i % 3) row(i, false);
    for (let i = 2; i < count; i += 9) { const y = H + 34 - i * gap; blossom(c, r, spine(y) + (i % 2 ? 20 : -20), y, 25, 1, i); }
  }

  /** A copied page has empty canvases. This fills them from the real ones. */
  function copyPictures(from, to) {
    brush?.owner?.draw(); // the graphics chip's picture can only be read right after it's drawn
    const copies = to.querySelectorAll('canvas');
    from.querySelectorAll('canvas').forEach((c, i) => { if (c.width && c.height) copies[i].getContext('2d').drawImage(c, 0, 0); });
  }

  window.salusPaint = { on: () => leaves.length > 0 && !ocean(), around, turn, copyPictures };
})();
