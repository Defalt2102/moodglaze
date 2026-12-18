// Forest Hush, in 3D: standing among old trunks on a green-gold morning. Sunlight comes through real gaps
// in the canopy: it dapples the moss, and lights shafts in the drifting mist. Trunks cast shadows into
// both. Everything is made here from noise; there are no models or textures to load.
//
// Rendered in linear light into a float target, then: volumetric mist (half size), bloom, filmic tone
// mapping and a little grain. The still wallpaper is one frame of this same render (moodglaze.capture).

const COMMON = /* glsl */`
  uniform float uTime;
  uniform sampler2D uCanopy;     // r: how open the canopy is above each spot
  uniform vec2 uMapCenter;
  uniform float uMapSize;
  uniform sampler2D uShadow;     // the trunks seen from the sun: depth
  uniform mat4 uLightVP;
  uniform vec3 uSunDir;          // toward the sun
  uniform vec3 uSunCol;
  uniform vec3 uSkyCol;
  uniform vec3 uBounce;
  const float CANOPY_H = 21.0;

  float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
  float hash13(vec3 p3) { p3 = fract(p3 * .1031); p3 += dot(p3, p3.zyx + 31.32); return fract((p3.x + p3.y) * p3.z); }
  float noise(vec2 p) {
    vec2 i = floor(p), f = fract(p); vec2 u = f * f * (3. - 2. * f);
    return mix(mix(hash12(i), hash12(i + vec2(1, 0)), u.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), u.x), u.y);
  }
  float noise3(vec3 p) {
    vec3 i = floor(p), f = fract(p); vec3 u = f * f * (3. - 2. * f);
    float a = mix(mix(hash13(i), hash13(i + vec3(1,0,0)), u.x), mix(hash13(i + vec3(0,1,0)), hash13(i + vec3(1,1,0)), u.x), u.y);
    float b = mix(mix(hash13(i + vec3(0,0,1)), hash13(i + vec3(1,0,1)), u.x), mix(hash13(i + vec3(0,1,1)), hash13(i + vec3(1,1,1)), u.x), u.y);
    return mix(a, b, u.z);
  }
  float fbm(vec2 p) { float s = 0., a = .5; for (int i = 0; i < 5; i++) { s += a * noise(p); p = p * 2.03 + 17.1; a *= .5; } return s; }

  float canopyOpen(vec3 p) {
    float t = (CANOPY_H - p.y) / uSunDir.y;
    vec2 q = p.xz + uSunDir.xz * t;
    return texture2D(uCanopy, (q - uMapCenter) / uMapSize + .5).r;
  }
  float trunkShadow(vec3 p) {
    vec4 l = uLightVP * vec4(p, 1.);
    vec3 c = l.xyz / l.w * .5 + .5;
    if (any(lessThan(c.xy, vec2(0.))) || any(greaterThan(c.xy, vec2(1.)))) return 1.;
    float lit = 0.;
    vec2 px = vec2(1. / 2048.);
    for (int i = 0; i < 4; i++) {
      vec2 o = vec2(i == 1 || i == 3 ? 1. : -1., i >= 2 ? 1. : -1.) * .7 * px;
      lit += step(c.z - .0015, texture2D(uShadow, c.xy + o).r);
    }
    return lit * .25;
  }
  float sunlight(vec3 p) { return canopyOpen(p) * trunkShadow(p); }

  // light on a surface: the sun through the gaps, the green-filtered sky, the moss bouncing light back
  vec3 shade(vec3 p, vec3 n, vec3 albedo, float ao, float translucent) {
    float sun = sunlight(p);
    float ndl = max(dot(n, uSunDir), 0.);
    vec3 d = normalize(p - cameraPosition);
    float through = translucent * pow(max(dot(d, uSunDir), 0.), 3.) * 1.6;
    vec3 amb = mix(uBounce, uSkyCol, n.y * .5 + .5) * ao;
    return albedo * (uSunCol * sun * (ndl + through) + amb);
  }
`;

const FULLSCREEN_VERT = /* glsl */`
  varying vec2 vUv;
  void main() { vUv = position.xy * .5 + .5; gl_Position = vec4(position.xy, 0., 1.); }
`;

