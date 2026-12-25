// Rescue helicopter: rotor thrust from blade-element and momentum theory, tail rotor, engine,
// a stabilised autopilot like the real aircraft has, and a winch cable that swings.
import { G, RHO, axis, clamp, approach, add, sub, mul, dot, len, Body, Stepper, pointContact, collideBoxes, pushOut, pick } from './core.js';

/** Light twin rescue helicopter (H145 class). Change values here to retune. */
export const HELICOPTER = {
  maxKmh: 110, // forward speed limit: the number to change for a slower or faster helicopter
  backKmh: 30,
  sideKmh: 40,
  cableKmh: 40, // speed limit while the cable is out
  cableTilt: 0.13, // gentler tilt while the cable is out, so smooth flying keeps the swing small
  climb: 4, // m/s
  descend: 3,
  maxTilt: 0.3, // rad, about 17 degrees: sets how hard it can speed up and stop
  yawRate: 0.7, // rad/s in a hover
  mass: 3400,
  inertia: [9000, 8500, 2600], // pitch, yaw, roll, kg m2
  size: { length: 9, width: 2, height: 2.6 },
  cgHeight: 1.55, // above the skids
  skids: { x: 1.15, z: [1.6, 0.8, 0, -0.75, -1.5] },
  rotor: { radius: 5.4, omega: 40, solidity: 0.078, lift: 5.7, drag: 0.011, hub: 1.75, stiffness: 150000, lag: 0.08, inertia: 3200, spoolTime: 12 },
  tail: { arm: 6.4, max: 6500, lag: 0.1, fin: 1.6 },
  power: 960000, // W at the rotor
  drag: { side: 9, vertical: 8, front: 2.2 }, // m2
  winch: { x: -1.35, y: 0.55, z: 0.5, max: 60, rate: 1.1, hook: 6 },
};

export class Helicopter {
  /** @param opts { x, z, y, yaw, running, spec } `y` picks which roof to start on; `running` starts with the rotor turning */
  constructor(world, { x = 0, z = 0, y = Infinity, yaw = 0, running = false, spec = {} } = {}) {
    this.world = world;
    this.spec = { ...HELICOPTER, ...spec };
    this.maxKmh = this.spec.maxKmh;
    /** All -1..1: forward, side (right +), climb, yaw (right +), winch (+1 lowers). steady 0..1: operator calming the cable. */
    this.input = { forward: 0, side: 0, climb: 0, yaw: 0, winch: 0, steady: 0 };
    this.engineOn = running;
    this.onCrash = null; // ({ dv, x, y, z }) => void
    this.onRotorStrike = null; // () => void
    this.stepper = new Stepper(240);
    this.placeAt(x, z, yaw, y);
    if (running) this.omega = this.spec.rotor.omega;
  }

  placeAt(x, z, yaw = 0, y = Infinity) {
    const s = this.spec;
    this.body = new Body(s.mass, s.inertia);
    this.body.standOn(this.world.surfaceAt(x, y, z), x, z, yaw, s.cgHeight);
    Object.assign(this, {
      omega: 0, inflow: 0, collective: 0, flapX: 0, flapZ: 0, tail: 0, thrust: 0, powerUsed: 0, rotorAngle: 0,
      trimX: 0, trimZ: 0, trimC: 0, tiltX: 0, tiltZ: 0, heading: yaw, holdY: null, holdXZ: null,
      skidGrip: s.skids.z.flatMap(() => [[0, 0, 0], [0, 0, 0]]),
      broken: false, onGround: true, touchSpeed: 0,
      cable: { length: 0, pos: [0, 0, 0], vel: [0, 0, 0], load: 0, area: 0, tension: 0, onGround: false },
    });
    this.cable.pos = add(this.body.pos, this.winchArm());
  }

  update(dt) { this.stepper.run(dt, (h) => this.step(h)); }

  shape() { const { size: z, cgHeight: c } = this.spec; return { hx: z.width / 2, hz: z.length / 2, y0: -c, y1: z.height - c }; }

  winchArm() { const w = this.spec.winch; return this.body.toWorld([w.x, w.y, w.z]); }

