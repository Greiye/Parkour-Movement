shader_type spatial;
render_mode cull_disabled, depth_draw_always;
// Still teal pool: moving ripples, clear at the edge, foam where stone breaks it.
uniform sampler2D ripple_tex : hint_normal, filter_linear_mipmap, repeat_enable;
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform vec3 shallow : source_color = vec3(0.24, 0.50, 0.50);
uniform vec3 deep : source_color = vec3(0.045, 0.17, 0.19);
uniform vec4 falls[4]; // x, z, reach
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec2 wp = (floor(world.xz * 20.0) + 0.5) / 20.0;      // pixels of 5 cm
	vec2 r1 = texture(ripple_tex, wp * 0.11 + TIME * vec2(0.012, 0.009)).xy * 2.0 - 1.0;
	vec2 r2 = texture(ripple_tex, wp.yx * 0.23 - TIME * vec2(0.015, 0.011)).xy * 2.0 - 1.0;
	vec2 r = (r1 + r2) * 0.18;
	float churn = 0.0;
	for (int i = 0; i < 4; i++) {
		float d = distance(wp, falls[i].xy);
		float near = smoothstep(falls[i].z, 0.0, d);
		r += normalize(wp - falls[i].xy + 0.001) * sin(d * 6.0 - TIME * 5.0) * 0.10 * near;
		churn += smoothstep(falls[i].z * 0.35, 0.0, d + r1.x * 1.5);
	}
	float z = texture(depth_tex, SCREEN_UV).x;
	vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, z, 1.0);
	float thick = max(0.0, VERTEX.z - v.z / v.w);
	float body = 1.0 - exp(-thick * 0.9);
	float lace = smoothstep(0.35, 0.0, thick + (r1.x + r2.y) * 0.35);
	float foam = floor(clamp(lace * 0.35 + churn * 0.7, 0.0, 1.0) * 5.0 + 0.5) / 5.0;
	ALBEDO = mix(mix(shallow, deep, body), vec3(0.62, 0.8, 0.8), foam);
	ALPHA = clamp(mix(0.35, 0.93, body) + foam, 0.0, 1.0);
	ROUGHNESS = mix(0.06, 0.6, foam);
	SPECULAR = 0.6;
	NORMAL = normalize((VIEW_MATRIX * vec4(r.x, 1.0, r.y, 0.0)).xyz);
	EMISSION = shallow * (0.07 + foam * 0.12);
}
