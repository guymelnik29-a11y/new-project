# פיזיקה לאמבולנס, למסוק ולמכוניות

קוד JavaScript רגיל בלי ספריות, מוכן לחיבור למשחק תלת־ממדי (למשל three.js).

## איפה משנים את המהירות

| מה | קובץ | ערך | עכשיו |
|---|---|---|---|
| אמבולנס | `ambulance.js` | `maxKmh` | 90 קמ"ש |
| מסוק | `helicopter.js` | `maxKmh` | 110 קמ"ש |
| מסוק כשהכבל בחוץ | `helicopter.js` | `cableKmh` | 40 קמ"ש |
| מכוניות | `cars.js` | `kmh` לכל סוג | 75 עד 140 |

אפשר לשנות גם באמצע המשחק: `ambulance.maxKmh = 70`.

## חיבור למשחק

```js
import { World, Ambulance, Helicopter, Car, updateAll } from './ambulance-physics/index.js';

const world = new World({
  ground: (x, z, y) => ({ y: 0, nx: 0, ny: 1, nz: 0, surface: 'asphalt' }), // גובה, כיוון הקרקע וסוג הכביש
  boxes: [{ x: 0, z: 50, hx: 10, hz: 10, y0: 0, y1: 30 }],                  // בניינים. אפשר לנחות על הגג
  wind: (x, y, z) => [0, 0, 0],                                             // רוח, טורנדו
});
const ambulance = new Ambulance(world, { x: 0, z: 0 });
const helicopter = new Helicopter(world, { x: 0, z: 50 });                  // מתחיל על הגג
const traffic = [new Car(world, 'family', { x: 4, z: 20 })];

// בכל פריים:
ambulance.input = { steer: 0, throttle: 1, brake: 0, handbrake: false };
helicopter.engineOn = true;
helicopter.input = { forward: 0, side: 0, climb: 1, yaw: 0, winch: 0, steady: 0 };
updateAll([ambulance, helicopter, ...traffic], dt);

const { position, quaternion, wheels } = ambulance.pose();
model.position.fromArray(position);
model.quaternion.fromArray(quaternion);
```

- כיוונים: Y למעלה, Z קדימה, X שמאלה. `steer`, `side` ו-`yaw` חיוביים הם ימינה.
- סוגי קרקע: `asphalt`, `wet`, `gravel`, `grass`, `sand`, `mud`, `snow`, `ice`.
- סוגי מכוניות: `small`, `family`, `fast`, `old`, `offroad`, `work`, `shop`, `truck`, `service`, `crazy`.
- `onCrash({ dv })` נקרא בכל תאונה. `dv` הוא שינוי המהירות במטר לשנייה, וממנו מחשבים נזק.
- `ambulance.gripScale = 0.5` מוריד אחיזה, למשל ברעידת אדמה.
- כבל: `helicopter.attach(85)` תולה אדם, `detach()` מכניס אותו פנימה, ו-`swing` היא זווית הנדנוד במעלות.
- למשחק ברשת: `getState()` ו-`setState()`.

## בדיקה

`node ambulance-physics/test.mjs`
