// Drives the original JavaScript ambulance through a set of tests and writes down what it did,
// so the C# version can be compared with it. Run: node traces.mjs > traces.json
import { World, Ambulance } from '../../../ambulance-physics/index.js';

const HZ = 480, EVERY = 48;
const grounds = {
  asphalt: () => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: 'asphalt' }),
  wet: () => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: 'wet' }),
  snow: () => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: 'snow' }),
  split: (x) => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: x > 0 ? 'ice' : 'asphalt' }),
  hill: (x, z) => ({ y: z * Math.tan(0.2), nx: 0, ny: Math.cos(0.2), nz: -Math.sin(0.2), surface: 'asphalt' }),
  // Rolling bumps, 12 m long and 12 cm high.
  bumps: (x, z) => {
    const k = (2 * Math.PI) / 12, d = 0.06 * k * Math.cos(k * z), l = Math.hypot(1, d);
    return { y: 0.06 * Math.sin(k * z), nx: 0, ny: 1 / l, nz: -d / l, surface: 'asphalt' };
  },
};
const none = { steer: 0, throttle: 0, brake: 0, handbrake: false };
const cases = [
  { name: 'full gas from standstill', ground: 'asphalt', parts: [[25, { throttle: 1 }]] },
  { name: 'full braking from 80, dry', ground: 'asphalt', from: [80, 5], parts: [[0.3, {}], [6, { brake: 1 }]] },
  { name: 'full braking from 80, wet', ground: 'wet', from: [80, 5], parts: [[0.3, {}], [8, { brake: 1 }]] },
  { name: 'slalom at 70', ground: 'asphalt', from: [70, 5], parts: [[0.3, {}], ...[1, -1, 1, -1].map((s) => [2, { steer: s, throttle: 0.4 }]), [3, {}]] },
  { name: 'full lock circle', ground: 'asphalt', parts: [[20, { steer: 1, throttle: 0.15 }]] },
  { name: 'reverse, then forward', ground: 'asphalt', parts: [[6, { brake: 1 }], [6, { throttle: 1, steer: -0.5 }]] },
  { name: 'gas and swerve on snow', ground: 'snow', parts: [[10, { throttle: 1 }], [3, { throttle: 1, steer: 1 }], [5, { brake: 1 }]] },
  { name: 'braking with one side on ice', ground: 'split', from: [70, 5], parts: [[0.3, {}], [8, { brake: 1 }]] },
  { name: 'parked, then up a hill', ground: 'hill', parts: [[3, {}], [10, { throttle: 1 }]] },
  { name: 'handbrake turn', ground: 'asphalt', from: [50, 4], parts: [[0.3, {}], [3, { steer: 1, handbrake: true }]] },
  { name: 'fast over bumps', ground: 'bumps', from: [60, 5], parts: [[10, { throttle: 0.8 }]] },
  { name: 'strong side wind', ground: 'asphalt', from: [80, 6], wind: [25, 0, 0], parts: [[6, { throttle: 0.6 }]] },
];

const out = cases.map((c) => {
  const a = new Ambulance(new World({ ground: grounds[c.ground], wind: () => c.wind || [0, 0, 0] }));
  if (c.from) {
    a.body.vel = a.body.fwd.map((v) => (v * c.from[0]) / 3.6);
    a.gear = c.from[1];
    for (const w of a.wheels) { w.spin = c.from[0] / 3.6 / a.spec.wheel.radius; w.locked = false; }
  }
  const samples = [];
  let n = 0;
  for (const [seconds, input] of c.parts) {
    Object.assign(a.input, none, input);
    for (let i = 0; i < Math.round(seconds * HZ); i++) {
      a.step(1 / HZ);
      if (++n % EVERY === 0) samples.push([...a.body.pos, ...a.body.q, ...a.body.vel, ...a.body.w, a.gear, a.rpm]);
    }
  }
  return { name: c.name, ground: c.ground, from: c.from || null, wind: c.wind || [0, 0, 0], parts: c.parts.map(([s, i]) => ({ steps: Math.round(s * HZ), ...none, ...i })), samples };
});
process.stdout.write(JSON.stringify({ every: EVERY, cases: out }));