  step(dt) {
    const s = this.spec, b = this.body, R = s.rotor, area = Math.PI * R.radius ** 2;
    const wind = this.world.wind(b.pos[0], b.pos[1], b.pos[2]);
    const air = b.toLocal(sub(b.vel, wind)); // left, up, forward
    const tip = this.omega * R.radius;
    const across = Math.hypot(air[0], air[2]);

    // Rotor: more air flowing down through the disc means less lift for the same blade angle.
    const bite = 0.5 * RHO * area * R.solidity * R.lift;
    this.fly(dt, { wind, tip, across, bite, climbFlow: air[1] });
    this.thrust = Math.max(0, bite * ((tip * tip * this.collective) / 3 + (across * across * this.collective) / 2 - (tip * (air[1] + this.inflow)) / 2));
    if (this.broken) this.thrust *= 0.05;
    const induced = this.thrust / (2 * RHO * area * Math.max(2, Math.hypot(across, this.inflow + air[1])));
    this.inflow += (clamp(induced, 0, 30) - this.inflow) * Math.min(1, dt / 0.12);

    // Ground effect: a cushion of air within about one rotor diameter of the surface.
    const hub = add(b.pos, mul(b.up, R.hub));
    const height = Math.max(hub[1] - this.world.surfaceAt(hub[0], hub[1], hub[2]).y, R.radius * 0.5);
    const cushion = 1 / (1 - Math.min(0.25, (R.radius / (4 * height)) ** 2 / (1 + (across / 12) ** 2)));
    const lift = this.thrust * cushion;

    // The disc tilts with the stick, lags a little and resists being rotated.
    const damp = 2.3 / Math.max(this.omega, 10);
    this.flapX += (this.stickX - damp * b.w[0] - this.flapX) * Math.min(1, dt / R.lag);
    this.flapZ += (this.stickZ - damp * b.w[2] - this.flapZ) * Math.min(1, dt / R.lag);
    const spin = (this.omega / R.omega) ** 2;
    b.addForce(b.toWorld([-lift * Math.sin(this.flapZ), lift * Math.cos(this.flapX) * Math.cos(this.flapZ), lift * Math.sin(this.flapX)]), mul(b.up, R.hub));
    b.addTorque([R.stiffness * spin * this.flapX, 0, R.stiffness * spin * this.flapZ]);

    // Engine holds rotor speed until it runs out of power; then the rotor droops.
    const profile = (RHO * area * R.solidity * R.drag * tip ** 3 * (1 + 4.65 * (across / Math.max(tip, 1)) ** 2)) / 8;
    this.powerUsed = this.thrust * (this.inflow + air[1]) + profile;
    const powered = this.engineOn && !this.broken;
    const spool = R.omega / R.spoolTime;
    if (powered && this.omega < R.omega * 0.9) this.omega += spool * dt;
    else {
      const give = powered ? clamp(this.powerUsed + (R.omega - this.omega) * 400000, 0, s.power) : 0;
      this.omega += ((give - this.powerUsed) / (R.inertia * Math.max(this.omega, 5))) * dt;
    }
    this.omega = clamp(this.omega - (powered ? 0 : 0.4 * dt) - (this.broken ? 25 * dt : 0), 0, R.omega * 1.12);
    this.rotorAngle = (this.rotorAngle + this.omega * dt) % (Math.PI * 2);

    // The engine turning the rotor turns the fuselage the other way; the tail rotor cancels it.
    if (powered && this.omega > 5) b.addTorque([0, -this.powerUsed / this.omega, 0]);
    const tailArm = mul(b.fwd, -s.tail.arm);
    b.addForce(mul(b.left, -this.tail * spin), tailArm);

    // Fuselage and fin.
    const q = -0.5 * RHO * len(air);
    b.addForce(b.toWorld([q * s.drag.side * air[0], q * s.drag.vertical * air[1], q * s.drag.front * air[2]]));
    const finFlow = air[0] - b.w[1] * s.tail.arm;
    b.addForce(mul(b.left, -0.5 * RHO * s.tail.fin * finFlow * (Math.abs(finFlow) + Math.abs(air[2]) * 2)), tailArm);
    b.addForce([0, -s.mass * G, 0]);

    // Skids, then nose, tail and cabin roof for crashes.
    let load = 0;
    const down = -b.vel[1], k = s.skids;
    k.z.forEach((z, i) => [-k.x, k.x].forEach((x, j) => { load += pointContact(b, this.world, [x, -s.cgHeight, z], { hz: 3.5, damp: 0.6, mu: 0.6, share: k.z.length * 2, stick: this.skidGrip[i * 2 + j], dt }); }));
    let scrape = 0;
    for (const p of [[0, -0.7, 2.6], [0, 0.3, -s.tail.arm], [0.9, 1.3, 0], [-0.9, 1.3, 0]]) scrape += pointContact(b, this.world, p, { mu: 0.5 });
    const landed = load > s.mass * G * 0.15;
    if (landed && !this.onGround) {
      this.touchSpeed = down;
      if (down > 3 && this.onCrash) this.onCrash({ dv: down, x: b.pos[0], y: b.pos[1] - s.cgHeight, z: b.pos[2] });
    }
    if (landed || load + scrape === 0) this.onGround = landed;

    this.stepCable(dt, wind);
    b.integrate(dt);
    collideBoxes(b, this.world, this.shape(), 0.4, this.onCrash);
    if (!this.broken && this.omega > 10 && this.rotorHits()) { this.broken = true; if (this.onRotorStrike) this.onRotorStrike(); }
  }

