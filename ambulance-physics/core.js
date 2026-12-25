// Shared maths, rigid body, ground sampling and collisions.
// Axes: +Y up, +Z forward, +X left (same handedness as three.js). SI units throughout.

export const G = 9.81;
export const RHO = 1.225; // air density, kg/m3

export const clamp = (v, lo, hi) => (v < lo ? lo : v > hi ? hi : v);
export const lerp = (a, b, t) => a + (b - a) * t;
/** A control value from the game, safe against NaN and out-of-range numbers. */
export const axis = (v, lo = -1) => (Number.isFinite(v) ? clamp(v, lo, 1) : 0);
/** Moves `v` towards `target` by at most `step`. */
export const approach = (v, target, step) => v + clamp(target - v, -step, step);

export const add = (a, b) => [a[0] + b[0], a[1] + b[1], a[2] + b[2]];
export const sub = (a, b) => [a[0] - b[0], a[1] - b[1], a[2] - b[2]];
export const mul = (a, s) => [a[0] * s, a[1] * s, a[2] * s];
export const dot = (a, b) => a[0] * b[0] + a[1] * b[1] + a[2] * b[2];
export const cross = (a, b) => [a[1] * b[2] - a[2] * b[1], a[2] * b[0] - a[0] * b[2], a[0] * b[1] - a[1] * b[0]];
export const len = (a) => Math.hypot(a[0], a[1], a[2]);
export const norm = (a) => { const l = len(a) || 1; return [a[0] / l, a[1] / l, a[2] / l]; };

/**
 * What the wheels and skids stand on. `mu` is peak grip, `roll` multiplies rolling
 * resistance, `soft` widens the slip needed to reach peak grip (loose ground slides progressively).
 */
export const SURFACES = {
  asphalt: { mu: 1.0, roll: 1, soft: 1 },
  wet: { mu: 0.7, roll: 1.1, soft: 1 },
  gravel: { mu: 0.6, roll: 2.5, soft: 1.8 },
  grass: { mu: 0.5, roll: 4, soft: 1.6 },
  sand: { mu: 0.45, roll: 9, soft: 2.2 },
  mud: { mu: 0.38, roll: 7, soft: 2 },
  snow: { mu: 0.34, roll: 3, soft: 1.5 },
  ice: { mu: 0.12, roll: 1, soft: 1 },
};

const FLAT = { y: 0, nx: 0, ny: 1, nz: 0, surface: 'asphalt' };
const NO_WIND = [0, 0, 0], NONE = [];
const CELL = 32, MARGIN = 10; // metres

/**
 * The world the vehicles move in. Every field is optional:
 *   ground(x, z, y) -> { y, nx, ny, nz, surface }   height, unit normal and surface name
 *   boxes: [{ x, z, hx, hz, y0, y1, yaw?, surface? }]   solid buildings and walls; roofs can be landed on
 *   wind(x, y, z) -> [x, y, z]   m/s; gusts, tornado, rotor wash
 */
export class World {
  constructor({ ground, boxes, wind } = {}) {
    this.ground = ground || (() => FLAT);
    this.boxes = boxes || [];
    this.wind = wind || (() => NO_WIND);
  }

  get boxes() { return this._boxes; }
  /** Assign a new array to change the boxes, so the lookup grid is rebuilt. */
  set boxes(list) {
    this._boxes = list;
    this.cells = new Map();
    for (const b of list) {
      const r = (b.yaw ? Math.hypot(b.hx, b.hz) : 0) + MARGIN;
      const rx = b.yaw ? r : b.hx + MARGIN, rz = b.yaw ? r : b.hz + MARGIN;
      for (let i = Math.floor((b.x - rx) / CELL); i <= Math.floor((b.x + rx) / CELL); i++) {
        for (let k = Math.floor((b.z - rz) / CELL); k <= Math.floor((b.z + rz) / CELL); k++) {
          const key = i * 100003 + k;
          if (this.cells.has(key)) this.cells.get(key).push(b); else this.cells.set(key, [b]);
        }
      }
    }
  }

  /** Boxes that something up to MARGIN metres in radius could touch from here. */
  near(x, z) { return this.cells.get(Math.floor(x / CELL) * 100003 + Math.floor(z / CELL)) || NONE; }

  /** Highest thing under a point: the terrain, or the roof of a box the point is on. */
  surfaceAt(x, y, z) {
    let best = this.ground(x, z, y);
    for (const b of this.near(x, z)) {
      if (b.y1 <= best.y || y < b.y1 - 0.6) continue;
      const [lx, lz] = toBox(b, x, z);
      if (Math.abs(lx) <= b.hx && Math.abs(lz) <= b.hz) best = { y: b.y1, nx: 0, ny: 1, nz: 0, surface: b.surface || 'asphalt' };
    }
    return best;
  }
}

