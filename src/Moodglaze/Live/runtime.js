// Moodglaze live scenes: the painted plate, with its moving parts laid back on top and brought to life.
// Loaded by index.html?layers=<folder with scene.json>/ ; the host calls moodglaze.pause(true|false).
import * as THREE from './three/three.module.js';
import { GLSL } from './glsl.js';
import { SCENES } from './scenes.js';

const query = new URLSearchParams(location.search);
const root = (query.get('layers') ?? 'layers/').replace(/\/?$/, '/');
const fps = Math.max(10, Math.min(60, +(query.get('fps') ?? 30)));

const state = { paused: false, time: +(query.get('t') ?? 0), ready: false, frames: 0 };
let resolveReady;
window.moodglaze = {
  pause(p) { state.paused = !!p; if (!state.paused) state.wake?.(); },
  ready: new Promise(r => (resolveReady = r)),
  state,
};

async function main() {
  const doc = await fetch(root + 'scene.json').then(r => r.json());
  if (doc.base) document.getElementById('still').src = root + doc.base;

  // a scene built in 3D rather than painted in layers
  if (doc.render === '3d') {
    const { start } = await import('./forest3d.js');
    return start({ THREE, doc, query, state, fps, resolveReady });
  }

  THREE.ColorManagement.enabled = false;
  const W = doc.w, H = doc.h, U = doc.u;
  const renderer = new THREE.WebGLRenderer({ antialias: false, alpha: false, powerPreference: 'low-power', preserveDrawingBuffer: query.has('shot') });
  renderer.outputColorSpace = THREE.LinearSRGBColorSpace;
  renderer.autoClear = false;
  renderer.domElement.style.opacity = '0';
  if (!query.has('shot')) renderer.domElement.style.transition = 'opacity .8s';
  document.body.appendChild(renderer.domElement);

  const scene = new THREE.Scene();
  const camera = new THREE.OrthographicCamera(0, W, H, 0, -10, 10);
  const shared = {
    uTime: { value: state.time },
    uW: { value: W }, uH: { value: H }, uU: { value: U },
    uPx: { value: 1 },
  };

  const loader = new THREE.TextureLoader();
  const textures = new Map();
  function tex(file, nearest = false) {
    if (!textures.has(file)) {
      textures.set(file, loader.loadAsync(root + file).then(t => {
        t.colorSpace = THREE.NoColorSpace;
        t.generateMipmaps = false;
        t.minFilter = t.magFilter = nearest ? THREE.NearestFilter : THREE.LinearFilter;
        t.wrapS = t.wrapT = THREE.ClampToEdgeWrapping;
        return t;
      }));
    }
    return textures.get(file);
  }
  const blank = new THREE.DataTexture(new Uint8Array([0, 0, 0, 255]), 1, 1);
  blank.needsUpdate = true;
  const mask = name => doc.masks[name] ? tex(doc.masks[name]) : Promise.resolve(blank);

  // colours from the scene leaned toward a custom mood's tint, the same way the painter does it
  const tint = doc.tint ? hex(doc.tint) : null;
  function col(h) {
    const c = hex(h);
    if (!tint || !doc.tintAmount) return c;
    const l = luma(c), tl = Math.max(.05, luma(tint));
    return c.clone().lerp(tint.clone().multiplyScalar(l / tl), doc.tintAmount);
  }

  const VERT = `
    uniform float uH;
    varying vec2 vImg;
    void main() {
      vec4 wp = modelMatrix * vec4(position, 1.0);
      vImg = vec2(wp.x, uH - wp.y);
      gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
    }`;

  function rectGeometry(x, y, w, h) {
    const g = new THREE.PlaneGeometry(w, h);
    g.translate(x + w / 2, H - (y + h / 2), 0);
    return g;
  }

  /** A rectangle of the picture (the whole of it by default) drawn by a fragment shader. */
  function quad(frag, uniforms = {}, o = {}) {
    const m = new THREE.ShaderMaterial({
      vertexShader: VERT,
      fragmentShader: GLSL.head + frag,
      uniforms: { ...shared, ...uniforms },
      transparent: o.blending !== 'none',
      blending: o.blending === 'add' ? THREE.AdditiveBlending : o.blending === 'none' ? THREE.NoBlending : THREE.NormalBlending,
      depthTest: false, depthWrite: false,
    });
    const r = o.rect ?? [0, 0, W, H];
    const mesh = new THREE.Mesh(rectGeometry(...r), m);
    mesh.renderOrder = o.order ?? 0;
    mesh.frustumCulled = false;
    (o.into ?? scene).add(mesh);
    return mesh;
  }

  /**
   * One of the painting's cut-out sprites. Options: sway (wind strength, in units), bob {x, y, rot, speed},
   * ripple (sideways wobble, in units), order.
   */
  async function sprite(name, o = {}) {
    const s = doc.sprites[name];
    if (!s) return null;
    const map = await tex(s.file);
    const sway = s.sway ? await tex(s.sway) : blank;
    const amp = (o.sway ?? 0) * U;
    const margin = Math.ceil(amp * 1.5 + (o.margin ?? 0) * U + 2 * U);
    const uniforms = {
      map: { value: map }, swayMap: { value: sway },
      rect: { value: new THREE.Vector4(s.x, s.y, s.w, s.h) },
      amp: { value: amp }, hasSway: { value: s.sway && amp > 0 ? 1 : 0 },
      shift: { value: new THREE.Vector2() }, rot: { value: 0 },
      pivot: { value: new THREE.Vector2(...(o.pivot ?? [s.x + s.w / 2, s.y + s.h])) },
      ripple: { value: (o.ripple ?? 0) * U },
      gust: { value: o.gust ?? 1 },
    };
    const mesh = quad(GLSL.sprite, uniforms, { rect: [s.x - margin, s.y - margin, s.w + 2 * margin, s.h + 2 * margin], order: o.order ?? 10 });
    return mesh;
  }

  /** Particles whose every move is worked out in the vertex shader from time; attrs are Float32 arrays per vertex. */
  function points(count, attrs, vert, frag, uniforms = {}, o = {}) {
    const g = new THREE.BufferGeometry();
    g.setAttribute('position', new THREE.BufferAttribute(new Float32Array(count * 3), 3));
    for (const [k, [arr, size]] of Object.entries(attrs)) g.setAttribute(k, new THREE.BufferAttribute(arr, size));
    const m = new THREE.ShaderMaterial({
      vertexShader: GLSL.pointHead + vert,
      fragmentShader: GLSL.head + frag,
      uniforms: { ...shared, ...uniforms },
      transparent: true,
      blending: o.blending === 'add' ? THREE.AdditiveBlending : o.blending === 'none' ? THREE.NoBlending : THREE.NormalBlending,
      depthTest: false, depthWrite: false,
    });
    const p = new THREE.Points(g, m);
    p.frustumCulled = false;
    p.renderOrder = o.order ?? 5;
    (o.into ?? scene).add(p);
    return p;
  }

  const rand = mulberry(doc.seed * 977 + 13);
  const ctx = {
    THREE, W, H, U, info: doc.info, doc, scene, camera, renderer, shared,
    tex, mask, col, quad, sprite, points, rand, VERT, rectGeometry,
    v3: h => col(h), before: [],
  };

  const make = SCENES[doc.scene];
  if (!make) throw new Error('no live scene for ' + doc.scene);
  const update = (await make(ctx)) ?? (() => {});
  window.moodglaze.scene = scene;
  window.moodglaze.ctx = ctx;

  // fill the screen like the wallpaper would ("cover")
  function resize() {
    const vw = innerWidth, vh = innerHeight;
    const a = vw / vh, s = W / H;
    let l = 0, r = W, b = 0, t = H;
    if (a > s) { const h = W / a; b = (H - h) / 2; t = b + h; }
    else { const w = H * a; l = (W - w) / 2; r = l + w; }
    Object.assign(camera, { left: l, right: r, top: t, bottom: b });
    camera.updateProjectionMatrix();
    // never draw at more pixels than the layers have
    const ratio = Math.min(devicePixelRatio || 1, (r - l) / vw);
    renderer.setPixelRatio(ratio);
    renderer.setSize(vw, vh, false);
    shared.uPx.value = (vh * ratio) / (t - b);
  }
  addEventListener('resize', resize);
  resize();

  let last = performance.now(), lastDraw = 0;
  // while paused, ask for no frames at all; pause(false) wakes the loop again
  let sleeping = false;
  state.wake = () => { if (sleeping) { sleeping = false; last = performance.now(); requestAnimationFrame(frame); } };
  function frame(now) {
    if (state.paused) { sleeping = true; return; }
    requestAnimationFrame(frame);
    const dt = Math.min(.1, (now - last) / 1000);
    last = now;
    if (document.hidden) return;
    state.time += dt;
    if (now - lastDraw < 1000 / fps - 4) return;
    lastDraw = now;
    draw();
  }
  let drawnAt = state.time;
  function draw() {
    const dt = Math.min(.25, Math.max(0, state.time - drawnAt));
    drawnAt = state.time;
    shared.uTime.value = state.time;
    update(state.time, dt);
    for (const b of ctx.before) b();
    renderer.setRenderTarget(null);
    renderer.clear();
    renderer.render(scene, camera);
    state.frames++;
  }
  // for tests: move time on and draw at once, even while paused
  window.moodglaze.step = (seconds = 0) => { state.time += seconds; draw(); };
  // let go of the GPU at once when the scene is taken away, instead of whenever the page is collected
  window.moodglaze.dispose = () => {
    state.paused = true;
    for (const t of textures.values()) t.then(x => x.dispose(), () => {});
    renderer.dispose();
    renderer.forceContextLoss();
  };

  draw();
  renderer.domElement.style.opacity = '1';
  setTimeout(() => { document.getElementById('still').style.display = 'none'; }, 1200);
  state.ready = true;
  resolveReady(true);
  requestAnimationFrame(frame);
}

function hex(h) {
  const n = parseInt(h.replace('#', ''), 16);
  return new THREE.Vector3(((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255);
}
function luma(c) { return .2126 * c.x + .7152 * c.y + .0722 * c.z; }
function mulberry(a) {
  return () => {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}

main().catch(e => {
  console.error('moodglaze live scene failed:', e);
  window.moodglaze.failed = String(e && e.stack || e);
  resolveReady(false);
});
