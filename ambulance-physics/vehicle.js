// Any road vehicle: rigid body on four sprung wheels, with real tyres, engine, automatic gearbox and brakes.
import { G, RHO, SURFACES, axis, clamp, approach, add, sub, mul, dot, cross, len, norm, Body, Stepper, pointContact, collideBoxes, pick } from './core.js';

const TYRE_C = 1.4, TYRE_B = Math.tan(Math.PI / (2 * TYRE_C));
/** Grip used for a given slip: rises to 1 at the peak, then falls to 0.81 in a full slide. */
const gripCurve = (s) => Math.sin(TYRE_C * Math.atan(TYRE_B * s));

const curve = (pts, x) => {
  if (x <= pts[0][0]) return pts[0][1];
  for (let i = 1; i < pts.length; i++) {
    if (x < pts[i][0]) { const [a, b] = [pts[i - 1], pts[i]]; return a[1] + ((x - a[0]) / (b[0] - a[0])) * (b[1] - a[1]); }
  }
  return pts[pts.length - 1][1];
};
const RPM = 30 / Math.PI;

export class Vehicle {
  /**
   * @param world World
   * @param opts { x, z, yaw, spec } see AMBULANCE in ambulance.js for every spec value
   */
  constructor(world, { x = 0, z = 0, yaw = 0, spec }) {
    this.world = world;
    this.spec = spec;
    this.maxKmh = this.spec.maxKmh;
    this.gripScale = 1; // game hook, e.g. 0.5 during an earthquake
    this.assists = { abs: true, esc: true, autoHold: true };
    /** steer -1 left .. +1 right; throttle, brake 0..1; holding brake at a standstill reverses. */
    this.input = { steer: 0, throttle: 0, brake: 0, handbrake: false };
    this.onCrash = null; // ({ dv, x, y, z }) => void, dv = speed change in m/s
    this.stepper = new Stepper(480);

    const s = this.spec, base = s.front.z - s.rear.z;
    this.wheels = [[1, s.front, -s.rear.z / base, true], [-1, s.front, -s.rear.z / base, true], [1, s.rear, s.front.z / base, false], [-1, s.rear, s.front.z / base, false]].map(([side, ax, share, front]) => {
      const m = (s.mass * share) / 2;
      const k = m * (2 * Math.PI * ax.hz) ** 2;
      return {
        x: (side * ax.track) / 2, z: ax.z, front, side, antiRoll: ax.antiRoll,
        m, k, c: 2 * ax.damping * Math.sqrt(k * m), sag: (m * G) / k,
        spin: 0, angle: 0, steer: 0, travel: (m * G) / k, load: m * G, ux: 0, uy: 0, slip: 0, brakeSlip: 0, driveSlip: 0, grip: 0, grounded: true, locked: true, surface: 'asphalt',
      };
    });
    this.converter = curve(spec.engine.torque, spec.engine.peak * 0.58) / (spec.engine.peak * 0.0606) ** 2; // stalls at about 58% of peak-power rpm
    this.driven = this.wheels.filter((w) => spec.drive === 'all' || w.front === (spec.drive === 'front'));
    this.placeAt(x, z, yaw);
  }

  placeAt(x, z, yaw = 0, y = Infinity) {
    const s = this.spec;
    this.body = new Body(s.mass, s.inertia);
    const g = this.world.surfaceAt(x, y, z);
    this.body.standOn(g, x, z, yaw, s.cgHeight);
    this.steer = 0;
    this.gear = 1; // -1 = reverse
    this.shift = 0;
    this.sinceShift = 1;
    this.engine = s.engine.idle / RPM;
    this.traction = 1;
    this.reverseHold = 0;
    this.accel = [0, 0, 0];
    for (const w of this.wheels) Object.assign(w, { spin: 0, ux: 0, uy: 0, slip: 0, brakeSlip: 0, driveSlip: 0, steer: 0, travel: w.sag, load: w.m * G, grip: w.m * G, locked: true });
  }

  update(dt) { this.stepper.run(dt, (h) => this.step(h)); }

