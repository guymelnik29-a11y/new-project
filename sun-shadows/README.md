<div dir="rtl">

# שמש וצללים למשחק three.js

המודול שם בעולם שמש אמיתית, ירח, אור שמיים וצללים.

- **מיקום השמש אמיתי**: לפי קו רוחב, יום בשנה ושעה. היא זורחת במזרח, גבוהה בצהריים ושוקעת במערב.
- **אורך הצל אמיתי**: ארוך בבוקר ובערב, קצר בצהריים.
- **צל חד ליד הרגליים ורך ככל שמתרחקים**, כמו במציאות.
- **הצבעים משתנים לבד**: כתום בשקיעה, לבן בצהריים, צל כחלחל, לילה עם אור ירח.
- **צל יציב**: קצות הצל לא רועדים כשהמצלמה זזה. כשהזמן רץ מהר נשאר ריצוד קל בקצוות.

## איך מחברים

</div>

```js
import * as THREE from 'three';
import { SunShadows } from './sun-shadows/SunShadows.js';

const scene = new THREE.Scene();
scene.background = new THREE.Color();        // המודול יצבע את השמיים
scene.fog = new THREE.Fog( 0xffffff, 100, 400 ); // וגם את הערפל

const camera = new THREE.PerspectiveCamera( 55, innerWidth / innerHeight, 0.3, 2000 );
camera.position.set( 0, 4, 12 );

const renderer = new THREE.WebGLRenderer( { antialias: true } );
renderer.setPixelRatio( Math.min( devicePixelRatio, 2 ) );
renderer.setSize( innerWidth, innerHeight );
document.body.append( renderer.domElement );

const sun = new SunShadows( scene, camera, renderer, {
	quality: 'phone', // 'phone' / 'medium' / 'high'
	hour: 9,
	timeSpeed: 60     // יממה שלמה ב-24 דקות
} );

const ground = new THREE.Mesh( new THREE.PlaneGeometry( 400, 400 ), new THREE.MeshStandardMaterial( { color: 0x9a9384 } ) );
ground.rotation.x = - Math.PI / 2;
ground.receiveShadow = true;                 // מקבל צל
scene.add( ground );

const box = new THREE.Mesh( new THREE.BoxGeometry( 2, 2, 4 ), new THREE.MeshStandardMaterial( { color: 0xffffff } ) );
box.position.y = 1;
box.castShadow = box.receiveShadow = true;   // מטיל צל וגם מקבל
scene.add( box );

const clock = new THREE.Clock();
renderer.setAnimationLoop( () => {

	const dt = clock.getDelta();
	// ...קודם מזיזים את המצלמה...
	sun.update( dt );                        // אחר כך השמש
	renderer.render( scene, camera );

} );
```

<div dir="rtl">

כל חומר רגיל של three.js עובד בלי שינוי (Standard, Lambert, Phong, Physical, Toon), גם עם InstancedMesh ועם דמויות מונפשות.

## מה אפשר לשנות

אפשר להעביר בהתחלה, ואפשר גם לשנות בזמן המשחק (למשל `sun.clouds = 0.5`). רק `quality` נקבע בהתחלה: כדי להחליף, קוראים ל-`sun.dispose()` ויוצרים חדש.

| הגדרה | ברירת מחדל | מה היא עושה |
|---|---|---|
| `quality` | `'phone'` | איכות הצל. `phone` מצייר 2 מפות צל, `medium` 3, `high` 4 |
| `hour` | 9 | שעה לפי השמש, 0 עד 24. ב-12 השמש הכי גבוהה |
| `timeSpeed` | 0 | כמה שניות במשחק עוברות בשנייה אמיתית. 0 = הזמן עומד |
| `day` | 100 | היום בשנה. 172 = אמצע הקיץ, 355 = אמצע החורף |
| `latitude` | 32 | קו רוחב. 32 = ישראל |
| `clouds` | 0 | עננים, 0 עד 1. מחלישים ומרככים את הצל. ב-1 אין צל |
| `softness` | 1 | רכות הצל. 1 = כמו במציאות, 3 = רך פי שלושה |
| `ground` | `0x8a857c` | צבע הקרקע, משפיע על האור שחוזר מלמטה. לשלג לבן, לחול צהבהב: `sun.ground.set( 0xffffff )` |
| `maxHeight` | 100 | הגובה במטרים של הדבר הכי גבוה שמטיל צל, כולל מה שטס |
| `north` | 0 | לאן הצפון. ב-0 הצפון הוא ‎-Z והמזרח ‎+X. מסתובב עם כיוון השעון, במעלות |

לקפוץ לשעה: `sun.setTime( 18 )`. בהירות כללית: `renderer.toneMappingExposure` (מתחיל ב-2.2).

**מה המשחק יכול לקרוא:** `sun.hour`, `sun.day`, `sun.elevation` (גובה השמש במעלות, מתחת ל-0 זה לילה, טוב להדלקת פנסים), `sun.sunDirection`, `sun.moonDirection`, `sun.zenithColor` ו-`sun.horizonColor` (צבעי השמיים למעלה ובאופק).

## כדאי לדעת

- **מהירות בטלפון:** כל מפת צל מציירת שוב את כל מה שמטיל צל. לכבות `castShadow` לדברים קטנים, ולחלק InstancedMesh גדול לאזורים במפה.
- **כבישים וקירות ארוכים:** לבנות בחלקים של עד 500 מטר. משולש אחד ארוך יותר עלול לקבל פס צל שגוי.
- **פנסים:** לא להוסיף עוד `DirectionalLight` עם `castShadow`. פנס (`SpotLight`) עם צל יעבוד, אבל קצה הצל שלו יהיה חד ולא רך.
- **גרסה:** נכתב ל-three.js 0.182 עם `WebGLRenderer`. בגרסה אחרת לבדוק מחדש. לא מתאים ל-WebGPURenderer.
- הירח תמיד מלא ותמיד מול השמש.

## בדיקה

</div>

```
node sun-shadows/test.mjs
```
