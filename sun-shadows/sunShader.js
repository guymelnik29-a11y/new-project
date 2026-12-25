import { DoubleSide, Object3D, ShaderChunk } from 'three';

// Replaces how three.js built-in lit materials read the directional shadow maps. The first
// directional light is the sun; each shadow map is one cascade of it, from the sharpest to the widest.
//
// Per cascade, three.js already passes these numbers to the shader. They are used here as:
//   shadowRadius      width of the sun's cone: shadow map uv per unit of shadow map depth
//   shadowNormalBias  a tenth of a texel, in metres
//   shadowBias        small depth offset against acne

const sunFunctions = /* glsl */`
#if defined( USE_SHADOWMAP ) && NUM_DIR_LIGHT_SHADOWS > 0

	#define SUN_SEARCH ( 2 + 2 * NUM_DIR_LIGHT_SHADOWS )
	#define SUN_TAPS ( 4 * NUM_DIR_LIGHT_SHADOWS )
	#define SUN_MAX_BLUR 0.8 // largest blur radius, in metres

	#ifdef USE_REVERSED_DEPTH_BUFFER
		#define SUN_DEPTH( z ) ( 1.0 - ( z ) )
	#else
		#define SUN_DEPTH( z ) ( z )
	#endif

	float sunNoise( vec2 p ) {

		return fract( 52.9829189 * fract( dot( p, vec2( 0.06711056, 0.00583715 ) ) ) );

	}

	vec2 sunDisk( float i, float turn ) {

		float a = i * 2.399963229728653 + turn;
		return vec2( cos( a ), sin( a ) );

	}

	// Share of the 2x2 texels around uv that hide the sun, smoothly weighted. The surface is taken as
	// flat (slope = change of depth per uv), so every texel is compared with the exact surface depth.
	float sunBlocked( sampler2D map, vec2 size, vec3 coord, vec2 slope, vec2 uv ) {

		vec2 p = uv * size - 0.5;
		vec2 f = fract( p );
		vec2 a = ( floor( p ) + 0.5 ) / size;
		vec2 b = a + 1.0 / size;
		vec2 step1 = slope / size;
		float z = coord.z + dot( slope, a - coord.xy );

		vec4 depth = vec4( textureLod( map, a, 0.0 ).r, textureLod( map, vec2( b.x, a.y ), 0.0 ).r,
			textureLod( map, vec2( a.x, b.y ), 0.0 ).r, textureLod( map, b, 0.0 ).r );
		vec4 hit = step( SUN_DEPTH( depth ), vec4( z, z + step1.x, z + step1.y, z + step1.x + step1.y ) );

		vec2 row = mix( hit.xz, hit.yw, f.x );
		return mix( row.x, row.y, f.y );

	}

	float sunCascade( sampler2D map, DirectionalLightShadow s, vec3 coord, vec2 slope, float turn ) {

		vec2 size = s.shadowMapSize;
		float texel = 1.0 / size.x;
		float cone = s.shadowRadius;
		float maxBlur = SUN_MAX_BLUR * texel / ( 10.0 * s.shadowNormalBias );
		slope *= min( 1.0, 100.0 * abs( s.shadowBias ) * size.x / ( length( slope ) + 1e-20 ) ); // surfaces edge-on to the sun
		coord.z += s.shadowBias;

		// 1. How far away are the things between here and the sun?
		float distances = 0.0, blockers = 0.0;

		for ( int i = 0; i < SUN_SEARCH + 4; i ++ ) {

			// four texels right around the point, then a spiral
			vec2 offset = i < 4
				? texel * ( vec2( i & 1, i >> 1 ) * 2.0 - 1.0 )
				: sunDisk( float( i ), turn ) * maxBlur * pow2( ( float( i ) - 3.5 ) / float( SUN_SEARCH ) );

			vec2 uv = ( floor( ( coord.xy + offset ) * size ) + 0.5 ) * texel;
			offset = uv - coord.xy;
			float height = coord.z + dot( slope, offset ) - SUN_DEPTH( textureLod( map, uv, 0.0 ).r );

			// it only counts if it stands inside the cone from this point to the sun's disc
			if ( height > 0.0 && height * cone + 2.0 * texel > length( offset ) ) {

				distances += height;
				blockers += 1.0;

			}

		}

		if ( blockers == 0.0 ) return 1.0;

		// 2. Blur in proportion to that distance: sharp at the contact, soft far away.
		float radius = clamp( cone * distances / blockers, 1.4 * texel, maxBlur );
		float blocked = 0.0;

		for ( int i = SUN_TAPS - 1; i >= 0; i -- ) {

			vec2 offset = sunDisk( float( i ), turn ) * radius * sqrt( ( float( i ) + 0.5 ) / float( SUN_TAPS ) );
			blocked += sunBlocked( map, size, coord, slope, coord.xy + offset );

			// the outer taps come first: if they are all dark, so is the rest
			if ( i == SUN_TAPS - 4 && blocked == 4.0 ) return 0.0;

		}

		return 1.0 - blocked / float( SUN_TAPS );

	}

	// 1 = full sun, 0 = full shadow. facing: cosine between the surface normal and the sun.
	float getSunShadow( float facing ) {

		float light = 0.0, rest = 1.0;
		float turn = sunNoise( gl_FragCoord.xy ) * 6.283185307;
		vec3 coord, normal;
		float weight, edge;

		#pragma unroll_loop_start
		for ( int i = 0; i < NUM_DIR_LIGHT_SHADOWS; i ++ ) {

			coord = vDirectionalShadowCoord[ i ].xyz;
			coord.z = SUN_DEPTH( coord.z );
			normal = cross( dFdx( coord ), dFdy( coord ) );
			edge = max( max( abs( coord.x * 2.0 - 1.0 ), abs( coord.y * 2.0 - 1.0 ) ), coord.z );

			// use the sharpest cascade that covers this point and blend into the next near its border
			weight = rest * ( 1.0 - smoothstep( 0.86, 0.96, edge ) );

			if ( weight > 0.0 && coord.z > 0.0 && facing > 0.0 ) {

				light += weight * sunCascade( directionalShadowMap[ i ], directionalLightShadows[ i ], coord,
					- normal.xy / ( abs( normal.z ) > 1e-20 ? normal.z : 1e-20 ), turn );
				rest -= weight;

			}

		}
		#pragma unroll_loop_end

		return facing > 0.0 ? light + rest : 0.0;

	}

#endif
`;