function toBox(b, x, z) {
  const dx = x - b.x, dz = z - b.z;
  if (!b.yaw) return [dx, dz];
  const c = Math.cos(b.yaw), s = Math.sin(b.yaw);
  return [dx * c - dz * s, dx * s + dz * c];
}

export class Body {
  constructor(mass, inertia) {
    this.mass = mass;
    this.I = inertia; // principal moments about body X, Y, Z
    this.pos = [0, 0, 0];
    this.q = [0, 0, 0, 1];
    this.vel = [0, 0, 0]; // world frame
    this.w = [0, 0, 0]; // body frame
    this.F = [0, 0, 0]; // world frame
    this.T = [0, 0, 0]; // body frame
    this.updateAxes();
  }

  setYaw(yaw) {
    this.q = [0, Math.sin(yaw / 2), 0, Math.cos(yaw / 2)];
    this.updateAxes();
  }

  /** Stands upright on ground `g`, facing `yaw`, with the centre of mass `height` above it along the slope. */
  standOn(g, x, z, yaw, height) {
    const a = Math.acos(clamp(g.ny, -1, 1)), l = Math.hypot(g.nx, g.nz) || 1, s = Math.sin(a / 2);
    const [tx, tz, tw] = [(g.nz / l) * s, (-g.nx / l) * s, Math.cos(a / 2)], sy = Math.sin(yaw / 2), cy = Math.cos(yaw / 2);
    this.q = [tx * cy - tz * sy, tw * sy, tz * cy + tx * sy, tw * cy];
    this.updateAxes();
    this.pos = [x + g.nx * height, g.y + g.ny * height, z + g.nz * height];
  }

  updateAxes() {
    const [x, y, z, w] = this.q;
    this.left = [1 - 2 * (y * y + z * z), 2 * (x * y + z * w), 2 * (x * z - y * w)];
    this.up = [2 * (x * y - z * w), 1 - 2 * (x * x + z * z), 2 * (y * z + x * w)];
    this.fwd = [2 * (x * z + y * w), 2 * (y * z - x * w), 1 - 2 * (x * x + y * y)];
  }

  toWorld(v) {
    const { left: l, up: u, fwd: f } = this;
    return [l[0] * v[0] + u[0] * v[1] + f[0] * v[2], l[1] * v[0] + u[1] * v[1] + f[1] * v[2], l[2] * v[0] + u[2] * v[1] + f[2] * v[2]];
  }

  toLocal(v) { return [dot(v, this.left), dot(v, this.up), dot(v, this.fwd)]; }

  /** Velocity of a point at world offset `r` from the centre of mass. */
  velAt(r) { return add(this.vel, cross(this.toWorld(this.w), r)); }

  /** World force at world offset `r` from the centre of mass. */
  addForce(f, r) {
    this.F[0] += f[0]; this.F[1] += f[1]; this.F[2] += f[2];
    if (r) this.addTorque(this.toLocal(cross(r, f)));
  }

  /** Torque in the body frame. */
  addTorque(t) { this.T[0] += t[0]; this.T[1] += t[1]; this.T[2] += t[2]; }

  applyImpulse(j, r) {
    this.vel = add(this.vel, mul(j, 1 / this.mass));
    const t = this.toLocal(cross(r, j));
    this.w = [this.w[0] + t[0] / this.I[0], this.w[1] + t[1] / this.I[1], this.w[2] + t[2] / this.I[2]];
  }

  /** Resistance to an impulse along unit vector `n` at offset `r`. */
  effectiveMass(n, r) {
    const t = this.toLocal(cross(r, n));
    return 1 / (1 / this.mass + (t[0] * t[0]) / this.I[0] + (t[1] * t[1]) / this.I[1] + (t[2] * t[2]) / this.I[2]);
  }

  integrate(dt) {
    const { I, w, T, F, mass } = this;
    this.vel = add(this.vel, mul(F, dt / mass));
    const gyro = cross(w, [I[0] * w[0], I[1] * w[1], I[2] * w[2]]);
    for (let i = 0; i < 3; i++) w[i] += ((T[i] - gyro[i]) / I[i]) * dt;
    this.pos = add(this.pos, mul(this.vel, dt));
    const [x, y, z, s] = this.q, h = dt / 2;
    const q = [
      x + h * (s * w[0] + y * w[2] - z * w[1]),
      y + h * (s * w[1] + z * w[0] - x * w[2]),
      z + h * (s * w[2] + x * w[1] - y * w[0]),
      s - h * (x * w[0] + y * w[1] + z * w[2]),
    ];
    const l = Math.hypot(...q);
    this.q = q.map((v) => v / l);
    this.F = [0, 0, 0];
    this.T = [0, 0, 0];
    this.updateAxes();
  }
}

