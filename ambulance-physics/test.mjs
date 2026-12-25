// Run: node ambulance-physics/test.mjs
import assert from 'node:assert/strict';
import { World, Ambulance, Helicopter, Car, CARS, updateAll } from './index.js';

const FPS = 60;
const flat = (surface = 'asphalt', extra = {}) => new World({ ground: () => ({ y: 0, nx: 0, ny: 1, nz: 0, surface }), ...extra });
function run(v, seconds, each, fps = FPS) {
  for (let i = 1; i <= Math.round(seconds * fps); i++) { v.update(1 / fps); if (each && each(i / fps) === false) return i / fps; }
  return seconds;
}
const rolling = (world, kmh, assists) => {
  const a = new Ambulance(world);
  Object.assign(a.assists, assists);
  a.body.vel = [0, 0, kmh / 3.6];
  a.gear = 5;
  for (const w of a.wheels) { w.spin = kmh / 3.6 / a.spec.wheel.radius; w.locked = false; }
  run(a, 0.3);
  return a;
};
const flying = (world, input = {}, height = 30) => {
  const h = new Helicopter(world, { running: true });
  h.input.climb = 1;
  run(h, 60, () => h.altitude < height);
  h.input.climb = 0;
  run(h, 6);
  Object.assign(h.input, input);
  return h;
};
const finite = (v) => [...v.body.pos, ...v.body.vel, ...v.body.q, ...v.body.w].every(Number.isFinite);
const between = (name, v, lo, hi, unit = '') => { console.log(`   ${name}: ${v.toFixed(2)}${unit}  (allowed ${lo} to ${hi})`); assert.ok(v >= lo && v <= hi, `${name} = ${v}`); };
let failed = 0;
const test = (name, fn) => { try { fn(); console.log(`ok   ${name}`); } catch (e) { failed++; console.log(`FAIL ${name}: ${e.message}`); } };

test('ambulance: stands still on its springs, also on a hill', () => {
  const s = Math.sin(0.15), c = Math.cos(0.15);
  for (const world of [flat(), new World({ ground: (x, z) => ({ y: z * Math.tan(0.15), nx: 0, ny: c, nz: -s, surface: 'asphalt' }) })]) {
    const a = new Ambulance(world);
    run(a, 3);
    const p = [...a.body.pos];
    run(a, 20);
    between('creep in 20 s', Math.hypot(...a.body.pos.map((v, i) => v - p[i])), 0, 0.02, ' m');
  }
});

test('ambulance: speeds up like a loaded van and stops at the limiter', () => {
  const a = new Ambulance(flat());
  a.input.throttle = 1;
  between('0-50 km/h', run(a, 60, () => a.speedKmh < 50), 4.5, 7.5, ' s');
  run(a, 60);
  between('top speed', a.speedKmh, 88, 91, ' km/h');
  a.maxKmh = 60;
  a.input.throttle = 0; a.input.brake = 1;
  run(a, 10, () => a.speedKmh > 20);
  a.input.brake = 0; a.input.throttle = 1;
  run(a, 30);
  between('top speed after setting 60', a.speedKmh, 58, 61, ' km/h');
});

test('ambulance: braking distance from 80 km/h depends on the road', () => {
  const stop = (surface) => { const a = rolling(flat(surface), 80), z = a.body.pos[2]; a.input.brake = 1; run(a, 60, () => a.speedKmh > 0.5); return a.body.pos[2] - z; };
  between('dry', stop('asphalt'), 26, 36, ' m');
  between('wet', stop('wet'), 36, 52, ' m');
  between('sand', stop('sand'), 40, 75, ' m');
  between('snow', stop('snow'), 65, 110, ' m');
  between('ice', stop('ice'), 170, 300, ' m');
});

const slope = (deg, surface) => { const t = (deg * Math.PI) / 180; return new World({ ground: (x, z) => ({ y: z * Math.tan(t), nx: 0, ny: Math.cos(t), nz: -Math.sin(t), surface }) }); };

test('ambulance: parks on and climbs steep roads, also in snow', () => {
  for (const [deg, surface, least] of [[30, 'asphalt', 3], [20, 'asphalt', 15], [10, 'snow', 10], [8, 'sand', 10]]) {
    const a = new Ambulance(slope(deg, surface));
    const z = a.body.pos[2];
    run(a, 10);
    between(`${deg} deg ${surface}, slip while parked`, Math.abs(a.body.pos[2] - z), 0, 0.05, ' m');
    a.input.throttle = 1;
    run(a, 15);
    between('   climbing speed', a.speedKmh, least, 90, ' km/h');
  }
});

