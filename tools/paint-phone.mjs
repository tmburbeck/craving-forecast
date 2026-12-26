// Paints the phone app's garden pictures with the web app's own painter (wwwroot/js/painted.js), so both apps show the same place.
// Run it again after changing the painter, its pictures or its colors: node tools/paint-phone.mjs   (needs tests/e2e's "npm ci")
import { createRequire } from 'node:module';
import { createServer } from 'node:http';
import { copyFileSync, readFileSync, writeFileSync } from 'node:fs';
import { extname, join } from 'node:path';
const root = join(import.meta.dirname, '..'), web = join(root, 'src/CravingForecast.Web/wwwroot'), out = join(root, 'src/CravingForecast.Mobile/Resources/Images');
let chromium;
try { ({ chromium } = createRequire(join(root, 'tests/e2e/package.json'))('playwright')); } catch { ({ chromium } = createRequire(import.meta.url)('playwright')); }

// The painter with a few switches. window.layer: the hills alone, how solid they are, or only the near meadow. window.part: the answer plant's stem (-1) or one of its leaves.
// window.sun: the sun's path on the water stays. window.side: the page turn's vine without its leaves behind (1) or with nothing else (0).
const swap = (text, pairs) => pairs.reduce((t, [a, b]) => { if (t.split(a).length !== 2) throw new Error(`painted.js changed: ${a}`); return t.replace(a, () => b); }, text);
const painter = swap(readFileSync(join(web, 'js/painted.js'), 'utf8'), [
  ['uniform float near, ridge[41];', 'uniform float near, ridge[41], layer;'],
  ['if (size.x > 767.) uv.x', 'if (size.x > 1e9) uv.x'],
  ['c = mix(c, g, h.a);', 'c = layer > .5 ? vec3(h.a) : g;'],
  ['if (near > 0.) {', 'if (layer > 1.5) return texture(hills, vec2((p.x + 48.) / 1024., (925. - abs(p.y - 313.)) / 936.)).rgb * tint;\n    if (near > 0.) {'],
  ['if (d < 0.) c = garden(p, blur);', 'if (layer > 2.5) c = vec3(smoothstep(-.7, .7, d));\n    else if (d < 0.) c = garden(p, blur);'],
  ['(hash(gl_FragCoord.xy * .37) - .5) * .022', '(hash(gl_FragCoord.xy * .37) - .5) * (layer < 0. || layer > 2.5 ? 0. : .022)'], // no grain on the water, which would make its pictures several times the size
  ["gl.uniform2f(at('sun'), ...sunAt);", "gl.uniform2f(at('sun'), ...window.sun ? sunAt : [-9999, -9999]); gl.uniform1f(at('layer'), window.layer ?? 0);"],
  ['      stem(c, r, points, 9);\n', '      if (window.part === -1) stem(c, r, points, 9);\n'],
  ['g > .995 ? 1 : clamp((g - u) * 6, 0, 1));', 'window.part === -1 ? 1 : 0);'],
  ['if (open > .02) blade(', 'if (window.part === i) blade('],
  ['    for (let i = 0; i < count; i++) row(i, true);\n', '    if (window.side === 0) { for (let i = 0; i < count; i++) row(i, true); return; }\n'],
  ['shadow.addColorStop(0, css(dark, .42));', 'shadow.addColorStop(0, css(dark, 0));'], // the phone app casts the shadow itself
  ['window.salusPaint = { on:', 'window.parts = { bloom, cloud, clear, drawEdge, leaf, blossom }; window.salusPaint = { on:'],
]);
const page = `<!DOCTYPE html><html data-look="garden"><link rel="stylesheet" href="css/theme.css"><style>body{margin:0}salus-scene,salus-scene canvas,answer-art,answer-art canvas{display:block;position:absolute;left:0;top:0;width:100%;height:100%}
#box{position:relative}salus-scene .young{top:auto;bottom:0;height:280px}</style><div id="box"></div><script src="js/painted.js"></script></html>`;
const types = { '.css': 'text/css', '.js': 'text/javascript', '.webp': 'image/webp', '.svg': 'image/svg+xml', '.html': 'text/html' };
const server = createServer((q, r) => {
  const path = q.url === '/' ? '/index.html' : q.url.split('?')[0];
  try {
    const body = path === '/index.html' ? page : path === '/js/painted.js' ? painter : readFileSync(join(web, path));
    r.writeHead(200, { 'content-type': types[extname(path)] ?? 'application/octet-stream' }).end(body);
  } catch { r.writeHead(404).end(); }
}).listen(0);
const browser = await chromium.launch({ channel: 'chromium', args: ['--use-angle=swiftshader', '--enable-unsafe-swiftshader'] });
const tab = await browser.newPage({ deviceScaleFactor: 2, viewport: { width: 1100, height: 1000 }, reducedMotion: 'reduce' });
tab.on('pageerror', e => { throw e; });
await tab.goto(`http://localhost:${server.address().port}/`);
await tab.waitForFunction(() => window.salusPaint?.on());
await tab.addScriptTag({ content: `
  const box = document.getElementById('box'), wait = ms => new Promise(d => setTimeout(d, ms));
  async function scene(w, h, markup) { box.style.width = w + 'px'; box.style.height = h + 'px'; box.innerHTML = markup; const s = box.firstElementChild; for (let i = 0; i < 100 && !s.querySelector('canvas.ready'); i++) await wait(50); await wait(200); return s; }
  function take(from, w, h, crop) { const c = document.createElement('canvas'), [x, y, cw, ch] = crop ?? [0, 0, from.width, from.height]; c.width = w; c.height = h; c.getContext('2d', { willReadFrequently: true }).drawImage(from, x, y, cw, ch, 0, 0, w, h); return c; }
  const file = (c, quality) => c.toDataURL('image/webp', quality).split(',')[1];
  /** The hills in one light, clear where the sky shows. */
  async function hills(light, w, h, blur) {
    const s = await scene(1024, 936, '<salus-scene style="--skyline:118px" zoom="' + 720 / 818 + '" blur="' + blur + '"></salus-scene>'), gl = s.querySelector('canvas');
    s.light.jump(light);
    window.layer = 0; s.draw(); const color = take(gl, w, h);
    window.layer = 1; s.draw(); const solid = take(gl, w, h).getContext('2d').getImageData(0, 0, w, h).data;
    const x = color.getContext('2d'), data = x.getImageData(0, 0, w, h);
    for (let i = 0; i < solid.length; i += 4) data.data[i + 3] = solid[i] < 6 ? 0 : solid[i] > 248 ? 255 : solid[i];
    x.putImageData(data, 0, 0);
    return color;
  }
  async function meadow(light) {
    const s = await scene(1024, 640, '<salus-scene></salus-scene>');
    s.light.jump(light); window.layer = 2; s.draw();
    return take(s.querySelector('canvas'), 1024, 640);
  }
  async function young(light) {
    const s = await scene(390, 280, '<salus-scene plants></salus-scene>');
    s.light.jump(light); s.tall.jump(1); s.draw();
    return s.querySelector('.young');
  }
  /** The answer plant on its 342 by 440 sheet: one part of it, cut to its edges, and where that goes. */
  async function answers(part) {
    window.part = part;
    box.style.width = '342px'; box.style.height = '440px';
    box.innerHTML = '<button class="choice"><span></span></button>'.repeat(3) + '<answer-art></answer-art>';
    await wait(400);
    const all = box.querySelector('answer-art canvas'), c = take(all, 684, 880), x = c.getContext('2d');
    if (part < 0) { x.globalCompositeOperation = 'destination-out'; const g = x.createLinearGradient(0, 720, 0, 880); g.addColorStop(0, 'transparent'); g.addColorStop(1, 'black'); x.fillStyle = g; x.fillRect(0, 720, 684, 160); }
    const d = x.getImageData(0, 0, 684, 880).data; let [l, t, r, b] = [684, 880, 0, 0];
    for (let i = 3; i < d.length; i += 4) if (d[i] > 3) { const px = (i >> 2) % 684, py = (i >> 2) / 684 | 0; l = Math.min(l, px); r = Math.max(r, px + 1); t = Math.min(t, py); b = Math.max(b, py + 1); }
    l &= ~1; t &= ~1; r += r & 1; b += b & 1;
    const word = part < 0 ? null : box.querySelectorAll('button')[part].style;
    return { file: file(take(c, r - l, b - t, [l, t, r - l, b - t]), .9), place: [l / 2, t / 2, (r - l) / 2, (b - t) / 2], word: word && [word.left, word.top] };
  }` });