/**
 * Spring-damper contact with friction between one body point and the ground. Returns the load in newtons.
 * Pass `stick` (an [x, y, z] kept by the caller) and `dt` to let the point grip without creeping.
 */
export function pointContact(body, world, local, { hz = 9, damp = 0.5, mu = 0.5, share = 4, stick, dt } = {}) {
  const r = body.toWorld(local);
  const p = add(body.pos, r);
  const g = world.surfaceAt(p[0], p[1], p[2]);
  const pen = (g.y - p[1]) * g.ny;
  if (pen <= 0) { if (stick) stick.fill(0); return 0; }
  const n = [g.nx, g.ny, g.nz];
  const m = body.mass / share;
  const k = m * (2 * Math.PI * hz) ** 2;
  const v = body.velAt(r);
  const vn = dot(v, n);
  const load = Math.max(0, k * Math.min(pen, 0.5) - 2 * damp * Math.sqrt(k * m) * vn);
  const slide = sub(v, mul(n, vn));
  const max = mu * Math.min(1, SURFACES[g.surface].mu * 1.5) * load;
  let grip = mul(slide, -m * 40);
  if (stick) {
    const kt = m * 400;
    for (let i = 0; i < 3; i++) { stick[i] += slide[i] * dt; grip[i] = -kt * stick[i] - m * 28 * slide[i]; }
    if (len(grip) > max) for (let i = 0; i < 3; i++) stick[i] = (-grip[i] * max) / len(grip) / kt;
  }
  if (len(grip) > max) grip = mul(grip, max / len(grip));
  body.addForce(add(mul(n, load), grip), r);
  return load;
}

/** Overlap of two upright boxes seen from above: push-out axis (from B to A), depth and contact point, or null. */
function overlap(A, B) {
  const dx = A.x - B.x, dz = A.z - B.z;
  let depth = Infinity, axis = null;
  for (const o of [A, B]) {
    const c = Math.cos(o.yaw || 0), s = Math.sin(o.yaw || 0);
    for (const a of [[c, -s], [s, c]]) {
      const d = dx * a[0] + dz * a[1], over = extent(A, a) + extent(B, a) - Math.abs(d);
      if (over <= 0) return null;
      if (over < depth) { depth = over; axis = d < 0 ? [-a[0], -a[1]] : a; }
    }
  }
  // Contact point: the middle of the corners of each that lie inside the other.
  const pts = [...corners(A).filter((p) => inside(B, p)), ...corners(B).filter((p) => inside(A, p))];
  const at = pts.length ? [0, 1].map((k) => pts.reduce((t, p) => t + p[k], 0) / pts.length) : [(A.x + B.x) / 2, (A.z + B.z) / 2];
  return { n: [axis[0], 0, axis[1]], depth, at };
}

const footprint = (body, shape) => ({ x: body.pos[0], z: body.pos[2], hx: shape.hx, hz: shape.hz, yaw: Math.atan2(body.fwd[0], body.fwd[2]) });

/** Keeps a small object such as the winch load from passing through walls. */
export function pushOut(pos, vel, world, radius) {
  for (const b of world.near(pos[0], pos[2])) {
    if (pos[1] > b.y1 - 0.3 || pos[1] < b.y0 - radius) continue;
    const c = overlap({ x: pos[0], z: pos[2], hx: radius, hz: radius }, b);
    if (!c) continue;
    const vn = Math.min(0, dot(vel, c.n));
    for (let i = 0; i < 3; i++) { pos[i] += c.n[i] * c.depth; vel[i] -= c.n[i] * vn * 1.2; }
  }
}

/** Crash impulse on `a`, and the opposite one on `b` if it can move. Crumpling metal hardly bounces. */
function crash(a, b, n, ra, rb) {
  const v = b ? sub(a.velAt(ra), b.velAt(rb)) : a.velAt(ra), vn = dot(v, n);
  if (vn >= 0) return 0;
  const inv = (dir) => 1 / a.effectiveMass(dir, ra) + (b ? 1 / b.effectiveMass(dir, rb) : 0);
  const j = (-1.12 * vn) / inv(n);
  const slide = sub(v, mul(n, vn)), s = len(slide);
  let push = mul(n, j);
  if (s > 1e-6) { const t = mul(slide, 1 / s); push = add(push, mul(t, -Math.min(0.35 * j, s / inv(t)))); }
  a.applyImpulse(push, ra);
  if (b) b.applyImpulse(mul(push, -1), rb);
  return j;
}

/**
 * Pushes a body out of solid boxes. `shape` is { hx, hz, y0, y1 }: an upright box around the centre
 * of mass. Calls `hit({ dv, x, y, z })` with the speed change in m/s.
 */
