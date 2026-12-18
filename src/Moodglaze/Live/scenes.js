// What moves in each of the six places. Each scene gets the runtime's helpers (see runtime.js) and
// returns an optional update(time, dt) called before every frame.

import * as THREE from './three/three.module.js';

const v = (x, y, z = 0) => new THREE.Vector3(x, y, z);

// Thin streaky clouds drifting across the sky, behind the land. Shared by golden hour and the snowed-in valley.
const STREAK_CLOUDS = `
  uniform vec4 cloudBox;   // top, bottom, scale, streak
  uniform float cover, cloudSpeed;
  float streakCloud(vec2 p) {
    vec2 q = vec2((p.x - uTime * cloudSpeed * uU) / cloudBox.z, p.y / cloudBox.w);
    float n = fbm(q + vec2(uTime * .004, 0.)) + .35 * fbm(q * vec2(.5, .25) + 7.3);
    float env = smoothstep(cloudBox.x, cloudBox.x + 90. * uU, p.y) * (1. - smoothstep(cloudBox.y - 70. * uU, cloudBox.y + 30. * uU, p.y));
    return smoothstep(.58, .84, n) * env * cover;
  }
`;

function fill(n, fn) {
  const out = [];
  for (let i = 0; i < n; i++) out.push(fn(i));
  return out;
}
function attr(list, size) { return [new Float32Array(list.flat()), size]; }

// Soft round glows, for motes, fireflies and the like: a = [x, y, speed, phase], b = [size (units), rate]
const SOFT_DOT = `
  uniform vec3 tint; uniform float strength, core;
  varying float vA;
  void main() {
    float d = length(gl_PointCoord - .5) * 2.;
    float a = exp(-d * d * 5.) * .55 + (1. - smoothstep(core * .6, core, d)) * .9;
    if (d > 1.) discard;
    gl_FragColor = vec4(tint, a * vA * strength);
  }`;

