'use strict';
// Draws the 3D film with WebGL. The shaders are those of the Windows game, where Direct3D runs them.
function filmOrders(find, whenReady, bytes, send) {
  const COMMON = `#version 300 es
precision highp float; precision highp sampler2DArray; precision highp sampler2DShadow;
uniform mat4 View, Light; uniform vec4 Sun, SunColour, SkyLight, GroundLight, Fog, Zenith, Eye, Table, Right, Up;
vec4 gl(vec4 p) { return vec4(p.xy, 2. * p.z - p.w, p.w); }`;
  const MODEL = `layout(location=0) in vec3 at; layout(location=1) in vec3 normal; layout(location=2) in vec4 colour; layout(location=3) in vec4 x; layout(location=4) in vec4 y; layout(location=5) in vec4 z; layout(location=6) in vec4 tint;`;
  const LIT = `uniform sampler2DShadow Shadows;
float lit(vec3 world) { vec4 s = Light * vec4(world, 1.); vec2 uv = s.xy * .5 + .5; if (any(lessThan(uv, vec2(.002))) || any(greaterThan(uv, vec2(.998)))) return 1.;
  float sum = 0.; for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) sum += texture(Shadows, vec3(uv + vec2(i, j) / 2048., s.z - .0012)); return sum / 9.; }
vec3 haze(vec3 c, vec3 world) { return mix(c, Fog.rgb, clamp((distance(world, Eye.xyz) - Eye.w) / Fog.w, 0., 1.)); }
vec3 shade(vec3 c, vec3 n, vec3 world) { float sun = clamp(dot(n, Sun.xyz), 0., 1.); return c * (SunColour.rgb * sun * lit(world + n * .04) + mix(GroundLight.rgb, SkyLight.rgb, n.y * .5 + .5)); }
in vec3 world, nor; in vec4 col; out vec4 o;`;
  const SOLID = COMMON + MODEL + `out vec3 world, nor; out vec4 col; void main() { vec4 p = vec4(at, 1.), n = vec4(normal, 0.); world = vec3(dot(x, p), dot(y, p), dot(z, p)); nor = vec3(dot(x, n), dot(y, n), dot(z, n));
  gl_Position = gl(View * vec4(world, 1.)); col = vec4(colour.rgb * mix(vec3(1.), tint.rgb, colour.a), tint.a); }`;
  const SHADERS = {
    cast: [COMMON + MODEL + `void main() { vec4 p = vec4(at, 1.); gl_Position = gl(Light * vec4(dot(x, p), dot(y, p), dot(z, p), 1.)); }`, COMMON + `void main() { }`],
    solid: [SOLID, COMMON + LIT + `void main() { vec3 n = normalize(nor); o = vec4(haze(mix(shade(col.rgb, n, world), col.rgb, col.a), world), 1.); }`],
    ground: [SOLID, COMMON + LIT + `uniform sampler2D Ground, Beyond; void main() { vec2 uv = world.xz / Table.xy; vec3 n = normalize(nor); vec3 far = texture(Beyond, world.xz / vec2(72., 48.)).rgb, near = texture(Ground, clamp(uv, 0., 1.)).rgb;
  vec2 d = max(-world.xz, world.xz - Table.xy); float outside = max(d.x, d.y); vec3 c = mix(near, far * .72, smoothstep(-.05, .05, outside)); c = mix(c, vec3(.95, .85, .6), .55 * (1. - smoothstep(.03, .11, abs(outside)))); o = vec4(haze(shade(c, n, world), world), 1.); }`],
    sky: [COMMON + `out vec2 at; void main() { at = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2)) * 2. - 1.; gl_Position = vec4(at, 1., 1.); }`,
      COMMON + `in vec2 at; out vec4 o; void main() { vec3 ahead = cross(Up.xyz, Right.xyz), d = normalize(ahead + Right.xyz * at.x * Right.w + Up.xyz * at.y * Up.w); o = vec4(mix(Fog.rgb, Zenith.rgb, clamp(d.y * 2.2, 0., 1.)) + SunColour.rgb * .35 * pow(clamp(dot(d, Sun.xyz), 0., 1.), 24.), 1.); }`],
    puff: [COMMON + `layout(location=0) in vec4 at; layout(location=1) in vec4 colour; layout(location=2) in vec4 more; out vec3 uv, world; out vec4 col; out float add;
  void main() { vec2 c = vec2(float(gl_VertexID & 1), float(gl_VertexID >> 1)) * 2. - 1.; float sn = sin(more.y), cs = cos(more.y); vec2 r = vec2(c.x * cs - c.y * sn, c.x * sn + c.y * cs) * at.w * .5;
  world = at.xyz + Right.xyz * r.x + Up.xyz * r.y; gl_Position = gl(View * vec4(world, 1.)); uv = vec3(c.x * .5 + .5, .5 - c.y * .5, more.x); col = colour; add = more.z; }`,
      COMMON + `uniform sampler2DArray Puffs; in vec3 uv, world; in vec4 col; in float add; out vec4 o; void main() { vec4 t = texture(Puffs, uv); float far = distance(world, Eye.xyz), a = col.a * (1. - clamp((far - Eye.w) / Fog.w, 0., 1.)) * clamp(far / 6. - .4, 0., 1.); o = vec4(t.rgb * col.rgb * a, t.a * a * (1. - add)); }`]
  };
  const NAMES = ['Sun', 'SunColour', 'SkyLight', 'GroundLight', 'Fog', 'Zenith', 'Eye', 'Table', 'Right', 'Up'], SHADOW = 2048;

  function stage(id) {
    const e = find(id); if (!e) return null;
    if (e.stage !== undefined) return e.stage;
    const g = e.glass.getContext('webgl2', { alpha: false, antialias: true, powerPreference: 'high-performance' });
    if (!g) { e.stage = null; send({ k: 'nogl', i: id }); return null; }
    const s = e.stage = { g, e, id, programs: {}, meshes: new Map() };
    s.build = () => {
      for (const [name, [v, f]] of Object.entries(SHADERS)) {
        const p = g.createProgram();
        for (const [kind, text] of [[g.VERTEX_SHADER, v], [g.FRAGMENT_SHADER, f]]) { const o = g.createShader(kind); g.shaderSource(o, text); g.compileShader(o); if (!g.getShaderParameter(o, g.COMPILE_STATUS) && !g.isContextLost()) throw new Error(name + ': ' + g.getShaderInfoLog(o)); g.attachShader(p, o); }
        g.linkProgram(p); g.useProgram(p); const at = n => g.getUniformLocation(p, n);
        s.programs[name] = { p, view: at('View'), light: at('Light'), rest: NAMES.map(at) };
        ['Ground', 'Beyond', 'Puffs', 'Shadows'].forEach((n, i) => { const l = at(n); if (l) g.uniform1i(l, i); });
      }
      s.shadow = g.createTexture(); g.bindTexture(g.TEXTURE_2D, s.shadow); g.texStorage2D(g.TEXTURE_2D, 1, g.DEPTH_COMPONENT24, SHADOW, SHADOW);
      // Not every phone can smooth between depths; nine samples are smooth enough
      for (const [k, v] of [[g.TEXTURE_MIN_FILTER, g.LINEAR], [g.TEXTURE_MAG_FILTER, g.LINEAR], [g.TEXTURE_WRAP_S, g.CLAMP_TO_EDGE], [g.TEXTURE_WRAP_T, g.CLAMP_TO_EDGE], [g.TEXTURE_COMPARE_MODE, g.COMPARE_REF_TO_TEXTURE], [g.TEXTURE_COMPARE_FUNC, g.LEQUAL]]) g.texParameteri(g.TEXTURE_2D, k, v);
      s.frame = g.createFramebuffer(); g.bindFramebuffer(g.FRAMEBUFFER, s.frame); g.framebufferTexture2D(g.FRAMEBUFFER, g.DEPTH_ATTACHMENT, g.TEXTURE_2D, s.shadow, 0); g.drawBuffers([g.NONE]); g.readBuffer(g.NONE); g.bindFramebuffer(g.FRAMEBUFFER, null);
      s.one = g.createBuffer(); g.bindBuffer(g.ARRAY_BUFFER, s.one); g.bufferData(g.ARRAY_BUFFER, new Float32Array([1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 1, 1, 1, 0]), g.STATIC_DRAW);
      s.sprites = g.createBuffer(); s.puffs = g.createVertexArray(); g.bindVertexArray(s.puffs); g.bindBuffer(g.ARRAY_BUFFER, s.sprites);
      for (let i = 0; i < 3; i++) { g.enableVertexAttribArray(i); g.vertexAttribPointer(i, 4, g.FLOAT, false, 48, 16 * i); g.vertexAttribDivisor(i, 1); }
      s.empty = g.createVertexArray(); g.bindVertexArray(null); s.meshes.clear();
    };
    s.build();
    return s;
  }
  // The pixels come as blue, green, red
  const pixels = data => { const b = bytes(data); for (let i = 0; i < b.length; i += 4) [b[i], b[i + 2]] = [b[i + 2], b[i]]; return b; };

  function picture(s, what, unit, edge) {
    const g = s.g, t = g.createTexture();
    const put = image => {
      g.activeTexture(g.TEXTURE0 + unit); g.bindTexture(g.TEXTURE_2D, t); g.pixelStorei(g.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false);
      if (Array.isArray(what)) g.texImage2D(g.TEXTURE_2D, 0, g.RGBA, what[0], what[1], 0, g.RGBA, g.UNSIGNED_BYTE, pixels(what[2])); else g.texImage2D(g.TEXTURE_2D, 0, g.RGBA, g.RGBA, g.UNSIGNED_BYTE, image);
      g.generateMipmap(g.TEXTURE_2D);
      g.texParameteri(g.TEXTURE_2D, g.TEXTURE_MIN_FILTER, g.LINEAR_MIPMAP_LINEAR); g.texParameteri(g.TEXTURE_2D, g.TEXTURE_WRAP_S, edge); g.texParameteri(g.TEXTURE_2D, g.TEXTURE_WRAP_T, edge);
      const x = g.getExtension('EXT_texture_filter_anisotropic'); if (x) g.texParameterf(g.TEXTURE_2D, x.TEXTURE_MAX_ANISOTROPY_EXT, 8);
      again(s);
    };
    Array.isArray(what) ? put() : whenReady(what, p => put(p.image));
    return t;
  }

  function mesh(s, first, count, vertex) {
    const key = first + ':' + vertex; let m = s.meshes.get(key); if (m) return m;
    const g = s.g; m = { first, count, copies: 0, room: 0, buffer: g.createBuffer(), all: new Float32Array(0) };
    m.array = own => { // where its corners start, and whose copies
      const a = g.createVertexArray(); g.bindVertexArray(a); g.bindBuffer(g.ELEMENT_ARRAY_BUFFER, s.indices); g.bindBuffer(g.ARRAY_BUFFER, s.vertices);
      g.vertexAttribPointer(0, 3, g.FLOAT, false, 28, vertex * 28); g.vertexAttribPointer(1, 3, g.FLOAT, false, 28, vertex * 28 + 12); g.vertexAttribPointer(2, 4, g.UNSIGNED_BYTE, true, 28, vertex * 28 + 24);
      g.bindBuffer(g.ARRAY_BUFFER, own); for (let i = 0; i < 4; i++) { g.vertexAttribPointer(3 + i, 4, g.FLOAT, false, 64, 16 * i); g.vertexAttribDivisor(3 + i, 1); }
      for (let i = 0; i < 7; i++) g.enableVertexAttribArray(i); return a;
    };
    m.vao = m.array(m.buffer); s.meshes.set(key, m); return m;
  }

  let waiting = new Set();
  function again(s) { if (s.last && !waiting.has(s)) { waiting.add(s); requestAnimationFrame(() => { waiting.delete(s); if (s.last && !s.gone) show(s); }); } }

  function show(s) {
    const g = s.g, { numbers, ground, models, sprites } = s.last, e = s.e;
    if (g.isContextLost()) return;
    const k = Math.min(2, devicePixelRatio || 1), W = Math.round(e.clientWidth * k), H = Math.round(e.clientHeight * k); if (!W || !H) return;
    if (e.glass.width !== W || e.glass.height !== H) [e.glass.width, e.glass.height] = [W, H];
    const use = name => { const p = s.programs[name]; g.useProgram(p.p); if (p.view) g.uniformMatrix4fv(p.view, false, numbers, 0, 16); if (p.light) g.uniformMatrix4fv(p.light, false, numbers, 16, 16); p.rest.forEach((l, i) => { if (l) g.uniform4fv(l, numbers, 32 + 4 * i, 4); }); };
    const part = (m, n) => { if (n > 0) { g.bindVertexArray(m.vao); g.drawElementsInstanced(g.TRIANGLES, m.count, g.UNSIGNED_INT, m.first * 4, n); } };
    const bind = (unit, kind, t) => { g.activeTexture(g.TEXTURE0 + unit); g.bindTexture(kind, t || null); };
    g.disable(g.BLEND); g.disable(g.CULL_FACE); g.enable(g.DEPTH_TEST); g.depthMask(true); g.depthFunc(g.LESS);
    bind(3, g.TEXTURE_2D, null);
    g.bindFramebuffer(g.FRAMEBUFFER, s.frame); g.viewport(0, 0, SHADOW, SHADOW); g.clear(g.DEPTH_BUFFER_BIT); g.enable(g.POLYGON_OFFSET_FILL); g.polygonOffset(1.5, 0);
    use('cast'); part(ground, 1); models.forEach(([m, n]) => part(m, n));
    g.disable(g.POLYGON_OFFSET_FILL); g.bindFramebuffer(g.FRAMEBUFFER, null); g.viewport(0, 0, W, H); g.clear(g.DEPTH_BUFFER_BIT | g.COLOR_BUFFER_BIT);
    bind(0, g.TEXTURE_2D, s.ground); bind(1, g.TEXTURE_2D, s.beyond); bind(2, g.TEXTURE_2D_ARRAY, s.pictures); bind(3, g.TEXTURE_2D, s.shadow);
    g.disable(g.DEPTH_TEST); use('sky'); g.bindVertexArray(s.empty); g.drawArrays(g.TRIANGLES, 0, 3); g.enable(g.DEPTH_TEST);
    use('ground'); part(ground, 1); use('solid'); models.forEach(([m, n]) => part(m, n));
    if (sprites.length && s.pictures) {
      g.bindBuffer(g.ARRAY_BUFFER, s.sprites); g.bufferData(g.ARRAY_BUFFER, sprites, g.STREAM_DRAW);
      g.depthMask(false); g.enable(g.BLEND); g.blendFunc(g.ONE, g.ONE_MINUS_SRC_ALPHA); use('puff'); g.bindVertexArray(s.puffs); g.drawArraysInstanced(g.TRIANGLE_STRIP, 0, 4, sprites.length / 12); g.depthMask(true);
    }
    g.bindVertexArray(null);
  }

  return {
    gm: (id, vertices, indices) => { const s = stage(id); if (!s) return; const g = s.g; g.bindVertexArray(null); s.vertices = g.createBuffer(); g.bindBuffer(g.ARRAY_BUFFER, s.vertices); g.bufferData(g.ARRAY_BUFFER, bytes(vertices), g.STATIC_DRAW); s.indices = g.createBuffer(); g.bindBuffer(g.ELEMENT_ARRAY_BUFFER, s.indices); g.bufferData(g.ELEMENT_ARRAY_BUFFER, bytes(indices), g.STATIC_DRAW); },
    gg: (id, table, beyond) => { const s = stage(id); if (!s) return; s.ground = picture(s, table, 0, s.g.CLAMP_TO_EDGE); s.beyond = picture(s, beyond, 1, s.g.MIRRORED_REPEAT); },
    gp: (id, size, list) => {
      const s = stage(id); if (!s) return; const g = s.g; s.pictures = g.createTexture(); const levels = Math.log2(size) + 1; g.activeTexture(g.TEXTURE2); g.bindTexture(g.TEXTURE_2D_ARRAY, s.pictures); g.texStorage3D(g.TEXTURE_2D_ARRAY, levels, g.RGBA8, size, size, list.length);
      for (const [k, v] of [[g.TEXTURE_MIN_FILTER, g.LINEAR_MIPMAP_LINEAR], [g.TEXTURE_WRAP_S, g.CLAMP_TO_EDGE], [g.TEXTURE_WRAP_T, g.CLAMP_TO_EDGE]]) g.texParameteri(g.TEXTURE_2D_ARRAY, k, v);
      list.forEach((what, layer) => {
        const put = image => { g.activeTexture(g.TEXTURE2); g.bindTexture(g.TEXTURE_2D_ARRAY, s.pictures); g.pixelStorei(g.UNPACK_PREMULTIPLY_ALPHA_WEBGL, !!image); g.texSubImage3D(g.TEXTURE_2D_ARRAY, 0, 0, 0, layer, size, size, 1, g.RGBA, g.UNSIGNED_BYTE, image || pixels(what[2])); g.pixelStorei(g.UNPACK_PREMULTIPLY_ALPHA_WEBGL, false); g.generateMipmap(g.TEXTURE_2D_ARRAY); again(s); };
        Array.isArray(what) ? put() : whenReady(what, p => { const c = document.createElement('canvas'); c.width = c.height = size; c.getContext('2d').drawImage(p.image, 0, 0, size, size); put(c); });
      });
    },
    gd: (id, numbers, ground, models, sprites) => {
      const s = stage(id); if (!s) return; const g = s.g, floats = t => new Float32Array(bytes(t).buffer);
      let floor = s.floor; if (!floor) { floor = s.floor = mesh(s, ...ground); floor.vao = floor.array(s.one); }
      const parts = models.map(([first, count, vertex, n, same, data]) => {
        const m = mesh(s, first, count, vertex);
        if (data) {
          const now = floats(data), all = new Float32Array(16 * n); all.set(m.all.subarray(0, 16 * same)); all.set(now, 16 * same); m.all = all;
          g.bindBuffer(g.ARRAY_BUFFER, m.buffer);
          if (n > m.room) { m.room = Math.ceil(n * 1.5) + 4; g.bufferData(g.ARRAY_BUFFER, m.room * 64, g.DYNAMIC_DRAW); g.bufferSubData(g.ARRAY_BUFFER, 0, all); } else g.bufferSubData(g.ARRAY_BUFFER, 64 * same, now);
        } else if (m.all.length > 16 * n) m.all = m.all.slice(0, 16 * n);
        return [m, n];
      });
      s.last = { numbers: floats(numbers), ground: floor, models: parts, sprites: floats(sprites) };
      show(s);
    },
    gx: id => { const s = find(id)?.stage; if (s) { s.gone = true; s.last = null; s.g.getExtension('WEBGL_lose_context')?.loseContext(); } }
  };
}