  step(dt) {
    const s = this.spec, b = this.body, a = this.assists, inp = this.input;
    const before = b.vel;
    const v = dot(b.vel, b.fwd), speed = Math.abs(v);

    // Pedals. Holding the brake at a standstill selects reverse, holding the gas selects drive.
    let gas = axis(inp.throttle, 0), brake = axis(inp.brake, 0);
    if (this.gear > 0 && brake > 0.1 && gas < 0.05 && speed < 0.4) {
      if ((this.reverseHold += dt) > 0.35) { this.gear = -1; this.reverseHold = 0; }
    } else if (this.gear < 0 && gas > 0.05 && speed < 0.6) this.gear = 1;
    else this.reverseHold = 0;
    if (this.gear < 0) [gas, brake] = [brake, gas];
    if (brake > 0.3) gas = 0; // both pedals: the brake wins
    if (a.autoHold && gas < 0.02 && speed < 0.6) brake = Math.max(brake, 1 - speed);
    const limit = (this.gear < 0 ? s.reverseKmh : this.maxKmh) / 3.6;
    gas *= clamp((limit * 1.02 - speed) / 1.2, 0, 1);

    this.updateSteering(dt, speed);
    const support = this.updateSuspension();
    const drive = this.updateDrivetrain(dt, gas, v);
    const esc = a.esc ? this.stability(v) : { add: [0, 0, 0, 0], ease: [1, 1] };
    const [fl, fr, rl, rr] = this.wheels.map((w) => w.grip), low = Math.min(rl, rr);

    const geared = this.ratio();
    this.wheels.forEach((w, i) => {
      let torque = brake * (w.front ? s.brake.front : s.brake.rear);
      // ABS holds each wheel just short of its peak grip.
      // When one side is slippery the other is held back, so braking does not spin the vehicle.
      const hold = w.front ? Math.min(w.grip, 2 * Math.min(fl, fr) + 0.1 * w.load) : low;
      if (a.abs && speed > 1.5) torque = Math.min(torque * esc.ease[i & 1], hold * s.wheel.radius * clamp(0.95 + 0.8 * (0.95 - w.brakeSlip), 0, 1.7));
      torque += esc.add[i];
      if (a.esc && w.driveSlip > 1) torque += Math.min(3000, (w.driveSlip - 1) * 6000) * (s.mass / 3900);
      if (inp.handbrake && !w.front) torque = Math.max(torque, s.brake.hand);
      this.tyre(dt, w, support[i], this.driven.includes(w) ? drive / this.driven.length : 0, torque, this.driven.includes(w) ? (0.05 * geared * geared) / this.driven.length : 0);
    });

    // Air. Wind and rotor wash push the tall flat sides hard.
    const air = b.toLocal(sub(b.vel, this.world.wind(b.pos[0], b.pos[1], b.pos[2]))), q = -0.5 * RHO * len(air);
    b.addForce(b.toWorld([q * s.aero.side * air[0], q * s.aero.top * air[1], q * s.aero.front * air[2]]), mul(b.up, s.aero.height));
    b.addForce([0, -s.mass * G, 0]);

    // Bodywork touching the ground: rollovers and steep ramps.
    const { length: L, width: W, height: H, clearance: C } = s.size;
    for (const y of b.up[1] > 0.7 ? [C - s.cgHeight] : [C - s.cgHeight, H - s.cgHeight]) for (const x of [-W / 2, W / 2]) for (const z of [-L / 2, -L / 6, L / 6, L / 2]) pointContact(b, this.world, [x, y, z], { mu: 0.45 });

    b.integrate(dt);
    collideBoxes(b, this.world, this.shape(), C + 0.05, this.onCrash);
    const acc = b.toLocal(mul(sub(b.vel, before), 1 / dt));
    for (let i = 0; i < 3; i++) this.accel[i] += (acc[i] - this.accel[i]) * Math.min(1, dt * 12);
  }

  /** Upright box around the centre of mass, used for collisions. */
  shape() { const { size: z, cgHeight: c } = this.spec; return { hx: z.width / 2, hz: z.length / 2, y0: -c, y1: z.height - c }; }

  updateSteering(dt, speed) {
    const s = this.spec, base = s.front.z - s.rear.z;
    // A driver never throws full lock on at speed: allow what the tyres can use and a little more.
    const max = Math.min(s.steer.lock, (base * 7.8 * s.tyre.mu) / Math.max(speed * speed, 1) + 0.07);
    const target = -axis(this.input.steer) * max;
    const back = Math.abs(target) < Math.abs(this.steer) || target * this.steer < 0;
    this.steer = approach(this.steer, target, (back ? s.steer.centreRate : s.steer.rate) * dt);
    // Ackermann: the inner wheel turns tighter.
    const t = Math.tan(this.steer);
    for (const w of this.wheels) if (w.front) w.steer = Math.atan(t / (1 - (t * w.x) / base));
  }

