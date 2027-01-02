shader_type spatial;
render_mode specular_disabled;
// One pixel picture on any shape, by world position: walls and timber. The corner's colour tints it.
// What makes it look built rather than tiled costs no draw call: every course (or board) comes from a place of its own in the picture,
// patches of light and dark go over it, and it is damp and mossy at the foot
#include "pixel_ground.gdshaderinc"
uniform sampler2D picture : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec3 tint = vec3(1.0);      // above 1 makes it paler
uniform bool upright = false;       // its pieces run up and down: boards
uniform float foot = -1000.0;       // how high the ground is that it stands on. None: no damp
uniform float course = 8.0;         // how high a course is, or how wide a board, in pixels

varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(normalize(MODEL_NORMAL_MATRIX * NORMAL));
}

void fragment() {
	vec2 metres = spot(world, facing), at = metres * PIXELS;
	if (facing.y <= 0.5) at.y = -at.y;      // pictures start at the top
	vec2 dx = dFdx(at) / 64.0, dy = dFdy(at) / 64.0;
	vec2 run = upright ? at.yx : at;
	float piece = floor(run.y / course);
	uint any = uint(int(piece) + 5000) * 2654435769u;
	run = vec2(run.x + float((any >> 12u) & 63u), run.y - piece * course + float((any >> 24u) & 7u) * course);
	vec3 look = textureGrad(picture, (upright ? run.yx : run) / 64.0, dx, dy).rgb * tint * COLOR.rgb;
	vec2 worn = wear(metres);
	look *= mix(1.0, shade(worn.r), 0.55);
	if (facing.y <= 0.5) {
		float high = (floor(world.y * PIXELS) + 0.5) / PIXELS - foot;
		float damp = clamp(ceil((1.0 - high / 1.5 + (worn.g - 0.5) * 2.2) * 3.0) / 3.0, 0.0, 1.0);      // three steps with a ragged edge
		look *= mix(vec3(1.0), vec3(0.60, 0.70, 0.52), damp) * (high < 0.15 ? 0.75 : 1.0);
	}
	ALBEDO = min(look, vec3(1.0));
	ROUGHNESS = 1.0;
}
