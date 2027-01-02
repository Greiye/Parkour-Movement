shader_type spatial;
// Stone in pixels of 5 cm, laid on by world position: one plain reading of its picture and one of the noise, on any shape. Moss on what
// faces up, wet and lit by the water near the water line. Vertex colour: r brightness, g moss.
#include "res://demo/textures/pixel_ground.gdshaderinc"
#include "moss.gdshaderinc"
uniform sampler2D picture : source_color, filter_nearest_mipmap, repeat_enable;
uniform float side = 64.0;          // the picture's pixels
uniform float course = 0.0;         // how high a course of blocks is, in pixels: each comes from a place of its own. 0: not in courses
uniform vec3 tint = vec3(1.0);      // above 1 makes it paler
uniform float overgrown = 0.0;      // moss on the upright faces too
uniform float water_y = -1000.0;
varying vec3 wp;
varying vec3 wn;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

void fragment() {
	// The way it faces most, which changes along a ragged edge where the rock bends round
	vec3 dx = dFdx(wp) * PIXELS / side, dy = dFdy(wp) * PIXELS / side;
	vec3 cell = floor(wp * PIXELS);
	vec3 a = abs(wn) + (fract(sin(dot(cell, vec3(12.99, 78.23, 37.72))) * 437.58) - 0.5) * vec3(0.16, -0.16, 0.08);
	int way = a.y > a.x && a.y > a.z ? 1 : a.x > a.z ? 0 : 2;
	vec2 at = (way == 1 ? wp.xz : way == 0 ? vec2(wp.z, -wp.y) : vec2(wp.x, -wp.y)) * PIXELS;
	if (course > 0.0) {
		uint any = uint(int(floor(at.y / course)) + 5000) * 2654435769u;
		at.x += float((any >> 12u) & 63u);
		at.y += float((any >> 24u) & 3u) * course;
	}
	vec3 look = textureGrad(picture, at / side, way == 1 ? dx.xz : way == 0 ? dx.zy : dx.xy, way == 1 ? dy.xz : way == 0 ? dy.zy : dy.xy).rgb * tint * COLOR.r;
	vec2 worn = wear((way == 1 ? wp.xz : way == 0 ? wp.zy : wp.xy) + 3.7 * float(way));
	look *= mix(1.0, shade(worn.r), 0.6);
	look = mossy(look, COLOR.g, wn.y, worn, overgrown, cell);
	float up = (cell.y + 0.5) / PIXELS - water_y;
	float wet = 1.0 - clamp(floor(up * 5.0) / 5.0 - 0.1, 0.0, 0.8) / 0.8;
	look *= mix(1.0, 0.5, wet);
	ALBEDO = min(look, vec3(1.0));
	ROUGHNESS = mix(0.95, 0.3, wet);
	SPECULAR = 0.35 * wet;
	// Light thrown back up by moving water
	if (up > -3.0 && up < 4.0) {
		vec2 c = (cell.xz * 0.5 + cell.y * 0.35) / PIXELS;
		float b = sin(c.x * 3.1 + TIME * 1.1 + sin(c.y * 2.3 + TIME)) + sin(c.y * 3.7 - TIME * 0.9 + sin(c.x * 2.9 - TIME * 0.7));
		float ripple = floor(pow(1.0 - abs(b) * 0.5, 6.0) * 4.0 + 0.4) / 4.0;
		EMISSION = look * vec3(0.25, 0.75, 0.8) * ripple * 0.9 * (1.0 - abs(wn.y)) * (1.0 - smoothstep(0.0, 4.0, up));
	}
}
