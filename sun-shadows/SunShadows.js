import { BasicShadowMap, Color, DirectionalLight, Group, HemisphereLight, Matrix4, ReinhardToneMapping, Vector3 } from 'three';
import { RAD, lighting, poleDirection, sunDirection } from './sunMath.js';
import { installSunShader, removeSunShader } from './sunShader.js';

// radii: half the width of each cascade in metres. One shadow map, and one extra pass over the
// shadow casters, per radius.
export const PRESETS = {
	phone: { mapSize: 2048, radii: [ 22, 130 ] },
	medium: { mapSize: 2048, radii: [ 20, 70, 240 ] },
	high: { mapSize: 2048, radii: [ 14, 42, 130, 420 ] }
};

const SUN_RADIUS = 0.2666; // the sun and the moon are both about 0.53 degrees across
const BOUNCE = 0.06; // share of the sunlight that surroundings scatter into the shade
const MAX_REACH = 600; // longest distance between a caster and its shadow, in metres

// Screen colours by sun elevation: straight up, at the horizon, and the tint of the light the sky gives.
const SKY = [
	[ - 18, '#060a1a', '#101a33', '#8fa8e8' ],
	[ - 8, '#0f1a3a', '#2c3560', '#8fa4e6' ],
	[ - 3, '#2a3a6e', '#8a5f73', '#9aa6e6' ],
	[ 1, '#44619f', '#e29a6c', '#b9b4e0' ],
	[ 6, '#4c7cc0', '#f0c79a', '#bcc6ee' ],
	[ 18, '#3f83d6', '#c9deee', '#aacdff' ],
	[ 60, '#2f76d2', '#aed4f2', '#a2c8ff' ]
].map( ( [ elevation, ...colors ] ) => ( { elevation, colors: colors.map( ( c ) => new Color( c ) ) } ) );

const GREY_SKY = new Color( '#aab4be' );
const ORIGIN = new Vector3();

const luminance = ( c ) => 0.2126 * c.r + 0.7152 * c.g + 0.0722 * c.b;

export class SunShadows {

	constructor( scene, camera, renderer, options = {} ) {

		const preset = PRESETS[ options.quality ?? 'phone' ];
		if ( ! preset ) throw new Error( `SunShadows: unknown quality "${ options.quality }"` );

		this.scene = scene;
		this.camera = camera; // may be replaced at any time
		this.renderer = renderer;

		// Settings. All of them can be changed at any time.
		this.hour = options.hour ?? 9; // local solar time, 0 to 24
		this.day = options.day ?? 100; // day of the year
		this.timeSpeed = options.timeSpeed ?? 0; // game seconds per real second; 60 = a 24 minute day
		this.latitude = options.latitude ?? 32; // degrees, negative in the south
		this.north = options.north ?? 0; // 0 = north is -Z and east is +X; degrees clockwise from above
		this.clouds = options.clouds ?? 0; // 0 = clear, 1 = overcast without shadows
		this.softness = options.softness ?? 1; // 1 = the sun's real size, 3 = three times softer
		this.maxHeight = options.maxHeight ?? 100; // highest thing that casts a shadow, flying or standing, in metres
		this.ground = new Color( options.ground ?? 0x8a857c ); // main ground colour, tints the light from below

		// Results, for the game to read.
		this.sunDirection = new Vector3();
		this.moonDirection = new Vector3();
		this.elevation = 0; // of the sun, in degrees; below 0 is night
		this.zenithColor = new Color();
		this.horizonColor = new Color(); // also right for fog

		// Only the first light shines. The others carry the shadow maps of the wider cascades.
		this.group = new Group();
		this.group.name = 'SunShadows';
		this.skyLight = new HemisphereLight( 0xffffff, 0xffffff, 1 );
		this.group.add( this.skyLight );

		this.cascades = preset.radii.map( ( radius ) => {

			const light = new DirectionalLight( 0xffffff, 0 );
			const shadow = light.shadow;
			light.castShadow = true;
			shadow.mapSize.setScalar( preset.mapSize );
			shadow.camera.left = shadow.camera.bottom = - radius;
			shadow.camera.right = shadow.camera.top = radius;
			shadow.camera.near = 0;
			this.group.add( light, light.target );
			return { light, radius, center: new Vector3() };

		} );

		this.sunLight = this.cascades[ 0 ].light;
		scene.add( this.group );

		installSunShader();
		renderer.shadowMap.enabled = true;
		renderer.shadowMap.type = BasicShadowMap; // the shader does the filtering
		renderer.toneMapping = ReinhardToneMapping; // keeps colours in the shade, where the others turn black
		renderer.toneMappingExposure = 2.2; // overall brightness; change it freely

		this.update( 0 );

	}

	setTime( hour, day = this.day ) {

		this.hour = hour;
		this.day = day;
		this.update( 0 );

	}