await tab.addScriptTag({ content: `
  /** The craving flower at a level from 0 to 10, standing still on its 390 by 340 sheet. */
  async function flower(level) {
    box.style.width = '390px'; box.style.height = '340px';
    box.innerHTML = '<div style="height:100%"></div>';
    const f = salusPaint.flower(box.firstElementChild, level);
    f.canvas.style.cssText = 'display:block;width:390px;height:340px';
    await wait(60);
    f.petals.forEach(p => p.open.jump(level / 10)); f.lean.jump(0); f.shown.jump(1); f.draw(0);
    f.stop();
    return f;
  }
  /** The water under its shore, clear above it, at one moment. */
  async function water(light, time) {
    const s = await scene(430, 932, '<salus-scene water=".565"></salus-scene>'), gl = s.querySelector('canvas'), w = 645, h = 636, crop = [0, 508 * gl.height / 932, gl.width, 424 * gl.height / 932];
    cancelAnimationFrame(s.frame); s.frame = 1;
    s.light.jump(light); s.time = time; s.tide = 0; window.sun = 1;
    window.layer = -1; s.draw(); const color = take(gl, w, h, crop);
    window.layer = 3; s.draw(); const solid = take(gl, w, h, crop).getContext('2d').getImageData(0, 0, w, h).data;
    window.layer = 0; window.sun = 0;
    const x = color.getContext('2d'), data = x.getImageData(0, 0, w, h);
    for (let i = 0; i < solid.length; i += 4) data.data[i + 3] = solid[i];
    x.putImageData(data, 0, 0);
    return color;
  }
  async function cloud(w, h, seed) {
    box.style.width = w + 'px'; box.innerHTML = '<div class="clouds"><button class="choice" style="display:block;border:0;padding:0;width:' + w + 'px;height:' + h + 'px"></button></div>';
    const b = box.querySelector('button');
    parts.cloud(b, seed);
    const art = new Image(); art.src = b.style.getPropertyValue('--puffs').slice(4, -1); await art.decode();
    return take(art, art.width, art.height);
  }
  /** The page turn's vine, upright on a sheet 340 by 1000. */
  function vine(side) {
    window.side = side;
    const c = document.createElement('canvas'); c.width = 680; c.height = 2000;
    parts.drawEdge(parts.clear(c), 2, 170, 1, 1000, y => 170 + 3 * Math.sin(y / 74) + 1.5 * Math.sin(y / 29), 0, 0);
    return take(c, 510, 1500);
  }
  /** One leaf of the vine around a card, or its blossom, standing on the middle of its bottom edge (the blossom on its own middle). */
  function sprig(kind) {
    const c = document.createElement('canvas'), blossom = kind === 5; c.width = blossom ? 66 : 63; c.height = blossom ? 66 : 120;
    if (blossom) parts.blossom(parts.clear(c), 3, 11, 11, 11, 1, 0); else parts.leaf(parts.clear(c), 3, 10.5, 40, -Math.PI / 2, 40, 20, kind, 1, 0);
    return c;
  }` });