test('ambulance: brakes straight with one side on ice', () => {
  const a = rolling(new World({ ground: (x) => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: x > 0 ? 'ice' : 'asphalt' }) }), 70);
  a.input.brake = 1;
  let turn = 0;
  run(a, 12, () => { turn = Math.max(turn, Math.abs(Math.atan2(a.body.fwd[0], a.body.fwd[2])) * 57.3); });
  between('turned', turn, 0, 20, ' deg');
});

test('cars: every type drives, stops and stays on its wheels', () => {
  for (const type of Object.keys(CARS)) {
    const c = new Car(flat(), type);
    c.input.throttle = 1;
    run(c, 60);
    const top = c.speedKmh;
    let up = 1;
    for (const s of [1, -1, 1]) { c.input.steer = s; run(c, 2, () => { up = Math.min(up, c.body.up[1]); }); }
    Object.assign(c.input, { steer: 0, throttle: 0, brake: 1 });
    run(c, 30, () => c.speedKmh > 0.4);
    c.input.brake = 0;
    run(c, 3);
    assert.ok(Math.abs(top - CARS[type].maxKmh) < 3, `${type} top speed ${top}`);
    assert.ok(up > 0.97, `${type} leans too far`);
    assert.ok(Math.hypot(...c.body.vel) < 0.01, `${type} does not settle`);
  }
});

test('crashes: momentum is kept, nobody passes through, nobody is launched', () => {
  const w = flat();
  const hit = (a, b) => {
    const p = (v) => v.body.vel.map((x) => x * v.spec.mass), before = p(a).map((x, i) => x + p(b)[i]);
    const at = [a.body.pos, b.body.pos].map((x) => [...x]);
    let top = 0, dv = 0;
    a.onCrash = (e) => { if (!dv) { dv = e.dv; const now = p(a).map((x, i) => x + p(b)[i]); between('   momentum change', Math.hypot(now[0] - before[0], now[2] - before[2]) / (a.spec.mass + b.spec.mass), 0, 1.5, ' m/s'); } };
    for (let i = 0; i < 240; i++) { updateAll([a, b], 1 / 60); top = Math.max(top, a.pose().position[1], b.pose().position[1]); }
    assert.ok(dv > 1, 'no crash happened');
    between('   height', top, -0.1, 0.4, ' m');
    return at;
  };
  const go = (v, kmh) => { v.body.vel = v.body.fwd.map((x) => (x * kmh) / 3.6); v.gear = v.spec.gears.length; for (const x of v.wheels) { x.spin = kmh / 3.6 / v.spec.wheel.radius; x.locked = false; } return v; };
  const a = go(new Ambulance(w, { z: -20 }), 70), b = go(new Car(w, 'small', { z: 20, yaw: Math.PI }), 70);
  hit(a, b);
  assert.ok(a.body.pos[2] < b.body.pos[2], 'passed through');
  hit(go(new Car(w, 'truck', { z: -20 }), 70), new Ambulance(w, { x: 1.5, yaw: Math.PI / 2 }));
});

test('crashes: overlapping cars slide apart, a light car under a truck is not pushed into the road', () => {
  const w = flat(), a = new Car(w, 'fast'), b = new Car(w, 'small', { x: 0.2, z: 0.3 });
  for (let i = 0; i < 240; i++) updateAll([a, b], 1 / 60);
  for (const c of [a, b]) { between('height', c.pose().position[1], -0.05, 0.05, ' m'); assert.ok(c.body.up[1] > 0.99); }
  const t = new Car(w, 'truck'), s = new Car(w, 'crazy', { x: 0.2 });
  t.body.pos[1] += 1.5;
  let low = 0;
  for (let i = 0; i < 300; i++) { updateAll([t, s], 1 / 60); low = Math.min(low, s.body.pos[1] - s.spec.cgHeight); }
  between('lowest point', low, -0.45, 0, ' m');
});

test('ambulance: nose dives when braking, body leans out of a turn', () => {
  const a = rolling(flat(), 60);
  a.input.brake = 1;
  run(a, 1);
  between('dive', (Math.asin(-a.body.fwd[1]) * 180) / Math.PI, 0.8, 4, ' deg');
  const t = rolling(flat(), 45);
  t.input.steer = 1; t.input.throttle = 0.3;
  run(t, 1.5);
  assert.ok(t.body.left[1] < 0, 'must lean away from the turn');
  between('lean', (Math.asin(-t.body.left[1]) * 180) / Math.PI, 1.5, 8, ' deg');
  assert.ok(t.body.pos[0] < 0, 'steer +1 must turn right (-X)');
});

