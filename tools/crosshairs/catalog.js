/* Crosshair Studio core: model, sanitizer, SVG renderer, 100 handmade + generated presets (18 categories), share codes.
   Shared by the app window, the overlay window and the main process. */
(function (root, factory) {
  const XH = factory();
  if (typeof module === 'object' && module.exports) module.exports = XH; else root.XH = XH;
})(typeof self !== 'undefined' ? self : this, function () {
'use strict';
const clone = o => JSON.parse(JSON.stringify(o));
const esc = s => String(s).replace(/[&<>"']/g, ch => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[ch]));
const r2 = n => Math.round(n * 1000) / 1000;
const fmtN = n => String(Math.round(n * 100) / 100);
const isHex = v => typeof v === 'string' && /^#[0-9a-fA-F]{6}$/.test(v);
const cleanName = v => String(v == null ? '' : v).replace(/[\u0000-\u001f\u007f]/g, '').replace(/\s+/g, ' ').trim().slice(0, 40);
const newId = () => 'c' + Date.now().toString(36) + Math.random().toString(36).slice(2, 7);
const getP = (o, p) => p.split('.').reduce((a, k) => (a == null ? a : a[k]), o);
const setP = (o, p, v) => { const ks = p.split('.'); const last = ks.pop(); ks.reduce((a, k) => a[k], o)[last] = v; };
const lsGet = k => { try { const v = localStorage.getItem(k); return v ? JSON.parse(v) : null; } catch (e) { return null; } };
const lsSet = (k, v) => { try { localStorage.setItem(k, JSON.stringify(v)); return true; } catch (e) { return false; } };

/* ================= crosshair model ================= */
const BASE = {
  color: '#3dff7a', opacity: 1, scale: 1, rotation: 0,
  lines:   { on: true, len: 7, thick: 2, gap: 4, top: true, right: true, bottom: true, left: true, round: false, rotation: 0, color: null, opacity: 1 },
  dot:     { on: false, size: 2, shape: 'circle', color: null, opacity: 1 },
  ring:    { on: false, radius: 12, thick: 1.5, segments: 0, gap: 0, rotation: 0, color: null, opacity: 1 },
  extra:   { type: 'none', size: 6, thick: 1.5, offset: 8, count: 3, spacing: 4, color: null, opacity: 1 },
  outline: { on: true, thick: 1, color: '#000000', opacity: 1 },
  glow:    { on: false, size: 4, color: null, opacity: 0.8 },
  anim:    { type: 'none', speed: 0.5, amount: 50 }
};
const EXTRA_TYPES = ['none', 'chevron', 'brackets', 'box', 'diamond', 'triangle', 'ticks', 'arcs', 'dots', 'star', 'heart', 'sparkle', 'petals'];
const ANIM_TYPES = ['none', 'rgb', 'pulse', 'breathe', 'spin', 'flare', 'blink', 'wobble', 'heartbeat', 'strobe', 'glitch', 'vortex'];
const ANIM_LABEL = { none: 'None', rgb: 'RGB cycle', pulse: 'Pulse', breathe: 'Breathe', spin: 'Spin', flare: 'Flare', blink: 'Blink', wobble: 'Wobble', heartbeat: 'Heartbeat', strobe: 'Strobe', glitch: 'Glitch', vortex: 'Vortex' };
const EXTRA_LABEL = { none: 'None', chevron: 'Chevron', brackets: 'Brackets', box: 'Box', diamond: 'Diamond', triangle: 'Triangle', ticks: 'Drop ticks', arcs: 'Arcs', dots: 'Dot ring', star: 'Star', heart: 'Heart', sparkle: 'Sparkle', petals: 'Petals' };
const SCHEMA = {
  color: ['c'], opacity: ['n', 0.05, 1], scale: ['n', 0.25, 6], rotation: ['n', -360, 360],
  lines: { on: ['b'], len: ['n', 0, 60], thick: ['n', 0.5, 12], gap: ['n', -10, 40], top: ['b'], right: ['b'], bottom: ['b'], left: ['b'], round: ['b'], rotation: ['n', -360, 360], color: ['c?'], opacity: ['n', 0, 1] },
  dot: { on: ['b'], size: ['n', 0.5, 20], shape: ['e', ['circle', 'square', 'diamond']], color: ['c?'], opacity: ['n', 0, 1] },
  ring: { on: ['b'], radius: ['n', 1, 60], thick: ['n', 0.5, 10], segments: ['i', 0, 32], gap: ['n', 0, 120], rotation: ['n', -360, 360], color: ['c?'], opacity: ['n', 0, 1] },
  extra: { type: ['e', EXTRA_TYPES], size: ['n', 0.5, 170], thick: ['n', 0.5, 8], offset: ['n', -10, 60], count: ['i', 1, 16], spacing: ['n', 0.5, 20], color: ['c?'], opacity: ['n', 0, 1] },
  outline: { on: ['b'], thick: ['n', 0.5, 6], color: ['c'], opacity: ['n', 0, 1] },
  glow: { on: ['b'], size: ['n', 0.5, 20], color: ['c?'], opacity: ['n', 0.05, 1] },
  anim: { type: ['e', ANIM_TYPES], speed: ['n', 0.05, 4], amount: ['n', 0, 100] }
};
function sanitizeNode(schema, input, base) {
  const out = {};
  for (const k of Object.keys(schema)) {
    const s = schema[k], v = input ? input[k] : undefined, d = base[k];
    if (!Array.isArray(s)) { out[k] = sanitizeNode(s, (v && typeof v === 'object') ? v : null, d); continue; }
    const t = s[0];
    if (t === 'b') out[k] = typeof v === 'boolean' ? v : d;
    else if (t === 'n' || t === 'i') {
      let n = (typeof v === 'number' && isFinite(v)) ? v : d;
      n = Math.min(s[2], Math.max(s[1], n));
      out[k] = t === 'i' ? Math.round(n) : r2(n);
    }
    else if (t === 'c') out[k] = isHex(v) ? v.toLowerCase() : d;
    else if (t === 'c?') out[k] = v === null ? null : (isHex(v) ? v.toLowerCase() : d);
    else if (t === 'e') out[k] = s[1].includes(v) ? v : d;
  }
  return out;
}
const sanitize = input => sanitizeNode(SCHEMA, (input && typeof input === 'object') ? input : null, BASE);
function deepMerge(base, over) {
  const o = clone(base);
  for (const k in over) {
    if (over[k] && typeof over[k] === 'object' && !Array.isArray(over[k]) && o[k] && typeof o[k] === 'object') o[k] = deepMerge(o[k], over[k]);
    else o[k] = over[k];
  }
  return o;
}
function diff(c, b) {
  const o = {};
  for (const k in c) {
    if (c[k] && typeof c[k] === 'object') { const d = diff(c[k], (b && b[k]) || {}); if (Object.keys(d).length) o[k] = d; }
    else if (!b || c[k] !== b[k]) o[k] = c[k];
  }
  return o;
}

/* ================= renderer (SVG) ================= */
let UID = 0;
const DEG = Math.PI / 180;
const pt = (r, a) => [r2(r * Math.sin(a * DEG)), r2(-r * Math.cos(a * DEG))];
function arcD(r, a0, a1) {
  const [x0, y0] = pt(r, a0), [x1, y1] = pt(r, a1);
  return `M${x0} ${y0}A${r2(r)} ${r2(r)} 0 ${(a1 - a0) > 180 ? 1 : 0} 1 ${x1} ${y1}`;
}
function extent(c, spread) {
  const o = c.outline.on ? c.outline.thick : 0;
  let R = 1;
  const L = c.lines;
  if (L.on && L.len > 0 && (L.top || L.right || L.bottom || L.left)) R = Math.max(R, Math.hypot(L.thick / 2 + o, Math.max(0, L.gap + spread + L.len) + o + 0.5));
  if (c.dot.on) R = Math.max(R, (c.dot.size / 2 + o) * (c.dot.shape === 'circle' ? 1 : Math.SQRT2));
  if (c.ring.on) R = Math.max(R, c.ring.radius + c.ring.thick / 2 + o);
  const e = c.extra;
  if (e.type !== 'none') {
    let r = 0;
    switch (e.type) {
      case 'chevron': r = Math.hypot(e.size, Math.abs(e.offset) + e.size) + e.thick * 1.5 + o; break;
      case 'brackets': case 'box': r = (e.offset + e.thick + o) * Math.SQRT2; break;
      case 'diamond': r = e.offset + e.thick * 1.5 + o * 1.5; break;
      case 'triangle': r = e.offset + e.thick * 2 + o * 2; break;
      case 'ticks': r = Math.hypot(e.size / 2 + e.thick, Math.abs(e.offset) + (e.count - 1) * e.spacing) + e.thick + o; break;
      case 'arcs': r = e.offset + e.thick / 2 + o; break;
      case 'dots': r = e.offset + e.size / 2 + o; break;
      case 'star': case 'sparkle': r = e.offset + e.size + o * 1.6; break;
      case 'heart': r = e.offset + e.size * 0.68 + o * 1.6; break;
      case 'petals': r = e.offset + e.size + o * 1.6; break;
    }
    R = Math.max(R, r);
  }
  return R;
}
function layout(c, spread = 0) {
  const s = c.scale;
  const a = c.anim || BASE.anim;
  const glowPad = (c.glow.on ? c.glow.size * 1.5 : 0) + (a.type === 'flare' ? (2 + a.amount / 100 * 8) * 2.2 : 0);
  const grow = (a.type === 'pulse' || a.type === 'heartbeat') ? 1 + a.amount / 200 : 1;
  const jit = a.type === 'glitch' ? Math.ceil(0.5 + a.amount / 100 * 2.5) : 0;
  const ref = (c.lines.on && c.lines.len > 0) ? c.lines.thick : (c.dot.on ? c.dot.size : 2);
  const odd = Math.round(ref * s) % 2 === 1;
  const W = 2 * Math.ceil(extent(c, spread) * s * grow + glowPad + jit + 1) + (odd ? 1 : 0);
  return { W, odd, s };
}
function gridSVG(W, zoom) {
  const h = W / 2, sw = r2(1 / zoom);
  let d = '';
  for (let i = 1; i < W; i++) { const p = r2(-h + i); d += `M${p} ${-h}V${h}M${-h} ${p}H${h}`; }
  return `<path d="${d}" fill="none" stroke="rgba(140,150,160,.28)" stroke-width="${sw}"/>` +
    `<path d="M0 ${-h}V${h}M${-h} 0H${h}" fill="none" stroke="rgba(255,91,56,.55)" stroke-width="${sw}" stroke-dasharray="${r2(3 / zoom)} ${r2(3 / zoom)}"/>` +
    `<rect x="${-h}" y="${-h}" width="${W}" height="${W}" fill="none" stroke="rgba(140,150,160,.5)" stroke-width="${sw}"/>`;
}
// An RGB cycle has nothing to rotate on white or grey, so those start from red.
function animBase(c) {
  if (!c.anim || (c.anim.type !== 'rgb' && c.anim.type !== 'vortex')) return c;
  const n = parseInt(c.color.slice(1), 16), r = n >> 16, g = (n >> 8) & 255, b = n & 255;
  return (Math.max(r, g, b) - Math.min(r, g, b) < 48) ? Object.assign({}, c, { color: '#ff3347' }) : c;
}
function animVars(c) {
  const a = c.anim, amt = a.amount / 100;
  return `--xd:${r2(1 / a.speed)}s;--xs:${r2(1 + amt / 2)};--xs2:${r2(1 + amt * 0.3)};--xo:${r2(a.type === 'blink' ? 1 - amt * 0.9 : 1 - amt * 0.85)};--xf:${r2(2 + amt * 8)}px;--xc:${c.color};--xw:${r2(4 + amt * 36)}deg;--xb:${r2(1 + amt * 1.6)};--xj:${r2(0.5 + amt * 2.5)}px`;
}
// Filled shapes, drawn pointing up (−y) around their own origin.
const SHAPE_PATH = {
  star: R => { let d = ''; for (let k = 0; k < 10; k++) { const [x, y] = pt(k % 2 ? R * 0.45 : R, k * 36); d += (k ? 'L' : 'M') + x + ' ' + y; } return d + 'Z'; },
  sparkle: R => { const c = r2(R * 0.13), r = r2(R); return `M0 ${-r}Q${c} ${-c} ${r} 0Q${c} ${c} 0 ${r}Q${-c} ${c} ${-r} 0Q${-c} ${-c} 0 ${-r}Z`; },
  heart: S => { const s = S / 2, f = v => r2(v * s); return `M0 ${f(0.95)}C${f(-0.35)} ${f(0.62)} ${f(-1.25)} ${f(0.05)} ${f(-1.02)} ${f(-0.55)}C${f(-0.8)} ${f(-1.12)} ${f(-0.12)} ${f(-1.08)} 0 ${f(-0.5)}C${f(0.12)} ${f(-1.08)} ${f(0.8)} ${f(-1.12)} ${f(1.02)} ${f(-0.55)}C${f(1.25)} ${f(0.05)} ${f(0.35)} ${f(0.62)} 0 ${f(0.95)}Z`; },
  petals: L => { const w = L * 0.42, f = r2; return `M0 0C${f(w)} ${f(-L * 0.3)} ${f(w * 0.95)} ${f(-L * 0.86)} ${f(w * 0.3)} ${f(-L)}L0 ${f(-L * 0.84)}L${f(-w * 0.3)} ${f(-L)}C${f(-w * 0.95)} ${f(-L * 0.86)} ${f(-w)} ${f(-L * 0.3)} 0 0Z`; }
};
function renderSVG(c, opt = {}) {
  c = animBase(c);
  const zoom = opt.zoom || 1, spread = opt.spread || 0;
  const { W, odd, s } = layout(c, spread), h = W / 2;
  const uid = 'xh' + (++UID);
  const o = c.outline.on ? c.outline.thick : 0, OC = c.outline.color;
  const col = el => el.color || c.color;
  const O = [], F = [];

  // lines
  const L = c.lines;
  if (L.on && L.len > 0) {
    const g = L.gap + spread + (odd ? 0.5 / s : 0), t = L.thick, len = L.len;
    const tot = (((L.rotation + c.rotation) % 90) + 90) % 90;
    const crisp = (tot === 0 && !L.round && s === Math.round(s)) ? ' shape-rendering="crispEdges"' : '';
    let fa = '', oa = '';
    for (const [k, a] of [['top', 0], ['right', 90], ['bottom', 180], ['left', 270]]) {
      if (!L[k]) continue;
      const tr = `rotate(${r2(a + L.rotation)})`;
      fa += `<g transform="${tr}"><g class="kick"><rect x="${r2(-t / 2)}" y="${r2(-(g + len))}" width="${r2(t)}" height="${r2(len)}"${L.round ? ` rx="${r2(t / 2)}"` : ''}${crisp}/></g></g>`;
      if (o) oa += `<g transform="${tr}"><g class="kick"><rect x="${r2(-t / 2 - o)}" y="${r2(-(g + len) - o)}" width="${r2(t + 2 * o)}" height="${r2(len + 2 * o)}"${L.round ? ` rx="${r2(t / 2 + o)}"` : ''}${crisp}/></g></g>`;
    }
    if (fa) { F.push(`<g fill="${col(L)}" opacity="${L.opacity}">${fa}</g>`); if (oa) O.push(`<g fill="${OC}">${oa}</g>`); }
  }

  // center dot
  const D = c.dot;
  if (D.on) {
    const r = D.size / 2;
    const sh = grow => {
      if (D.shape === 'circle') return `<circle r="${r2(r + grow)}"/>`;
      const hs = D.shape === 'square' ? r + grow : r / Math.SQRT2 + grow;
      return `<rect x="${r2(-hs)}" y="${r2(-hs)}" width="${r2(2 * hs)}" height="${r2(2 * hs)}"${D.shape === 'diamond' ? ' transform="rotate(45)"' : ''}/>`;
    };
    F.push(`<g fill="${col(D)}" opacity="${D.opacity}">${sh(0)}</g>`);
    if (o) O.push(`<g fill="${OC}">${sh(o)}</g>`);
  }

  // circle
  const G = c.ring;
  if (G.on) {
    const rr = G.radius, sw = G.thick;
    if (G.segments === 0 || G.gap <= 0) {
      F.push(`<circle r="${r2(rr)}" fill="none" stroke="${col(G)}" stroke-width="${r2(sw)}" opacity="${G.opacity}"/>`);
      if (o) O.push(`<circle r="${r2(rr)}" fill="none" stroke="${OC}" stroke-width="${r2(sw + 2 * o)}"/>`);
    } else {
      const n = G.segments, step = 360 / n, gp = Math.min(G.gap, step - 2), ext = o / rr / DEG;
      let fd = '', od = '', fullOutline = false;
      for (let i = 0; i < n; i++) {
        const a0 = G.rotation + i * step + gp / 2, a1 = G.rotation + (i + 1) * step - gp / 2;
        fd += arcD(rr, a0, a1);
        if (o) { if ((a1 - a0) + 2 * ext >= 359.5) fullOutline = true; else od += arcD(rr, a0 - ext, a1 + ext); }
      }
      F.push(`<path d="${fd}" fill="none" stroke="${col(G)}" stroke-width="${r2(sw)}" opacity="${G.opacity}"/>`);
      if (o) O.push(fullOutline ? `<circle r="${r2(rr)}" fill="none" stroke="${OC}" stroke-width="${r2(sw + 2 * o)}"/>` : `<path d="${od}" fill="none" stroke="${OC}" stroke-width="${r2(sw + 2 * o)}"/>`);
    }
  }

  // extra shape
  const E = c.extra;
  if (E.type !== 'none') {
    const t = E.thick, d = E.offset, sz = E.size, ec = col(E);
    const sa = (w, color, cap) => `fill="none" stroke="${color}" stroke-width="${r2(w)}" stroke-linejoin="miter" stroke-miterlimit="10" stroke-linecap="${cap}"`;
    let path = '', opath = null, cap = 'square', dots = null, fill = null;
    switch (E.type) {
      case 'chevron': path = `M${r2(-sz)} ${r2(d + sz)}L0 ${r2(d)}L${r2(sz)} ${r2(d + sz)}`; break;
      case 'brackets': { const a = r2(d), b = r2(d - sz); path = `M${-a} ${-b}L${-a} ${-a}L${-b} ${-a}M${b} ${-a}L${a} ${-a}L${a} ${-b}M${a} ${b}L${a} ${a}L${b} ${a}M${-b} ${a}L${-a} ${a}L${-a} ${b}`; break; }
      case 'box': { const a = r2(d); path = `M${-a} ${-a}H${a}V${a}H${-a}Z`; break; }
      case 'diamond': { const a = r2(d); path = `M0 ${-a}L${a} 0L0 ${a}L${-a} 0Z`; break; }
      case 'triangle': { const p = [0, 120, 240].map(a => pt(d, a)); path = `M${p[0][0]} ${p[0][1]}L${p[1][0]} ${p[1][1]}L${p[2][0]} ${p[2][1]}Z`; break; }
      case 'ticks': for (let i = 0; i < E.count; i++) { const y = r2(d + i * E.spacing), hw = r2(sz / 2 * (1 - i * 0.5 / E.count)); path += `M${-hw} ${y}H${hw}`; } break;
      case 'arcs': {
        cap = 'butt'; const n = E.count, rr = Math.max(d, 0.5), ext = o / rr / DEG; let p2 = '';
        for (let i = 0; i < n; i++) { const cen = 90 + i * 360 / n, a0 = cen - sz / 2, a1 = cen + sz / 2; path += arcD(rr, a0, a1); if (o) p2 += arcD(rr, a0 - ext, a1 + ext); }
        opath = p2; break;
      }
      case 'dots': dots = []; for (let i = 0; i < E.count; i++) dots.push(pt(d, i * 360 / E.count)); break;
      case 'star': case 'heart': case 'sparkle': case 'petals': {
        const sh = SHAPE_PATH[E.type](sz), n = d <= 0 && E.type !== 'petals' ? 1 : E.count;
        fill = []; for (let i = 0; i < n; i++) fill.push(`<path transform="rotate(${r2(i * 360 / n)}) translate(0 ${r2(-d)})" d="${sh}"/>`);
        fill = fill.join(''); break;
      }
    }
    if (fill) {
      F.push(`<g fill="${ec}" opacity="${E.opacity}">${fill}</g>`);
      if (o) O.push(`<g fill="${OC}" stroke="${OC}" stroke-width="${r2(2 * o)}" stroke-linejoin="round">${fill}</g>`);
    } else if (dots) {
      F.push(`<g fill="${ec}" opacity="${E.opacity}">${dots.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="${r2(sz / 2)}"/>`).join('')}</g>`);
      if (o) O.push(`<g fill="${OC}">${dots.map(([x, y]) => `<circle cx="${x}" cy="${y}" r="${r2(sz / 2 + o)}"/>`).join('')}</g>`);
    } else if (path) {
      F.push(`<path d="${path}" ${sa(t, ec, cap)} opacity="${E.opacity}"/>`);
      if (o) O.push(`<path d="${opath || path}" ${sa(t + 2 * o, OC, cap)}/>`);
    }
  }

  let defs = '', filt = '';
  if (c.glow.on) {
    const gc = c.glow.color || c.color;
    defs = `<defs><filter id="${uid}" filterUnits="userSpaceOnUse" x="${-h}" y="${-h}" width="${W}" height="${W}" color-interpolation-filters="sRGB"><feGaussianBlur in="SourceAlpha" stdDeviation="${r2(c.glow.size / 2)}" result="b"/><feFlood flood-color="${gc}" flood-opacity="${c.glow.opacity}"/><feComposite in2="b" operator="in" result="g"/><feMerge><feMergeNode in="g"/><feMergeNode in="g"/><feMergeNode in="SourceGraphic"/></feMerge></filter></defs>`;
    filt = ` filter="url(#${uid})"`;
  }
  const grid = opt.grid ? gridSVG(W, zoom) : '';
  const a11y = opt.label ? ` role="img" aria-label="${esc(opt.label)}"` : ' aria-hidden="true" focusable="false"';
  const anim = c.anim && c.anim.type !== 'none' && opt.animate !== false ? ` data-anim="${c.anim.type}" style="${animVars(c)}"` : '';
  return `<svg xmlns="http://www.w3.org/2000/svg" class="xh" width="${r2(W * zoom)}" height="${r2(W * zoom)}" viewBox="${-h} ${-h} ${W} ${W}"${a11y}${anim}>${defs}${grid}<g class="xa"><g${filt}><g transform="scale(${s}) rotate(${r2(c.rotation)})" opacity="${c.opacity}"><g opacity="${c.outline.opacity}">${O.join('')}</g>${F.join('')}</g></g></g></svg>`;
}
function features(c) {
  const f = [], L = c.lines;
  const n = ['top', 'right', 'bottom', 'left'].filter(k => L[k]).length;
  if (L.on && n && L.len > 0) f.push(`${n} line${n > 1 ? 's' : ''} ${fmtN(L.len)}px, gap ${fmtN(L.gap)}`);
  if (c.dot.on) f.push(`${c.dot.shape} dot ${fmtN(c.dot.size)}px`);
  if (c.ring.on) f.push(`${c.ring.segments > 0 && c.ring.gap > 0 ? c.ring.segments + '-part ' : ''}circle r${fmtN(c.ring.radius)}`);
  if (c.extra.type !== 'none') f.push(EXTRA_LABEL[c.extra.type].toLowerCase());
  if (c.outline.on) f.push(`${fmtN(c.outline.thick)}px outline`);
  if (c.glow.on) f.push('glow');
  if (c.anim && c.anim.type !== 'none') f.push(ANIM_LABEL[c.anim.type].toLowerCase() + ' ' + fmtN(c.anim.speed) + '/s');
  return f;
}
function thumbZoom(W, box = 104) { return Math.max(1, Math.min(4, Math.floor(box / W * 2) / 2)); }

/* ================= 100 presets ================= */
const Gc = '#3dff7a', Cc = '#00e5ff', Yc = '#ffe600', Mc = '#ff3df2', Rc = '#ff3347', Wc = '#ffffff', Oc = '#ff9a1f', Lc = '#b6ff1a', Pc = '#ff7ad9', Vc = '#a87bff', Bc = '#3aa0ff', Kc = '#000000', Ic = '#bfeeff';
const NOL = { on: false };
const PRESET_SRC = [
  ['Classic', [
    ['Standard Issue', { color: Gc }],
    ['Tight Cross', { color: Cc, lines: { len: 5, gap: 2 } }],
    ['Long Cross', { color: Yc, lines: { len: 12, gap: 5 } }],
    ['Heavy Cross', { color: Wc, lines: { len: 8, thick: 4, gap: 4 } }],
    ['Hairline', { color: Gc, lines: { len: 9, thick: 1, gap: 3 } }],
    ['Closed Plus', { color: Rc, lines: { len: 7, gap: 0 } }],
    ['Cross & Dot', { color: Cc, lines: { len: 6, gap: 4 }, dot: { on: true, size: 2 } }],
    ['T-Bar', { color: Gc, lines: { top: false, len: 8, gap: 3 } }],
    ['Rounded Cross', { color: Oc, lines: { len: 8, thick: 3, gap: 4, round: true } }],
    ['Saltire', { color: Mc, lines: { len: 8, gap: 4, rotation: 45 } }]
  ]],
  ['Dot', [
    ['Pinpoint', { color: Gc, lines: NOL, dot: { on: true, size: 3 } }],
    ['Big Dot', { color: Yc, lines: NOL, dot: { on: true, size: 6 } }],
    ['Square Dot', { color: Cc, lines: NOL, dot: { on: true, size: 4, shape: 'square' } }],
    ['Diamond Dot', { color: Mc, lines: NOL, dot: { on: true, size: 6, shape: 'diamond' } }],
    ['Micro Dot', { color: Wc, lines: NOL, dot: { on: true, size: 2 } }],
    ['Hollow Dot', { color: Gc, lines: NOL, ring: { on: true, radius: 3, thick: 1.5 } }],
    ['Dot in Ring', { color: Rc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 6, thick: 1 } }],
    ['Glow Dot', { color: Cc, lines: NOL, dot: { on: true, size: 4 }, glow: { on: true, size: 5 } }],
    ['Halo Dot', { color: Pc, lines: NOL, dot: { on: true, size: 3 }, ring: { on: true, radius: 5, thick: 1, opacity: 0.5 } }],
    ['Quad Dots', { color: Lc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'dots', count: 4, offset: 5, size: 2 } }]
  ]],
  ['Circle', [
    ['Ring Sight', { color: Gc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 10 } }],
    ['Big Ring', { color: Cc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 16, thick: 2 } }],
    ['Ring Cross', { color: Wc, lines: { len: 6, gap: 11 }, ring: { on: true, radius: 10 } }],
    ['Inner Cross Ring', { color: Yc, lines: { len: 6, gap: 3 }, ring: { on: true, radius: 12 } }],
    ['Quarter Ring', { color: Mc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 11, segments: 4, gap: 30 } }],
    ['Split Ring', { color: Rc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 10, segments: 2, gap: 40 } }],
    ['Horseshoe', { color: Oc, lines: NOL, dot: { on: true, size: 3 }, ring: { on: true, radius: 9, thick: 2, segments: 1, gap: 70, rotation: 180 } }],
    ['Tri Ring', { color: Cc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 10, segments: 3, gap: 30 } }],
    ['Dashed Ring', { color: Lc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 12, segments: 12, gap: 12 } }],
    ['Thin Ring Plus', { color: Wc, lines: { len: 4, thick: 1, gap: 2 }, ring: { on: true, radius: 14, thick: 1 } }]
  ]],
  ['Precision', [
    ['Needle', { color: Rc, lines: { len: 14, thick: 1, gap: 1 } }],
    ['Sniper Post', { color: Rc, lines: { top: false, len: 12, thick: 1.5, gap: 2 }, dot: { on: true, size: 1.5 } }],
    ['Mil-Dot', { color: Wc, lines: { len: 18, thick: 1, gap: 0 }, extra: { type: 'dots', count: 4, offset: 9, size: 2.5 } }],
    ['Rangefinder', { color: Yc, lines: { top: false, len: 10, thick: 1, gap: 2 }, extra: { type: 'ticks', count: 4, size: 8, offset: 6, spacing: 4, thick: 1 } }],
    ['Fine Point', { color: Cc, lines: { len: 5, thick: 1, gap: 2 }, dot: { on: true, size: 1 } }],
    ['Long Posts', { color: Wc, lines: { len: 16, thick: 3, gap: 9 }, dot: { on: true, size: 1.5 } }],
    ['Laser', { color: Rc, lines: NOL, dot: { on: true, size: 2 }, glow: { on: true, size: 6 } }],
    ['Pin Cross', { color: Gc, lines: { len: 3, thick: 1, gap: 1 }, ring: { on: true, radius: 8, thick: 1, opacity: 0.6 } }],
    ['Three Post', { color: Oc, lines: { top: false, len: 12, gap: 3 } }],
    ['Dot Grid', { color: Cc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'dots', count: 8, offset: 6, size: 1.5 } }]
  ]],
  ['Spread', [
    ['Scatter Ring', { color: Oc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 18, segments: 8, gap: 20 } }],
    ['Wide Brackets', { color: Gc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'brackets', size: 5, offset: 14, thick: 2 } }],
    ['Pellet Spread', { color: Yc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'dots', count: 8, offset: 12, size: 2.5 } }],
    ['Buckshot', { color: Rc, lines: NOL, dot: { on: true, size: 3 }, extra: { type: 'dots', count: 6, offset: 9, size: 3 } }],
    ['Wide Open', { color: Cc, lines: { len: 6, gap: 14 }, dot: { on: true, size: 2 } }],
    ['Bracket Box', { color: Wc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'brackets', size: 6, offset: 10, thick: 1.5 } }],
    ['Spread Arcs', { color: Mc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'arcs', count: 2, size: 60, offset: 14, thick: 2 } }],
    ['Choke', { color: Lc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'arcs', count: 4, size: 40, offset: 12, thick: 2 } }],
    ['Wide Ring', { color: Pc, lines: NOL, dot: { on: true, size: 3 }, ring: { on: true, radius: 20, thick: 2 } }],
    ['Slug', { color: Oc, lines: { len: 4, thick: 1.5, gap: 2 }, ring: { on: true, radius: 12, segments: 4, gap: 50, rotation: 45 } }]
  ]],
  ['Tactical', [
    ['Chevron', { color: Oc, lines: NOL, extra: { type: 'chevron', size: 6, offset: 0, thick: 2 } }],
    ['Chevron Dot', { color: Gc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'chevron', size: 5, offset: 3, thick: 2 } }],
    ['Holo Chevron', { color: Rc, lines: NOL, ring: { on: true, radius: 12 }, extra: { type: 'chevron', size: 5, offset: 0, thick: 1.5 }, glow: { on: true, size: 3, opacity: 0.6 } }],
    ['Tri-Post Dot', { color: Yc, lines: { top: false, len: 8, gap: 3 }, dot: { on: true, size: 2 } }],
    ['Delta', { color: Cc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'triangle', offset: 6, thick: 1.5 } }],
    ['Bracket Cross', { color: Wc, lines: { len: 4, gap: 3 }, extra: { type: 'brackets', size: 4, offset: 9, thick: 1.5 } }],
    ['Drop Ticks', { color: Gc, lines: { top: false, len: 8, thick: 1.5, gap: 3 }, extra: { type: 'ticks', count: 3, size: 6, offset: 14, spacing: 4, thick: 1.5 } }],
    ['Horseshoe Chevron', { color: Rc, lines: NOL, ring: { on: true, radius: 10, segments: 1, gap: 60 }, extra: { type: 'chevron', size: 4, offset: 0, thick: 1.5 } }],
    ['Inverted T', { color: Cc, lines: { bottom: false, len: 8, gap: 3 } }],
    ['Sentinel', { color: Lc, lines: { len: 5, gap: 6 }, ring: { on: true, radius: 4, thick: 1 } }]
  ]],
  ['Neon', [
    ['Neon Cross', { color: Gc, glow: { on: true, size: 5 } }],
    ['Cyan Pulse', { color: Cc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 8, thick: 2 }, glow: { on: true, size: 6 } }],
    ['Magenta Cross', { color: Mc, lines: { len: 8, gap: 3, round: true }, glow: { on: true, size: 5 } }],
    ['Plasma Ring', { color: Vc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 11, thick: 2, segments: 6, gap: 20 }, glow: { on: true, size: 5 } }],
    ['Ember', { color: Oc, lines: { len: 4, gap: 5 }, dot: { on: true, size: 3 }, glow: { on: true, size: 6 } }],
    ['Ice X', { color: Ic, lines: { len: 7, gap: 3, rotation: 45 }, dot: { on: true, size: 2 }, glow: { on: true, size: 5, color: Cc } }],
    ['Synthwave', { color: Pc, lines: NOL, ring: { on: true, radius: 13 }, extra: { type: 'chevron', size: 6, offset: 0, thick: 2 }, glow: { on: true, size: 5, color: Vc } }],
    ['Toxic', { color: Lc, lines: { len: 6, gap: 2 }, extra: { type: 'brackets', size: 4, offset: 11, thick: 1.5 }, glow: { on: true, size: 5 } }],
    ['Electric', { color: Bc, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'diamond', offset: 8, thick: 1.5 }, glow: { on: true, size: 5 } }],
    ['Solar', { color: Yc, lines: NOL, dot: { on: true, size: 3 }, ring: { on: true, radius: 10, thick: 2.5, segments: 12, gap: 15 }, glow: { on: true, size: 5, color: Oc } }]
  ]],
  ['Geometric', [
    ['Box', { color: Gc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'box', offset: 6, thick: 1.5 } }],
    ['Diamond', { color: Cc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'diamond', offset: 7, thick: 1.5 } }],
    ['Triangle', { color: Yc, lines: NOL, dot: { on: true, size: 1.5 }, extra: { type: 'triangle', offset: 7, thick: 1.5 } }],
    ['Box Cross', { color: Wc, lines: { len: 5, gap: 9 }, extra: { type: 'box', offset: 6, thick: 1.5 } }],
    ['Diamond Cross', { color: Mc, lines: { len: 4, gap: 2, thick: 1.5 }, extra: { type: 'diamond', offset: 9, thick: 1.5 } }],
    ['Square Ring', { color: Oc, lines: NOL, ring: { on: true, radius: 4, thick: 1.5 }, extra: { type: 'box', offset: 10, thick: 2 } }],
    ['Target Box', { color: Rc, lines: NOL, dot: { on: true, size: 1.5 }, ring: { on: true, radius: 4, thick: 1 }, extra: { type: 'brackets', size: 4, offset: 9, thick: 1.5 } }],
    ['Hex Dots', { color: Lc, lines: NOL, dot: { on: true, size: 2 }, ring: { on: true, radius: 11, thick: 1 }, extra: { type: 'dots', count: 6, offset: 7, size: 1.5 } }],
    ['Compass', { color: Yc, lines: { len: 8, thick: 1.5, gap: 2 }, extra: { type: 'diamond', offset: 5, thick: 1.5 } }],
    ['Prism', { color: Vc, rotation: 180, lines: NOL, dot: { on: true, size: 2 }, extra: { type: 'triangle', offset: 9, thick: 2 } }]
  ]],
  ['Minimal', [
    ['Ghost', { color: Wc, opacity: 0.7, lines: { len: 6, thick: 1, gap: 3 }, outline: { on: false } }],
    ['Whisper Dot', { color: Wc, opacity: 0.85, lines: NOL, dot: { on: true, size: 2 }, outline: { on: false } }],
    ['Thin Ring', { color: Gc, lines: NOL, ring: { on: true, radius: 7, thick: 1 }, outline: { on: false } }],
    ['Barely There', { color: Cc, lines: { len: 3, thick: 1, gap: 2 }, outline: { on: false } }],
    ['Four Dots', { color: Wc, lines: NOL, extra: { type: 'dots', count: 4, offset: 3, size: 1.5 }, outline: { on: false } }],
    ['Corners', { color: Gc, lines: NOL, extra: { type: 'brackets', size: 3, offset: 5, thick: 1 }, outline: { on: false } }],
    ['Blackout', { color: Kc, lines: { len: 6, gap: 3 }, dot: { on: true, size: 2 }, outline: { color: Wc } }],
    ['Soft Plus', { color: Pc, opacity: 0.85, lines: { len: 5, gap: 0, round: true }, outline: { on: false } }],
    ['Dot & Hair', { color: Cc, lines: { len: 8, thick: 1, gap: 6 }, dot: { on: true, size: 1.5 }, outline: { on: false } }],
    ['Clean X', { color: Wc, lines: { len: 5, thick: 1, gap: 2, rotation: 45 }, outline: { on: false } }]
  ]],
  ['Wild', [
    ['Lens', { color: Rc, lines: NOL, dot: { on: true, size: 3 }, extra: { type: 'arcs', count: 2, size: 120, offset: 9, thick: 2 } }],
    ['Snowflake', { color: Ic, lines: { len: 8, gap: 2, thick: 1.5 }, extra: { type: 'dots', count: 8, offset: 12, size: 2 } }],
    ['Sunburst', { color: Oc, lines: NOL, dot: { on: true, size: 3 }, ring: { on: true, radius: 7, thick: 3, segments: 16, gap: 10 } }],
    ['Atom', { color: Cc, lines: NOL, dot: { on: true, size: 3 }, extra: { type: 'arcs', count: 3, size: 100, offset: 9, thick: 1.5 } }],
    ['Arcade', { color: Lc, lines: { len: 4, thick: 4, gap: 4 }, outline: { thick: 2 } }],
    ['Shuriken', { color: Wc, lines: { len: 9, thick: 3, gap: 0, rotation: 45, round: true }, ring: { on: true, radius: 3, thick: 1.5, color: Rc } }],
    ['Radar', { color: Lc, lines: { len: 28, thick: 1, gap: 0, opacity: 0.6 }, ring: { on: true, radius: 14, thick: 1 }, dot: { on: true, size: 2 } }],
    ['Arrowhead', { color: Mc, lines: { top: false, left: false, right: false, len: 6, gap: 7 }, extra: { type: 'triangle', offset: 5, thick: 2 } }],
    ['Halo Cross', { color: Yc, lines: { len: 10, thick: 1.5, gap: 2 }, ring: { on: true, radius: 6, thick: 1.5, segments: 4, gap: 40, rotation: 45 } }],
    ['Prismatic', { color: Rc, lines: { len: 7, gap: 4 }, dot: { on: true, size: 2, color: Yc }, ring: { on: true, radius: 13, color: Cc, segments: 4, gap: 40 }, extra: { type: 'brackets', size: 3, offset: 8, thick: 1.5, color: Mc } }]
  ]]
];
// Built-in animated crosshairs (the rest are static).
const PRESET_ANIM = {
  'Neon Cross': { type: 'breathe', speed: 0.5, amount: 45 }, 'Cyan Pulse': { type: 'pulse', speed: 0.8, amount: 40 },
  'Magenta Cross': { type: 'rgb', speed: 0.25, amount: 50 }, 'Plasma Ring': { type: 'spin', speed: 0.25, amount: 50 },
  'Ember': { type: 'flare', speed: 0.6, amount: 40 }, 'Synthwave': { type: 'rgb', speed: 0.3, amount: 50 },
  'Toxic': { type: 'breathe', speed: 0.6, amount: 50 }, 'Solar': { type: 'spin', speed: 0.15, amount: 50 },
  'Atom': { type: 'spin', speed: 0.4, amount: 50 }, 'Radar': { type: 'spin', speed: 0.1, amount: 50 },
  'Prismatic': { type: 'rgb', speed: 0.35, amount: 50 }
};
const OLD_CATS = PRESET_SRC.map(([c]) => c);
// Display order. The first ten have 10 handmade crosshairs each; every category is filled out by the generator.
const CATS = ['Classic', 'Dot', 'Circle', 'Precision', 'Pro', 'Sniper', 'Holo', 'Spread', 'Tactical', 'Neon', 'Retro', 'Sci-Fi', 'Cosmic', 'Elemental', 'Anime', 'Geometric', 'Minimal', 'Wild'];
const PRESETS = [];
PRESET_SRC.forEach(([cat, list]) => list.forEach(([name, o]) => {
  const n = PRESETS.length + 1;
  const src = PRESET_ANIM[name] ? Object.assign({}, o, { anim: PRESET_ANIM[name] }) : o;
  PRESETS.push({ id: 'p' + String(n).padStart(3, '0'), num: String(n).padStart(3, '0'), name, cat, cfg: sanitize(deepMerge(BASE, src)) });
}));
PRESETS.forEach(p => { p.featured = true; });
/* ================= generated catalog ================= */
// 4,900 more crosshairs, built from a fixed seed so every install gets the same set with the same ids
// (g0101 … g5000). Each category has its own recipe; duplicates are re-rolled.
function mulberry32(a) { return function () { a |= 0; a = a + 0x6D2B79F5 | 0; let t = Math.imul(a ^ a >>> 15, 1 | a); t = t + Math.imul(t ^ t >>> 7, 61 | t) ^ t; return ((t ^ t >>> 14) >>> 0) / 4294967296; }; }
const PAL = [
  ['Green', '#3dff7a', 6, ['Venom', 'Viper', 'Jade', 'Emerald', 'Radium', 'Toxic', 'Moss', 'Serpent']],
  ['Lime', '#b6ff1a', 3, ['Volt', 'Acid', 'Zest', 'Slime', 'Hornet']],
  ['Cyan', '#00e5ff', 6, ['Cryo', 'Arctic', 'Tidal', 'Glacier', 'Hydro', 'Polar', 'Sonic']],
  ['Aqua', '#2af5d0', 2, ['Lagoon', 'Reef', 'Tide', 'Siren']],
  ['Blue', '#3aa0ff', 3, ['Cobalt', 'Azure', 'Sapphire', 'Storm', 'Ion']],
  ['Violet', '#a87bff', 3, ['Nebula', 'Amethyst', 'Phantom', 'Ultra', 'Astral']],
  ['Purple', '#c04dff', 2, ['Royal', 'Void', 'Plasma', 'Warlock']],
  ['Magenta', '#ff3df2', 4, ['Synth', 'Vapor', 'Fuchsia', 'Hyper', 'Retro']],
  ['Pink', '#ff7ad9', 3, ['Sakura', 'Candy', 'Bubble', 'Blossom', 'Flamingo']],
  ['Red', '#ff3347', 5, ['Inferno', 'Ruby', 'Ember', 'Rogue', 'Havoc', 'Fury', 'Raptor']],
  ['Crimson', '#e8173a', 2, ['Scarlet', 'Vandal', 'Crimson', 'Reaper']],
  ['Orange', '#ff9a1f', 4, ['Blaze', 'Solar', 'Tiger', 'Magma', 'Phoenix']],
  ['Amber', '#ffc21a', 2, ['Amber', 'Honey', 'Sunset', 'Dune']],
  ['Yellow', '#ffe600', 5, ['Hazard', 'Canary', 'Sun', 'Lightning', 'Wasp']],
  ['White', '#ffffff', 6, ['Ghost', 'Frost', 'Spectre', 'Pearl', 'Chalk', 'Wraith', 'Halo']],
  ['Ice', '#bfeeff', 2, ['Glacial', 'Snow', 'Crystal', 'Blizzard']],
  ['Mint', '#9dffc8', 2, ['Mint', 'Spring', 'Fresh']],
  ['Gold', '#ffd166', 2, ['Gilded', 'Golden', 'Midas', 'Regal']],
  ['Coral', '#ff6f61', 2, ['Coral', 'Peach', 'Salmon']],
  ['Teal', '#14d1b8', 2, ['Teal', 'Marine', 'Abyss']]
];
const PAL_W = PAL.reduce((s, p) => s + p[2], 0);
const NOUNS = {
  Classic: ['Cross', 'Plus', 'Sight', 'Mark', 'Standard', 'Classic', 'Regular', 'Cruciform', 'Iron'],
  Dot: ['Dot', 'Pin', 'Point', 'Pip', 'Bead', 'Pixel', 'Spot', 'Pellet', 'Nib'],
  Circle: ['Ring', 'Halo', 'Orbit', 'Loop', 'Eclipse', 'Disc', 'Corona', 'Hoop', 'Lens'],
  Precision: ['Needle', 'Post', 'Reticle', 'Scope', 'Wire', 'Hair', 'Marksman', 'Zero', 'Pinpoint'],
  Spread: ['Spread', 'Scatter', 'Burst', 'Bloom', 'Cone', 'Spray', 'Flak', 'Blast', 'Pattern'],
  Tactical: ['Chevron', 'Vector', 'Fang', 'Talon', 'Recon', 'Ranger', 'Breach', 'Strike', 'Sentinel'],
  Neon: ['Glow', 'Neon', 'Lumen', 'Beam', 'Flux', 'Aura', 'Shine', 'Spark', 'Arc'],
  Geometric: ['Prism', 'Frame', 'Delta', 'Facet', 'Cube', 'Matrix', 'Polygon', 'Lattice', 'Vertex'],
  Minimal: ['Whisper', 'Trace', 'Hint', 'Mote', 'Fleck', 'Speck', 'Breath', 'Shadow', 'Silk'],
  Wild: ['Storm', 'Chaos', 'Rift', 'Warp', 'Nova', 'Vortex', 'Glitch', 'Hydra', 'Kraken', 'Comet']
};
const ROMAN = ['', ' II', ' III', ' IV', ' V', ' VI', ' VII', ' VIII', ' IX', ' X'];
// Second wave (ids g5001 and up): more names, new categories, new shapes and animations.
const PAL_X = { Sakura: ['Sakura', '#ffb7d5', 0, ['Sakura', 'Blossom']], Lavender: ['Lavender', '#c9a7ff', 0, ['Lavender', 'Lilac']], Rose: ['Rose', '#ff4f7b', 0, ['Rose', 'Valentine']], Black: ['Black', '#000000', 0, ['Onyx', 'Midnight', 'Obsidian', 'Night', 'Shadow']] };
const PAL_BY = Object.fromEntries(PAL.map(p => [p[0], p]).concat(Object.entries(PAL_X)));
const NOUNS_MORE = {
  Classic: ['Crux', 'Cross Mk', 'Sightline', 'Plus Mk', 'Standard Mk'], Dot: ['Dotlet', 'Ember', 'Point Mk', 'Pinhole', 'Seed'], Circle: ['Annulus', 'Crown', 'Wheel', 'Ringlet', 'Aperture'],
  Precision: ['Hairline', 'Filament', 'Crosswire', 'Fineline', 'Calibre'], Spread: ['Shrapnel', 'Spatter', 'Fan', 'Scatterline', 'Swarm'], Tactical: ['Op', 'Patrol', 'Outpost', 'Flank', 'Overwatch'],
  Neon: ['Halo', 'Gleam', 'Radiance', 'Blaze', 'Shimmer'], Geometric: ['Tessera', 'Rhombus', 'Hexa', 'Octo', 'Shape'], Minimal: ['Ghostline', 'Subtle', 'Quiet', 'Feather', 'Murmur'],
  Wild: ['Mayhem', 'Frenzy', 'Riot', 'Tempest', 'Anomaly'],
  Pro: ['Pro', 'Clutch', 'Ace', 'Frag', 'Entry', 'Flick', 'Tap', 'Major', 'Peek', 'Anchor', 'Duelist', 'Carry', 'Headshot', 'Prefire'],
  Sniper: ['Scope', 'Mil-Dot', 'Duplex', 'Longshot', 'Ballistic', 'Windage', 'Zeroed', 'Range', 'Marksman', 'Recon Scope', 'Overwatch'],
  Holo: ['Holo', 'Reflex', 'Optic', 'Red Dot', 'Collimator', 'Sight', 'Visor', 'HUD', 'Prism Sight', 'Projector'],
  Retro: ['Pixel', '8-Bit', 'Arcade', 'Byte', 'Sprite', 'Cartridge', 'Joystick', 'CRT', 'Chiptune', 'Hi-Score', '16-Bit', 'Combo'],
  'Sci-Fi': ['Vector', 'Quantum', 'Phaser', 'Nexus', 'Cortex', 'Ion Core', 'Warp Drive', 'Hyperion', 'Drone', 'Mech', 'Android', 'Starship'],
  Cosmic: ['Orbit', 'Quasar', 'Pulsar', 'Comet', 'Galaxy', 'Meteor', 'Cosmos', 'Starlight', 'Supernova', 'Zenith', 'Aurora', 'Nebula']
};
const NOUNS2 = Object.fromEntries(Object.keys(NOUNS_MORE).map(k => [k, (NOUNS[k] || []).concat(NOUNS_MORE[k])]));
const JP = ['Sakura', 'Kawaii', 'Hoshi', 'Tsuki', 'Neko', 'Kitsune', 'Yume', 'Hikari', 'Kira', 'Chibi', 'Senpai', 'Sora', 'Hana', 'Kaze', 'Akari', 'Mochi', 'Usagi', 'Kumo', 'Ame', 'Yuki', 'Koi', 'Ryu', 'Tenshi', 'Mahou', 'Momo', 'Hotaru', 'Kirei', 'Niji'];
const ANIME_NOUN = ['Sparkle', 'Charm', 'Wish', 'Spirit', 'Petal', 'Heart', 'Star', 'Blossom', 'Dream', 'Magic', 'Glow', 'Moon', 'Wink', 'Ribbon', 'Twinkle', 'Crush'];
const ELEM = {
  fire: [['Red', 'Orange', 'Amber', 'Gold', 'Crimson'], ['Blaze', 'Inferno', 'Ember', 'Pyre', 'Cinder', 'Wildfire', 'Magma']],
  ice: [['Ice', 'Cyan', 'White', 'Aqua'], ['Frost', 'Glacier', 'Rime', 'Hail', 'Permafrost', 'Icicle']],
  storm: [['Yellow', 'Violet', 'Blue', 'White'], ['Thunder', 'Tempest', 'Volt', 'Squall', 'Cyclone', 'Lightning']],
  nature: [['Green', 'Lime', 'Mint', 'Sakura'], ['Grove', 'Thorn', 'Bloom', 'Verdant', 'Wildwood', 'Fern']],
  water: [['Blue', 'Aqua', 'Teal', 'Cyan'], ['Tide', 'Torrent', 'Ripple', 'Monsoon', 'Current', 'Abyss']],
  shadow: [['Violet', 'Purple', 'Lavender', 'White'], ['Shade', 'Umbra', 'Wraith', 'Eclipse', 'Dusk', 'Phantom']]
};
const ELEM_NOUN = ['Sigil', 'Rune', 'Mark', 'Crest', 'Glyph', 'Seal', 'Core', 'Spirit', 'Totem', 'Shard'];
const fastCfg = o => ({ color: o.color, opacity: o.opacity ?? BASE.opacity, scale: BASE.scale, rotation: o.rotation ?? BASE.rotation,
  lines: { ...BASE.lines, ...o.lines }, dot: { ...BASE.dot, ...o.dot }, ring: { ...BASE.ring, ...o.ring }, extra: { ...BASE.extra, ...o.extra },
  outline: { ...BASE.outline, ...o.outline }, glow: { ...BASE.glow, ...o.glow }, anim: { ...BASE.anim, ...o.anim } });
const catSeed = c => [...c].reduce((h, ch) => Math.imul(h ^ ch.charCodeAt(0), 16777619), 2166136261);
function genCatalog(existing) {
  const seen = new Set(existing.map(p => JSON.stringify(diff(p.cfg, BASE)))), names = new Set(existing.map(p => p.name));
  const byCat = Object.fromEntries(CATS.map(c => [c, []]));
  const make = (n, cat, v2) => {
    let cfg = null, name = '', tries = 0;
    for (let k = 0; tries < 40; k++, tries++) {
      const r = mulberry32(n * 7919 + k * 104729 + 1337);
      const R = (a, b, st = 0.5) => r2(a + Math.floor(r() * ((b - a) / st + 1)) * st);
      const P = arr => arr[Math.floor(r() * arr.length)];
      const ch = p => r() < p;
      const col = () => { let x = r() * PAL_W; for (const p of PAL) { x -= p[2]; if (x <= 0) return p; } return PAL[0]; };
      let pc = col(); const other = () => { let q = col(); while (q === pc) q = col(); return q[1]; };
      const theme = list => { pc = PAL_BY[P(list)]; o.color = pc[1]; };
      let words = null;
      const o = { color: pc[1], lines: {}, dot: {}, ring: {}, extra: {}, outline: {}, glow: {}, anim: {} };
      const L = o.lines, Dt = o.dot, Rg = o.ring, X = o.extra, Ol = o.outline, Gl = o.glow;
      const noLines = () => { L.on = false; };
      const ex = (type, extra) => Object.assign(X, { type }, extra);
      Ol.on = ch(0.82); if (ch(0.18)) Ol.thick = P([1.5, 2]); if (ch(0.08)) Ol.opacity = P([0.6, 0.8]);
      switch (cat) {
        case 'Classic':
          Object.assign(L, { len: R(3, 12), thick: R(1, 3.5), gap: R(0, 6), round: ch(0.2), rotation: ch(0.12) ? 45 : 0 });
          if (ch(0.35)) Object.assign(Dt, { on: true, size: R(1, 3), color: ch(0.15) ? other() : null });
          if (ch(0.1)) Object.assign(L, { top: false });
          break;
        case 'Dot':
          noLines(); Object.assign(Dt, { on: true, size: R(1.5, 8), shape: P(['circle', 'circle', 'circle', 'square', 'diamond']) });
          if (ch(0.3)) Object.assign(Rg, { on: true, radius: r2(Dt.size / 2 + R(2, 6)), thick: R(1, 1.5), opacity: P([0.5, 0.75, 1]) });
          if (ch(0.15)) ex('dots', { count: P([4, 6, 8]), size: R(1, 2), offset: R(4, 8) });
          if (ch(0.15)) Object.assign(Gl, { on: true, size: R(3, 6) });
          break;
        case 'Circle': {
          const rad = R(5, 18); Object.assign(Rg, { on: true, radius: rad, thick: R(1, 2.5) });
          if (ch(0.5)) Object.assign(Rg, { segments: P([2, 3, 4, 4, 6, 8, 12]), gap: R(8, 40, 2), rotation: P([0, 0, 45, 30, 90]) });
          if (ch(0.7)) Object.assign(Dt, { on: true, size: R(1.5, 3) });
          if (ch(0.35)) { if (ch(0.5)) Object.assign(L, { len: Math.max(2, r2(rad - 4)), thick: R(1, 2), gap: R(1, 2) }); else Object.assign(L, { len: R(3, 7), thick: R(1, 2.5), gap: r2(rad - 2) }); } else noLines();
          if (ch(0.2)) Rg.color = other();
          break;
        }
        case 'Precision':
          Object.assign(L, { len: R(8, 22, 1), thick: R(1, 2), gap: R(0, 6) });
          if (ch(0.3)) L.top = false;
          if (ch(0.5)) Object.assign(Dt, { on: true, size: R(1, 2) });
          if (ch(0.2)) ex('ticks', { count: P([3, 4, 5]), size: R(4, 10), offset: R(5, 9), spacing: R(3, 5), thick: 1 });
          if (ch(0.15)) ex('dots', { count: 4, size: R(1.5, 2.5), offset: R(6, 12) });
          Ol.on = ch(0.6);
          break;
        case 'Spread':
          if (ch(0.5)) Object.assign(L, { len: R(3, 7), thick: R(1, 2.5), gap: R(6, 14) }); else noLines();
          ex(P(['brackets', 'arcs', 'dots', 'dots', 'arcs']), {});
          if (X.type === 'brackets') Object.assign(X, { size: R(3, 6), offset: R(7, 14), thick: R(1, 2) });
          if (X.type === 'arcs') Object.assign(X, { count: P([2, 3, 4]), size: R(30, 90, 5), offset: R(8, 16), thick: R(1, 2.5) });
          if (X.type === 'dots') Object.assign(X, { count: P([4, 6, 8, 10, 12]), size: R(1, 3), offset: R(7, 15) });
          if (ch(0.6)) Object.assign(Dt, { on: true, size: R(1.5, 3) });
          break;
        case 'Tactical': {
          const t = P(['chevron', 'chevron', 'tee', 'ticks', 'triangle', 'posts']);
          if (t === 'chevron') { noLines(); ex('chevron', { size: R(4, 8), offset: R(0, 4), thick: R(1.5, 2.5) }); if (ch(0.5)) Object.assign(Dt, { on: true, size: R(1.5, 2.5) }); }
          if (t === 'tee') Object.assign(L, { top: false, len: R(5, 11), thick: R(1, 2.5), gap: R(1, 4) });
          if (t === 'ticks') { Object.assign(L, { top: false, left: ch(0.5), right: true, len: R(5, 10), thick: R(1, 2), gap: R(1, 3) }); L.left = L.right; ex('ticks', { count: P([2, 3, 4]), size: R(5, 10), offset: R(5, 8), spacing: R(3, 5), thick: R(1, 1.5) }); }
          if (t === 'triangle') { Object.assign(L, { top: false, left: false, right: false, len: R(4, 8), gap: R(5, 9) }); ex('triangle', { offset: R(4, 7), thick: R(1.5, 2) }); }
          if (t === 'posts') Object.assign(L, { len: R(8, 16), thick: R(2, 4), gap: R(5, 10) });
          if (ch(0.3)) Object.assign(Dt, { on: true, size: R(1, 2) });
          break;
        }
        case 'Neon': {
          const s = P(['cross', 'dot', 'ring']);
          if (s === 'cross') Object.assign(L, { len: R(4, 10), thick: R(1.5, 3), gap: R(1, 5), round: ch(0.4) });
          else noLines();
          if (s !== 'cross' || ch(0.3)) Object.assign(Dt, { on: true, size: R(2, 5) });
          if (s === 'ring') Object.assign(Rg, { on: true, radius: R(5, 12), thick: R(1, 2), segments: ch(0.4) ? P([3, 4, 6]) : 0, gap: R(15, 35, 5) });
          Object.assign(Gl, { on: true, size: R(3, 8), opacity: P([0.6, 0.8, 1]) });
          Ol.on = ch(0.3);
          break;
        }
        case 'Geometric':
          ex(P(['box', 'diamond', 'triangle', 'brackets', 'box', 'diamond']), {});
          Object.assign(X, { offset: R(4, 12), thick: R(1, 2) });
          if (X.type === 'brackets') X.size = R(3, 6);
          if (ch(0.55)) Object.assign(L, { len: R(2, 6), thick: R(1, 2), gap: R(0, 3) }); else noLines();
          if (ch(0.5)) Object.assign(Dt, { on: true, size: R(1.5, 3), shape: P(['circle', 'square', 'diamond']) });
          if (ch(0.2)) o.rotation = 45;
          if (ch(0.2)) X.color = other();
          break;
        case 'Minimal':
          if (ch(0.6)) Object.assign(L, { len: R(2.5, 5), thick: R(1, 1.5), gap: R(1, 3), round: ch(0.3) }); else noLines();
          if (!L.on || ch(0.3)) Object.assign(Dt, { on: true, size: R(1.5, 2.5) });
          Ol.on = ch(0.4); if (ch(0.4)) o.opacity = P([0.65, 0.75, 0.85]);
          break;
        case 'Pro':
          Object.assign(L, { len: R(2, 5), thick: R(1, 2), gap: R(0, 3) });
          if (ch(0.2)) Object.assign(Dt, { on: true, size: R(1, 2) });
          if (ch(0.08)) L.top = false;
          Ol.on = ch(0.88);
          break;
        case 'Sniper': {
          if (ch(0.3)) { pc = PAL_BY.Black; o.color = pc[1]; Ol.on = true; Ol.color = '#ffffff'; } else theme(['Red', 'Green', 'White', 'Yellow', 'Cyan', 'Red']);
          const t = P(['duplex', 'mildot', 'ring', 'post']);
          if (t === 'duplex') { Object.assign(L, { len: R(14, 28, 1), thick: R(1, 2), gap: R(0, 2) }); if (ch(0.4)) Object.assign(Dt, { on: true, size: R(1, 1.5) }); }
          if (t === 'mildot') { Object.assign(L, { len: R(16, 26, 1), thick: 1, gap: 0 }); ex('dots', { count: 4, size: R(1.5, 2.5), offset: R(6, 12) }); }
          if (t === 'ring') { Object.assign(Rg, { on: true, radius: R(14, 26, 1), thick: R(1, 1.5) }); Object.assign(L, { len: R(10, 24, 1), thick: 1, gap: R(0, 3) }); if (ch(0.6)) Object.assign(Dt, { on: true, size: R(1, 2) }); }
          if (t === 'post') { Object.assign(L, { top: false, len: R(12, 24, 1), thick: R(1.5, 3), gap: R(1, 3) }); Object.assign(Dt, { on: true, size: R(1, 2) }); }
          if (t !== 'mildot' && ch(0.15)) ex('ticks', { count: P([3, 4, 5]), size: R(4, 9), offset: R(5, 9), spacing: R(3, 5), thick: 1 });
          break;
        }
        case 'Holo': {
          theme(['Red', 'Red', 'Green', 'Amber', 'Cyan', 'Crimson', 'Lime']);
          noLines(); Object.assign(Rg, { on: true, radius: R(6, 14), thick: R(1, 2) });
          if (ch(0.3)) Object.assign(Rg, { segments: P([2, 4]), gap: R(20, 50, 5), rotation: P([0, 45]) });
          Object.assign(Dt, { on: true, size: R(1.5, 3.5) });
          if (ch(0.25)) Object.assign(L, { on: true, len: R(2, 4), thick: 1.5, gap: r2(Rg.radius + R(1, 3)) });
          if (ch(0.15)) ex('ticks', { count: P([2, 3]), size: R(4, 7), offset: r2(Rg.radius + 2), spacing: 3, thick: 1 });
          if (ch(0.5)) Object.assign(Gl, { on: true, size: R(2, 4), opacity: 0.6 });
          Ol.on = ch(0.5);
          break;
        }
        case 'Retro': {
          const t = P(['plus', 'plus', 'square', 'box', 'invader', 'arrow']);
          if (t === 'plus') Object.assign(L, { len: R(3, 8, 1), thick: P([2, 3, 4]), gap: R(0, 4, 1) });
          if (t === 'square') { noLines(); Object.assign(Dt, { on: true, shape: 'square', size: P([3, 4, 5, 6]) }); if (ch(0.4)) ex('box', { offset: R(5, 8, 1), thick: 2 }); }
          if (t === 'box') { Object.assign(L, { len: R(2, 4, 1), thick: 2, gap: R(5, 8, 1) }); ex('box', { offset: R(4, 7, 1), thick: P([2, 3]) }); Object.assign(Dt, { on: true, shape: 'square', size: 2 }); }
          if (t === 'invader') { noLines(); Object.assign(Dt, { on: true, shape: 'square', size: P([2, 3]) }); ex('dots', { count: 4, size: P([2, 3]), offset: R(4, 7, 1) }); }
          if (t === 'arrow') { Object.assign(L, { top: false, left: false, right: false, len: R(4, 7, 1), thick: 2, gap: R(4, 7, 1) }); ex('triangle', { offset: R(4, 6, 1), thick: 2 }); }
          Ol.on = true; Ol.thick = P([1, 2]);
          break;
        }
        case 'Sci-Fi': {
          theme(['Cyan', 'Teal', 'Violet', 'Blue', 'Magenta', 'Ice', 'Aqua']);
          noLines(); Object.assign(Rg, { on: true, radius: R(7, 15), thick: R(1, 2), segments: P([3, 4, 5, 6]), gap: R(15, 40, 5), rotation: P([0, 45, 30]) });
          if (ch(0.5)) { ex(P(['chevron', 'brackets', 'arcs', 'triangle']), {}); Object.assign(X, { chevron: { size: R(3, 5), offset: R(1, 3), thick: 1.5 }, brackets: { size: R(2, 4), offset: r2(Rg.radius + R(2, 4)), thick: 1.5 }, arcs: { count: P([2, 3]), size: R(30, 70, 10), offset: r2(Rg.radius + R(3, 5)), thick: 1.5 }, triangle: { offset: R(3, 5), thick: 1.5 } }[X.type]); }
          if (ch(0.5)) Object.assign(L, { on: true, len: R(3, 8), thick: 1, gap: R(2, 4) });
          if (ch(0.6)) Object.assign(Dt, { on: true, size: R(1.5, 3), shape: P(['circle', 'diamond']) });
          if (ch(0.35)) Object.assign(Gl, { on: true, size: R(3, 6) });
          Ol.on = ch(0.55);
          break;
        }
        case 'Cosmic': {
          theme(['Violet', 'Purple', 'Blue', 'White', 'Ice', 'Magenta', 'Gold', 'Lavender']);
          noLines();
          const t = P(['star', 'sparkle', 'planet', 'constellation', 'orbit']);
          if (t === 'star') { ex('star', { count: 1, size: R(3, 6), offset: 0 }); if (ch(0.6)) Object.assign(Rg, { on: true, radius: R(8, 14), thick: 1, segments: ch(0.5) ? P([6, 8, 12]) : 0, gap: R(10, 20, 2) }); }
          if (t === 'sparkle') { ex('sparkle', { count: 1, size: R(4, 8), offset: 0 }); if (ch(0.6)) Object.assign(Rg, { on: true, radius: R(9, 14), thick: 1, opacity: 0.6 }); }
          if (t === 'planet') { Object.assign(Dt, { on: true, size: R(3, 5) }); ex('arcs', { count: 2, size: R(100, 150, 10), offset: R(6, 10), thick: R(1, 2) }); }
          if (t === 'constellation') { Object.assign(Dt, { on: true, size: R(1.5, 2.5) }); ex(P(['dots', 'star']), {}); Object.assign(X, X.type === 'dots' ? { count: P([5, 6, 7, 8]), size: R(1, 2), offset: R(6, 12) } : { count: P([4, 5, 6]), size: R(1.5, 2.5), offset: R(7, 12) }); }
          if (t === 'orbit') { Object.assign(Rg, { on: true, radius: R(6, 12), thick: 1, segments: 1, gap: R(40, 80, 10), rotation: R(0, 90, 15) }); ex('dots', { count: 1, size: R(2, 3), offset: R(10, 15) }); Object.assign(Dt, { on: true, size: R(2, 3) }); }
          if (ch(0.4)) Object.assign(Gl, { on: true, size: R(3, 7) });
          Ol.on = ch(0.5); if (ch(0.3)) X.color = other();
          break;
        }
        case 'Elemental': {
          const el = P(Object.keys(ELEM)); theme(ELEM[el][0]); words = ELEM[el][1];
          if (el === 'fire') { if (ch(0.5)) { ex('chevron', { size: R(4, 7), offset: R(-2, 2), thick: R(2, 3) }); noLines(); } else Object.assign(L, { len: R(4, 9), thick: R(2, 3), gap: R(2, 5), round: true }); Object.assign(Gl, { on: true, size: R(3, 7) }); if (ch(0.5)) Object.assign(Dt, { on: true, size: R(2, 3) }); }
          if (el === 'ice') { Object.assign(L, { len: R(5, 10), thick: R(1, 2), gap: R(1, 3), rotation: P([0, 45]) }); ex(P(['dots', 'sparkle']), {}); Object.assign(X, X.type === 'dots' ? { count: P([4, 6, 8]), size: R(1.5, 2.5), offset: R(9, 14) } : { count: 1, size: R(3, 5), offset: 0 }); }
          if (el === 'storm') { Object.assign(L, { len: R(4, 10), thick: R(1.5, 3), gap: R(2, 6), rotation: P([0, 15, 30, 45]) }); if (ch(0.5)) ex('chevron', { size: R(3, 5), offset: R(4, 8), thick: 2 }); }
          if (el === 'nature') { noLines(); ex('petals', { count: P([4, 5, 6]), size: R(3, 6), offset: R(0, 2) }); Object.assign(Dt, { on: true, size: R(1.5, 3), color: PAL_BY[P(['Gold', 'Yellow', 'White'])][1] }); }
          if (el === 'water') { noLines(); Object.assign(Rg, { on: true, radius: R(5, 10), thick: R(1, 2) }); ex('arcs', { count: P([2, 3, 4]), size: R(40, 80, 10), offset: r2(Rg.radius + R(3, 5)), thick: R(1, 2) }); Object.assign(Dt, { on: true, size: R(1.5, 3) }); }
          if (el === 'shadow') { Object.assign(L, { len: R(3, 8), thick: R(1, 2), gap: R(2, 5) }); Object.assign(Gl, { on: true, size: R(4, 8), color: PAL_BY.Purple[1] }); if (ch(0.5)) ex('diamond', { offset: R(4, 8), thick: 1.5 }); }
          Ol.on = ch(0.6);
          break;
        }
        case 'Anime': {
          theme(['Pink', 'Sakura', 'Violet', 'Cyan', 'Gold', 'White', 'Rose', 'Mint', 'Coral', 'Lavender', 'Red']);
          noLines(); words = JP;
          const t = P(['sparkle', 'heart', 'star', 'sakura', 'magic', 'kira', 'speed']);
          if (t === 'sparkle') { if (ch(0.5)) { ex('sparkle', { count: 1, size: R(4, 8), offset: 0 }); if (ch(0.4)) Object.assign(Rg, { on: true, radius: R(8, 12), thick: 1, segments: 8, gap: 25 }); } else { ex('sparkle', { count: 4, size: R(2, 3.5), offset: R(6, 10) }); Object.assign(Dt, { on: true, size: R(2, 3) }); } }
          if (t === 'heart') { if (ch(0.5)) ex('heart', { count: 1, size: R(5, 9), offset: 0 }); else { ex('heart', { count: P([3, 4, 5]), size: R(3, 5), offset: R(4, 7) }); Object.assign(Dt, { on: true, size: R(1.5, 2.5) }); } }
          if (t === 'star') { if (ch(0.5)) { ex('star', { count: 1, size: R(3, 6), offset: 0 }); if (ch(0.4)) Object.assign(Rg, { on: true, radius: R(8, 12), thick: 1 }); } else { ex('star', { count: 5, size: R(1.5, 2.5), offset: R(7, 11) }); Object.assign(Dt, { on: true, size: R(2, 3) }); } }
          if (t === 'sakura') { ex('petals', { count: 5, size: R(3, 6), offset: R(0, 1.5) }); Object.assign(Dt, { on: true, size: R(1.5, 2.5), color: PAL_BY[P(['Gold', 'White', 'Yellow'])][1] }); }
          if (t === 'magic') { Object.assign(Rg, { on: true, radius: R(8, 14), thick: R(1, 1.5) }); ex(P(['star', 'sparkle']), { count: 1, size: R(3, 5), offset: 0 }); if (ch(0.5)) Object.assign(Rg, { segments: P([5, 6, 8]), gap: R(10, 20, 2) }); }
          if (t === 'kira') { ex('sparkle', { count: 1, size: R(3, 6), offset: 0 }); Object.assign(Rg, { on: true, radius: R(7, 11), thick: 1.5, segments: P([2, 3, 4]), gap: R(30, 60, 10), rotation: 45 }); }
          if (t === 'speed') { Object.assign(L, { on: true, len: R(6, 12), thick: 1, gap: R(5, 9) }); ex('sparkle', { count: 1, size: R(3, 5), offset: 0 }); }
          if (ch(0.35)) Object.assign(Gl, { on: true, size: R(2, 5), opacity: 0.7 });
          Ol.on = ch(0.6); if (ch(0.25)) X.color = other();
          break;
        }
        default: { // Wild
          if (ch(0.6)) Object.assign(L, { len: R(3, 12), thick: R(1, 3.5), gap: R(0, 8), rotation: P([0, 0, 45, 30, 15]), round: ch(0.3), color: ch(0.3) ? other() : null }); else noLines();
          if (ch(0.6)) Object.assign(Rg, { on: true, radius: R(4, 16), thick: R(1, 3), segments: P([0, 3, 4, 5, 6, 8, 12, 16]), gap: R(6, 40, 2), rotation: R(0, 45, 15), color: ch(0.4) ? other() : null });
          if (ch(0.6)) { ex(P(v2 ? ['chevron', 'brackets', 'box', 'diamond', 'triangle', 'arcs', 'dots', 'star', 'sparkle', 'heart', 'petals'] : ['chevron', 'brackets', 'box', 'diamond', 'triangle', 'arcs', 'dots']), Object.assign({}, { chevron: { size: 5, offset: 2, thick: 2 }, brackets: { size: 4, offset: R(8, 13), thick: 1.5 }, box: { offset: R(6, 11), thick: 1.5 }, diamond: { offset: R(6, 11), thick: 1.5 }, triangle: { offset: R(6, 10), thick: 1.5 }, arcs: { count: P([2, 3, 4]), size: R(40, 110, 10), offset: R(8, 15), thick: 2 }, dots: { count: P([3, 5, 6, 8, 12]), size: R(1, 2.5), offset: R(6, 14) }, ...(v2 ? { star: { count: P([1, 4, 5]), size: R(2, 4), offset: R(0, 10, 2) }, sparkle: { count: P([1, 4]), size: R(3, 6), offset: R(0, 8, 4) }, heart: { count: P([1, 4]), size: R(4, 7), offset: R(0, 7, 3.5) }, petals: { count: P([4, 5, 6]), size: R(3, 6), offset: R(0, 2) } } : {}) }[X.type || 'box'] || {})); if (ch(0.4)) X.color = other(); }
          if (ch(0.5)) Object.assign(Dt, { on: true, size: R(1.5, 4), shape: P(['circle', 'square', 'diamond']), color: ch(0.3) ? other() : null });
          if (ch(0.2)) Object.assign(Gl, { on: true, size: R(3, 7) });
          if (!L.on && !Dt.on && !Rg.on && !X.type) Object.assign(Dt, { on: true, size: 3 });
        }
      }
      if (X.type === 'chevron' && !X.size) Object.assign(X, { size: 5, offset: 2, thick: 2 });
      const ap = !v2 ? (cat === 'Neon' ? 0.32 : cat === 'Wild' ? 0.36 : 0.05) : ({ Neon: 0.34, Wild: 0.38, Anime: 0.42, Cosmic: 0.36, 'Sci-Fi': 0.34, Elemental: 0.36, Retro: 0.3, Holo: 0.1, Pro: 0.03, Sniper: 0.03 }[cat] ?? 0.07);
      if (ch(ap)) {
        const round = Rg.on || ['arcs', 'dots', 'star', 'sparkle', 'petals', 'heart'].includes(X.type);
        const t = !v2 ? P(Rg.on || X.type === 'arcs' || X.type === 'dots' ? ['rgb', 'spin', 'spin', 'pulse', 'breathe', 'flare'] : ['rgb', 'rgb', 'pulse', 'breathe', 'flare'])
          : P(cat === 'Retro' ? ['blink', 'strobe', 'glitch', 'rgb', 'blink'] : cat === 'Anime' ? ['heartbeat', 'pulse', 'breathe', 'rgb', 'blink', 'wobble', round ? 'spin' : 'pulse'] : cat === 'Elemental' ? ['flare', 'breathe', 'glitch', 'strobe', 'heartbeat', 'wobble']
            : round ? ['rgb', 'spin', 'vortex', 'pulse', 'breathe', 'flare', 'heartbeat', 'wobble', 'glitch', 'blink', 'strobe'] : ['rgb', 'pulse', 'breathe', 'flare', 'blink', 'wobble', 'heartbeat', 'glitch', 'strobe']);
        Object.assign(o.anim, { type: t, speed: (t === 'spin' || t === 'vortex') ? P([0.1, 0.2, 0.3, 0.5]) : t === 'blink' ? P([0.6, 1, 1.5]) : P([0.3, 0.5, 0.8, 1.2]), amount: P([30, 45, 60, 75]) });
        if (t === 'flare') Gl.on = false;
      }
      const c = fastCfg(o);
      if (!c.lines.on && !c.dot.on && !c.ring.on && c.extra.type === 'none') continue;
      const key = JSON.stringify(diff(c, BASE));
      if (seen.has(key)) continue;
      seen.add(key); cfg = c;
      const base = !v2 ? `${P(pc[3])} ${P(NOUNS[cat])}` : words === JP ? `${P(JP)} ${P(ANIME_NOUN)}` : words ? `${P(words)} ${P(ELEM_NOUN)}` : `${P(pc[3])} ${P(NOUNS2[cat])}`;
      const sfx = i => i < ROMAN.length ? ROMAN[i] : ' ' + (i + 1);
      let i = 0; while (names.has(base + sfx(i)) && i < 60) i++;
      name = base + sfx(i); names.add(name);
      break;
    }
    if (cfg) byCat[cat].push({ id: 'g' + String(n).padStart(4, '0'), num: String(n), name, cat, cfg, gen: true });
  };
  // Wave 1 (g0101–g5000) is kept exactly as first released so saved ids still point at the same crosshairs.
  for (let n = 101; n <= 5000; n++) make(n, OLD_CATS[(n - 101) % OLD_CATS.length], false);
  // Wave 2: every category gets a fixed "random" size between 500 and 1,000.
  const hand = c => existing.filter(p => p.cat === c).length;
  const target = Object.fromEntries(CATS.map(c => [c, 500 + Math.floor(mulberry32(catSeed(c))() * 501)]));
  const short = c => hand(c) + byCat[c].length < target[c];
  let n = 5001;
  for (let active = CATS.filter(short); active.length && n < 40000; active = active.filter(short)) for (const c of active) make(n++, c, true);
  const out = [], longest = Math.max(...CATS.map(c => byCat[c].length));
  for (let i = 0; i < longest; i++) for (const c of CATS) if (byCat[c][i]) out.push(byCat[c][i]);
  return out;
}
PRESETS.push(...genCatalog(PRESETS));
const PRESET_BY_ID = Object.fromEntries(PRESETS.map(p => [p.id, p]));

/* ================= share codes ================= */
function encodeCode(cfg, name) {
  const json = JSON.stringify({ n: cleanName(name), c: diff(cfg, BASE) });
  const b64 = btoa(unescape(encodeURIComponent(json))).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
  return 'XHS1-' + b64;
}
function decodeCode(str) {
  const s = String(str || '').replace(/\s+/g, '');
  if (!/^XHS1-[A-Za-z0-9_-]+$/.test(s)) return null;
  try {
    let b = s.slice(5).replace(/-/g, '+').replace(/_/g, '/');
    while (b.length % 4) b += '=';
    const obj = JSON.parse(decodeURIComponent(escape(atob(b))));
    if (!obj || typeof obj !== 'object') return null;
    return { name: cleanName(obj.n) || 'Imported crosshair', cfg: sanitize(obj.c) };
  } catch (e) { return null; }
}


return { clone, esc, r2, fmtN, isHex, cleanName, newId, getP, setP, BASE, EXTRA_TYPES, EXTRA_LABEL, ANIM_TYPES, ANIM_LABEL, animBase, SCHEMA, sanitize, deepMerge, diff,
  layout, renderSVG, features, thumbZoom, PRESETS, PRESET_BY_ID, CATS, encodeCode, decodeCode,
  COLORS: { Gc, Cc, Yc, Mc, Rc, Wc, Oc, Lc, Pc, Vc, Bc, Kc, Ic }, NOL };
});