export const SCENES = {
  // ------------------------------------------------------------------ golden hour
  async Golden(c) {
    const { info: I, U, W, H } = c;
    const cl = I.clouds, bd = I.birds;
    c.quad(`
      uniform sampler2D tBase, tLand;
      uniform vec3 sun, cShadow, cLit, cRays, cBird, birdA;
      ${STREAK_CLOUDS}
      void main() {
        vec2 p = vImg, uv = uvOf(p);
        vec3 col = texture2D(tBase, uv).rgb;
        float sky = 1. - texture2D(tLand, uv).r;
        if (sky > .01 && p.y < cloudBox.y + 40. * uU) {
          float dens = streakCloud(p);
          float lit = clamp(.25 + (p.y - cloudBox.x) / (cloudBox.y - cloudBox.x) * .55 + (1. - smoothstep(0., 700. * uU, distance(p, sun.xy))) * .45, 0., 1.);
          col = mix(col, mix(cShadow, cLit, lit), dens * .8 * sky);
        }
        // light coming through the haze in slow, breathing shafts
        vec2 d = p - sun.xy; float dist = length(d);
        vec2 dir = d / max(dist, 1.);
        float r = noise(dir * 4.5 + vec2(uTime * .025, -uTime * .018)) * .65 + noise(dir * 11. - uTime * .04) * .35;
        float ray = smoothstep(.45, .85, r) * smoothstep(sun.z, sun.z * 4., dist) * exp(-dist / (750. * uU)) * (.8 + .2 * sin(uTime * .37));
        col = screen(col, cRays * ray * .2 * (.25 + .75 * sky));
        // a few birds heading home, now and then
        float cyc = floor(uTime / 64.), lt = uTime - cyc * 64.;
        if (hash11(cyc * 1.91 + 2.) > .2) {
          float dirx = hash11(cyc * 3.1) > .5 ? 1. : -1.;
          float fx = -160. * uU + lt * 40. * uU; if (dirx < 0.) fx = uW - fx;
          float fy = mix(birdA.x, birdA.y, hash11(cyc * 7.7));
          float b = 0.;
          for (int i = 0; i < 5; i++) {
            float fi = float(i);
            vec2 off = vec2((hash11(fi * 5.3 + cyc) - .5) * 150. * uU - dirx * fi * 22. * uU, (hash11(fi * 9.1 + cyc) - .5) * 70. * uU + sin(uTime * .5 + fi) * 6. * uU);
            float s = birdA.z * (.8 + .5 * hash11(fi * 2.7 + cyc));
            float fl = sin(uTime * (6. + fi * .7) + fi * 2.) * mix(.15, 1., step(.4, noise1(uTime * .35 + fi * 3.)));
            b = max(b, bird(p, vec2(fx, fy) + off, s, fl));
          }
          col = mix(col, cBird, b * .9 * sky);
        }
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, tLand: { value: await c.mask('land') },
      sun: { value: v(...I.sun) },
      cShadow: { value: c.col(cl.shadow) }, cLit: { value: c.col(cl.lit) }, cRays: { value: c.col(I.rays) }, cBird: { value: c.col(bd.color) },
      birdA: { value: v(bd.y0, bd.y1, bd.size) },
      cloudBox: { value: { x: cl.top, y: cl.bottom, z: cl.scale, w: cl.streak } }, cover: { value: cl.cover }, cloudSpeed: { value: 7 },
    }, { order: -1 });

    // pollen and dust lit by the low sun
    const n = 80;
    c.points(n, {
      a: attr(fill(n, () => [c.rand() * W, I.horizon - 300 * U + c.rand() * (H - I.horizon + 300 * U), 4 + c.rand() * 10, c.rand() * 6.28]), 4),
      b: attr(fill(n, () => [3 + c.rand() * 5, c.rand()]), 2),
    }, `
      attribute vec4 a; attribute vec2 b;
      uniform vec4 region;
      varying float vA;
      void main() {
        float t = uTime, w = region.z - region.x, h = region.w - region.y;
        vec2 p = vec2(a.x + t * a.z * uU * .7 + sin(t * .3 + a.w) * 30. * uU, a.y - t * a.z * uU * .35 + sin(t * .21 + a.w * 2.) * 20. * uU);
        p = region.xy + mod(p - region.xy, vec2(w, h));
        vA = (.35 + .65 * pow(.5 + .5 * sin(t * (.7 + b.y) + a.w * 5.), 2.)) * smoothstep(region.y, region.y + 80. * uU, p.y);
        gl_Position = clipOf(p);
        gl_PointSize = b.x * uU * uPx;
      }`, SOFT_DOT, {
      region: { value: { x: -20 * U, y: I.horizon - 300 * U, z: W + 20 * U, w: H } },
      tint: { value: c.col(I.motes) }, strength: { value: .55 }, core: { value: .35 },
    }, { order: 5, blending: 'add' });

    await c.sprite('grass', { sway: 9, order: 10 });
  },

  // ------------------------------------------------------------------ forest hush
  async Forest(c) {
    const { info: I, U, W, H } = c;
    c.quad(`
      uniform sampler2D tBase;
      uniform vec3 sun, cRay; uniform float rayAng;
      void main() {
        vec2 p = vImg;
        vec3 col = texture2D(tBase, uvOf(p)).rgb;
        if (p.y > sun.y) {
          vec2 d = p - sun.xy; float dist = length(d);
          float ang = atan(d.y, d.x), dd = ang - rayAng;
          float spread = exp(-dd * dd / .35);
          float r = noise1(ang * 9. + uTime * .05) * .65 + noise1(ang * 23. - uTime * .08) * .35;
          float ray = smoothstep(.3, .8, r) * spread * smoothstep(60. * uU, 200. * uU, dist) * exp(-dist / (900. * uU));
          col = screen(col, cRay * ray * (.2 + .06 * sin(uTime * .3)));
        }
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, sun: { value: v(...I.sun) },
      cRay: { value: c.col(I.rays.color) }, rayAng: { value: I.rays.angle },
    }, { order: -1 });

    // mist drifting in each valley, tucked behind the nearer ridges
    const fog = c.col(I.fog);
    for (const [i, top, bottom] of I.mists) {
      const y = top - 80 * U, h = bottom - top + 160 * U;
      c.quad(`
        uniform vec3 cFog, band;
        void main() {
          vec2 p = vImg;
          float n = fbm3(vec2((p.x - uTime * (4. + band.z * 2.5) * uU) / (320. * uU), p.y / (70. * uU) + band.z * 3.7 + uTime * .01));
          float env = smoothstep(band.x - 50. * uU, band.x + 70. * uU, p.y) * (1. - smoothstep(band.y - 10. * uU, band.y + 70. * uU, p.y));
          gl_FragColor = vec4(cFog, smoothstep(.42, .82, n) * env * (.2 - .02 * band.z));
        }`, { cFog: { value: fog }, band: { value: v(top, bottom, i) } }, { rect: [0, y, W, h], order: i * 2 });
      await c.sprite('layer' + i, { order: i * 2 + 1 });
    }

    // fireflies wandering among the nearest trees
    const n = 18, top = I.fireflyTop;
    c.points(n, {
      a: attr(fill(n, () => [c.rand() * W, top + c.rand() * (H - 20 * U - top), .6 + c.rand() * .8, c.rand() * 6.28]), 4),
      b: attr(fill(n, () => [26 + c.rand() * 16, c.rand()]), 2),
    }, `
      attribute vec4 a; attribute vec2 b;
      varying float vA;
      void main() {
        float t = uTime;
        vec2 p = a.xy + vec2(sin(t * .17 * a.z + a.w) * 70. + sin(t * .41 + a.w * 3.) * 18., sin(t * .23 * a.z + a.w * 1.7) * 26. + sin(t * .6 + a.w) * 8.) * uU;
        vA = smoothstep(.45, .7, noise1(t * (.25 + .2 * b.y) + a.w * 7.));
        gl_Position = clipOf(p);
        gl_PointSize = b.x * uU * uPx;
      }`, SOFT_DOT, { tint: { value: c.col(I.firefly) }, strength: { value: .9 }, core: { value: .08 } }, { order: 20, blending: 'add' });

    await c.sprite('ferns', { sway: 5, gust: .6, order: 30 });
  },

  // ------------------------------------------------------------------ midnight tea
  async Night(c) {
    const { info: I, U, W, H } = c;
    const land = await c.mask('land');
    const wins = fill(24, i => I.windows[i] ? v(...I.windows[i]) : v(0, 0, 0));
    c.quad(`
      uniform sampler2D tBase, tWater, tLand;
      uniform vec3 moon, cCream, cAmber;
      uniform float shore;
      uniform vec3 wins[24];
      uniform int nWins;
      void main() {
        vec2 p = vImg, uv = uvOf(p);
        float water = texture2D(tWater, uv).r;
        vec3 col;
        if (water > .01) {
          // the lake breathes: its reflections waver sideways
          float depth = (p.y - shore) / (uH - shore);
          vec2 q = p + vec2(sin(p.y / (2.2 * uU) + uTime * 1.6 + sin(p.x / (90. * uU) + uTime * .4) * 2.) * (.6 + depth * 2.) * uU, 0.);
          col = texture2D(tBase, texture2D(tWater, uvOf(q)).r > .5 ? uvOf(q) : uv).rgb;
          // the moon's path, broken strokes that come and go
          float t = (p.y - shore - 6. * uU) / ((uH - shore) * .8);
          if (t > 0. && t < 1.) {
            float spread = moon.z * (.3 + t * 1.5);
            float rowH = (3.2 + 4. * t) * uU;
            float row = floor((p.y - shore) / rowH), yIn = fract((p.y - shore) / rowH);
            // each row holds one stroke at a time, which slides, swells and fades before another takes its place
            float k = uTime * (.35 + .3 * hash11(row * 2.1)) + hash11(row) * 9.;
            float kk = floor(k), life = sin(3.14159 * fract(k));
            float cx = moon.x + (hash12(vec2(row, kk)) - .5) * 1.1 * spread + sin(uTime * .6 + row) * 3. * uU;
            float len = (.25 + .75 * hash12(vec2(kk, row * 1.7))) * spread * .45 * (.6 + .4 * life);
            float on = step(.35, hash12(vec2(row * 3.3, kk * 1.3))) * (.45 + .55 * hash12(vec2(kk * .7, row)));
            float yc = .5 + (hash12(vec2(row * 5.1, kk)) - .5) * .4;
            float a = on * life * (1. - smoothstep(len * .55, len, abs(p.x - cx)));
            a *= (1. - smoothstep(.1, .24, abs(yIn - yc))) * (1. - smoothstep(.65, 1., t)) * smoothstep(0., .04, t);
            col = mix(col, cCream, clamp(a, 0., 1.) * .62 * water);
          }
          // lit windows trembling on the water
          for (int i = 0; i < 24; i++) {
            if (i >= nWins) break;
            vec3 w = wins[i];
            float top = shore + (shore - w.y) * .9;
            if (p.y > top - 3. * uU && p.y < top + 36. * uU && abs(p.x - w.x) < 12. * uU) {
              float kf = (p.y - top + 3.5 * uU) / (7. * uU), row = floor(kf), yIn = fract(kf);
              float ph = floor(uTime * 3. + hash11(row + w.x));
              float cx = w.x + (hash12(vec2(row, ph + w.x)) - .5) * 5. * uU;
              float len = (1.5 + 3. * hash12(vec2(ph, row + w.y))) * uU;
              float g = (1. - smoothstep(len - .8, len + .8, abs(p.x - cx))) * (1. - smoothstep(.12, .26, abs(yIn - .5))) * max(0., 1. - row * .22);
              col = mix(col, cAmber, clamp(g, 0., 1.) * .8 * water);
            }
          }
        } else {
          col = texture2D(tBase, uv).rgb;
          // a shooting star, once in a while
          float P = 21., cyc = floor(uTime / P), lt = uTime - cyc * P;
          if (lt < 1.1 && hash11(cyc * 1.3 + .7) > .45) {
            float sky = 1. - texture2D(tLand, uv).r;
            vec2 s0 = vec2(hash11(cyc * 4.1) * uW, (.05 + .3 * hash11(cyc * 2.9)) * shore);
            vec2 dir = normalize(vec2(hash11(cyc * 7.3) > .5 ? 1. : -1., .42));
            float travel = 420. * uU * lt / 1.1;
            vec2 head = s0 + dir * travel, tail = head - dir * min(travel, 120. * uU);
            float d = sdSeg(p, tail, head);
            float along = clamp(dot(p - tail, dir) / max(1., length(head - tail)), 0., 1.);
            col = mix(col, cCream, (1. - smoothstep(.5 * uU, 1.6 * uU, d)) * along * sin(3.14159 * lt / 1.1) * sky);
          }
        }
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, tWater: { value: await c.mask('water') }, tLand: { value: land },
      moon: { value: v(...I.moon) }, shore: { value: I.shore },
      cCream: { value: c.col(I.cream) }, cAmber: { value: c.col(I.amber) },
      wins: { value: wins }, nWins: { value: Math.min(24, I.windows.length) },
    }, { order: -1 });

    // twinkling stars, hidden by the hills
    const cream = c.col(I.cream);
    const stars = I.stars;
    c.points(stars.length, {
      a: attr(stars, 4),
      b: attr(fill(stars.length, () => [c.rand() * 6.28, .5 + c.rand() * 2]), 2),
    }, `
      attribute vec4 a; attribute vec2 b;
      uniform sampler2D tLand;
      varying float vA;
      void main() {
        float tw = .6 + .4 * sin(uTime * b.y + b.x * 9.) * sin(uTime * b.y * .37 + b.x);
        vA = a.w * tw * (1. - texture2D(tLand, uvOf(a.xy)).r);
        gl_Position = clipOf(a.xy);
        gl_PointSize = (a.z * 2. + 1.5 * uU) * uPx;
      }`, `
      uniform vec3 tint;
      varying float vA;
      void main() {
        float d = length(gl_PointCoord - .5) * 2.;
        gl_FragColor = vec4(tint, (1. - smoothstep(.55, 1., d)) * vA * .9);
      }`, { tLand: { value: land }, tint: { value: cream } }, { order: 1 });

    const sp = I.sparkles;
    c.points(sp.length, {
      a: attr(sp.map(s => [s[0], s[1], s[2], c.rand() * 6.28]), 4),
    }, `
      attribute vec4 a;
      varying float vA;
      void main() {
        float k = .5 + .5 * sin(uTime * .9 + a.w * 7.);
        vA = .65 + .35 * k;
        gl_Position = clipOf(a.xy);
        gl_PointSize = a.z * 2. * (.85 + .25 * k) * uPx;
      }`, `
      uniform vec3 tint;
      varying float vA;
      void main() {
        vec2 q = abs(gl_PointCoord - .5) * 2.;
        float s = sqrt(q.x) + sqrt(q.y);
        gl_FragColor = vec4(tint, (1. - smoothstep(.85, 1., s)) * vA);
      }`, { tint: { value: cream } }, { order: 2 });

    // gouache clouds drifting past the moon
    const clouds = [];
    for (const [k, cd] of I.clouds.entries()) {
      const puffs = fill(10, i => cd.puffs[i] ? v(...cd.puffs[i]) : v(0, 0, 0));
      const pad = 70 * U;
      const mesh = c.quad(`
        uniform vec4 cl;
        uniform vec3 puffs[10];
        uniform int nP;
        uniform vec3 cBody, cRim;
        uniform sampler2D tLand;
        float shape(vec2 q) {
          vec2 e = q / vec2(cl.z * .5 + 10. * uU, cl.w);
          float a = 1. - smoothstep(1. - 1.5 * uU / cl.w, 1., length(e));
          for (int i = 0; i < 10; i++) {
            if (i >= nP) break;
            a = max(a, 1. - smoothstep(puffs[i].z - uU, puffs[i].z + uU, length(q - puffs[i].xy)));
          }
          return a;
        }
        void main() {
          vec2 q = vImg - cl.xy;
          float cut = 1. - smoothstep(-.5, .5, q.y);
          float body = shape(q) * cut, rim = shape(q + vec2(0., 3.5 * uU)) * cut;
          float a = max(body, rim) * (1. - texture2D(tLand, uvOf(vImg)).r);
          if (a < .003) discard;
          vec3 col = mix(cRim, cBody, body / max(a, .001));
          col *= 1. + .05 * (fbm3(vImg / (9. * uU)) - .5);
          gl_FragColor = vec4(col, a);
        }`, {
        cl: { value: { x: cd.x, y: cd.y, z: cd.len, w: cd.band } },
        puffs: { value: puffs }, nP: { value: Math.min(10, cd.puffs.length) },
        cBody: { value: c.col('#2C3667') }, cRim: { value: c.col('#4C5893') }, tLand: { value: land },
      }, { rect: [cd.x - cd.len / 2 - pad, cd.y - 130 * U, cd.len + 2 * pad, 140 * U], order: 3 });
      clouds.push({ mesh, x0: cd.x, len: cd.len + 2 * pad, speed: (3 + k * 1.3) * U });
    }

    await c.sprite('reeds', { sway: 5, gust: .7, order: 10 });

    return t => {
      for (const cl of clouds) {
        const span = W + cl.len;
        const x = -cl.len / 2 + ((((cl.x0 + cl.len / 2 + t * cl.speed) % span) + span) % span);
        cl.mesh.position.x = x - cl.x0;
        cl.mesh.material.uniforms.cl.value.x = x;
      }
    };
  },

  // ------------------------------------------------------------------ snowed in
  async Snow(c) {
    const { info: I, U, W, H } = c;
    const cl = I.clouds, win = I.window;
    c.quad(`
      uniform sampler2D tBase, tLand;
      uniform vec3 cShadow, cLit, cGlow;
      uniform vec4 win;
      ${STREAK_CLOUDS}
      void main() {
        vec2 p = vImg, uv = uvOf(p);
        vec3 col = texture2D(tBase, uv).rgb;
        float sky = 1. - texture2D(tLand, uv).r;
        if (sky > .01 && p.y < cloudBox.y + 30. * uU) {
          float dens = streakCloud(p);
          float lit = streakCloud(p - vec2(0., 18. * uU));
          col = mix(col, mix(cLit, cShadow, smoothstep(0., .5, dens - lit + .2)), dens * .7 * sky);
        }
        // the fire inside: the window light flickers a little, and spills out
        float flick = .55 * noise1(uTime * 2.3) + .3 * noise1(uTime * 6.1 + 3.) + .15 * noise1(uTime * 13.);
        vec2 c0 = win.xy + win.zw * .5;
        vec2 dq = max(abs(p - c0) - win.zw * .5, 0.);
        float dist = length(dq);
        float inside = 1. - smoothstep(0., 1., dist);
        float glow = exp(-dist * dist / (2. * pow(26. * uU, 2.)));
        col += cGlow * (glow * (1. - inside) * .16 + inside * .1) * (flick - .35);
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, tLand: { value: await c.mask('land') },
      cShadow: { value: c.col(cl.shadow) }, cLit: { value: c.col(cl.lit) }, cGlow: { value: c.col('#FFC46E') },
      win: { value: { x: win[0], y: win[1], z: win[2], w: win[3] } },
      cloudBox: { value: { x: cl.top, y: cl.bottom, z: cl.scale, w: cl.streak } }, cover: { value: cl.cover }, cloudSpeed: { value: 5 },
    }, { order: -1 });

    // woodsmoke curling up from the chimney
    const [chx, chy, drift] = I.chimney;
    const ns = 44;
    c.points(ns, {
      a: attr(fill(ns, i => [i / ns, c.rand() * 6.28, c.rand(), 0]), 4),
    }, `
      attribute vec4 a;
      uniform vec3 chim;
      varying float vA;
      void main() {
        float L = 11.;
        float age = fract(uTime / L + a.x);
        float wob = sin(uTime * .5 + a.y + age * 4.) * 8. * age + (noise1(uTime * .2 + a.y) - .5) * 16. * age;
        vec2 p = chim.xy + vec2(chim.z * (6. * age + 5. * age * age) * 26. + wob, -(10. * age + 2. * age * age) * 26.) * uU;
        vA = (1. - age) * smoothstep(0., .06, age) * (.6 + .4 * a.z);
        gl_Position = clipOf(p);
        gl_PointSize = (6. + 26. * age) * 4.4 * uU * uPx;
      }`, `
      uniform vec3 tint;
      varying float vA;
      void main() {
        float d = length(gl_PointCoord - .5) * 2.;
        gl_FragColor = vec4(tint, exp(-d * d * 3.) * (1. - smoothstep(.75, 1., d)) * vA * .42);
      }`, { chim: { value: v(chx, chy, drift) }, tint: { value: c.col('#A9B1BE') } }, { order: 3 });

    // snow at three depths
    const fall = (n, size, speed, alpha, order) => c.points(n, {
      a: attr(fill(n, () => [c.rand() * W, c.rand() * H, speed * (.75 + c.rand() * .5), c.rand() * 6.28]), 4),
      b: attr(fill(n, () => [size[0] + c.rand() * (size[1] - size[0]), .5 + c.rand()]), 2),
    }, `
      attribute vec4 a; attribute vec2 b;
      varying float vA;
      void main() {
        float t = uTime, m = 40. * uU;
        vec2 p = vec2(a.x + t * a.z * .25 * uU + 60. * uU * sin(t * .07) + sin(t * b.y + a.w) * a.z * .3 * uU, a.y + t * a.z * uU);
        p = mod(p + m, vec2(uW, uH) + 2. * m) - m;
        vA = 1.;
        gl_Position = clipOf(p);
        gl_PointSize = b.x * 2. * uU * uPx;
      }`, `
      uniform float alpha, soft;
      varying float vA;
      void main() {
        float d = length(gl_PointCoord - .5) * 2.;
        gl_FragColor = vec4(1., 1., 1., (1. - smoothstep(soft, 1., d)) * alpha);
      }`, { alpha: { value: alpha }, soft: { value: size[0] > 6 ? .2 : .55 } }, { order });

    const nf = Math.round(W * H / (900 * U * U) * .7);
    fall(nf, [.8, 2], 26, .7, 4);
    fall(Math.round(nf / 6), [2.5, 4.5], 52, .8, 5);
    await c.sprite('stalks', { sway: 4, gust: .7, order: 10 });
    fall(Math.max(4, Math.round(nf / 140)), [8, 15], 115, .3, 12);
  },

  // ------------------------------------------------------------------ rainy window
  async Rain(c) {
    const { info: I, U, W, H } = c;
    const MAXOFF = 80 * U;

    // the glass: every drop drawn into a map saying where it looks through to
    const rt = new THREE.WebGLRenderTarget(W, H, { minFilter: THREE.NearestFilter, magFilter: THREE.NearestFilter, depthBuffer: false });
    const glass = new THREE.Scene();
    const glassCam = new THREE.OrthographicCamera(0, W, H, 0, -10, 10);

    const small = Math.round(W * H / (1300 * U * U));
    const big = Math.round(W * H / (52000 * U * U));
    const maxTrail = 1400;
    const total = maxTrail + small + big;
    const pos = new Float32Array(total * 2), dat = new Float32Array(total * 4);
    c.debug = { pos, dat };
    const drops = c.points(total, { pxy: [pos, 2], dat: [dat, 4] }, `
      attribute vec2 pxy; attribute vec4 dat;
      varying vec4 vD;
      void main() {
        vD = dat;
        gl_Position = clipOf(pxy);
        gl_PointSize = dat.w > 0. ? dat.y * 2.12 + 2. : 0.;
      }`, `
      uniform float maxOff;
      varying vec4 vD;   // radius, radius tall, kind (0 drop, 1 trail), strength
      void main() {
        vec2 q = (gl_PointCoord - .5) * 2.;
        vec2 pp = q * (vD.y * 1.06 + 1.);
        if (vD.z > .5) {
          float d = length(pp) / vD.x;
          if (d > 1.) discard;
          gl_FragColor = vec4(.5 + q.x * .02, .5, vD.w * (1. - smoothstep(.55, 1., d)), .5 + .5 * (.1 + .25 * smoothstep(.3, .9, q.x)));
          return;
        }
        vec2 dn = vec2(pp.x / vD.x, pp.y / vD.y);
        float d = length(dn);
        if (d > 1.02) discard;
        float cov = clamp((1. - d) * vD.x + .5, 0., 1.) * vD.w;
        vec2 off = dn * vD.xy * 4.2;
        float shade = .05 - .25 * smoothstep(.55, 1., d) * clamp(.6 + dn.y, 0., 1.);
        float rim = smoothstep(.62, .95, d) * clamp(dn.y * 1.4, 0., 1.) * .35;
        float glint = (1. - smoothstep(0., .22, length(dn + vec2(.38, .42)))) * .85;
        float L = max(rim, glint);
        gl_FragColor = vec4(.5 + off / (2. * maxOff), cov, .5 + .5 * clamp(L > .02 ? L : shade, -1., 1.));
      }`, { uPx: { value: 1 }, maxOff: { value: MAXOFF } }, { into: glass, blending: 'none' });

    // the simulation, in picture pixels
    const R = c.rand;
    const smallDrops = fill(small, () => ({ x: R() * W, y: R() * H, r: (1.6 + Math.pow(R(), 3) * 3) * U, born: -10 }));
    const newBig = () => ({ x: R() * W, y: R() * H, r: (4 + R() * 9) * U, vy: 0, sliding: false, since: 0, born: -10, wob: R() * 100 });
    const bigDrops = fill(big, newBig);
    const trail = [];
    let tNow = 0;

    function step(t, dt) {
      tNow = t;
      // fresh rain landing on the pane
      const rate = 14 * dt * (W / 1920), landing = Math.floor(rate) + (R() < rate % 1 ? 1 : 0);
      for (let k = 0; k < landing; k++) {
        const s = smallDrops[(R() * small) | 0];
        s.x = R() * W; s.y = R() * H; s.r = (1.6 + Math.pow(R(), 3) * 3) * U; s.born = t;
      }
      for (const b of bigDrops) {
        if (!b.sliding) {
          b.r = Math.min(14 * U, b.r + dt * .05 * U);
          if (R() < dt * 1.2 / big * (b.r / (10 * U)) ** 2) { b.sliding = true; b.vy = 0; }
          continue;
        }
        // stick and slip, wandering a little side to side
        const go = Math.sin(t * 1.7 + b.wob) * .5 + Math.sin(t * 3.1 + b.wob * 2) * .5 > -.35;
        const target = go ? (60 + 90 * (b.r / (10 * U))) * U : 4 * U;
        b.vy += (target - b.vy) * Math.min(1, dt * 3);
        const oy = b.y;
        b.y += b.vy * dt;
        b.x += Math.sin(t * 2.3 + b.wob) * dt * 8 * U;
        b.r = Math.max(3 * U, b.r - dt * .25 * U);
        if ((b.since += b.y - oy) > 3 * U && trail.length < maxTrail) {
          b.since = 0;
          trail.push({ x: b.x + (R() - .5) * U, y: b.y - b.r * .8, w: b.r * (.5 + R() * .2), born: t, life: 12 + R() * 10 });
        }
        // it gathers up the small drops in its way
        for (const s of smallDrops) {
          const dx = s.x - b.x, dy = s.y - b.y;
          if (dx * dx + dy * dy < (b.r + s.r) ** 2) { s.x = R() * W; s.y = R() * H; s.born = t; }
        }
        if (b.y - b.r > H) Object.assign(b, newBig(), { r: (4 + R() * 3) * U, born: t });
      }
      for (let i = trail.length - 1; i >= 0; i--) if (t - trail[i].born > trail[i].life) trail.splice(i, 1);

      let k = 0;
      const put = (x, y, r, ry, kind, s) => {
        pos[k * 2] = x; pos[k * 2 + 1] = y;
        dat[k * 4] = r; dat[k * 4 + 1] = ry; dat[k * 4 + 2] = kind; dat[k * 4 + 3] = s;
        k++;
      };
      for (const tr of trail) {
        const age = (t - tr.born) / tr.life;
        put(tr.x, tr.y, tr.w * (1 - age * .3), tr.w * (1 - age * .3), 1, .85 * (1 - age) ** 1.5);
      }
      for (const s of smallDrops) {
        const g = Math.min(1, (t - s.born) / .15);
        put(s.x, s.y, s.r * g, s.r * 1.12 * g, 0, 1);
      }
      for (const b of bigDrops) {
        const g = Math.min(1, (t - b.born) / .3);
        const stretch = b.sliding ? 1 + Math.min(.35, b.vy / (400 * U)) : 1;
        put(b.x, b.y, b.r * g, b.r * 1.12 * stretch * g, 0, 1);
      }
      for (; k < total; k++) dat[k * 4 + 3] = 0;
      drops.geometry.attributes.pxy.needsUpdate = true;
      drops.geometry.attributes.dat.needsUpdate = true;
    }

    c.before.push(() => {
      const r = c.renderer;
      r.setRenderTarget(rt);
      r.setClearColor(new THREE.Color(.5, .5, 0), .5);
      r.clear();
      r.render(glass, glassCam);
      r.setClearColor(new THREE.Color(0, 0, 0), 1);
    });

    const lamps = fill(12, i => I.lamps[i] ? v(...I.lamps[i]) : v(0, 0));
    const [mx, my, mw] = I.steam;
    c.quad(`
      uniform sampler2D tBase, tView, tFront, tGlass;
      uniform float maxOff, horizon, street;
      uniform vec3 lamps[12];
      uniform int nLamps;
      uniform vec3 steam, cSteam;
      void main() {
        vec2 p = vImg, uv = uvOf(p);
        vec3 col = texture2D(tBase, uv).rgb;
        float front = texture2D(tFront, uv).r, out_ = 1. - front;
        // rain falling beyond the glass
        for (int l = 0; l < 2; l++) {
          float cell = (l == 0 ? 9. : 15.) * uU;
          vec2 sp = vec2(p.x + p.y * .1, p.y);
          float ci = floor(sp.x / cell), h = hash11(ci * 1.37 + float(l) * 17.);
          float speed = (700. + 600. * h) * uU, len = (26. + 40. * h) * uU;
          float head = mod(uTime * speed + h * 4000. * uU, uH + 300. * uU) - 150. * uU;
          float dy = head - sp.y;
          float along = step(0., dy) * step(dy, len) * (1. - dy / len);
          float xIn = abs(fract(sp.x / cell) - .5 - (h - .5) * .6) * cell;
          col = mix(col, vec3(.86, .89, .93), along * (1. - smoothstep(.25 * uU, .8 * uU, xIn)) * (l == 0 ? .1 : .16) * out_ * step(.3, h));
        }
        // the street lamps buzz and dip
        for (int i = 0; i < 12; i++) {
          if (i >= nLamps) break;
          vec2 lp = lamps[i].xy;
          float d = distance(p, lp);
          float g = exp(-d * d / (2. * pow(70. * uU, 2.)));
          float f = (noise1(uTime * 5. + float(i) * 13.) - .5) * .12 - step(.92, noise1(uTime * .6 + float(i) * 3.)) * .25;
          col += vec3(1., .86, .62) * g * f * out_;
        }
        // now and then, far-off lightning
        float P = 47., cyc = floor(uTime / P), lt = uTime - cyc * P;
        if (hash11(cyc * 2.3 + 1.) > .45 && lt < .8) {
          float fl = exp(-lt * 14.) + .7 * exp(-max(0., lt - .2) * 16.) * step(.2, lt);
          col += vec3(.75, .8, .9) * fl * .16 * out_ * (1. - .5 * smoothstep(horizon, street + 100. * uU, p.y));
        }
        // the drops and trails on the glass, each showing the world through it
        vec4 g = texture2D(tGlass, uv);
        float cov = g.b * out_;
        if (cov > .002) {
          vec2 off = (g.rg - .5) * 2. * maxOff;
          float L = (g.a - .5) * 2.;
          vec3 inside = texture2D(tView, uvOf(p - off)).rgb * 1.02;
          inside = L > 0. ? mix(inside, vec3(.96, .97, .98), L) : inside * (1. + L);
          col = mix(col, inside, cov);
        }
        // steam rising off the mug
        if (abs(p.x - steam.x) < 70. * uU && p.y < steam.y + 4. * uU && p.y > steam.y - 150. * uU) {
          float t = (steam.y - p.y) / (140. * uU);
          float a = 0.;
          for (int j = 0; j < 2; j++) {
            float fj = float(j);
            float cx = steam.x + (sin(t * 7. + uTime * .9 + fj * 2.4) * 10. * t + (noise1(t * 3. - uTime * .45 + fj * 5.) - .5) * 26. * t) * uU;
            float w = (2.5 + 7. * t) * uU;
            a += exp(-pow((p.x - cx) / w, 2.)) * (1. - t) * smoothstep(0., .12, t) * (.55 + .45 * noise(vec2(p.x / (8. * uU), p.y / (14. * uU) + uTime * .8)));
          }
          col = mix(col, cSteam, clamp(a, 0., 1.) * .32);
        }
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, tView: { value: await c.tex(c.doc.images.view) },
      tFront: { value: await c.mask('front') }, tGlass: { value: rt.texture },
      maxOff: { value: MAXOFF }, horizon: { value: I.horizon }, street: { value: I.street },
      lamps: { value: lamps }, nLamps: { value: Math.min(12, I.lamps.length) },
      steam: { value: v(mx, my, mw) }, cSteam: { value: c.col('#F5F6F7') },
    }, { order: -1 });

    // let the pane settle for a while first, so it doesn't start dry
    for (let i = 0; i < 40; i++) step(-40 + i, 1);
    return (t, dt) => step(t, dt);
  },

  // ------------------------------------------------------------------ slow sunday
  async Seaside(c) {
    const { info: I, U, W, H } = c;
    const tops = I.beachTop;
    const beach = new THREE.DataTexture(new Float32Array(tops), tops.length, 1, THREE.RedFormat, THREE.FloatType);
    beach.minFilter = beach.magFilter = THREE.NearestFilter;
    beach.needsUpdate = true;
    const g = I.gulls;
    c.quad(`
      uniform sampler2D tBase, tLand, tWater, tBeach;
      uniform float beachN, beachStep, horizon, shore, gullN;
      uniform vec3 sun, lamp, cSheet, cUnder, cRipple, cFoam, cGull, gullA, cSea;
      uniform vec4 cloudScale;
      float beachTop(float x) {
        float f = x / beachStep, i = floor(f);
        float a = texture2D(tBeach, vec2((i + .5) / beachN, .5)).r, b = texture2D(tBeach, vec2((i + 1.5) / beachN, .5)).r;
        return mix(a, b, f - i);
      }
      float cloud(vec2 p) {
        vec2 q = vec2((p.x - uTime * 5. * uU) / cloudScale.x, p.y / cloudScale.y) + cloudScale.z;
        return smoothstep(.5, .7, fbm(q + vec2(0., uTime * .006)) + (p.y / horizon - .45) * .18);
      }
      void main() {
        vec2 p = vImg, uv = uvOf(p);
        float water = texture2D(tWater, uv).r;
        vec3 col;
        if (water > .01) {
          float depth = clamp((p.y - horizon) / (shore - horizon), 0., 1.);
          vec2 q = p + vec2(sin(p.y / (2. * uU) + uTime * 1.4) * .8 * depth * uU, 0.);
          col = texture2D(tBase, texture2D(tWater, uvOf(q)).r > .5 ? uvOf(q) : uv).rgb;
          // ripples: short strokes drifting in, fading and returning
          float rowH = (5. + 7. * depth) * uU;
          float row = floor((p.y - horizon) / rowH), yIn = fract((p.y - horizon) / rowH);
          float cw = 140. * uU, xs = p.x + uTime * (3. + 4. * hash11(row)) * uU;
          float ci = floor(xs / cw);
          float h = hash12(vec2(ci, row)), h2 = hash12(vec2(row, ci * 1.3));
          float len = (20. + 70. * h2) * uU * (.4 + depth) * .5;
          float cx = (ci + .2 + .6 * h) * cw;
          float life = pow(sin(uTime * (.25 + .2 * h) + h * 6.28) * .5 + .5, 1.5);
          float rip = step(.35, h) * life * (1. - smoothstep(len - uU, len + uU, abs(xs - cx))) * (1. - smoothstep(.1, .22, abs(yIn - .5) * (1. + depth)));
          col = mix(col, cRipple, rip * .38 * water);
          // the sun's glitter
          float near = exp(-pow((p.x - sun.x) / ((60. + (p.y - horizon) * .9) * uU), 2.));
          vec2 cell = floor(vec2(p.x / (7. * uU), p.y / (2.6 * uU)));
          float hc = hash12(cell);
          float tw = pow(max(0., sin(uTime * (1.5 + 2. * hc) + hc * 40.)), 8.);
          vec2 inC = fract(vec2(p.x / (7. * uU), p.y / (2.6 * uU))) - .5;
          float spark = tw * step(.72, hc) * (1. - smoothstep(.15, .4, length(inC * vec2(1., 1.6))));
          col = mix(col, cSheet, spark * near * .9 * water);
        } else {
          col = texture2D(tBase, uv).rgb;
        }
        // waves washing up the sand and slipping back
        float bt = beachTop(p.x);
        if (p.y > bt - 45. * uU && p.y < bt + 30. * uU) {
          float ph = uTime * 6.2832 / 9. - p.x / (520. * uU);
          float reach = .5 + .5 * sin(ph);
          float yw = bt - 5. * uU + reach * reach * 20. * uU + (noise1(p.x / (60. * uU) + floor(ph / 6.2832) * 7.) - .5) * 4. * uU;
          if (p.y > bt + 2. * uU && p.y < yw) col = mix(col, cSea, .28 * smoothstep(yw, yw - 6. * uU, p.y) + .08);
          float brk = smoothstep(.38, .62, fbm3(vec2(p.x / (45. * uU), uTime * .12)) + (noise(vec2(p.x / (9. * uU), uTime * .2)) - .5) * .25);
          col = mix(col, cFoam, (1. - smoothstep(1. * uU, 2.4 * uU, abs(p.y - yw))) * brk * .85);
          float f2 = fract(uTime / 9. - p.x / (520. * uU * 6.2832) + .35);
          float yo = bt - 4. * uU - 36. * uU * (1. - f2);
          float brk2 = smoothstep(.45, .7, fbm3(vec2(p.x / (60. * uU), 3. + uTime * .08)));
          col = mix(col, cFoam, (1. - smoothstep(.8 * uU, 1.8 * uU, abs(p.y - yo))) * brk2 * sin(3.14159 * f2) * .55 * water);
        }
        if (p.y < horizon + 4. * uU) {
          float sky = 1. - texture2D(tLand, uv).r;
          if (sky > .01) {
            // soft paper-white clouds lifting out of the wash, grey-violet where they thicken below
            float a = cloud(p), b = cloud(p - vec2(0., 22. * uU));
            col = mix(col, cSheet, a * .8 * sky);
            col = mix(col, cUnder, a * (1. - b) * .3 * sky);
            // gulls
            float gb = 0.;
            for (int i = 0; i < 5; i++) {
              if (float(i) >= gullN) break;
              float fi = float(i);
              vec2 cp = vec2(uW * (.15 + .7 * hash11(fi * 3.7)) + sin(uTime * .045 * (1. + fi * .2) + fi * 2.) * uW * .2,
                             mix(gullA.x, gullA.y, hash11(fi * 5.1)) + sin(uTime * .11 + fi * 2.) * 40. * uU);
              float fl = .2 + .15 * sin(uTime * .8 + fi) + step(.75, noise1(uTime * .25 + fi * 7.)) * sin(uTime * 9. + fi) * .8;
              gb = max(gb, bird(p, cp, gullA.z * (.8 + .4 * hash11(fi * 9.3)), fl));
            }
            col = mix(col, cGull, gb * .85 * sky);
          }
        }
        // the lighthouse lamp turning
        float ld = distance(p, lamp.xy);
        float beam = pow(.5 + .5 * sin(uTime * 1.3), 8.);
        col = screen(col, vec3(1., .93, .7) * exp(-ld * ld / (2. * pow(lamp.z * 1.6, 2.))) * beam * .75);
        gl_FragColor = vec4(col, 1.);
      }`, {
      tBase: { value: await c.tex(c.doc.base) }, tLand: { value: await c.mask('land') }, tWater: { value: await c.mask('water') },
      tBeach: { value: beach }, beachN: { value: tops.length }, beachStep: { value: I.beachStep },
      horizon: { value: I.horizon }, shore: { value: I.shore }, gullN: { value: Math.min(5, g.count) },
      sun: { value: v(...I.sun) }, lamp: { value: v(...I.lamp) },
      cSheet: { value: c.col(I.sheet) }, cUnder: { value: c.col(I.clouds.under) }, cRipple: { value: c.col(I.ripple) },
      cFoam: { value: c.col(I.foam) }, cGull: { value: c.col(g.color) }, gullA: { value: v(g.y0, g.y1, g.size) },
      cSea: { value: c.col('#A9CBC9') },
      cloudScale: { value: { x: I.clouds.sx, y: I.clouds.sy, z: (I.clouds.seed % 50) * 1.7, w: 0 } },
    }, { order: -1 });

    const [bx, by, s] = I.boat;
    const refl = await c.sprite('reflection', { ripple: .9, margin: 6, order: 3 });
    const boat = await c.sprite('boat', { pivot: [bx, by + 3 * s], margin: 30, order: 4 });
    await c.sprite('grass', { sway: 8, order: 10 });

    return t => {
      const dx = Math.sin(t * .045) * 30 * U, bob = Math.sin(t * 1.1) * 1.3 * U;
      if (boat) {
        boat.material.uniforms.shift.value.set(dx, bob);
        boat.material.uniforms.rot.value = Math.sin(t * .9 + .6) * .025;
      }
      if (refl) refl.material.uniforms.shift.value.set(dx, -bob * .6);
    };
  },
};