  updateSuspension() {
    const s = this.spec, b = this.body;
    const hits = this.wheels.map((w) => {
      const r = b.toWorld([w.x, -(s.cgHeight + w.sag), w.z]); // tyre bottom at full droop
      const p = add(b.pos, r);
      const g = this.world.surfaceAt(p[0], p[1] + 0.35, p[2]);
      const n = [g.nx, g.ny, g.nz], lean = dot(b.up, n);
      const travel = lean > 0.25 ? ((g.y - p[1]) * g.ny) / lean : 0;
      w.grounded = travel > 0;
      w.travel = clamp(travel, 0, w.sag + s.travel);
      w.surface = g.surface;
      if (!w.grounded) return null;
      const at = add(r, mul(b.up, travel));
      return { n, at, travel, rate: -dot(b.velAt(at), n) / lean };
    });
    return hits.map((h, i) => {
      const w = this.wheels[i];
      if (!h) { w.load = 0; return null; }
      const other = hits[i ^ 1];
      const over = h.travel - (w.sag + s.travel * 0.75);
      let f = w.k * h.travel + w.c * h.rate * (h.rate > 0 ? 0.8 : 1.25) + w.antiRoll * (h.travel - (other ? other.travel : 0));
      if (over > 0) f += w.k * 30 * over + w.c * 4 * Math.max(0, h.rate); // bump stop
      w.load = clamp(f, 0, w.m * G * 8);
      this.body.addForce(mul(h.n, w.load), h.at);
      return h;
    });
  }

  ratio() { return (this.gear < 0 ? -this.spec.reverse : this.spec.gears[this.gear - 1]) * this.spec.final; }

  /** Engine, torque converter and automatic gearbox. Returns torque at the driven wheels. */
  updateDrivetrain(dt, gas, v) {
    const s = this.spec, e = s.engine, driven = this.driven;
    const axle = driven.reduce((t, w) => t + w.spin, 0) / driven.length;
    const G_ = this.ratio(), turbine = axle * G_;

    // Shift on road speed, not wheelspin.
    this.sinceShift += dt;
    this.shift = Math.max(0, this.shift - dt);
    if (this.gear > 0 && this.sinceShift > 0.7) {
      const rpmIn = (g) => ((Math.max(0, v) / s.wheel.radius) * s.gears[g - 1] * s.final) * RPM;
      let next = this.gear;
      if (this.gear < s.gears.length && rpmIn(this.gear) > e.peak * (0.5 + gas * 0.485)) next++;
      else if (this.gear > 1 && rpmIn(this.gear) < e.peak * (0.28 + gas * 0.2) && rpmIn(this.gear - 1) < e.peak * 0.92) next--;
      if (next !== this.gear) { this.gear = next; this.shift = 0.22; this.sinceShift = 0; }
    }

    // Traction control eases the engine when the driven wheels spin; single spinning wheels are braked in step().
    const spinning = driven.reduce((t, w) => t + w.driveSlip, 0) / driven.length;
    this.traction = clamp(this.traction + (this.assists.esc && spinning > 1.3 ? -8 : 2.5) * dt, 0.08, 1);
    const pedal = gas * this.traction * (this.shift > 0 ? 0.4 : 1);

    const w = this.engine, rpm = w * RPM;
    const idle = clamp((e.idle / RPM - w) * 6, 0, 200);
    const torque = pedal * curve(e.torque, rpm) - (1 - pedal) * (12 + e.drag * rpm) + idle;
    const sr = turbine / Math.max(w, 1);
    const pump = this.converter * w * w * clamp((1 - sr) * 7, -0.5, 1);
    this.engine = Math.max(30, w + ((torque - pump) / e.inertia) * dt);
    const boost = sr < 0.85 ? 2 - clamp(sr, 0, 1) / 0.85 : 1;
    return pump * boost * G_ * 0.93;
  }

  /** Electronic stability: brakes single wheels, or eases the brakes on one side, to stop a spin or a rollover. */
  stability(v) {
    const out = [0, 0, 0, 0], ease = [1, 1], b = this.body, s = this.spec;
    if (v < 3) return { add: out, ease };
    const base = s.front.z - s.rear.z, yaw = dot(b.toWorld(b.w), [0, 1, 0]);
    const grip = Math.max(...this.wheels.map((w) => SURFACES[w.surface].mu)) * s.tyre.mu * this.gripScale;
    const want = clamp((v * this.steer) / (base + 0.0045 * v * v), (-0.85 * grip * G) / v, (0.85 * grip * G) / v);
    const err = yaw - want; // positive: turning further left than asked
    const spin = Math.abs(err) - 0.06;
    // Wheels 0 and 2 are on the left, 1 and 3 on the right.
    if (spin > 0) out[err > 0 ? 1 : 0] += Math.min(3800, spin * 16000) * (s.mass / 3900);
    if (spin > 0) ease[err > 0 ? 0 : 1] = clamp(1 - spin * 6, 0.1, 1);
    const lean = Math.abs(this.accel[0]) - s.leanLimit, size = s.mass / 3900;
    if (lean > 0) { out[this.accel[0] > 0 ? 1 : 0] += Math.min(4200, lean * 4000) * size; this.traction = Math.min(this.traction, 0.3); }
    return { add: out, ease };
  }

