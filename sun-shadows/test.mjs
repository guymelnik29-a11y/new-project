// Checks the sun maths against known values. Run: node sun-shadows/test.mjs
import assert from 'node:assert/strict';
import { RAD, daylightLux, declination, lighting, sunDirection } from './sunMath.js';

const EQUINOX = 79, SUMMER = 172, AUTUMN = 265, WINTER = 355; // 20 March, 21 June, 22 September, 21 December

const elevation = ( lat, day, hour ) => Math.asin( sunDirection( lat, day, hour )[ 1 ] ) / RAD;
const azimuth = ( lat, day, hour ) => { // degrees clockwise from north

	const [ x, , z ] = sunDirection( lat, day, hour );
	return ( Math.atan2( x, - z ) / RAD + 360 ) % 360;

};

// Hour at which the centre of the sun crosses the horizon.
function crossing( lat, day, from, to ) {

	const rising = elevation( lat, day, to ) > 0;
	for ( let i = 0; i < 40; i ++ ) {

		const middle = ( from + to ) / 2;
		if ( elevation( lat, day, middle ) > 0 === rising ) to = middle; else from = middle;

	}

	return from;

}

let count = 0;
function near( name, value, expected, tolerance ) {

	assert.ok( Math.abs( value - expected ) <= tolerance, `${ name }: got ${ value }, expected ${ expected } +- ${ tolerance }` );
	console.log( `ok  ${ name }: ${ value.toFixed( 2 ) } (expected ${ + expected.toFixed( 2 ) })` );
	count ++;

}

function check( name, condition ) {

	assert.ok( condition, name );
	console.log( `ok  ${ name }` );
	count ++;

}

// Declination, against almanac values for noon UT
near( 'declination 21 June', declination( SUMMER + 0.5 ) / RAD, 23.44, 0.03 );
near( 'declination 21 December', declination( WINTER + 0.5 ) / RAD, - 23.44, 0.03 );
near( 'declination at the March 2025 equinox (20 March 09:01)', declination( 79.376 ) / RAD, 0, 0.02 );
near( 'declination at the September 2025 equinox (22 September 18:19)', declination( 265.763 ) / RAD, 0, 0.02 );

// Noon height
for ( const lat of [ 0, 32, 51.5, - 34 ] ) near( `equinox noon elevation at latitude ${ lat }`, elevation( lat, EQUINOX, 12 ), 90 - Math.abs( lat ), 0.3 );
near( 'summer solstice noon at 32 N', elevation( 32, SUMMER, 12 ), 90 - 32 + 23.44, 0.05 );
near( 'winter solstice noon at 32 N', elevation( 32, WINTER, 12 ), 90 - 32 - 23.44, 0.05 );

// Sunrise and sunset
near( 'equinox sunrise at 32 N', crossing( 32, EQUINOX, 0, 12 ), 6, 0.05 );
near( 'equinox sunset at 32 N', crossing( 32, EQUINOX, 12, 24 ), 18, 0.05 );
const half = Math.acos( - Math.tan( 32 * RAD ) * Math.tan( 23.44 * RAD ) ) / RAD / 15;
near( 'summer solstice sunrise at 32 N', crossing( 32, SUMMER, 0, 12 ), 12 - half, 0.02 );
near( 'winter solstice sunrise at 32 N', crossing( 32, WINTER, 0, 12 ), half, 0.02 );
check( 'the sun does not set at 70 N in June', elevation( 70, SUMMER, 0 ) > 0 );

// Compass
near( 'equinox sunrise azimuth (east)', azimuth( 32, EQUINOX, 6 ), 90, 0.5 );
near( 'equinox sunset azimuth (west)', azimuth( 32, EQUINOX, 18 ), 270, 0.5 );
near( 'noon azimuth at 32 N (south)', azimuth( 32, EQUINOX, 12 ), 180, 0.01 );
check( 'noon sun stands in the north at 34 S', Math.cos( azimuth( - 34, EQUINOX, 12 ) * RAD ) > 0.999 );
check( 'summer sunrise is north of east, winter sunrise south of east', azimuth( 32, SUMMER, crossing( 32, SUMMER, 0, 12 ) ) < 65 && azimuth( 32, WINTER, crossing( 32, WINTER, 0, 12 ) ) > 115 );
check( 'sunrise is at +X, and at +Z when north is turned 90 degrees', sunDirection( 32, EQUINOX, 6 )[ 0 ] > 0.999 && sunDirection( 32, EQUINOX, 6, 90 )[ 2 ] > 0.999 );

// Shadow of a 10 m pole: intersect the ray from its top with the ground
for ( const hour of [ 7, 9, 12, 16 ] ) {

	const [ x, y, z ] = sunDirection( 32, EQUINOX, hour );
	near( `shadow of a 10 m pole at ${ hour }:00, in metres`, Math.hypot( 10 * x / y, 10 * z / y ), + ( 10 / Math.tan( elevation( 32, EQUINOX, hour ) * RAD ) ).toFixed( 4 ), 0.001 );

}

check( 'morning shadows point west, noon shadows north', - sunDirection( 32, EQUINOX, 8 )[ 0 ] < 0 && - sunDirection( 32, EQUINOX, 12 )[ 2 ] < 0 );

// Light
near( 'clear noon sun in kilolux', daylightLux( 70 ).sun / 1000, 102, 6 );
check( 'no direct sun at or below the horizon', daylightLux( 0 ).sun === 0 && daylightLux( - 5 ).sun === 0 );
check( 'the moon is off until the sun is well down', lighting( - 3 ).moon === 0 && lighting( - 20 ).moon > 0.4 );
check( 'overcast sky has no direct sun', lighting( 50, 1 ).sun === 0 );
const color = lighting( 5 ).sunColor;
check( 'a low sun is orange', color[ 0 ] > 2 * color[ 1 ] && color[ 1 ] > 3 * color[ 2 ] );
let previous = lighting( - 90 ), largest = 0;
for ( let e = - 90; e <= 90; e += 0.01 ) { // no jumps in any light over the whole day

	const l = lighting( e );
	for ( const k of [ 'sun', 'sky', 'moon', 'nightSky' ] ) largest = Math.max( largest, Math.abs( l[ k ] - previous[ k ] ) );
	previous = l;

}

check( `light changes smoothly (largest step ${ largest.toFixed( 3 ) } per 0.01 degrees)`, largest < 0.02 );

// The shader patch depends on the text of three.js' own shader; check it if three is installed here.
const three = await import( 'three' ).catch( () => null );
if ( three ) {

	const { installSunShader, removeSunShader } = await import( './sunShader.js' );
	const before = three.ShaderChunk.lights_fragment_begin;
	installSunShader();
	check( `shader patch fits three r${ three.REVISION }`, three.ShaderChunk.lights_fragment_begin.includes( 'getSunShadow(' ) );
	removeSunShader();
	check( 'shader patch can be undone', three.ShaderChunk.lights_fragment_begin === before );

} else console.log( '--  three is not installed, shader patch not checked' );

console.log( `\n${ count } checks passed` );