  /** Autopilot: turns stick commands into speeds, holds position and height hands-off, never exceeds the limits. */
  fly(dt, { wind, tip, across, bite, climbFlow }) {
    const s = this.spec, b = this.body, inp = this.input, stick = (k) => axis(inp[k]);
    const ready = this.omega > s.rotor.omega * 0.85 && !this.broken;
    const yaw = Math.atan2(b.fwd[0], b.fwd[2]), sin = Math.sin(yaw), cos = Math.cos(yaw);
    const wantsUp = stick('climb') > 0.05;
    if (!ready || (this.onGround && !wantsUp)) {
      // Sitting on the skids: blades flat, stick centred.
      this.collective = approach(this.collective, 0, 0.12 * dt);
      this.stickX = this.stickZ = 0;
      this.tail = this.powerUsed / Math.max(this.omega, 5) / s.tail.arm;
      Object.assign(this, { trimX: 0, trimZ: 0, trimC: 0, tiltX: 0, tiltZ: 0, heading: yaw, holdY: null, holdXZ: null });
      return;
    }
    const f = b.vel[0] * sin + b.vel[2] * cos, l = b.vel[0] * cos - b.vel[2] * sin; // forward and left speed

    // Speeds the pilot is asking for.
    const cap = (this.cable.length > 2 ? Math.min(this.maxKmh, s.cableKmh) : this.maxKmh) / 3.6;
    const fwd = stick('forward'), side = stick('side');
    const steering = Math.abs(fwd) >= 0.05 || Math.abs(side) >= 0.05;
    let wantF = fwd * (fwd > 0 ? cap : Math.min(cap, s.backKmh / 3.6)), wantL = -side * Math.min(cap, s.sideKmh / 3.6);
    const over = Math.hypot(wantF, wantL) / cap;
    if (over > 1) { wantF /= over; wantL /= over; }
    if (!steering && !this.onGround) {
      if (!this.holdXZ && Math.hypot(f, l) < 0.8) this.holdXZ = [b.pos[0], b.pos[2]];
      if (this.holdXZ) {
        const dx = this.holdXZ[0] - b.pos[0], dz = this.holdXZ[1] - b.pos[2];
        wantF = clamp(0.12 * (dx * sin + dz * cos), -1.5, 1.5);
        wantL = clamp(0.12 * (dx * cos - dz * sin), -1.5, 1.5);
      }
    } else this.holdXZ = null;

    // Tilt gives the acceleration, so stopping takes distance. It also cancels drag and the
    // sideways push of the tail rotor; the trims learn whatever is left over.
    const maxTilt = this.cable.length > 2 ? s.cableTilt : s.maxTilt;
    const airF = f - wind[0] * sin - wind[2] * cos, airL = l - wind[0] * cos + wind[2] * sin;
    const flow = (0.5 * RHO * Math.hypot(airF, airL)) / s.mass, dragF = flow * s.drag.front * airF, dragL = flow * s.drag.side * airL;
    const yawSpeed = dot(b.toWorld(b.w), [0, 1, 0]);
    const most = G * Math.tan(maxTilt), errF = wantF - f, errL = wantL - l;
    if (Math.abs(errF) < 1.5) this.trimX = clamp(this.trimX + 0.006 * errF * dt, -0.1, 0.1);
    if (Math.abs(errL) < 1.5) this.trimZ = clamp(this.trimZ + 0.006 * errL * dt, -0.1, 0.1);
    const aF = clamp(0.42 * errF, -most * 0.85, most * 0.85) - (steering ? l * yawSpeed : 0) + dragF;
    const aL = clamp(0.42 * errL, -most * 0.85, most * 0.85) + (steering ? f * yawSpeed : 0) + dragL;
    const lean = (now, want) => clamp((clamp(want, -maxTilt, maxTilt) - now) * 4, -0.5, 0.5); // rad/s: how fast the pilot leans it
    // While yawing, the lean has to move round the fuselage to keep pointing the same way over the ground.
    // The lean that cancels the tail rotor stays put.
    const tailLean = -this.tail / (s.mass * G);
    const rateX = lean(this.tiltX, aF / G + this.trimX) - yawSpeed * (this.tiltZ - tailLean);
    const rateZ = lean(this.tiltZ, -aL / G - this.trimZ + tailLean) + yawSpeed * this.tiltX;
    this.tiltX += rateX * dt;
    this.tiltZ += rateZ * dt;
    const pitch = Math.asin(clamp(-b.fwd[1], -1, 1)), roll = Math.asin(clamp(b.left[1], -1, 1));
    const power = this.thrust * s.rotor.hub + s.rotor.stiffness;
    const hold = (err, w, I, bw) => clamp((I * (bw * bw * err - 1.8 * bw * w)) / power, -0.16, 0.16);
    this.stickX = hold(this.tiltX - pitch, b.w[0] - rateX, s.inertia[0], 2.6);
    this.stickZ = hold(this.tiltZ - roll, b.w[2] - rateZ, s.inertia[2], 3.6) + (s.winch.x * this.cable.tension) / power; // counter the weight at the door

    // Pedals: turn rate falls with speed so turns stay coordinated.
    const turn = -stick('yaw') * Math.min(s.yawRate, 3 / Math.max(Math.abs(f), 1));
    this.heading += turn * dt;
    let off = Math.atan2(Math.sin(this.heading - yaw), Math.cos(this.heading - yaw));
    if (Math.abs(off) > 0.35) { off = Math.sign(off) * 0.35; this.heading = yaw + off; }
    const torque = this.powerUsed / Math.max(this.omega, 5);
    const push = clamp((torque + s.inertia[1] * (3 * off + 2.6 * (turn - b.w[1]))) / s.tail.arm, -s.tail.max, s.tail.max);
    this.tail += (push - this.tail) * Math.min(1, dt / s.tail.lag);

    // Height. Slows the descent near the surface so a normal landing is soft.
    const c = stick('climb'), skids = b.pos[1] - s.cgHeight;
    const above = skids - this.world.surfaceAt(b.pos[0], b.pos[1], b.pos[2]).y;
    let wantV = c > 0 ? c * s.climb : c * Math.min(s.descend, 0.55 + 0.3 * Math.max(0, above));
    if (Math.abs(c) < 0.05) {
      if (this.holdY === null && Math.abs(b.vel[1]) < 0.4) this.holdY = b.pos[1];
      wantV = this.holdY === null ? 0 : clamp(0.8 * (this.holdY - b.pos[1]), -1.5, 1.5);
    } else this.holdY = null;
    const errV = wantV - b.vel[1];
    if (Math.abs(errV) < 2) this.trimC = clamp(this.trimC + 0.6 * errV * dt, -3, 3);
    const hang = this.cable.tension / s.mass;
    const need = (s.mass * (G + hang + this.trimC + clamp(2.4 * errV, -3.5, 3))) / Math.max(0.7, b.up[1]);
    const angle = (need / bite + (tip * (climbFlow + this.inflow)) / 2) / ((tip * tip) / 3 + (across * across) / 2);
    this.collective = approach(this.collective, clamp(angle, 0, 0.3), 0.25 * dt);
  }