export function collideBoxes(body, world, shape, step, hit) {
  for (const o of world.near(body.pos[0], body.pos[2])) {
    const lo = Math.max(body.pos[1] + shape.y0, o.y0), hi = Math.min(body.pos[1] + shape.y1, o.y1);
    if (hi <= lo + (o.y1 < body.pos[1] + shape.y1 ? step : 0)) continue;
    const c = overlap(footprint(body, shape), o);
    if (!c) continue;
    body.pos = add(body.pos, mul(c.n, c.depth));
    const r = [c.at[0] - body.pos[0], clamp((lo + hi) / 2 - body.pos[1], shape.y0, 0), c.at[1] - body.pos[2]];
    const j = crash(body, null, c.n, r);
    if (hit && j / body.mass > 0.4) hit({ dv: j / body.mass, x: c.at[0], y: body.pos[1] + r[1], z: c.at[1] });
  }
}

/** Crash between two vehicles or helicopters. */
export function collidePair(a, b) {
  const A = a.body, B = b.body, sa = a.shape(), sb = b.shape();
  if (Math.hypot(A.pos[0] - B.pos[0], A.pos[2] - B.pos[2]) > Math.hypot(sa.hx, sa.hz) + Math.hypot(sb.hx, sb.hz)) return;
  const lo = Math.max(A.pos[1] + sa.y0, B.pos[1] + sb.y0), hi = Math.min(A.pos[1] + sa.y1, B.pos[1] + sb.y1);
  if (hi <= lo) return;
  const c = overlap(footprint(A, sa), footprint(B, sb));
  if (!c) return;
  // One on top of the other: hold it up instead of shoving it out sideways.
  // Only the upper one moves, or a truck would press a small car into the road.
  let shareA = B.mass / (A.mass + B.mass);
  if (hi - lo < Math.min(c.depth, 0.6)) { shareA = A.pos[1] > B.pos[1] ? 1 : 0; c.n = [0, shareA ? 1 : -1, 0]; c.depth = hi - lo; }
  A.pos = add(A.pos, mul(c.n, c.depth * shareA));
  B.pos = sub(B.pos, mul(c.n, c.depth * (1 - shareA)));
  const y = (lo + hi) / 2;
  const ra = [c.at[0] - A.pos[0], c.n[1] ? y - A.pos[1] : clamp(y - A.pos[1], sa.y0, 0), c.at[1] - A.pos[2]], rb = [c.at[0] - B.pos[0], c.n[1] ? y - B.pos[1] : clamp(y - B.pos[1], sb.y0, 0), c.at[1] - B.pos[2]];
  const j = crash(A, B, c.n, ra, rb);
  for (const [v, other, body] of [[a, b, A], [b, a, B]]) if (v.onCrash && j / body.mass > 0.4) v.onCrash({ dv: j / body.mass, x: c.at[0], y, z: c.at[1], other });
}

/** Moves everything forward and lets it crash into each other. Call once per frame instead of each update(). */
export function updateAll(vehicles, dt) {
  const slices = Math.max(1, Math.ceil(Math.min(dt, 0.1) * 120 - 1e-6)); // small slices so fast cars cannot pass through each other
  for (let s = 0; s < slices; s++) {
    for (const v of vehicles) v.update(Math.min(dt, 0.1) / slices);
    for (let i = 0; i < vehicles.length; i++) for (let k = i + 1; k < vehicles.length; k++) {
      if (Math.abs(vehicles[i].body.pos[0] - vehicles[k].body.pos[0]) < 16) collidePair(vehicles[i], vehicles[k]);
    }
  }
}

const extent = (o, a) => {
  const c = Math.cos(o.yaw || 0), s = Math.sin(o.yaw || 0);
  return o.hx * Math.abs(c * a[0] - s * a[1]) + o.hz * Math.abs(s * a[0] + c * a[1]);
};
const corners = (o) => {
  const c = Math.cos(o.yaw || 0), s = Math.sin(o.yaw || 0);
  return [[1, 1], [1, -1], [-1, 1], [-1, -1]].map(([i, k]) => [o.x + i * o.hx * c + k * o.hz * s, o.z - i * o.hx * s + k * o.hz * c]);
};
const inside = (o, p) => { const [x, z] = toBox(o, p[0], p[1]); return Math.abs(x) <= o.hx + 0.02 && Math.abs(z) <= o.hz + 0.02; };

/** Fixed-step runner so the physics behaves the same at 30, 60 or 144 fps. */
export class Stepper {
  constructor(hz) { this.dt = 1 / hz; this.left = 0; }
  run(dt, step) {
    this.left += Math.min(dt, 0.1); // after a long freeze, slow down instead of exploding
    while (this.left >= this.dt - 1e-9) { step(this.dt); this.left -= this.dt; }
  }
}

/** Deep-copies the listed fields, for network snapshots and saves. */
export const pick = (o, keys) => JSON.parse(JSON.stringify(Object.fromEntries(keys.map((k) => [k, o[k]]))));