test('ambulance: full-lock turning circle of a long van', () => {
  const a = new Ambulance(flat());
  a.input.steer = 1;
  let lo = Infinity, hi = -Infinity;
  run(a, 60, (t) => { a.input.throttle = a.speedKmh < 7 ? 0.2 : 0; if (t > 20) { const x = a.body.pos[0] + a.body.fwd[0] * 2 + a.body.left[0] * 0.85; lo = Math.min(lo, x); hi = Math.max(hi, x); } });
  between('outer front wheel', hi - lo, 12, 15.5, ' m');
});

test('ambulance: stability control prevents the rollover that happens without it', () => {
  const swerve = (kmh, esc) => {
    const a = rolling(flat(), kmh, { esc });
    let up = 1;
    a.input.throttle = 0.3;
    for (const s of [1, -1, 1]) { a.input.steer = s; run(a, 2, () => { up = Math.min(up, a.body.up[1]); }); }
    return (Math.acos(Math.min(1, up)) * 180) / Math.PI;
  };
  for (const kmh of [50, 70, 90]) between(`lean with help, ${kmh} km/h`, swerve(kmh, true), 0, 14, ' deg');
  between('lean without help, 90 km/h', swerve(90, false), 45, 181, ' deg');
});

test('ambulance: reverses when the brake is held, and handbrake holds', () => {
  const a = new Ambulance(flat());
  a.input.brake = 1;
  run(a, 8);
  between('reverse', a.speedKmh, -19, -15, ' km/h');
  a.input.brake = 0; a.input.handbrake = true;
  run(a, 5);
  between('after handbrake', Math.abs(a.speedKmh), 0, 0.2, ' km/h');
});

test('ambulance: cannot drive through a wall, and reports the crash', () => {
  const a = rolling(flat('asphalt', { boxes: [{ x: 0, z: 40, hx: 20, hz: 2, y0: 0, y1: 10 }] }), 70);
  let dv = 0;
  a.onCrash = (e) => { dv = Math.max(dv, e.dv); };
  a.input.throttle = 1;
  run(a, 5);
  between('crash', dv, 15, 24, ' m/s');
  between('front bumper', a.body.pos[2] + 3.3, 30, 38.1, ' m');
});

test('ambulance: strong wind lifts and carries it', () => {
  const a = new Ambulance(flat('asphalt', { wind: () => [60, 60, 0] }));
  let y = 0;
  run(a, 4, () => { y = Math.max(y, a.body.pos[1]); });
  assert.ok(finite(a));
  between('height reached', y, 1.5, 400, ' m');
});

test('helicopter: spools up, climbs, hovers in place', () => {
  const h = new Helicopter(flat());
  h.engineOn = true;
  h.input.climb = 1;
  between('time to lift off', run(h, 40, () => h.altitude < 0.5), 9, 17, ' s');
  run(h, 8);
  between('climb rate', h.climbRate, 3.5, 4.5, ' m/s');
  h.input.climb = 0;
  run(h, 8);
  const p = [...h.body.pos];
  let off = 0;
  run(h, 30, () => { off = Math.max(off, Math.hypot(...h.body.pos.map((v, i) => v - p[i]))); });
  between('drift in 30 s of hover', off, 0, 0.8, ' m');
  between('hover power', h.powerUsed / 1000, 400, 700, ' kW');
});

test('helicopter: speed limit holds and stopping takes distance', () => {
  const h = flying(flat(), { forward: 1 });
  let top = 0;
  run(h, 40, () => { top = Math.max(top, h.speedKmh); });
  between('top speed', top, 106, 113, ' km/h');
  const z = h.body.pos[2], y = h.body.pos[1];
  h.input.forward = 0;
  between('time to stop', run(h, 60, () => h.speedKmh > 3), 8, 18, ' s');
  between('distance to stop', h.body.pos[2] - z, 130, 260, ' m');
  between('height change', Math.abs(h.body.pos[1] - y), 0, 2, ' m');
});

test('helicopter: turns on the spot, both ways', () => {
  for (const yaw of [1, -1]) {
    const h = flying(flat(), { yaw });
    const p = [...h.body.pos];
    let off = 0;
    run(h, 30, () => { off = Math.max(off, Math.hypot(h.body.pos[0] - p[0], h.body.pos[2] - p[2])); });
    between('wander in 3 turns', off, 0, 2.5, ' m');
  }
});

