// Shader pieces every live scene shares. Picture coordinates are pixels of the painting, y pointing down.
const common = `
  uniform float uTime, uW, uH, uU, uPx;
  float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
  float hash11(float p) { p = fract(p * .1031); p *= p + 33.33; p *= p + p; return fract(p); }
  float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); vec2 w = f * f * (3. - 2. * f);
    return mix(mix(hash12(i), hash12(i + vec2(1, 0)), w.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), w.x), w.y);
  }
  float noise1(float x) { float i = floor(x), f = fract(x); return mix(hash11(i), hash11(i + 1.), f * f * (3. - 2. * f)); }
  float fbm(vec2 p) { float v = 0., a = .5; for (int i = 0; i < 5; i++) { v += a * noise(p); p = p * 2.03 + vec2(1.7, 9.2); a *= .5; } return v; }
  float fbm3(vec2 p) { float v = 0., a = .5; for (int i = 0; i < 3; i++) { v += a * noise(p); p = p * 2.03 + vec2(1.7, 9.2); a *= .5; } return v / .875; }
  vec2 uvOf(vec2 img) { return vec2(img.x / uW, 1. - img.y / uH); }
`;

export const GLSL = {
  head: `
  precision highp float;
  varying vec2 vImg;
  ${common}
  float sdSeg(vec2 p, vec2 a, vec2 b) { vec2 pa = p - a, ba = b - a; float h = clamp(dot(pa, ba) / dot(ba, ba), 0., 1.); return length(pa - ba * h); }
  vec3 screen(vec3 a, vec3 b) { return 1. - (1. - a) * (1. - b); }
  // a bird as two bent strokes: flap 1 is wings up, -1 wings down
  float bird(vec2 p, vec2 c, float s, float flap) {
    vec2 q = p - c; q.x = abs(q.x);
    if (q.x > s * 1.2 || abs(q.y) > s * 1.1) return 0.;
    vec2 elbow = vec2(.45 * s, -.12 * s - .3 * s * flap);
    vec2 tip = vec2(s, .1 * s - .55 * s * flap);
    float d = min(sdSeg(q, vec2(0), elbow), sdSeg(q, elbow, tip));
    float w = mix(.11, .05, clamp(q.x / s, 0., 1.)) * s;
    return 1. - smoothstep(w - .7, w + .7, d);
  }
  `,

  pointHead: `
  ${common}
  vec4 clipOf(vec2 img) { return projectionMatrix * modelViewMatrix * vec4(img.x, uH - img.y, 0., 1.); }
  `,

  // a cut-out from the painting, laid back where it was and moved: swayed by wind, bobbed, rippled
  sprite: `
  uniform sampler2D map, swayMap;
  uniform vec4 rect;
  uniform float amp, hasSway, rot, ripple, gust;
  uniform vec2 shift, pivot;
  float swayAt(vec2 lp) { return texture2D(swayMap, vec2(lp.x / rect.z, 1. - lp.y / rect.w)).r; }
  float wind(float x) {
    float t = uTime;
    float g = noise1(x / (900. * uU) - t * .22) * noise1(t * .13 + 4.);
    return sin(t * 1.15 + x / (160. * uU)) * .45 + sin(t * 2.05 + x / (57. * uU) + 1.7) * .2 + (g - .25) * 1.6 * gust;
  }
  void main() {
    vec2 p = vImg - shift;
    vec2 d0 = p - pivot; float cr = cos(rot), sr = sin(rot);
    p = pivot + vec2(cr * d0.x + sr * d0.y, -sr * d0.x + cr * d0.y);
    if (ripple > 0.) p.x += sin(p.y / (1.4 * uU) + uTime * 2.6) * ripple + sin(p.y / (3.1 * uU) - uTime * 1.7) * ripple * .6;
    vec2 lp = p - rect.xy;
    if (hasSway > .5) {
      float w = wind(p.x) * amp;
      float s = swayAt(lp);
      vec2 d = vec2(w * s, abs(w) * s * s * .18);
      s = swayAt(lp - d);
      d = vec2(w * s, abs(w) * s * s * .18);
      lp -= d;
    }
    vec2 uv = vec2(lp.x / rect.z, 1. - lp.y / rect.w);
    if (uv.x < 0. || uv.y < 0. || uv.x > 1. || uv.y > 1.) discard;
    vec4 c = texture2D(map, uv);
    if (c.a < .002) discard;
    gl_FragColor = c;
  }`,
};