  /** Winch: a weight on a cable. It swings when the flying is rough and drags the helicopter with it. */
  stepCable(dt, wind) {
    const w = this.spec.winch, b = this.body, c = this.cable, arm = this.winchArm(), top = add(b.pos, arm);
    c.length = clamp(c.length + axis(this.input.winch) * w.rate * dt, 0, w.max);
    const m = w.hook + c.load;
    if (c.length < 0.4) { // hauled in: hangs at the door until detach() takes it inside
      Object.assign(c, { pos: add(top, [0, -c.length, 0]), vel: b.velAt(arm), tension: m * G, onGround: false });
      b.addForce([0, -m * G, 0], arm);
      return;
    }
    const d = sub(c.pos, top), dist = len(d) || 1e-6, n = mul(d, 1 / dist);
    const topVel = b.velAt(arm), rel = sub(c.vel, topVel);
    // Stiff spring for the steel cable. It only pulls.
    const k = m * 1400;
    c.tension = dist > c.length ? Math.max(0, k * (dist - c.length) + 1.2 * Math.sqrt(k * m) * dot(rel, n)) : 0;
    const most = Math.max(1500, 3 * m * G); // the winch slips instead of snapping the cable
    if (c.tension > most) { c.tension = most; c.length = Math.min(w.max, dist - most / k); }
    const airflow = sub(c.vel, add(wind, this.washAt(c.pos))), drag = -0.5 * RHO * (0.06 + c.area) * len(airflow);
    const calm = -m * (0.7 * axis(this.input.steady, 0) + Math.max(0, 1 - c.length / 5)); // near the door the crew can reach the cable
    const f = [-n[0] * c.tension + drag * airflow[0] + calm * rel[0], -n[1] * c.tension + drag * airflow[1] - m * G, -n[2] * c.tension + drag * airflow[2] + calm * rel[2]];
    c.vel = add(c.vel, mul(f, dt / m));
    c.pos = add(c.pos, mul(c.vel, dt));
    pushOut(c.pos, c.vel, this.world, 0.35);
    const g = this.world.surfaceAt(c.pos[0], c.pos[1] + 0.3, c.pos[2]);
    c.onGround = c.pos[1] <= g.y + 0.02;
    if (c.pos[1] < g.y) {
      c.pos[1] = g.y;
      const slow = Math.max(0, 1 - 6 * dt);
      c.vel = [c.vel[0] * slow, Math.max(0, c.vel[1]), c.vel[2] * slow];
    }
    b.addForce(mul(n, c.tension), arm);
  }

