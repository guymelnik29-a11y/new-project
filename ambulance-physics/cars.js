// Ordinary traffic: the same physics as the ambulance, built from a few real-world figures per type.
import { Vehicle } from './vehicle.js';

const PETROL = [[0.12, 0.55], [0.3, 0.9], [0.6, 1], [0.8, 0.95], [1, 0.8], [1.1, 0.6], [1.18, 0]]; // share of peak rpm, share of peak torque

/** kg, Nm, wheelbase, length, width, height, centre of mass height, speed limit in km/h, grip. */
function car({ kg, nm, base, L, W, H, cg, kmh, grip = 0.95, drive = 'front', peak = 5500, wheel = 0.31, final = 4.1, front = 0.58, gears = [3.9, 2.25, 1.5, 1.13, 0.87, 0.7], ride = 1.5, roll = 7.5, drag = 0.33, clearance = 0.18 }) {
  const box = (a, b) => (kg * (a * a + b * b)) / 12, track = W * 0.84, brake = kg * 9.81 * 1.25 * grip * wheel;
  return {
    maxKmh: kmh, reverseKmh: 25, mass: kg, cgHeight: cg, leanLimit: roll,
    inertia: [box(L, H) * 0.9, box(L, W) * 0.95, box(W, H) * 1.1],
    size: { length: L, width: W, height: H, clearance },
    front: { z: base * (1 - front), track, hz: ride, damping: 0.32, antiRoll: kg * 13 },
    rear: { z: -base * front, track, hz: ride * 1.12, damping: 0.32, antiRoll: kg * 7 },
    travel: 0.16,
    wheel: { radius: wheel, inertia: 1 * (wheel / 0.31) ** 4 },
    tyre: { mu: grip, slipX: 0.1, slipY: 0.13, relaxX: 0.25, relaxY: 0.4, loadSense: 0.1, rolling: 0.012 },
    steer: { lock: 0.62, rate: 0.9, centreRate: 1.3 },
    engine: { torque: PETROL.map(([r, t]) => [r * peak, t * nm]), idle: Math.min(800, peak * 0.2), peak, inertia: 0.18 + nm / 2500, drag: 0.006 + nm / 60000 },
    gears, reverse: 3.4, final, drive,
    brake: { front: brake * 0.33, rear: brake * 0.17, hand: brake * 0.25 },
    aero: { front: drag * W * H * 0.85, side: L * H * 0.8, top: L * W, height: H * 0.12 },
  };
}

export const CARS = {
  small: car({ kg: 1050, nm: 120, base: 2.4, L: 3.7, W: 1.65, H: 1.5, cg: 0.54, kmh: 90 }),
  family: car({ kg: 1500, nm: 220, base: 2.7, L: 4.6, W: 1.82, H: 1.48, cg: 0.55, kmh: 100 }),
  fast: car({ kg: 1550, nm: 380, base: 2.6, L: 4.5, W: 1.92, H: 1.27, cg: 0.45, kmh: 140, grip: 1.08, drive: 'all', peak: 7000, wheel: 0.34, final: 3.7, front: 0.45, ride: 2, roll: 10, clearance: 0.12 }),
  old: car({ kg: 1150, nm: 105, base: 2.5, L: 4.2, W: 1.62, H: 1.42, cg: 0.56, kmh: 75, grip: 0.78, drive: 'rear', peak: 5000, front: 0.53, ride: 1.2, gears: [3.6, 2.1, 1.4, 1], roll: 6.5, drag: 0.45 }),
  offroad: car({ kg: 2100, nm: 400, base: 2.85, L: 4.8, W: 1.95, H: 1.85, cg: 0.74, kmh: 95, grip: 0.86, drive: 'all', peak: 4200, wheel: 0.39, final: 3.9, front: 0.52, ride: 1.35, roll: 6.6, drag: 0.42, clearance: 0.28 }),
  work: car({ kg: 2300, nm: 320, base: 3.2, L: 5.3, W: 1.95, H: 2.1, cg: 0.8, kmh: 85, grip: 0.85, peak: 3900, wheel: 0.34, final: 4.2, front: 0.52, ride: 1.4, roll: 6.2, drag: 0.38, clearance: 0.2 }),
  shop: car({ kg: 3000, nm: 340, base: 3.4, L: 5.9, W: 2.05, H: 2.6, cg: 0.92, kmh: 75, grip: 0.84, drive: 'rear', peak: 3800, wheel: 0.345, final: 4.3, front: 0.47, ride: 1.4, roll: 5.6, drag: 0.5, clearance: 0.25 }),
  truck: car({ kg: 12000, nm: 1100, base: 4.6, L: 8.2, W: 2.45, H: 3.2, cg: 1.25, kmh: 75, grip: 0.74, drive: 'rear', peak: 2300, wheel: 0.48, final: 4.6, front: 0.4, gears: [6.9, 4.1, 2.5, 1.6, 1.15, 1], ride: 1.5, roll: 4.6, drag: 0.7, clearance: 0.35 }),
  service: car({ kg: 1750, nm: 300, base: 2.8, L: 4.9, W: 1.87, H: 1.55, cg: 0.57, kmh: 120, grip: 0.98, peak: 5200, wheel: 0.33 }),
  crazy: car({ kg: 700, nm: 150, base: 1.9, L: 2.9, W: 1.5, H: 1.6, cg: 0.55, kmh: 80, grip: 0.9, drive: 'rear', front: 0.45, ride: 1.8, roll: 7 }),
};

export class Car extends Vehicle {
  /** @param type a key of CARS */
  constructor(world, type = 'family', opts = {}) { super(world, { ...opts, spec: { ...CARS[type], ...opts.spec } }); this.type = type; }
}
