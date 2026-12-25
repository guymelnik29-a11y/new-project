// Sun position and daylight levels. Plain maths, no three.js, so it can be tested in node.

export const RAD = Math.PI / 180;

const smoothstep = ( a, b, x ) => {

	const t = Math.min( 1, Math.max( 0, ( x - a ) / ( b - a ) ) );
	return t * t * ( 3 - 2 * t );

};

const mix = ( a, b, t ) => a + ( b - a ) * t;

// Angle between the sun and the equator, in radians (Astronomical Almanac low-precision formula,
// good to 0.01 degrees). `day` is the day of the year and may be fractional: 1 = 1 January, 0:00.
export function declination( day ) {

	const n = 9130.5 + day; // days since the year 2000, taking 2025 as the year
	const g = ( 357.529 + 0.98560028 * n ) * RAD;
	const longitude = ( 280.459 + 0.98564736 * n + 1.915 * Math.sin( g ) + 0.020 * Math.sin( 2 * g ) ) * RAD;
	return Math.asin( Math.sin( 23.436 * RAD ) * Math.sin( longitude ) );

}

// World direction of a compass vector. North is -Z and east is +X when north = 0;
// `north` turns the compass clockwise (seen from above), in degrees.
export function compassToWorld( east, up, northward, north = 0 ) {

	const c = Math.cos( north * RAD ), s = Math.sin( north * RAD );
	return [ east * c + northward * s, up, east * s - northward * c ];

}

// Unit vector pointing from the ground to the sun. `hour` is local solar time: at 12 the sun is highest.
export function sunDirection( latitude, day, hour, north = 0 ) {

	const lat = latitude * RAD;
	const dec = declination( day + hour / 24 );
	const angle = ( hour - 12 ) * 15 * RAD; // the earth turns 15 degrees an hour

	return compassToWorld(
		- Math.cos( dec ) * Math.sin( angle ),
		Math.sin( lat ) * Math.sin( dec ) + Math.cos( lat ) * Math.cos( dec ) * Math.cos( angle ),
		Math.sin( dec ) * Math.cos( lat ) - Math.cos( dec ) * Math.cos( angle ) * Math.sin( lat ),
		north
	);

}

// The axis the sun turns around (points at the celestial north pole).
export function poleDirection( latitude, north = 0 ) {

	return compassToWorld( 0, Math.sin( latitude * RAD ), Math.cos( latitude * RAD ), north );

}

// Scale a linear RGB colour so that its luminance is 1.
function unit( [ r, g, b ] ) {

	const l = 0.2126 * r + 0.7152 * g + 0.0722 * b;
	return [ r / l, g / l, b / l ];

}

// How much air sunlight crosses, 1 = sun overhead (Kasten & Young 1989).
function airMass( elevation ) {

	const e = Math.max( elevation, 0 );
	return 1 / ( Math.sin( e * RAD ) + 0.50572 * Math.pow( e + 6.07995, - 1.6364 ) );

}

// Outdoor light in lux for a sun elevation in degrees, from the IES clear and overcast sky formulas.
// sun: on a surface facing the sun. sky: on level ground, from the sky alone.
export function daylightLux( elevation, clouds = 0 ) {

	const sin = Math.max( 0, Math.sin( elevation * RAD ) );
	const clearSky = 15500 * Math.sqrt( sin + 0.0027 ); // IES has 800 + 15500 sqrt( sin ), which jumps at sunrise
	const greySky = 300 + 21000 * sin;
	const twilight = elevation < 0 ? Math.pow( 10, 0.4 * elevation ) : 1; // 10 times darker every 2.5 degrees

	return {
		// Reaches exactly zero at the horizon, where the shadow light is handed over to the moon.
		sun: 128000 * Math.exp( - 0.21 * airMass( elevation ) ) * smoothstep( 0, 2, elevation ) * Math.pow( 1 - clouds, 1.5 ),
		sky: mix( clearSky, greySky, clouds ) * twilight
	};

}

// Everything the scene lights need, in three.js light units, for a renderer exposure of 1.
// The eye adapts to dim light, so the day-to-night range is compressed. Sun, sky and ground
// always get the same factor, which keeps the contrast between sunlight and shadow true to life.
export function lighting( elevation, clouds = 0 ) {

	const lux = daylightLux( elevation, clouds );
	const sin = Math.max( 0, Math.sin( elevation * RAD ) ), cos = Math.cos( elevation * RAD );

	const scene = lux.sky + lux.sun * ( 0.7 * sin + 0.3 * cos ); // average over ground and sunlit walls
	const scale = 3.5 * Math.pow( scene / 92000, 0.35 ) / scene;

	// Air scatters blue away, so a low sun is orange. White balanced for a high sun.
	const air = airMass( elevation ) - 1;
	const sunColor = unit( [ Math.exp( - 0.10 * air ), 0.97 * Math.exp( - 0.19 * air ), 0.91 * Math.exp( - 0.38 * air ) ] );

	// The full moon stands opposite the sun. Its level is a readable-night choice, not real lux.
	const night = smoothstep( - 4, - 14, elevation );

	return {
		sun: lux.sun * scale,
		sunColor,
		sky: lux.sky * scale,
		moon: 0.5 * night * Math.pow( 1 - clouds, 1.5 ),
		moonColor: unit( [ 0.62, 0.76, 1 ] ),
		nightSky: 0.16 * smoothstep( 2, - 10, elevation )
	};

}