const save = (name, data) => { const bytes = Buffer.from(data, 'base64'); writeFileSync(join(out, `${name}.webp`), bytes); console.log(name, Math.round(bytes.length / 1024) + ' KB'); };
for (let light = 0; light < 5; light++) {
  save(`hills_${light}`, await tab.evaluate(async l => file(await hills(l, 1280, 1170, 0), .8), light));
  save(`hills_soft_${light}`, await tab.evaluate(async l => file(await hills(l, 640, 585, 1.6), .8), light));
  save(`meadow_${light}`, await tab.evaluate(async l => file(await meadow(l), .78), light));
}
for (const [name, light] of [['day', 1], ['night', 4]])
  for (const [side, x] of [['left', 0], ['right', 560]]) save(`young_${side}_${name}`, await tab.evaluate(async ([l, x]) => file(take(await young(l), 220, 560, [x, 0, 220, 560]), .88), [light, x]));
for (const [part, name] of [[-1, 'answer_stem'], [0, 'answer_yes'], [1, 'answer_no'], [2, 'answer_unsure']]) {
  const made = await tab.evaluate(p => answers(p), part);
  save(name, made.file);
  console.log('  place', made.place.join(), 'word', made.word?.join() ?? '');
}
for (let half = 0; half <= 20; half++) save(`flower_${half}`, await tab.evaluate(async l => file((await flower(l)).canvas, .86), half / 2));
for (let i = 1; i <= 5; i++) save(`petal_${i}`, await tab.evaluate(l => { const art = parts.bloom(l / 5); return file(take(art, 120, 120 * art.height / art.width), .86); }, i));
save('heart', await tab.evaluate(async () => { // the open flower's heart alone, 84 across
  const c = take((await flower(10)).canvas, 168, 168, [2 * (195 - 42), 2 * (154 - 42), 168, 168]), x = c.getContext('2d'), edge = x.createRadialGradient(84, 84, 0, 84, 84, 84);
  edge.addColorStop(.74, '#000'); edge.addColorStop(.86, 'transparent');
  x.globalCompositeOperation = 'destination-in'; x.fillStyle = edge; x.fillRect(0, 0, 168, 168);
  return file(c, .9);
}));
for (const light of [2, 4]) for (let i = 0; i < 6; i++) save(`water_${light}_${i}`, await tab.evaluate(async ([l, t]) => file(await water(l, t), .8), [light, 40 + i * .6]));
for (const [name, w, h] of [['cloud', 270, 62], ['cloud_small', 180, 46]]) for (let i = 0; i < 2; i++) save(`${name}_${i}`, await tab.evaluate(async a => file(await cloud(...a), .86), [w, h, i]));
for (const [name, side] of [['vine_behind', 0], ['vine', 1]]) save(name, await tab.evaluate(n => file(vine(n), .86), side));
for (let kind = 0; kind < 6; kind++) save(kind < 5 ? `leaf_${kind}` : 'blossom', await tab.evaluate(k => file(sprig(k), .9), kind));
save('vesta_garden_night', await tab.evaluate(async () => {
  const art = new Image(); art.src = 'art/vesta-garden.webp'; await art.decode();
  const c = document.createElement('canvas'), x = c.getContext('2d'); c.width = art.width; c.height = art.height;
  x.filter = 'brightness(.5) saturate(.7)'; x.drawImage(art, 0, 0);
  return file(c, .84);
}));
copyFileSync(join(web, 'art/vesta-garden.webp'), join(out, 'vesta_garden.webp'));
copyFileSync(join(web, 'art/table.webp'), join(out, 'table.webp'));
await browser.close();
server.close();