  /** One tyre: slip builds a carcass deflection, which gives grip that peaks and then lets go. */
  tyre(dt, w, hit, drive, brake, gearInertia) {
    const s = this.spec, t = s.tyre, R = s.wheel.radius, I = s.wheel.inertia + gearInertia;
    let fx = 0;
    w.slip = w.brakeSlip = w.driveSlip = w.grip = 0;
    if (hit && w.load > 1) {
      const b = this.body, surf = SURFACES[w.surface];
      const dir = add(mul(b.fwd, Math.cos(w.steer)), mul(b.left, Math.sin(w.steer)));
      const f = norm(sub(dir, mul(hit.n, dot(dir, hit.n)))), l = cross(hit.n, f);
      const vel = b.velAt(hit.at), vx = dot(vel, f), vy = dot(vel, l), sx = vx - w.spin * R;
      const V = Math.max(Math.abs(vx), Math.abs(w.spin * R), Math.abs(vy));
      w.ux = (w.ux + sx * dt) / (1 + (V / t.relaxX) * dt);
      w.uy = (w.uy + vy * dt) / (1 + (V / t.relaxY) * dt);
      const px = t.slipX * surf.soft, py = t.slipY * surf.soft;
      let kx = w.ux / t.relaxX / px, ky = w.uy / t.relaxY / py, slip = Math.hypot(kx, ky);
      if (V < 1 && slip > 1.5) { w.ux *= 1.5 / slip; w.uy *= 1.5 / slip; kx *= 1.5 / slip; ky *= 1.5 / slip; slip = 1.5; }
      const mu = t.mu * surf.mu * this.gripScale * clamp(1 - t.loadSense * (w.load / (w.m * G) - 1), 0.6, 1.15);
      const max = (w.grip = mu * w.load), k = slip > 1e-6 ? (max * gripCurve(slip)) / slip : max * TYRE_C * TYRE_B;
      fx = -k * kx;
      let fy = -k * ky;
      // Near a standstill the tyre is a spring; damp it so the vehicle settles instead of rocking.
      const still = 1 - Math.min(1, V / 1.5);
      if (still > 0 && slip < 1) {
        const stiff = Math.sqrt((max * TYRE_C * TYRE_B * w.m) / (py * t.relaxY));
        fy -= still * stiff * vy;
        fx -= still * (w.locked ? stiff : (0.25 * I) / (R * R * dt)) * sx;
        const m = Math.hypot(fx, fy);
        if (m > max) { fx *= max / m; fy *= max / m; }
      }
      b.addForce(add(mul(f, fx), mul(l, fy)), hit.at);
      w.slip = slip;
      const along = vx >= 0 ? kx : -kx;
      w.brakeSlip = Math.max(0, along);
      w.driveSlip = Math.max(0, this.gear < 0 ? kx : -kx);
      brake += t.rolling * surf.roll * w.load * R;
    }
    w.spin += ((drive - fx * R) / I) * dt;
    const stop = (brake / I) * dt;
    w.locked = Math.abs(w.spin) <= stop;
    w.spin = w.locked ? 0 : w.spin - Math.sign(w.spin) * stop;
    w.angle = (w.angle + w.spin * dt) % (Math.PI * 2);
  }

  get speedKmh() { return dot(this.body.vel, this.body.fwd) * 3.6; }
  get rpm() { return this.engine * RPM; }
  get flipped() { return this.body.up[1] < 0.35; }
  /** 0 = gripping, 1 = tyres at the limit, above 1 = sliding. Drives screech sound and smoke. */
  get skid() { return Math.max(...this.wheels.map((w) => (w.grounded && Math.hypot(...this.body.vel) > 1.5 ? w.slip : 0))); }

  /** Pose for the 3D model. Model origin: on the ground under the centre of mass, facing +Z. */
  pose() {
    const s = this.spec, b = this.body;
    return {
      position: sub(b.pos, mul(b.up, s.cgHeight)),
      quaternion: [...b.q],
      wheels: this.wheels.map((w) => ({ x: w.x, y: s.wheel.radius + w.travel - w.sag, z: w.z, steer: w.steer, spin: w.angle })),
    };
  }

  getState() { return { ...pick(this, STATE), body: pick(this.body, ['pos', 'q', 'vel', 'w']), wheels: this.wheels.map((w) => pick(w, WHEEL)) }; }
  setState(st) {
    const c = JSON.parse(JSON.stringify(st));
    for (const k of STATE) this[k] = c[k];
    Object.assign(this.body, c.body);
    this.body.updateAxes();
    c.wheels.forEach((w, i) => Object.assign(this.wheels[i], w));
  }
}
const STATE = ['steer', 'gear', 'shift', 'sinceShift', 'engine', 'traction', 'reverseHold', 'accel', 'maxKmh', 'gripScale'];
const WHEEL = ['spin', 'angle', 'steer', 'travel', 'load', 'ux', 'uy', 'grip', 'locked', 'grounded', 'surface', 'slip', 'brakeSlip', 'driveSlip'];