export async function start({ THREE, doc, query, state, fps, resolveReady }) {
  const shot = query.has('shot');
  const fixed = query.get('size')?.split('x').map(Number); // capture at an exact size, whatever the window is
  const renderer = new THREE.WebGLRenderer({ antialias: false, alpha: false, powerPreference: 'low-power', preserveDrawingBuffer: shot });
  renderer.autoClear = false;
  renderer.domElement.style.opacity = '0';
  if (!shot) renderer.domElement.style.transition = 'opacity .8s';
  document.body.appendChild(renderer.domElement);

  const rand = mulberry(doc.seed ?? 1);
  const V = (x, y, z) => new THREE.Vector3(x, y, z);
  const sunDir = V(-.32, .62, -.72).normalize();

  // -------------------------------------------------- shared uniforms
  const canopyRT = new THREE.WebGLRenderTarget(1024, 1024, { type: THREE.HalfFloatType, magFilter: THREE.LinearFilter, minFilter: THREE.LinearFilter });
  const shadowRT = new THREE.WebGLRenderTarget(2048, 2048, { depthTexture: new THREE.DepthTexture(2048, 2048) });
  const U = {
    uTime: { value: 0 },
    uCanopy: { value: canopyRT.texture },
    uMapCenter: { value: new THREE.Vector2(0, -50) },
    uMapSize: { value: 240 },
    uShadow: { value: shadowRT.depthTexture },
    uLightVP: { value: new THREE.Matrix4() },
    uSunDir: { value: sunDir },
    uSunCol: { value: V(6.4, 5.0, 3.0) },
    uSkyCol: { value: V(.25, .31, .26) },
    uBounce: { value: V(.075, .1, .045) },
  };
  const mat = (vertexShader, fragmentShader, extra = {}, opts = {}) => new THREE.ShaderMaterial({
    vertexShader, fragmentShader: COMMON + fragmentShader, uniforms: { ...U, ...extra }, ...opts,
  });
  const fsQuad = material => { const m = new THREE.Mesh(new THREE.PlaneGeometry(2, 2), material); m.frustumCulled = false; return m; };
  const fsCam = new THREE.Camera();

  // -------------------------------------------------- the canopy map: where the light gets through
  const canopyMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT, uniforms: U,
    fragmentShader: COMMON + /* glsl */`
      varying vec2 vUv;
      void main() {
        vec2 q = uMapCenter + (vUv - .5) * uMapSize;
        vec2 sway = vec2(sin(uTime * .31), cos(uTime * .23)) * .35 + vec2(uTime * .03, 0.);
        float c = fbm(q * .04 + 3.7) * .6 + fbm(q * .19 + sway * .2 + 11.) * .38 + noise(q * .9 + sway) * .16;
        float open = smoothstep(.6, .68, c);
        gl_FragColor = vec4(open, 0., 0., 1.);
      }`,
  });
  const canopyScene = new THREE.Scene(); canopyScene.add(fsQuad(canopyMat));

  // -------------------------------------------------- trunks
  const trunks = [];
  const pathX = z => 2.2 * Math.sin(z * .045) + 1.0 * Math.sin(z * .11 + 1.3);
  trunks.push([-4.6, 1.5, .8], [5.6, -2.5, .7], [-9.5, -7, .65], [2.6, -15, .55]);
  for (let gx = -70; gx < 70; gx += 4.6) {
    for (let gz = -140; gz < 6; gz += 4.6) {
      const x = gx + rand() * 4.2, z = gz + rand() * 4.2;
      if (Math.hypot(x, z - 10) < 9) continue;
      if (z > -75 && Math.abs(x - pathX(z)) < 2.6 + (z + 75) * .01) continue;
      if (trunks.some(t => Math.hypot(t[0] - x, t[1] - z) < 2.4)) continue;
      trunks.push([x, z, .28 + rand() * rand() * .55]);
    }
  }
  const tCount = trunks.length;
  const tA = new Float32Array(tCount * 4), tB = new Float32Array(tCount * 4);
  trunks.forEach(([x, z, r], i) => {
    tA.set([x, z, r, 34 + rand() * 6], i * 4);
    tB.set([rand(), (rand() - .5) * .05, (rand() - .5) * .05, 0], i * 4);
  });
  const cyl = new THREE.CylinderGeometry(1, 1, 1, 18, 40, true);
  const trunkGeo = new THREE.InstancedBufferGeometry();
  trunkGeo.index = cyl.index;
  trunkGeo.setAttribute('position', cyl.getAttribute('position'));
  trunkGeo.setAttribute('aT', new THREE.InstancedBufferAttribute(tA, 4));
  trunkGeo.setAttribute('aT2', new THREE.InstancedBufferAttribute(tB, 4));
  trunkGeo.instanceCount = tCount;
  const TRUNK_VERT = /* glsl */`
    attribute vec4 aT;   // x, z, radius, height
    attribute vec4 aT2;  // seed, lean x, lean z
    varying vec3 vWorld; varying vec3 vNormal; varying vec2 vBark; varying float vSeed; varying float vY;
    float h1(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
    float n1(vec2 p) { vec2 i = floor(p), f = fract(p); vec2 u = f * f * (3. - 2. * f);
      return mix(mix(h1(i), h1(i + vec2(1, 0)), u.x), mix(h1(i + vec2(0, 1)), h1(i + vec2(1, 1)), u.x), u.y); }
    vec3 trunkAt(vec3 pos) {
      float y01 = pos.y + .5, h = aT.w, y = y01 * h;
      float ang = atan(pos.z, pos.x);
      float r = aT.z * (1. - .4 * y01) * (1. + 1.5 * exp(-y / (aT.z * 1.6)));
      // roots: a few buttresses at the foot
      r *= 1. + .35 * exp(-y / (aT.z * 1.2)) * pow(abs(sin(ang * 2.5 + aT2.x * 9.)), 3.);
      r *= 1. + .05 * (n1(vec2(ang * 3. + aT2.x * 30., y * .5)) - .5);
      vec2 lean = aT2.yz * y * y * .5;
      return vec3(aT.x + cos(ang) * r + lean.x, y - 1.2, aT.y + sin(ang) * r + lean.y);
    }
  `;
  const trunkMat = mat(TRUNK_VERT + /* glsl */`
    void main() {
      vec3 w = trunkAt(position);
      float ang = atan(position.z, position.x);
      vNormal = normalize(vec3(cos(ang), .12 + .5 * exp(-(w.y + 1.2) / .8), sin(ang)));
      vWorld = w; vBark = vec2(ang * aT.z * 6., w.y); vSeed = aT2.x; vY = w.y;
      gl_Position = projectionMatrix * viewMatrix * vec4(w, 1.);
    }`, /* glsl */`
    varying vec3 vWorld; varying vec3 vNormal; varying vec2 vBark; varying float vSeed; varying float vY;
    void main() {
      // bark: long ridges with furrows between, broken by plates
      float ridge = noise(vec2(vBark.x * 2.2 + vSeed * 40., vBark.y * .45)) * .6 + noise(vBark * vec2(6., 1.6)) * .28 + noise(vBark * vec2(18., 5.)) * .12;
      float furrow = smoothstep(.3, .62, ridge);
      vec3 bark = mix(vec3(.018, .015, .013), vec3(.12, .105, .09), furrow);
      bark *= .75 + .5 * noise(vBark * vec2(.6, .12) + vSeed * 9.);
      bark = mix(bark, bark * vec3(1.15, 1.1, .9) + .02, smoothstep(.6, .9, noise(vBark * vec2(1.2, .3) + 3.)) * .5); // lichen-pale plates
      // moss climbs the shaded side and the foot
      vec3 n = vNormal;
      float shadeSide = .5 - .5 * dot(normalize(n.xz), normalize(uSunDir.xz));
      float moss = smoothstep(.55, .85, exp(-max(vY, 0.) / 2.2) * .8 + shadeSide * .3 + (noise(vBark * .9 + vSeed * 7.) - .5) * .8);
      moss *= .4 + .6 * furrow;
      vec3 albedo = mix(bark, vec3(.05, .09, .02) * (.7 + .6 * ridge), moss);
      // bark relief tilts the normal, so the low sun picks out the ridges
      n = normalize(n + (ridge - .5) * 1.1 * vec3(-n.z, 0., n.x) + vec3(0., (noise(vBark * vec2(3., .8)) - .5) * .4, 0.));
      float ao = .35 + .65 * smoothstep(-1., 3., vY);
      gl_FragColor = vec4(shade(vWorld, n, albedo, ao, 0.), 1.);
    }`);
  const trunkMesh = new THREE.Mesh(trunkGeo, trunkMat);
  trunkMesh.frustumCulled = false;

  const shadowMat = new THREE.ShaderMaterial({
    uniforms: U,
    vertexShader: TRUNK_VERT + /* glsl */`
      uniform mat4 uLightVP;
      void main() { gl_Position = uLightVP * vec4(trunkAt(position), 1.); }`,
    fragmentShader: 'void main() { gl_FragColor = vec4(1.); }',
  });
  const shadowMesh = new THREE.Mesh(trunkGeo, shadowMat);
  shadowMesh.frustumCulled = false;
  const shadowScene = new THREE.Scene(); shadowScene.add(shadowMesh);
  {
    const lc = new THREE.OrthographicCamera(-110, 110, 110, -110, 1, 400);
    lc.position.copy(V(0, 0, -50).addScaledVector(sunDir, 200));
    lc.lookAt(0, 0, -50);
    lc.updateMatrixWorld(); lc.updateProjectionMatrix();
    U.uLightVP.value.multiplyMatrices(lc.projectionMatrix, lc.matrixWorldInverse);
  }

  // -------------------------------------------------- the forest floor
  const groundGeo = new THREE.PlaneGeometry(300, 300, 300, 300);
  groundGeo.rotateX(-Math.PI / 2);
  groundGeo.translate(0, 0, -60);
  const HEIGHT = /* glsl */`
    float groundH(vec2 p) {
      float path = 2.2 * sin(p.y * .045) + 1.0 * sin(p.y * .11 + 1.3);
      float h = (fbm(p * .05) - .5) * 2.4 + (noise(p * .4) - .5) * .25;
      h -= .25 * exp(-pow((p.x - path) / 1.6, 2.)) * step(p.y, 4.);   // the path is worn a little lower
      h += max(0., -p.y - 60.) * .04;                                  // the ground rises far off
      return h;
    }`;
  const groundMat = mat(/* glsl */`
    varying vec3 vWorld;
    float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
    float noise(vec2 p) { vec2 i = floor(p), f = fract(p); vec2 u = f * f * (3. - 2. * f);
      return mix(mix(hash12(i), hash12(i + vec2(1, 0)), u.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), u.x), u.y); }
    float fbm(vec2 p) { float s = 0., a = .5; for (int i = 0; i < 5; i++) { s += a * noise(p); p = p * 2.03 + 17.1; a *= .5; } return s; }
    ${HEIGHT}
    void main() {
      vec3 p = position; p.y = groundH(p.xz);
      vWorld = p;
      gl_Position = projectionMatrix * viewMatrix * vec4(p, 1.);
    }`, HEIGHT + /* glsl */`
    varying vec3 vWorld;
    void main() {
      vec2 p = vWorld.xz;
      float e = .08;
      vec3 n = normalize(vec3(groundH(p - vec2(e, 0.)) - groundH(p + vec2(e, 0.)), 2. * e, groundH(p - vec2(0., e)) - groundH(p + vec2(0., e))));
      float clump = fbm(p * .7 + 5.);
      float fine = noise(p * 9.) * .6 + noise(p * 23.) * .4;
      float path = 2.2 * sin(p.y * .045) + 1.0 * sin(p.y * .11 + 1.3);
      float worn = exp(-pow((p.x - path) / 1.3, 2.)) * step(p.y, 4.);
      float leafy = noise(p * 4.5 + 9.) * .5 + noise(p * 11.) * .3 + noise(p * 31.) * .2;
      vec3 moss = mix(vec3(.03, .055, .012), vec3(.075, .115, .02), smoothstep(.3, .75, clump)) * (.6 + .8 * fine);
      vec3 litter = mix(vec3(.05, .032, .018), vec3(.13, .08, .035), smoothstep(.3, .8, leafy)) * (.7 + .5 * clump);
      vec3 soil = vec3(.03, .023, .017) * (.8 + .4 * fine);
      float bare = smoothstep(.4, .6, fbm(p * .22 + 31.) + (leafy - .5) * .25);
      vec3 albedo = mix(moss, litter, max(bare, worn * .85));
      albedo = mix(albedo, soil, worn * .35 * fine);
      n = normalize(n + vec3(fine - .5, 0., noise(p * 9. + 4.) - .5) * .6 + vec3(leafy - .5, 0., noise(p * 11. + 2.) - .5) * .5);
      float ao = .55 + .45 * smoothstep(.2, .7, fine * .5 + leafy * .5);
      gl_FragColor = vec4(shade(vWorld, n, albedo, ao, .0) * vec3(1., .97, .92), 1.);
    }`);
  const ground = new THREE.Mesh(groundGeo, groundMat);
  ground.frustumCulled = false;

  // -------------------------------------------------- the canopy overhead, and leaf clusters below it
  const roofGeo = new THREE.PlaneGeometry(400, 400);
  roofGeo.rotateX(Math.PI / 2);
  roofGeo.translate(0, 21, -60);
  const roofMat = mat(/* glsl */`
    varying vec3 vWorld;
    void main() { vWorld = position; gl_Position = projectionMatrix * viewMatrix * vec4(position, 1.); }`, /* glsl */`
    varying vec3 vWorld;
    void main() {
      float open = texture2D(uCanopy, (vWorld.xz - uMapCenter) / uMapSize + .5).r;
      vec3 d = normalize(vWorld - cameraPosition);
      float toSun = pow(max(dot(d, uSunDir), 0.), 6.);
      vec3 sky = vec3(2.2, 2.4, 1.9) + vec3(9., 7.5, 4.5) * toSun;
      float glow = smoothstep(.0, .45, open) * (1. - open);
      vec3 leaves = vec3(.012, .02, .008) + vec3(.25, .32, .05) * glow * (.4 + 2. * toSun);
      gl_FragColor = vec4(mix(leaves, sky, smoothstep(.45, .8, open)), 1.);
    }`, {}, { side: THREE.DoubleSide });
  const roof = new THREE.Mesh(roofGeo, roofMat);
  roof.frustumCulled = false;

  const leafList = [];
  for (const [x, z, r] of trunks) {
    if (z < -110) continue;
    const n = 6 + Math.floor(rand() * 6);
    for (let i = 0; i < n; i++) {
      const a = rand() * Math.PI * 2, d = 1 + rand() * 5;
      leafList.push([x + Math.cos(a) * d, 12 + rand() * 8.5, z + Math.sin(a) * d, 1.6 + rand() * 2.4 + r * 1.5, rand()]);
    }
  }
  const quad = new THREE.PlaneGeometry(2, 2);
  const leafGeo = new THREE.InstancedBufferGeometry();
  leafGeo.index = quad.index;
  leafGeo.setAttribute('position', quad.getAttribute('position'));
  const lA = new Float32Array(leafList.length * 4), lB = new Float32Array(leafList.length);
  leafList.forEach((l, i) => { lA.set(l.slice(0, 4), i * 4); lB[i] = l[4]; });
  leafGeo.setAttribute('aL', new THREE.InstancedBufferAttribute(lA, 4));
  leafGeo.setAttribute('aS', new THREE.InstancedBufferAttribute(lB, 1));
  leafGeo.instanceCount = leafList.length;
  const leafMat = mat(/* glsl */`
    attribute vec4 aL; attribute float aS;
    uniform float uTime;
    varying vec2 vUv; varying float vSeed; varying vec3 vWorld;
    void main() {
      vec3 right = vec3(viewMatrix[0][0], viewMatrix[1][0], viewMatrix[2][0]);
      vec3 up = vec3(viewMatrix[0][1], viewMatrix[1][1], viewMatrix[2][1]);
      vec3 c = aL.xyz + vec3(sin(uTime * .4 + aS * 20.), 0., cos(uTime * .33 + aS * 13.)) * .08 * aL.w;
      vec3 w = c + (right * position.x + up * position.y * .7) * aL.w;
      vUv = position.xy; vSeed = aS; vWorld = w;
      gl_Position = projectionMatrix * viewMatrix * vec4(w, 1.);
    }`, /* glsl */`
    varying vec2 vUv; varying float vSeed; varying vec3 vWorld;
    void main() {
      float s = fbm(vUv * 2.6 + vSeed * 50.) - pow(length(vUv), 1.5) * .85 + .2;
      float leaves = noise(vUv * 30. + vSeed * 9.) * .3 + noise(vUv * 70. + vSeed * 3.) * .25;
      float body = s + leaves - .5;
      if (body < 0.) discard;
      float thick = smoothstep(.0, .22, body);        // thin at the edges, where the light comes through
      vec3 albedo = vec3(.045, .075, .018);
      float sun = sunlight(vWorld);
      vec3 d = normalize(vWorld - cameraPosition);
      float through = pow(max(dot(d, uSunDir), 0.), 3.) * (1. - thick) * 1.8;
      vec3 col = albedo * (uSkyCol * (.25 + .3 * (1. - thick)) + uSunCol * sun * through) * (.6 + .4 * noise(vUv * 9. + vSeed));
      gl_FragColor = vec4(col, 1.);
    }`);
  const leafMesh = new THREE.Mesh(leafGeo, leafMat);
  leafMesh.frustumCulled = false;

  // -------------------------------------------------- ferns
  const ferns = [];
  for (let i = 0; i < 1400; i++) {
    const z = 9 - Math.pow(rand(), 1.6) * 90, x = (rand() - .5) * (24 + (9 - z) * 1.2);
    const path = pathX(z);
    if (Math.abs(x - path) < 1.3 + rand() * .8 && z > -75) continue;
    if (Math.hypot(x, z - 10) < 2.2) continue;
    if (fbmJs(x * .12, z * .12) < .42 && rand() < .7) continue;   // in patches
    ferns.push([x, z, .55 + rand() * .7, rand()]);
  }
  const frond = new THREE.PlaneGeometry(1, 1, 1, 10);
  const fernGeo = new THREE.InstancedBufferGeometry();
  fernGeo.index = frond.index;
  fernGeo.setAttribute('position', frond.getAttribute('position'));
  const FRONDS = 8;
  const fA = new Float32Array(ferns.length * FRONDS * 4), fB = new Float32Array(ferns.length * FRONDS * 4);
  ferns.forEach(([x, z, s, seed], i) => {
    for (let k = 0; k < FRONDS; k++) {
      const yaw = (k / FRONDS) * Math.PI * 2 + rand() * .6, len = s * (.7 + rand() * .5);
      fA.set([x, z, yaw, len], (i * FRONDS + k) * 4);
      fB.set([seed, .75 + rand() * .45, rand(), 0], (i * FRONDS + k) * 4);
    }
  });
  fernGeo.setAttribute('aF', new THREE.InstancedBufferAttribute(fA, 4));
  fernGeo.setAttribute('aF2', new THREE.InstancedBufferAttribute(fB, 4));
  fernGeo.instanceCount = ferns.length * FRONDS;
  const fernMat = mat(/* glsl */`
    attribute vec4 aF; attribute vec4 aF2;
    uniform float uTime;
    varying vec2 vUv; varying vec3 vWorld; varying vec3 vNormal; varying float vSeed;
    float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
    float noise(vec2 p) { vec2 i = floor(p), f = fract(p); vec2 u = f * f * (3. - 2. * f);
      return mix(mix(hash12(i), hash12(i + vec2(1, 0)), u.x), mix(hash12(i + vec2(0, 1)), hash12(i + vec2(1, 1)), u.x), u.y); }
    float fbm(vec2 p) { float s = 0., a = .5; for (int i = 0; i < 5; i++) { s += a * noise(p); p = p * 2.03 + 17.1; a *= .5; } return s; }
    ${HEIGHT}
    void main() {
      float u = position.y + .5, v = position.x * 2.;
      float yaw = aF.z + .06 * sin(uTime * 1.1 + aF2.x * 30. + aF.z) + .03 * sin(uTime * 2.7 + aF2.z * 10.);
      float lift = aF2.y + .05 * sin(uTime * .9 + aF2.x * 17.);
      float th = lift - u * (1.15 + aF2.z * .4);           // arches up, then droops
      vec3 along = vec3(cos(yaw), 0., sin(yaw));
      vec3 across = vec3(-sin(yaw), 0., cos(yaw));
      float L = aF.w;
      // integrate the arch: a parabola that is close enough
      float x = L * u * cos(lift - u * (.55 + aF2.z * .2));
      float y = L * u * sin(lift - u * (.55 + aF2.z * .2)) * 1.1;
      float width = L * .2 * pow(sin(3.14159 * min(u * 1.08, 1.)), .7);
      vec3 base = vec3(aF.x, groundH(aF.xy) - .02, aF.y);
      vec3 w = base + along * x + vec3(0., y, 0.) + across * v * width + vec3(0., abs(v) * width * .25, 0.);
      vUv = vec2(u, v); vWorld = w; vSeed = aF2.x;
      vNormal = normalize(cross(across, along * cos(th) + vec3(0., sin(th), 0.)));
      if (vNormal.y < 0.) vNormal = -vNormal;
      gl_Position = projectionMatrix * viewMatrix * vec4(w, 1.);
    }`, /* glsl */`
    varying vec2 vUv; varying vec3 vWorld; varying vec3 vNormal; varying float vSeed;
    void main() {
      float u = vUv.x, av = abs(vUv.y);
      float f = fract(u * 17. - av * .9);
      float leaflet = .5 - abs(f - .5) - av * av * .42;
      if (leaflet < .05 && av > .05) discard;
      vec3 albedo = mix(vec3(.05, .12, .018), vec3(.11, .2, .03), u * .7 + av * .3) * (.8 + .4 * vSeed);
      albedo = mix(albedo, vec3(.09, .08, .03), smoothstep(.85, 1., u) * .5);   // the tips are dry
      gl_FragColor = vec4(shade(vWorld, vNormal, albedo, .55 + .45 * u, 1.), 1.);
    }`, {}, { side: THREE.DoubleSide });
  const fernMesh = new THREE.Mesh(fernGeo, fernMat);
  fernMesh.frustumCulled = false;

  // -------------------------------------------------- dust, glittering where it crosses the light
  const DUST = 700;
  const dust = new Float32Array(DUST * 3), dustSeed = new Float32Array(DUST);
  for (let i = 0; i < DUST; i++) { dust.set([(rand() - .5) * 20, rand() * 7, 8 - rand() * 26], i * 3); dustSeed[i] = rand(); }
  const dustGeo = new THREE.BufferGeometry();
  dustGeo.setAttribute('position', new THREE.BufferAttribute(dust, 3));
  dustGeo.setAttribute('aSeed', new THREE.BufferAttribute(dustSeed, 1));
  const dustMat = mat(/* glsl */`
    attribute float aSeed;
    uniform float uTime; uniform float uPx;
    varying float vB; varying vec3 vWorld;
    void main() {
      vec3 d = position;
      float s = aSeed;
      vec3 p = vec3(d.x + sin(uTime * .07 + s * 40.) * 1.5 + uTime * .05, mod(d.y + uTime * (.02 + s * .03), 7.), d.z + cos(uTime * .05 + s * 30.) * 1.2);
      vWorld = p;
      vec4 mv = viewMatrix * vec4(p, 1.);
      gl_Position = projectionMatrix * mv;
      gl_PointSize = clamp(uPx * (.012 + s * .02) / -mv.z, 1., 8.);
      vB = .5 + .5 * sin(uTime * (1. + s * 3.) + s * 80.);
    }`, /* glsl */`
    varying float vB; varying vec3 vWorld;
    void main() {
      vec2 c = gl_PointCoord - .5;
      float a = smoothstep(.5, .0, length(c));
      vec3 d = normalize(vWorld - cameraPosition);
      float glint = sunlight(vWorld) * (.25 + pow(max(dot(d, uSunDir), 0.), 4.) * 2.5);
      gl_FragColor = vec4(uSunCol * glint * a * vB * .55, 1.);
    }`, { uPx: { value: 1000 } }, { blending: THREE.AdditiveBlending, depthWrite: false, transparent: true });
  const dustPts = new THREE.Points(dustGeo, dustMat);
  dustPts.frustumCulled = false;

  const scene = new THREE.Scene();
  scene.add(ground, trunkMesh, fernMesh, roof, leafMesh, dustPts);

  // -------------------------------------------------- after the scene: mist, bloom, the film look
  const camera = new THREE.PerspectiveCamera(50, 16 / 9, .1, 400);
  const sceneRT = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType, depthTexture: new THREE.DepthTexture(4, 4) });
  const mistRT = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType });
  const mistTmp = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType });
  const bloomA = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType });
  const bloomB = new THREE.WebGLRenderTarget(4, 4, { type: THREE.HalfFloatType });

  const mistMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT,
    uniforms: { ...U, uDepth: { value: sceneRT.depthTexture }, uInvProj: { value: new THREE.Matrix4() }, uCamWorld: { value: new THREE.Matrix4() }, uCamPos: { value: V(0, 0, 0) } },
    fragmentShader: COMMON + /* glsl */`
      varying vec2 vUv;
      uniform sampler2D uDepth; uniform mat4 uInvProj; uniform mat4 uCamWorld; uniform vec3 uCamPos;
      float density(vec3 p) {
        float low = exp(-max(p.y + .5, 0.) / 3.2);
        float drift = noise3(p * vec3(.09, .2, .09) + vec3(uTime * .05, 0., uTime * .018)) * .7 + noise3(p * .3 + vec3(0., uTime * .02, uTime * .06)) * .3;
        return .018 * (.4 + 1.8 * low) * (.35 + 1.3 * drift);
      }
      void main() {
        float z = texture2D(uDepth, vUv).r;
        vec4 v = uInvProj * vec4(vUv * 2. - 1., z * 2. - 1., 1.);
        vec3 vp = v.xyz / v.w;
        float dist = z >= 1. ? 160. : min(length(vp), 160.);
        vec3 dir = normalize((uCamWorld * vec4(normalize(vp), 0.)).xyz);
        const int STEPS = 30;
        float jitter = fract(52.9829189 * fract(dot(gl_FragCoord.xy, vec2(.06711056, .00583715))));   // steady, blurred away below
        float cosT = dot(dir, uSunDir);
        float g = .72;
        float hg = (1. - g * g) / pow(1. + g * g - 2. * g * cosT, 1.5) * .08;
        vec3 light = vec3(0.); float T = 1.;
        // steps grow with distance: fine near the eye, where the shafts are
        for (int i = 0; i < STEPS; i++) {
          float a = (float(i) + jitter) / float(STEPS), b = (float(i) + 1. + jitter) / float(STEPS);
          float t0 = a * a * dist, t1 = b * b * dist;
          if (t0 >= dist) break;
          float ds = min(t1, dist) - t0;
          vec3 p = uCamPos + dir * (t0 + ds * .5);
          float s = density(p) * ds;
          vec3 inscatter = uSunCol * sunlight(p) * hg * 1.6 + uSkyCol * .55;
          light += T * (1. - exp(-s)) * inscatter;
          T *= exp(-s);
          if (T < .02) break;
        }
        gl_FragColor = vec4(light, T);
      }`,
  });
  const mistScene = new THREE.Scene(); mistScene.add(fsQuad(mistMat));

  const brightMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT,
    uniforms: { uScene: { value: sceneRT.texture }, uMist: { value: mistRT.texture } },
    fragmentShader: /* glsl */`
      varying vec2 vUv; uniform sampler2D uScene; uniform sampler2D uMist;
      void main() {
        vec4 m = texture2D(uMist, vUv);
        vec3 c = texture2D(uScene, vUv).rgb * m.a + m.rgb;
        float l = dot(c, vec3(.2126, .7152, .0722));
        gl_FragColor = vec4(c * smoothstep(.9, 3.5, l), 1.);
      }`,
  });
  const blurMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT,
    uniforms: { uSrc: { value: null }, uStep: { value: new THREE.Vector2() } },
    fragmentShader: /* glsl */`
      varying vec2 vUv; uniform sampler2D uSrc; uniform vec2 uStep;
      void main() {
        vec3 c = texture2D(uSrc, vUv).rgb * .227;
        c += (texture2D(uSrc, vUv + uStep * 1.385).rgb + texture2D(uSrc, vUv - uStep * 1.385).rgb) * .316;
        c += (texture2D(uSrc, vUv + uStep * 3.231).rgb + texture2D(uSrc, vUv - uStep * 3.231).rgb) * .07;
        gl_FragColor = vec4(c, 1.);
      }`,
  });
  const tint = doc.tint ? hex(doc.tint) : V(0, 0, 0);
  const finalMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT,
    uniforms: {
      uScene: { value: sceneRT.texture }, uMist: { value: mistRT.texture }, uBloom: { value: bloomA.texture },
      uTime: U.uTime, uPx: { value: new THREE.Vector2(1, 1) }, uTint: { value: tint }, uTintAmount: { value: doc.tint ? doc.tintAmount ?? .3 : 0 }, uAspect: { value: 1 },
    },
    fragmentShader: /* glsl */`
      varying vec2 vUv;
      uniform sampler2D uScene, uMist, uBloom; uniform float uTime; uniform vec3 uTint; uniform float uTintAmount; uniform float uAspect; uniform vec2 uPx;
      vec3 comp(vec2 uv) { vec4 m = texture2D(uMist, uv); return texture2D(uScene, uv).rgb * m.a + m.rgb; }
      float lum(vec3 c) { c = c / (1. + c); return dot(c, vec3(.299, .587, .114)); }
      // smooth the stair-steps on leaf and trunk edges (FXAA, the small kind)
      vec3 smoothed(vec2 uv) {
        vec3 nw = comp(uv + vec2(-1., -1.) * uPx), ne = comp(uv + vec2(1., -1.) * uPx);
        vec3 sw = comp(uv + vec2(-1., 1.) * uPx), se = comp(uv + vec2(1., 1.) * uPx), m = comp(uv);
        float lnw = lum(nw), lne = lum(ne), lsw = lum(sw), lse = lum(se), lm = lum(m);
        float lo = min(lm, min(min(lnw, lne), min(lsw, lse))), hi = max(lm, max(max(lnw, lne), max(lsw, lse)));
        vec2 dir = vec2(-((lnw + lne) - (lsw + lse)), (lnw + lsw) - (lne + lse));
        float reduce = max((lnw + lne + lsw + lse) * .03125, 1. / 128.);
        dir = clamp(dir / (min(abs(dir.x), abs(dir.y)) + reduce), -8., 8.) * uPx;
        vec3 a = .5 * (comp(uv + dir * (1. / 3. - .5)) + comp(uv + dir * (2. / 3. - .5)));
        vec3 b = a * .5 + .25 * (comp(uv - dir * .5) + comp(uv + dir * .5));
        float lb = lum(b);
        return (lb < lo || lb > hi) ? a : b;
      }
      float hash12(vec2 p) { vec3 p3 = fract(vec3(p.xyx) * .1031); p3 += dot(p3, p3.yzx + 33.33); return fract((p3.x + p3.y) * p3.z); }
      vec3 aces(vec3 x) { return clamp((x * (2.51 * x + .03)) / (x * (2.43 * x + .59) + .14), 0., 1.); }
      void main() {
        vec3 c = smoothed(vUv);
        c += texture2D(uBloom, vUv).rgb * .55;
        c *= 1.05;
        // grade: cool green shade, warm gold light
        float l = dot(c, vec3(.2126, .7152, .0722));
        c = mix(c, vec3(l), .18);
        c = mix(c * vec3(.92, 1.0, .98), c * vec3(1.12, 1.0, .8), smoothstep(.05, 1.2, l));
        c = aces(c);
        c = pow(c, vec3(1. / 2.2));
        if (uTintAmount > 0.) c = mix(c, uTint * dot(c, vec3(.299, .587, .114)) / max(dot(uTint, vec3(.299, .587, .114)), .05), uTintAmount * .6);
        vec2 q = (vUv - .5) * vec2(uAspect, 1.);
        c *= 1. - .28 * smoothstep(.35, 1.05, length(q));
        c += (hash12(gl_FragCoord.xy + fract(uTime * 7.) * 300.) - .5) * .018;
        gl_FragColor = vec4(c, 1.);
      }`,
  });
  const mistBlurMat = new THREE.ShaderMaterial({
    vertexShader: FULLSCREEN_VERT,
    uniforms: { uSrc: { value: null }, uStep: { value: new THREE.Vector2() } },
    fragmentShader: /* glsl */`
      varying vec2 vUv; uniform sampler2D uSrc; uniform vec2 uStep;
      void main() {
        vec4 c = texture2D(uSrc, vUv) * .4;
        c += (texture2D(uSrc, vUv + uStep) + texture2D(uSrc, vUv - uStep)) * .22;
        c += (texture2D(uSrc, vUv + uStep * 2.) + texture2D(uSrc, vUv - uStep * 2.)) * .08;
        gl_FragColor = c;
      }`,
  });
  const mistBlurScene = new THREE.Scene(); mistBlurScene.add(fsQuad(mistBlurMat));
  const brightScene = new THREE.Scene(); brightScene.add(fsQuad(brightMat));
  const blurScene = new THREE.Scene(); blurScene.add(fsQuad(blurMat));
  const finalScene = new THREE.Scene(); finalScene.add(fsQuad(finalMat));

  renderer.setRenderTarget(shadowRT);
  renderer.clear();
  renderer.render(shadowScene, fsCam);

  // -------------------------------------------------- size
  const MAXW = 2560;
  let RW = 1, RH = 1;
  function resize() {
    const vw = fixed ? fixed[0] : innerWidth, vh = fixed ? fixed[1] : innerHeight;
    const ratio = fixed ? 1 : Math.min(devicePixelRatio || 1, MAXW / (vw * (devicePixelRatio || 1)) * (devicePixelRatio || 1));
    renderer.setPixelRatio(fixed ? 1 : ratio);
    renderer.setSize(vw, vh, !fixed);
    if (fixed) Object.assign(renderer.domElement.style, { width: '100vw', height: '100vh' });
    RW = Math.round(vw * (fixed ? 1 : ratio)); RH = Math.round(vh * (fixed ? 1 : ratio));
    sceneRT.setSize(RW, RH);
    sceneRT.depthTexture.image.width = RW; sceneRT.depthTexture.image.height = RH;
    mistRT.setSize(Math.ceil(RW / 2), Math.ceil(RH / 2));
    mistTmp.setSize(Math.ceil(RW / 2), Math.ceil(RH / 2));
    bloomA.setSize(Math.ceil(RW / 4), Math.ceil(RH / 4));
    bloomB.setSize(Math.ceil(RW / 4), Math.ceil(RH / 4));
    camera.aspect = RW / RH;
    // keep the same view on any screen shape: a fixed horizontal view on wide screens, a fixed vertical one on tall
    camera.fov = RW / RH >= 16 / 9 ? 2 * Math.atan(Math.tan(25 * Math.PI / 180) * (16 / 9) / (RW / RH)) * 180 / Math.PI : 50;
    camera.updateProjectionMatrix();
    finalMat.uniforms.uAspect.value = RW / RH;
    finalMat.uniforms.uPx.value.set(1 / RW, 1 / RH);
    dustMat.uniforms.uPx.value = RH / Math.tan(camera.fov * Math.PI / 360);
  }
  if (!fixed) addEventListener('resize', resize);
  resize();

  // -------------------------------------------------- one frame
  let canopyAt = -1;
  function draw(t) {
    U.uTime.value = t;
    // a slow sway on the spot, like someone standing still and breathing
    const k = Math.PI * 2;
    camera.position.set(.9 * Math.sin(t * k / 140), 1.65 + .08 * Math.sin(t * k / 23), 10 + .7 * Math.sin(t * k / 190));
    camera.lookAt(.6 * Math.sin(t * k / 140 + 1.1) - 1.2, 5.2 + .25 * Math.sin(t * k / 61), -30);
    camera.updateMatrixWorld();

    if (Math.abs(t - canopyAt) > .1) {
      canopyAt = t;
      renderer.setRenderTarget(canopyRT);
      renderer.render(canopyScene, fsCam);
    }
    renderer.setRenderTarget(sceneRT);
    renderer.setClearColor(0x000000, 1);
    renderer.clear();
    renderer.render(scene, camera);

    mistMat.uniforms.uInvProj.value.copy(camera.projectionMatrixInverse);
    mistMat.uniforms.uCamWorld.value.copy(camera.matrixWorld);
    mistMat.uniforms.uCamPos.value.copy(camera.position);
    renderer.setRenderTarget(mistRT);
    renderer.render(mistScene, fsCam);
    // soften the sampling pattern out of the mist
    mistBlurMat.uniforms.uSrc.value = mistRT.texture; mistBlurMat.uniforms.uStep.value.set(1 / mistRT.width, 0);
    renderer.setRenderTarget(mistTmp); renderer.render(mistBlurScene, fsCam);
    mistBlurMat.uniforms.uSrc.value = mistTmp.texture; mistBlurMat.uniforms.uStep.value.set(0, 1 / mistRT.height);
    renderer.setRenderTarget(mistRT); renderer.render(mistBlurScene, fsCam);

    renderer.setRenderTarget(bloomA);
    renderer.render(brightScene, fsCam);
    for (let i = 0; i < 2; i++) {
      blurMat.uniforms.uSrc.value = bloomA.texture; blurMat.uniforms.uStep.value.set((1 + i) / bloomA.width, 0);
      renderer.setRenderTarget(bloomB); renderer.render(blurScene, fsCam);
      blurMat.uniforms.uSrc.value = bloomB.texture; blurMat.uniforms.uStep.value.set(0, (1 + i) / bloomA.height);
      renderer.setRenderTarget(bloomA); renderer.render(blurScene, fsCam);
    }

    renderer.setRenderTarget(null);
    renderer.render(finalScene, fsCam);
    state.frames++;
  }

  // -------------------------------------------------- the loop, the same contract as the painted scenes
  let last = performance.now(), lastDraw = 0, sleeping = false;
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
    draw(state.time);
  }
  window.moodglaze.step = (seconds = 0) => { state.time += seconds; draw(state.time); };
  window.moodglaze.capture = (type = 'image/jpeg', quality = .93) => { draw(state.time); return renderer.domElement.toDataURL(type, quality); };
  window.moodglaze.dispose = () => {
    state.paused = true;
    for (const rt of [canopyRT, shadowRT, sceneRT, mistRT, mistTmp, bloomA, bloomB]) rt.dispose();
    renderer.dispose();
    renderer.forceContextLoss();
  };
  window.moodglaze.scene = scene;

  draw(state.time);
  renderer.domElement.style.opacity = '1';
  setTimeout(() => { const s = document.getElementById('still'); if (s) s.style.display = 'none'; }, 1200);
  state.ready = true;
  resolveReady(true);
  requestAnimationFrame(frame);

  function hex(h) {
    const n = parseInt(h.replace('#', ''), 16);
    return V(((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255);
  }
  function fbmJs(x, y) {
    let s = 0, a = .5;
    for (let i = 0; i < 4; i++) { s += a * vnoise(x, y); x = x * 2.03 + 17.1; y = y * 2.03 + 17.1; a *= .5; }
    return s;
  }
  function vnoise(x, y) {
    const xi = Math.floor(x), yi = Math.floor(y), fx = x - xi, fy = y - yi;
    const h = (a, b) => { const s = Math.sin(a * 127.1 + b * 311.7) * 43758.5453; return s - Math.floor(s); };
    const u = fx * fx * (3 - 2 * fx), v = fy * fy * (3 - 2 * fy);
    return (h(xi, yi) * (1 - u) + h(xi + 1, yi) * u) * (1 - v) + (h(xi, yi + 1) * (1 - u) + h(xi + 1, yi + 1) * u) * v;
  }
}

function mulberry(a) {
  return () => {
    a |= 0; a = (a + 0x6D2B79F5) | 0;
    let t = Math.imul(a ^ (a >>> 15), 1 | a);
    t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
    return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
  };
}
