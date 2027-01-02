shader_type spatial;
// Stone for something that moves: the picture sits on the figure at rest (CUSTOM0), so it doesn't swim as the limbs bend.
#include "res://demo/textures/pixel_ground.gdshaderinc"
#include "moss.gdshaderinc"
uniform sampler2D picture : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec3 tint = vec3(1.0);
varying vec3 rest;
varying vec3 rest_n;
varying float up;

void vertex() {
	rest = CUSTOM0.xyz;
	rest_n = CUSTOM1.xyz;
	up = normalize(MODEL_NORMAL_MATRIX * NORMAL).y;
}

void fragment() {
	vec3 a = abs(rest_n), dx = dFdx(rest) * PIXELS / 64.0, dy = dFdy(rest) * PIXELS / 64.0;
	int way = a.y > a.x && a.y > a.z ? 1 : a.x > a.z ? 0 : 2;
	vec2 at = way == 1 ? rest.xz : way == 0 ? vec2(rest.z, -rest.y) : vec2(rest.x, -rest.y);
	vec3 look = textureGrad(picture, at * PIXELS / 64.0, way == 1 ? dx.xz : way == 0 ? dx.zy : dx.xy, way == 1 ? dy.xz : way == 0 ? dy.zy : dy.xy).rgb * tint;
	vec2 worn = wear(at + 3.7 * float(way));
	ALBEDO = min(mossy(look * mix(1.0, shade(worn.r), 0.6), 0.9, up, worn, 0.0, floor(rest * PIXELS)), vec3(1.0));
	ROUGHNESS = 0.95;
	SPECULAR = 0.0;
}