test('helicopter: banks into a turn at speed without losing height', () => {
  const h = flying(flat(), { forward: 1 });
  run(h, 20);
  h.input.yaw = 1;
  const y = h.body.pos[1];
  run(h, 8);
  between('bank', (Math.asin(h.body.left[1]) * 180) / Math.PI, 5, 22, ' deg');
  between('height change', Math.abs(h.body.pos[1] - y), 0, 3, ' m');
  between('speed', h.speedKmh, 90, 116, ' km/h');
});

test('helicopter: holds position in steady and gusty wind', () => {
  let t = 0;
  const h = flying(flat('asphalt', { wind: () => [8 + 4 * Math.sin(t * 0.9), 0, 3 * Math.sin(t * 0.5)] }));
  run(h, 15, () => { t += 1 / FPS; });
  const p = [...h.body.pos];
  let off = 0;
  run(h, 30, () => { t += 1 / FPS; off = Math.max(off, Math.hypot(h.body.pos[0] - p[0], h.body.pos[2] - p[2])); });
  between('drift', off, 0, 5, ' m');
});

test('helicopter: lands softly on a roof', () => {
  const h = new Helicopter(flat('asphalt', { boxes: [{ x: 0, z: 0, hx: 12, hz: 12, y0: 0, y1: 30 }] }), { running: true });
  between('starts on roof', h.body.pos[1] - 1.55, 29.9, 30.1, ' m');
  h.input.climb = 1; run(h, 5);
  h.input.climb = -1; run(h, 20);
  assert.ok(h.onGround && !h.broken);
  between('touchdown', h.touchSpeed, 0, 0.9, ' m/s');
  between('height', h.body.pos[1] - 1.55, 29.9, 30.1, ' m');
});

test('helicopter: rests on the edge of a roof, and on a slope without sliding', () => {
  const h = new Helicopter(flat('asphalt', { boxes: [{ x: 0, z: 0, hx: 8, hz: 8, y0: 0, y1: 30 }] }), { z: 6.5, running: true });
  run(h, 20);
  between('height', h.body.pos[1] - 1.55, 29.9, 30.1, ' m');
  const s = flying(slope(10, 'grass'), { climb: -1 }, 8);
  run(s, 20);
  assert.ok(s.onGround);
  const p = [...s.body.pos];
  run(s, 30);
  between('slide in 30 s', Math.hypot(...s.body.pos.map((v, i) => v - p[i])), 0, 0.05, ' m');
});

test('winch: the load does not pass through a building', () => {
  const h = flying(flat('asphalt', { boxes: [{ x: 0, z: 30, hx: 8, hz: 8, y0: 0, y1: 22 }] }), { winch: 1 });
  run(h, 20);
  h.input.winch = 0; h.attach(90); h.input.forward = 0.5;
  run(h, 25, () => { const [x, y, z] = h.cable.pos; assert.ok(!(Math.abs(x) < 7.9 && Math.abs(z - 30) < 7.9 && y < 21.5), 'load inside the building'); });
  assert.ok(finite(h));
});

test('helicopter: engine failure brings it down, rotor strike breaks it', () => {
  const h = flying(flat());
  h.engineOn = false;
  let hit = 0;
  h.onCrash = (e) => { hit = Math.max(hit, e.dv); };
  run(h, 20);
  assert.ok(h.body.pos[1] < 3 && finite(h));
  between('impact', hit, 3, 25, ' m/s');
  const g = flying(flat('asphalt', { boxes: [{ x: 0, z: 60, hx: 30, hz: 3, y0: 0, y1: 60 }] }), { forward: 1 });
  let strikes = 0;
  g.onRotorStrike = () => { strikes++; };
  run(g, 25);
  assert.equal(strikes, 1);
  assert.ok(finite(g));
});

test('winch: smooth flying keeps the swing small, rough flying does not, the operator calms it', () => {
  const rescue = () => { const h = flying(flat(), { winch: 1 }); run(h, 15); h.input.winch = 0; h.attach(170); run(h, 25); return h; };
  const peak = (h, secs, fly) => { let m = 0; run(h, secs, (t) => { if (fly) fly(t); m = Math.max(m, h.swing); }); return m; };
  const smooth = rescue();
  between('hover', peak(smooth, 10), 0, 3, ' deg');
  between('smooth flight', peak(smooth, 25, (t) => { smooth.input.forward = Math.min(1, t / 10); }), 1, 19, ' deg');
  between('speed with cable', smooth.speedKmh, 34, 42, ' km/h');
  const rough = rescue();
  between('rough flight', peak(rough, 25, (t) => { rough.input.forward = Math.sin(t * 0.75) > 0 ? 1 : -1; }), 20, 80, ' deg');
  rough.input.forward = 0;
  rough.input.steady = 1;
  run(rough, 10);
  between('10 s with an operator', peak(rough, 3), 0, 5, ' deg');
});

