import { Vehicle } from './vehicle.js';

/** A loaded long-wheelbase box ambulance (Sprinter class). Change values here to retune. */
export const AMBULANCE = {
  maxKmh: 90, // speed limiter: the number to change for a slower or faster ambulance
  reverseKmh: 18,
  mass: 3900,
  inertia: [12500, 13000, 3000], // pitch, yaw, roll, kg m2
  size: { length: 6.6, width: 2.05, height: 2.75, clearance: 0.3 },
  cgHeight: 0.95,
  front: { z: 2.0, track: 1.71, hz: 1.35, damping: 0.33, antiRoll: 38000 },
  rear: { z: -1.665, track: 1.71, hz: 1.65, damping: 0.33, antiRoll: 14000 },
  travel: 0.2,
  wheel: { radius: 0.345, inertia: 1.6 },
  tyre: { mu: 0.89, slipX: 0.11, slipY: 0.15, relaxX: 0.28, relaxY: 0.45, loadSense: 0.09, rolling: 0.012 },
  steer: { lock: 0.62, rate: 0.75, centreRate: 1.1 },
  engine: {
    torque: [[600, 180], [1000, 270], [1400, 360], [2400, 360], [3000, 340], [3800, 302], [4300, 230], [4700, 0]], // rpm, Nm
    idle: 750, peak: 3800, inertia: 0.35, drag: 0.012,
  },
  gears: [4.38, 2.86, 1.92, 1.37, 1.0, 0.82, 0.73],
  reverse: 3.42,
  final: 3.92,
  drive: 'all', // or 'front', 'rear'. Four-wheel drive, so it can climb in snow and sand
  brake: { front: 4300, rear: 2700, hand: 3600 }, // Nm per wheel
  aero: { front: 2.6, side: 11, top: 18, height: 0.45 }, // drag area m2, height of the push above the centre of mass
  leanLimit: 6.4, // sideways m/s2 where the stability system steps in to prevent a rollover
};

export class Ambulance extends Vehicle {
  /** @param opts { x, z, yaw, spec } `spec` overrides any AMBULANCE value */
  constructor(world, opts = {}) { super(world, { ...opts, spec: { ...AMBULANCE, ...opts.spec } }); }
}