// The light loop: shade the sun once, with the shadow from all cascades together.
const sunLight = /* glsl */`
		#if defined( USE_SHADOWMAP ) && NUM_DIR_LIGHT_SHADOWS > 0 && UNROLLED_LOOP_INDEX == 0
		directLight.color *= receiveShadow ? getSunShadow( dot( geometryNormal, directLight.direction ) ) : 1.0;
		#endif
		#if UNROLLED_LOOP_INDEX == 0 || UNROLLED_LOOP_INDEX >= NUM_DIR_LIGHT_SHADOWS
		$1
		#endif`;

// three.js draws only the back faces of objects into shadow maps, which hides acne but lets light in
// under walls. The exact depth comparison above does not need that, so the sun sees both sides.
// Only the sun has an orthographic shadow camera. A material's own shadowSide is respected.
function drawBothSides( renderer, object, camera, shadowCamera, geometry, depthMaterial ) {

	if ( shadowCamera.isOrthographicCamera && object.material.shadowSide == null ) depthMaterial.side = DoubleSide;

}

const stockBeforeShadow = Object3D.prototype.onBeforeShadow;
const stock = {
	shadowmap_pars_fragment: ShaderChunk.shadowmap_pars_fragment,
	lights_fragment_begin: ShaderChunk.lights_fragment_begin
};

export function installSunShader() {

	const loop = /#if defined\( USE_SHADOWMAP \) && \( UNROLLED_LOOP_INDEX < NUM_DIR_LIGHT_SHADOWS \)[\s\S]*?(RE_Direct\([^;]*;)/;

	if ( ! loop.test( stock.lights_fragment_begin ) ) {

		throw new Error( 'SunShadows: this three.js version has a different light shader. Written for 0.182.' );

	}

	ShaderChunk.shadowmap_pars_fragment = stock.shadowmap_pars_fragment + sunFunctions;
	ShaderChunk.lights_fragment_begin = stock.lights_fragment_begin.replace( loop, sunLight );
	Object3D.prototype.onBeforeShadow = drawBothSides;

}

export function removeSunShader() {

	Object.assign( ShaderChunk, stock );
	Object3D.prototype.onBeforeShadow = stockBeforeShadow;

}