test('same result at 30, 60 and 120 fps', () => {
  const ends = [30, 60, 120].map((fps) => {
    const a = new Ambulance(flat());
    a.input.throttle = 1; run(a, 5, null, fps);
    a.input.steer = 0.5; run(a, 3, null, fps);
    return a.body.pos;
  });
  for (const e of ends.slice(1)) between('difference', Math.hypot(...e.map((v, i) => v - ends[0][i])), 0, 0.1, ' m');
});

test('saved state continues identically', () => {
  const w = flat(), a = rolling(w, 60), h = flying(w, { forward: 1, winch: 1 });
  a.input.steer = 0.6; run(a, 1); run(h, 4);
  const a2 = new Ambulance(w), h2 = new Helicopter(w);
  a2.setState(JSON.parse(JSON.stringify(a.getState()))); h2.setState(JSON.parse(JSON.stringify(h.getState())));
  a2.input = { ...a.input }; h2.input = { ...h.input };
  a2.stepper.left = a.stepper.left; h2.stepper.left = h.stepper.left;
  for (const v of [a, a2, h, h2]) run(v, 4);
  assert.deepEqual(a2.body.pos, a.body.pos);
  assert.deepEqual(h2.body.pos, h.body.pos);
});

test('ten minutes of random driving and flying over bumps never breaks the numbers', () => {
  let seed = 7;
  const rnd = () => ((seed = (seed * 16807) % 2147483647) / 2147483647) * 2 - 1;
  const names = ['asphalt', 'wet', 'sand', 'snow', 'ice', 'grass'];
  const y = (x, z) => 1.2 * Math.sin(x / 9) * Math.cos(z / 13);
  const world = new World({
    ground: (x, z) => {
      const dx = (y(x + 0.1, z) - y(x - 0.1, z)) / 0.2, dz = (y(x, z + 0.1) - y(x, z - 0.1)) / 0.2, l = Math.hypot(dx, 1, dz);
      return { y: y(x, z), nx: -dx / l, ny: 1 / l, nz: -dz / l, surface: names[Math.abs(Math.floor(x / 30) + Math.floor(z / 30)) % names.length] };
    },
    boxes: Array.from({ length: 25 }, (_, i) => ({ x: (i % 5) * 70 - 110, z: Math.floor(i / 5) * 70 - 110, hx: 6, hz: 9, y0: -5, y1: 12, yaw: i })),
  });
  const a = new Ambulance(world), h = new Helicopter(world, { running: true });
  let flips = 0;
  for (let s = 0; s < 300; s++) {
    Object.assign(a.input, { steer: rnd(), throttle: Math.max(0, rnd() + 0.5), brake: Math.max(0, rnd() - 0.4), handbrake: rnd() > 0.85 });
    Object.assign(h.input, { forward: rnd(), side: rnd(), climb: rnd() + 0.1, yaw: rnd(), winch: rnd() });
    run(a, 2); run(h, 2);
    assert.ok(finite(a) && finite(h), `broke at ${s * 2} s`);
    assert.ok(Math.hypot(...a.body.vel) < 60 && Math.hypot(...h.body.vel) < 80, `ran away at ${s * 2} s`);
    assert.ok(a.body.pos[1] > y(a.body.pos[0], a.body.pos[2]) - 1, `fell through the ground at ${s * 2} s`);
    if (a.flipped) { flips++; a.placeAt(a.body.pos[0], a.body.pos[2]); }
    if (h.broken) h.placeAt(rnd() * 20, rnd() * 20), (h.omega = 40);
  }
  console.log(`   rollovers on the way: ${flips}`);
});

test('cost per frame', () => {
  const w = flat('asphalt', { boxes: Array.from({ length: 200 }, (_, i) => ({ x: i * 40 + 30, z: 0, hx: 8, hz: 8, y0: 0, y1: 20 })) });
  for (const [name, v] of [['ambulance', rolling(w, 60)], ['helicopter', flying(w)]]) {
    run(v, 5);
    const t = performance.now();
    run(v, 30);
    between(name, (performance.now() - t) / (30 * FPS), 0, 4, ' ms');
  }
});

console.log(failed ? `\n${failed} failed` : '\nall passed');
process.exit(failed ? 1 : 0);