	// Call once per frame, after moving the camera and before rendering. dt is in seconds.
	update( dt ) {

		this.hour += dt * this.timeSpeed / 3600;
		const days = Math.floor( this.hour / 24 );
		this.hour -= days * 24;
		this.day += days;

		this.sunDirection.fromArray( sunDirection( this.latitude, this.day, this.hour, this.north ) );
		this.moonDirection.copy( this.sunDirection ).negate();
		this.elevation = Math.asin( this.sunDirection.y ) / RAD;

		this._updateLight();
		this._updateCascades();

	}

	_updateLight() {

		const { elevation, clouds, sunLight, skyLight } = this;
		const l = lighting( elevation, clouds );
		const day = elevation > 0;

		sunLight.color.setRGB( ...( day ? l.sunColor : l.moonColor ) );
		sunLight.intensity = day ? l.sun : l.moon;

		// sky colours
		let i = 1;
		while ( i < SKY.length - 1 && elevation > SKY[ i ].elevation ) i ++;
		const t = Math.min( 1, Math.max( 0, ( elevation - SKY[ i - 1 ].elevation ) / ( SKY[ i ].elevation - SKY[ i - 1 ].elevation ) ) );
		[ this.zenithColor, this.horizonColor, skyLight.color ].forEach( ( color, k ) => {

			color.lerpColors( SKY[ i - 1 ].colors[ k ], SKY[ i ].colors[ k ], t );
			_grey.copy( GREY_SKY ).multiplyScalar( luminance( color ) / luminance( GREY_SKY ) );
			color.lerp( _grey, clouds );

		} );

		// Light in the shade: the sky, sunlight bounced off the surroundings, and from below the lit ground.
		_sunlight.copy( sunLight.color ).multiplyScalar( sunLight.intensity );
		skyLight.color.multiplyScalar( ( l.sky + l.nightSky ) / luminance( skyLight.color ) );
		skyLight.color.r += BOUNCE * _sunlight.r;
		skyLight.color.g += BOUNCE * _sunlight.g;
		skyLight.color.b += BOUNCE * _sunlight.b;
		skyLight.groundColor.copy( _sunlight ).multiplyScalar( Math.abs( this.sunDirection.y ) ).add( skyLight.color ).multiply( this.ground );

		if ( this.scene.fog ) this.scene.fog.color.copy( this.horizonColor );
		if ( this.scene.background?.isColor ) this.scene.background.copy( this.horizonColor );

	}

	_updateCascades() {

		const direction = this.elevation > 0 ? this.sunDirection : this.moonDirection;

		// The sun turns around the earth's axis. Aligning the shadow maps with that axis makes them turn
		// as little as possible, so shadow edges glide instead of crawling.
		_up.fromArray( poleDirection( this.latitude, this.north ) );
		_matrix.lookAt( direction, ORIGIN, _up ).extractBasis( _x, _y, _z );

		this.camera.getWorldPosition( _position );
		this.camera.getWorldDirection( _forward );

		// Along the light, look this much further than the cascade itself: towards the sun for casters, and
		// away from it for the ground far below a flying object.
		const reach = Math.min( MAX_REACH, this.maxHeight / Math.max( direction.y, 0.01 ) );
		const cone = Math.tan( SUN_RADIUS * RAD ) * this.softness * ( 1 + 8 * this.clouds );

		for ( const { light, radius, center } of this.cascades ) {

			const shadow = light.shadow;
			const width = 2 * radius;
			const texel = width / shadow.mapSize.x;
			const range = 2 * ( reach + radius ) / 0.86; // beyond 0.86 the shader blends to the next cascade

			// Follow the camera in whole texels, starting from the last position, so that a still shadow
			// always falls on the same texels.
			_move.copy( _position ).addScaledVector( _forward, radius * 0.75 ).sub( center );
			center
				.addScaledVector( _x, Math.round( _move.dot( _x ) / texel ) * texel )
				.addScaledVector( _y, Math.round( _move.dot( _y ) / texel ) * texel )
				.addScaledVector( _z, _move.dot( _z ) );

			light.target.position.copy( center );
			light.position.copy( center ).addScaledVector( _z, reach + radius );

			shadow.camera.up.copy( _up );
			shadow.camera.far = range;
			shadow.camera.updateProjectionMatrix();

			// see sunShader.js for what these mean there
			shadow.radius = range * cone / width;
			shadow.normalBias = texel * 0.1;
			shadow.bias = - ( 0.002 + texel * 0.25 ) / range;

			shadow.autoUpdate = this.sunLight.intensity > 0; // no light, no need to draw the shadows

		}

	}

	dispose() {

		for ( const { light } of this.cascades ) light.dispose();
		this.skyLight.dispose();
		this.scene.remove( this.group );
		removeSunShader();

	}

}

const _matrix = new Matrix4();
const _x = new Vector3(), _y = new Vector3(), _z = new Vector3();
const _up = new Vector3(), _position = new Vector3(), _forward = new Vector3(), _move = new Vector3();
const _grey = new Color(), _sunlight = new Color();
