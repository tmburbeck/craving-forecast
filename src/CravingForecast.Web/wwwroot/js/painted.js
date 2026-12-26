// The painted garden: hills under a sky that follows the hour, and a flower, vines, leaves and clouds that all come from one painted petal.
// Everything here is decoration. Without WebGL or the pictures, theme.css's drawing of the same place stays (salus-scene in garden.css, the vines in garden.js).
// Nothing keeps moving except the breathing water, which has a Pause button: a scene settles a few seconds after it opens or changes. With reduced motion it's drawn once, already settled.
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

  let leaves = [], shade = null, stemColors = [], paint = null;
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
    paint = tones => {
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

  /** A leaf or petal that bends: the picture is laid along the points in strips, from its base to its tip. dark is how shaded each strip is. */
  function blade(c, r, points, widths, art, alpha, dark = i => .04 + .1 * (1 - i / (points.length - 1)), shadow = 0) {
    const n = points.length - 1, { width: pw, height: ph } = art, h = ph / n, over = n > 20 ? 5 : 1.5;
    const strip = (img, i, alpha, size = 1, dx = 0, dy = 0) => {
      const a = points[i], b = points[i + 1], w = widths[i], sy = (n - 1 - i) * h, tall = Math.min(h + over, ph - sy);
      c.setTransform(r * w[0] * size / pw, r * w[1] * size / pw, r * (a[0] - b[0]) / h, r * (a[1] - b[1]) / h, r * (b[0] - w[0] * size / 2 + dx), r * (b[1] - w[1] * size / 2 + dy));
      c.globalAlpha = alpha;
      c.drawImage(img, 0, sy, pw, tall, 0, 0, pw, tall);
    };
    if (shadow) for (let i = 0; i < n; i++) strip(shade, i, alpha * shadow, 1.03, 1, 3);
    for (let i = 0; i < n; i++) { strip(art, i, alpha); strip(shade, i, alpha * clamp(dark(i), 0, .62)); }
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
  uniform vec2 size, sun, moon;
  uniform float ratio, time, skyline, zoom, blur, night, water, sunless;
  uniform vec3 skyTop, skyLow, tint, sunColor, moonColor, deep;
  uniform sampler2D hills;
  uniform float near, ridge[41];
  out vec4 color;
  float hash(vec2 p) { p = fract(p * vec2(123.34, 456.21)); p += dot(p, p + 45.32); return fract(p.x * p.y); }
  float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); f = f * f * (3. - 2. * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
  }
  float clouds(vec2 p) { return noise(p) * .5 + noise(p * 2.1 + 7.) * .3 + noise(p * 4.3 + 3.) * .2; }
  /** How far down the near hill's edge is, on a smooth line through its 41 heights. */
  float edge(float x) {
    float t = clamp(x / size.x, 0., .9999) * 40., f = fract(t); int i = int(t);
    float a = ridge[max(i - 1, 0)], b = ridge[i], c = ridge[i + 1], d = ridge[min(i + 2, 40)];
    return b + .5 * f * (c - a + f * (2. * a - 5. * b + 4. * c - d + f * (3. * (b - c) + d - a)));
  }
  float mirror = 0.; // 1 in the water, where the sun is a path of light, not a disc
  vec3 garden(vec2 p, float blur) {
    float k = clamp(p.y / (skyline * 1.12), 0., 1.);
    vec3 c = mix(skyTop, skyLow, k * k * (3. - 2. * k));
    // Thin high cloud, lit from below
    float veil = smoothstep(.42, .85, clouds(vec2(p.x / 380. + time * .006, p.y / 120.)));
    c = mix(c, mix(skyLow, vec3(1), .35) * (1. - night * .8), veil * .38 * (1. - night * .7) * smoothstep(0., .5, k));
    if (night > .01) {
      vec2 cell = floor(p / 9.), at = fract(p / 9.) - .5; float r = hash(cell);
      float twinkle = .65 + .35 * sin(time * 1.1 + r * 90.);
      c += moonColor * step(.955, r) * smoothstep(.16 * fract(r * 77.) + .05, 0., length(at)) * night * twinkle * (1. - k * .8);
      vec2 m = p - moon; float d = length(m);
      c += moonColor * exp(-d / 70.) * night * .32 * (1. - sunless);
      c = mix(c, moonColor * (.74 + .3 * clouds(m * .07 + 4.)), smoothstep(24., 22.8, d) * smoothstep(.2, .6, night) * (1. - sunless) * (1. - mirror * .85));
    }
    float far = length(p - sun), day = 1. - night;
    vec3 glow = sunColor * (exp(-far / (size.y * .17)) * .34 + exp(-far / (size.y * .045)) * .26);
    c = 1. - (1. - c) * (1. - glow * vec3(1., .93, .86));
    c = mix(c, mix(vec3(1., .985, .92), sunColor, clamp(.12 + (1. - tint.r) * .7, .12, .5)), smoothstep(28., 26., far) * day * (1. - sunless) * (1. - mirror * .85));
    // The painting. Things further down are nearer, so the breeze moves them more.
    float scale = max(size.x / 1024., (size.y - skyline) / 720.) * zoom;
    vec2 q = vec2((p.x - size.x * .5) / scale + 512., (p.y - skyline) / scale + 118.);
    float close = clamp((q.y - 120.) / 800., 0., 1.);
    q.x += sin(time * .9 + q.x * .013 + q.y * .006) * close * close * 3.2;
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
    if (near > 0.) {
      // A hill in front, covered with the painting's own meadow. It's brighter where it faces the light.
      float under = p.y - edge(p.x) + (noise(vec2(p.x * .9, 3.)) - .5) * 5.;
      if (under > -2.) {
        float zoomed = max(size.x / 1600., .62);
        vec2 at = vec2((p.x - size.x * .5) / zoomed + 560. + sin(time * .9 + p.x * .03) * 1.6, 612. + under / zoomed);
        vec3 g = texture(hills, vec2(at.x / 1024., (925. - abs(at.y - 925.)) / 936.), -.4).rgb * tint;
        vec2 up = normalize(vec2(edge(p.x + 3.) - edge(p.x - 3.), -6.)), to = normalize(mix(sun, moon, night) - p + vec2(0, -60));
        float lit = dot(up, to), top = exp(-max(under, 0.) / 60.);
        g = mix(g * (.62 + .62 * max(lit, 0.)), skyLow, top * .2 * (1. - night * .5));
        g += mix(sunColor, moonColor * .5, night) * (max(lit, 0.) * top * .16 + exp(-max(under, 0.) / 5.) * .12);
        c = mix(c, g, smoothstep(-1.4, 1.2, under));
      }
    }
    return c;
  }
  void main() {
    vec2 p = vec2(gl_FragCoord.x, size.y * ratio - gl_FragCoord.y) / ratio;
    float line = water + sin(p.x * .0085 + time * .45) * 4.5 + sin(p.x * .019 - time * .31) * 2.2, d = p.y - line, n = d / size.y;
    vec3 c;
    if (d < 0.) c = garden(p, blur);
    else {
      mirror = 1.;
      // The same garden upside down, broken up by ripples, over deep water
      float w = noise(vec2(p.x * .017 / (.3 + n * 1.1) + time * .05, d * .3 / (.35 + n * 1.9) - time * .5)) - .5;
      float w2 = noise(vec2(p.x * .06 / (.3 + n * 1.3) - time * .12, d * .75 / (.4 + n * 2.1) + time * .35)) - .5;
      c = garden(vec2(p.x + (w * 26. + w2 * 16.) * (.15 + n * 1.6), line - d * .82 + (w * 38. + w2 * 24.) * (.08 + n * 1.3)), blur + .8 + n * 3.);
      c = mix(c * vec3(.86, .93, .87), mix(deep, deep * .25, night), clamp(.16 + n * 1.35, 0., .93));
      float path = exp(-abs(p.x - mix(sun.x, moon.x, night)) / (size.x * .05 + d * .34));
      c += mix(sunColor, moonColor * .6, night) * path * smoothstep(.1, .46, w * .8 + w2) * (1. - n) * .7;
      c += moonColor * smoothstep(2.2, 0., d) * .35 * (1. - night * .7);
      for (int i = 0; i < 4; i++) {
        float f = float(i), s = sin(p.x * .006 + time * .35 + f * 1.3) * 7.;
        c += moonColor * smoothstep(1.1, 0., abs(d - 26. - f * f * 17. - f * 22. - s)) * .1 * (1. - f * .2) * (1. - night * .6);
      }
    }
    color = vec4(c + (hash(gl_FragCoord.xy * .37) - .5) * .022, 1.);
  }`;

  let risingSun = null; // where the flower's heart was when its petals left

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
   * sunless: no sun or moon. water: how far down the shore is, 0 to 1. breathing: the water rises and falls, timed by the element's own
   * CSS animation, so the page's Pause button stops all of it.
   * ridge: a hill in front, as 41 heights from left to right. far: where the painted hills start. sun: how far across the sun is, and how high.
   * These three count up from the bottom, or from --ridge, on a sheet 400 wide, and move smoothly when they change.
   * scrolls: for a scene inside something that scrolls. The graphics chip's own picture can lose a strip there, so a plain copy is shown.
   * lends-sky: gives the color at the top of the sky to the Vesta page as --sky-top, so her header is the same sky.
   * plants: young plants at both edges, taller as the day goes on. They follow the clock, never what someone did.
   */
  customElements.define('salus-scene', class extends HTMLElement {
    static observedAttributes = ['hour', 'along', 'ridge', 'far', 'sun', 'sunless'];
    numbers(name) { return this.getAttribute(name)?.split(' ').map(Number); }
    number(name, otherwise = 0) { return this.hasAttribute(name) ? Number(this.getAttribute(name)) : otherwise; }

    connectedCallback() {
      if (inTurn(this) || this.hasAttribute('plain')) return;
      brush ??= makeBrush();
      const light = lightAt(this.number('hour', 12));
      this.light = new Spring(light, 60, 15);
      this.along = new Spring(this.number('along', .5), 210, 26);
      this.tall = new Spring(still.matches ? this.height() : 0, 38, 11);
      this.tall.to = this.height();
      this.veiled = new Spring(+this.hasAttribute('sunless'), 60, 15);
      this.hills = (this.numbers('ridge') ?? []).map(v => new Spring(v, 46, 11));
      this.places = [...this.numbers('sun') ?? [200, 200], this.number('far')].map(v => new Spring(v, 46, 13));
      this.time = 40;
      if (this.hasAttribute('water') && risingSun && performance.now() - risingSun.at < 4000) this.from = risingSun;
      risingSun = null;
      if (brush.canvas) {
        brush.owner = this;
        if (this.hasAttribute('scrolls')) this.copy = document.createElement('canvas');
        this.prepend(this.copy ?? brush.canvas);
      }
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
      else if (name === 'hour') { this.light.to = lightAt(this.number('hour', 12)); this.tall.to = this.height(); }
      else {
        this.veiled.to = +this.hasAttribute('sunless');
        this.numbers('ridge')?.forEach((v, i) => { this.hills[i].to = v; });
        [...this.numbers('sun') ?? this.places.slice(0, 2).map(s => s.to), this.number('far')].forEach((v, i) => { this.places[i].to = v; });
      }
      this.wake(2600);
    }
    springs() { return [this.light, this.along, this.tall, this.veiled, ...this.hills, ...this.places]; }
    height() { return mix(.42, 1, clamp(lightAt(this.number('hour', 12)) / 3, 0, 1)); }

    fit() {
      const w = this.clientWidth, h = this.clientHeight;
      if (!w || !h) return;
      this.lights = colors('--painted-light', this).map(c => c.map(v => v / 255));
      this.moon = colors('--painted-moon', this)[0].map(v => v / 255);
      this.deep = colors('--painted-water', this)[0].map(v => v / 255);
      // The far hills start just below the words, wherever the page ends them.
      const style = getComputedStyle(this);
      this.skyline = parseFloat(style.getPropertyValue('--skyline')) || h * .44;
      this.foot = parseFloat(style.getPropertyValue('--ridge')) || h;
      if (brush?.owner === this) {
        this.ratio = sharp(w > 900 ? 1.25 : 1.75);
        brush.canvas.width = w * this.ratio; brush.canvas.height = h * this.ratio;
        if (this.copy) { this.copy.width = brush.canvas.width; this.copy.height = brush.canvas.height; }
      }
      if (this.plants) { this.plants.width = w * sharp(2); this.plants.height = 280 * sharp(2); }
      this.draw(); // a new size empties the canvas
      this.wake();
    }

    /** The water follows one long breath: up for four seconds, down for four. */
    breathe() {
      const breath = this.getAnimations()[0];
      cancelAnimationFrame(this.frame);
      let last = -1;
      const tick = () => {
        const now = (breath.currentTime ?? 0) / 1000;
        if (now - last > .03 || now < last) { // thirty pictures a second is plenty for water
          this.time = 40 + now;
          this.tide = Math.cos(now / 4 * Math.PI) * .042;
          last = now;
          this.draw();
        }
        this.frame = this.isConnected ? requestAnimationFrame(tick) : 0;
      };
      tick();
    }

    /** Moves for a few seconds, then eases to rest. */
    wake(ms = 5000) {
      if (!this.light) return;
      if (this.hasAttribute('breathing') && !still.matches) { this.breathe(); return; }
      if (still.matches) { for (const s of this.springs()) s.jump(s.to); this.draw(); return; }
      this.until = Math.max(this.until ?? 0, performance.now() + ms);
      if (this.frame) return;
      let last = performance.now();
      const tick = now => {
        const dt = clamp((now - last) / 1000, 0, .05), left = this.until - now;
        last = now;
        this.time += dt * clamp(left / 2000, 0, 1);
        for (const s of this.springs()) s.step(dt);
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
      const unit = Math.min(w, 480) / 400;
      if (this.hasAttribute('far')) this.skyline = h - this.places[2].at * unit;
      gl.viewport(0, 0, canvas.width, canvas.height);
      gl.uniform2f(at('size'), w, h);
      const shore = this.hasAttribute('water') ? h * (this.number('water') + (this.tide ?? 0)) : h * 2;
      const day = clamp(light / 2.4, 0, 1), side = parseFloat(getComputedStyle(this).getPropertyValue('--side')) || 0;
      let sunAt = [clamp(side + this.along.at * (w - 2 * side), 34, w - 34), this.skyline + 4 - 80 * Math.sin((.08 + day * .84) * Math.PI) + Math.max(0, light - 2.4) * 130];
      let moonAt = [w * .5 + Math.min(w * .3, 300), this.skyline - 62];
      if (this.hasAttribute('sun')) sunAt = moonAt = [this.places[0].at * unit, this.foot - this.places[1].at * unit];
      if (this.hasAttribute('water')) {
        // Over water the sun or moon rests in the middle. After the flower, it rises from the flower's heart.
        const t = this.from ? clamp((performance.now() - this.from.at) / 2600, 0, 1) : 1, e = 1 - (1 - t) ** 3, rest = [w * (w >= 768 ? .62 : .5), h * .36];
        const box = this.from && this.getBoundingClientRect();
        sunAt = moonAt = this.from ? [mix(this.from.x - box.left, rest[0], e), mix(this.from.y - box.top, rest[1], e)] : rest;
      }
      gl.uniform2f(at('sun'), ...sunAt);
      gl.uniform2f(at('moon'), ...moonAt);
      set({ ratio: this.ratio, time: this.time, skyline: this.skyline, zoom: this.number('zoom', 1), blur: this.number('blur'), night, water: shore, sunless: clamp(this.veiled.at, 0, 1), near: +!!this.hills.length });
      if (this.hills.length) gl.uniform1fv(at('ridge'), this.hills.map(s => this.foot - s.at * unit));
      if (this.hasAttribute('lends-sky')) this.closest('.vesta')?.style.setProperty('--sky-top', css(top.map(v => v * 255 | 0)));
      for (const [name, c] of Object.entries({ skyTop: top, skyLow: low, tint: tint.map(v => v * 1.1), sunColor: sun, moonColor: this.moon, deep: this.deep })) gl.uniform3f(at(name), ...c);
      gl.drawArrays(gl.TRIANGLES, 0, 3);
      this.copy?.getContext('2d').drawImage(canvas, 0, 0);
      (this.copy ?? canvas).className = 'ready'; // fades in over the plain picture the first time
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
      this.buttons = [...this.host.querySelectorAll('.choice, li')];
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
    const big = Math.max(.8, h / 70); // a low answer gets smaller puffs, so none are cut off at the picture's edge
    const row = (count, from, small, large, lift, tone, alpha) => {
      for (let i = 0; i < count; i++) {
        const u = (i + .5) / count, middle = Math.sin(u * Math.PI);
        const px = w * (.02 + .96 * u) + (random(i + from) - .5) * 18, py = h * .56 - middle * lift * big * (.55 + .6 * random(i + from + 9)), size = mix(small, large, middle * .7 + random(i + from + 5) * .3) * big;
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

  // ---------- The craving flower ----------

  const blooms = new Map();
  /** The petal in the color it has when the flower is this open, from bud to full bloom. */
  function bloom(open) {
    const step = Math.round(clamp(open, 0, 1) * 24);
    if (!blooms.has(step)) {
      const tones = colors('--painted-flower'), at = [0, .4, .7, .87, 1], i = Math.min(3, Math.max(0, at.findLastIndex(a => step / 24 >= a))), t = (step / 24 - at[i]) / (at[i + 1] - at[i]);
      blooms.set(step, paint([0, 1, 2].map(k => tones[i * 3 + k].map((v, n) => mix(v, tones[i * 3 + 3 + k][n], t)))));
    }
    return blooms.get(step);
  }

  /** Three rings of petals, each a curved blade in three dimensions with a spring of its own. The outer ones open first and widest. */
  class Flower {
    constructor(host, level) {
      this.host = host;
      this.canvas = document.createElement('canvas');
      host.append(this.canvas);
      this.petals = [[9, 0, 1, 1.5], [9, .5, .84, 1.22], [7, .2, .6, .88]].flatMap(([n, off, long, wide], ring) => Array.from({ length: n }, (_, i) => ({
        turn: (i + off) / n * Math.PI * 2, ring, long: long * (1 + .05 * Math.sin(i * 7.3 + ring)), wide: wide * (1 + .05 * Math.sin(i * 4.1)),
        open: new Spring(level, 120 - ring * 26 - i * 37 % 11 * 3, 11 + i * 29 % 5), drift: i * 61 % 13 / 13
      })));
      this.petals.forEach((p, i) => { p.wait = i * 7 % 25 * .012; });
      this.lean = new Spring(still.matches ? 0 : .2, 60, 6);
      this.lean.to = 0;
      this.shown = new Spring(still.matches ? 1 : 0, 34, 9);
      this.shown.to = 1;
      this.time = 0;
      this.sized = new ResizeObserver(() => { this.canvas.width = this.canvas.clientWidth * sharp(2); this.canvas.height = this.canvas.clientHeight * sharp(2); this.wake(); });
      this.sized.observe(this.canvas);
    }
    stop() { cancelAnimationFrame(this.frame); this.frame = 0; this.sized.disconnect(); }

    set(level) {
      this.lean.at += clamp((level - this.petals[0].open.to) * .5, -.2, .2) * (still.matches ? 0 : 1); // a quick slide leans the stem
      for (const p of this.petals) p.open.to = level;
      this.wake();
    }
    /** The petals lift away. Resolves once most have gone. */
    letGo() {
      const box = this.canvas.getBoundingClientRect();
      this.left = 0;
      this.wake();
      risingSun = { x: box.left + this.head[0], y: box.top + this.head[1], at: performance.now() + 950 };
      return new Promise(done => setTimeout(done, 950));
    }

    wake() {
      const springs = [...this.petals.map(p => p.open), this.lean, this.shown];
      if (still.matches) { springs.forEach(s => s.jump(s.to)); this.draw(0); return; }
      this.until = performance.now() + 4500;
      if (this.frame) return;
      let last = performance.now();
      const tick = now => {
        const dt = clamp((now - last) / 1000, 0, .05), left = this.until - now;
        last = now;
        springs.forEach(s => s.step(dt));
        if (this.left !== undefined) this.left += dt;
        this.time += dt;
        this.draw(clamp(left / 1500, 0, 1));
        this.frame = left > 0 && this.host.isConnected ? requestAnimationFrame(tick) : 0;
      };
      this.frame = requestAnimationFrame(tick);
    }

    draw(breeze) {
      const W = this.canvas.clientWidth, H = this.canvas.clientHeight, r = sharp(2), c = clear(this.canvas), shown = clamp(this.shown.at, 0, 1.2);
      if (!W || shown < .01) return;
      const size0 = Math.min(W * .4, H * .42, 250), cx = W / 2, cy = H * .47;
      const open = clamp(this.petals.reduce((sum, p) => sum + p.open.at, 0) / this.petals.length, 0, 1.05);
      const sway = this.lean.at + (Math.sin(this.time * .8) * .018 + Math.sin(this.time * .47) * .012) * breeze;
      const tilt = mix(.12, 1.13, Math.min(1, open)), cosT = Math.cos(tilt), sinT = Math.sin(tilt), size = size0 * mix(.62, 1, open) * mix(.75, 1, shown);
      const hx = cx + Math.sin(sway) * size0 * .9, hy = cy + (1 - shown) * H * .4 + mix(size0 * .42, 0, open);
      this.head = [hx, hy];
      const flat = ([x, Y, Z]) => { const y = -(Y * cosT - Z * sinT); return [hx + x * Math.cos(sway) - y * Math.sin(sway), hy + x * Math.sin(sway) + y * Math.cos(sway), Y * sinT + Z * cosT]; };
      const gone = p => this.left === undefined ? 0 : clamp((this.left - p.wait) / (.9 + p.drift * .4), 0, 1) ** 1.5;
      const staying = 1 - clamp((this.left ?? 0) / .8, 0, 1);

      // The stem and its two leaves fade out above the words, and leave with the petals.
      if (staying > 0) {
        const foot = [cx - size0 * .1, H + 20], middle = [cx - size0 * .16 + sway * 40, mix(hy, H + 20, .5)], on = u => [0, 1].map(k => (1 - u) ** 2 * [hx, hy + size0 * .05][k] + 2 * u * (1 - u) * middle[k] + u * u * foot[k]);
        stem(c, r, Array.from({ length: 25 }, (_, i) => on(i / 24)), size0 * .058);
        for (const [side, up, long] of [[-1, .43, .86], [1, .56, .74]]) {
          const points = [on(up)], widths = [], w = size0 * .34;
          for (let i = 0; i < 26; i++) {
            const a = -Math.PI / 2 + side * (.55 + i * .04 + sway * side * .6), s = size0 * long / 26, q = points[i];
            points.push([q[0] + Math.cos(a) * s, q[1] + Math.sin(a) * s]);
            widths.push([-Math.sin(a) * w, Math.cos(a) * w]);
          }
          blade(c, r, points, widths, leaves[0], 1, i => .08 + i * .008);
        }
        c.setTransform(r, 0, 0, r, 0, 0);
        c.globalAlpha = 1;
        c.globalCompositeOperation = 'destination-out';
        const fade = c.createLinearGradient(0, H - 80, 0, H);
        fade.addColorStop(0, 'transparent'); fade.addColorStop(1, 'black');
        c.fillStyle = fade; c.fillRect(0, H - 80, W, 80);
        c.globalAlpha = 1 - staying; c.fillStyle = 'black'; c.fillRect(0, 0, W, H);
        c.globalCompositeOperation = 'source-over';
      }

      const art = bloom(open), S = 7;
      this.petals.map(p => {
        const o = clamp(p.open.at, -.05, 1.12), away = gone(p), s = size * p.long / S, sinA = Math.sin(p.turn), cosA = Math.cos(p.turn);
        const start = mix(.62, p.wide * .94, o) - p.ring * .06 * (1 - o), curl = mix(-1.15, .34, o), points = [], widths = [], dark = [];
        const w = size * mix(.33, .47, o) * (p.ring === 2 ? .82 : 1);
        let R = size * mix(.05, .1, o), Y = 0;
        for (let i = 0; i <= S; i++) {
          points.push(flat([R * cosA, Y, R * sinA]));
          const a = start + curl * i / S;
          R += Math.sin(a) * s; Y += Math.cos(a) * s;
          if (i === S) break;
          const across = flat([-sinA * w, 0, cosA * w]), facing = Math.abs(Math.cos(a) * cosA * -.45 + (-Math.sin(a) * sinT + Math.cos(a) * sinA * cosT) * .8);
          widths.push([across[0] - hx, across[1] - hy]);
          dark.push((1 - facing) * .42 + (i < 2 ? .22 - i * .08 : 0) + (p.ring === 0 ? .05 : 0));
        }
        if (away > 0) {
          const e = away * away, dx = e * W * (.6 + p.drift * .5), dy = -e * H * (.1 + p.drift * .34) + Math.sin(away * 6 + p.drift * 8) * 22 * away, spin = away * (1.6 + p.drift * 3), k = 1 - away * .45;
          const m = points[S >> 1].slice(), cos = Math.cos(spin) * k, sin = Math.sin(spin) * k, turned = (x, y) => [x * cos - y * sin, x * sin + y * cos];
          for (const q of points) { const [x, y] = turned(q[0] - m[0], q[1] - m[1]); q[0] = m[0] + x + dx; q[1] = m[1] + y + dy; }
          for (const q of widths) [q[0], q[1]] = turned(q[0], q[1]);
        }
        return { points, widths, dark, far: points[S >> 1][2] + (2 - p.ring) * -.12 * size * o, alpha: clamp(shown * 3, 0, 1) * clamp((1 - away) * 2.2, 0, 1) };
      }).sort((a, b) => a.far - b.far).forEach(p => p.alpha > .01 && blade(c, r, p.points, p.widths, art, p.alpha, i => p.dark[i], .2));

      // The heart: seeds in the same spiral as a sunflower
      const full = clamp((open - .16) / .84, 0, 1);
      if (open < .35 || staying <= 0) return;
      const [shadow, edge, inner, gold, ochre, green, light] = colors('--painted-heart'), hr = size * .25 * full, up = size * .1, [x0, y0] = flat([0, up * .6, 0]);
      c.setTransform(r, 0, 0, r, 0, 0);
      c.globalAlpha = Math.min(1, shown) * staying;
      const dot = (x, y, size, color) => { c.fillStyle = color; c.beginPath(); c.arc(x, y, size, 0, 7); c.fill(); };
      const under = c.createRadialGradient(x0, y0, 0, x0, y0, hr * 1.5);
      under.addColorStop(0, css(shadow, .7)); under.addColorStop(.6, css(shadow, .5)); under.addColorStop(1, css(shadow, 0));
      dot(x0, y0, hr * 1.5, under);
      Array.from({ length: 150 }, (_, i) => {
        const a = i * 2.39996, q = Math.sqrt(i / 150);
        return [...flat([Math.cos(a) * q * hr, up * (1.25 - q * q * .8), Math.sin(a) * q * hr]), q, i];
      }).sort((a, b) => a[2] - b[2]).forEach(([x, y, , q, i]) => {
        const seed = hr * mix(.052, .085, q) * (1 + .12 * Math.sin(i));
        dot(x + .7, y + 1.4, seed, css(q > .72 ? edge : inner));
        dot(x, y, seed, css(q > .72 ? gold : q > .4 ? ochre : green));
        dot(x - seed * .3, y - seed * .35, seed * .34, css(light, .75));
      });
    }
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

  /** From the flower to the water there's no page turn: the old screen fades while the flower's heart rises as the sun. */
  function melt(stage, old) {
    stage.classList.add('painted');
    return old.animate([{ opacity: 1 }, { opacity: 0 }], { duration: 800, easing: 'ease-in-out', fill: 'forwards' }).finished
      .catch(() => { }).then(() => stage.classList.remove('painted'));
  }

  /** A copied page has empty canvases. This fills them from the real ones. */
  function copyPictures(from, to) {
    brush?.owner?.draw(); // the graphics chip's picture can only be read right after it's drawn
    const copies = to.querySelectorAll('canvas');
    from.querySelectorAll('canvas').forEach((c, i) => { if (c.width && c.height) copies[i].getContext('2d').drawImage(c, 0, 0); });
  }

  window.salusPaint = { on: () => leaves.length > 0 && !ocean(), around, turn, melt, rising: () => !!risingSun, flower: (host, level) => new Flower(host, level), copyPictures };
})();