  /** Hook a person or stretcher on: weight in kg, frontal area in m2. */
  attach(kg, area = 0.6) { this.cable.load = kg; this.cable.area = area; }
  detach() { this.cable.load = 0; this.cable.area = 0; }

  /** Wind the rotor blows down at a point. Use it for dust, waves, people and vehicles below. */
  washAt(p) {
    const b = this.body, R = this.spec.rotor.radius, below = b.pos[1] + this.spec.rotor.hub - p[1];
    if (below < 0) return [0, 0, 0];
    const r = Math.hypot(p[0] - b.pos[0], p[2] - b.pos[2]) / (R * 0.8);
    const v = this.inflow * 2 * Math.exp(-(r ** 4)) * Math.exp(-below / (R * 6));
    return [0, -v, 0];
  }

  rotorHits() {
    const R = this.spec.rotor, b = this.body, hub = add(b.pos, mul(b.up, R.hub));
    for (let i = 0; i < 12; i++) {
      const a = (i * Math.PI) / 6;
      const p = add(hub, add(mul(b.left, Math.cos(a) * R.radius), mul(b.fwd, Math.sin(a) * R.radius)));
      if (p[1] < this.world.ground(p[0], p[2], p[1]).y) return true;
      for (const o of this.world.near(p[0], p[2])) {
        if (p[1] < o.y0 || p[1] > o.y1) continue;
        const c = Math.cos(o.yaw || 0), s = Math.sin(o.yaw || 0), dx = p[0] - o.x, dz = p[2] - o.z;
        if (Math.abs(dx * c - dz * s) < o.hx && Math.abs(dx * s + dz * c) < o.hz) return true;
      }
    }
    return false;
  }

  repair() { this.broken = false; }

  get speedKmh() { return Math.hypot(this.body.vel[0], this.body.vel[2]) * 3.6; }
  get climbRate() { return this.body.vel[1]; }
  get rotorPercent() { return (this.omega / this.spec.rotor.omega) * 100; }
  get altitude() { const p = this.body.pos, y = p[1] - this.spec.cgHeight; return y - this.world.surfaceAt(p[0], p[1], p[2]).y; }
  /** Cable angle from straight down, in degrees. */
  get swing() {
    const c = this.cable;
    if (c.length < 1 || c.onGround) return 0;
    const d = sub(add(this.body.pos, this.winchArm()), c.pos);
    return (Math.atan2(Math.hypot(d[0], d[2]), d[1]) * 180) / Math.PI;
  }

  /** Pose for the 3D model. Model origin: between the skids at ground level, facing +Z. */
  pose() {
    const b = this.body;
    return { position: sub(b.pos, mul(b.up, this.spec.cgHeight)), quaternion: [...b.q], rotor: this.rotorAngle, tailRotor: (this.rotorAngle * 5.5) % (Math.PI * 2), hook: [...this.cable.pos], cableTop: add(b.pos, this.winchArm()) };
  }

  getState() { return { ...pick(this, STATE), body: pick(this.body, ['pos', 'q', 'vel', 'w']) }; }
  setState(st) {
    const c = JSON.parse(JSON.stringify(st));
    for (const k of STATE) this[k] = c[k];
    Object.assign(this.body, c.body);
    this.body.updateAxes();
  }
}
const STATE = ['engineOn', 'maxKmh', 'omega', 'inflow', 'collective', 'flapX', 'flapZ', 'tail', 'thrust', 'powerUsed', 'rotorAngle', 'trimX', 'trimZ', 'trimC', 'tiltX', 'tiltZ', 'heading', 'holdY', 'holdXZ', 'broken', 'onGround', 'touchSpeed', 'cable', 'skidGrip'];
