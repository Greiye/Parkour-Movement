shader_type spatial;
render_mode cull_disabled, depth_draw_never, diffuse_lambert, specular_disabled, shadows_disabled;
uniform sampler2D noise_tex : filter_linear_mipmap, repeat_enable;
uniform float drop = 8.0;
uniform float body = 1.0;
void fragment() {
	vec2 uv = vec2((floor(UV.x * 20.0) + 0.5) / 20.0, (floor(UV.y * drop * 20.0) + 0.5) / 20.0 / drop);
	float a = texture(noise_tex, vec2(uv.x * 0.55, uv.y * drop * 0.05 - TIME * 0.55)).r;
	float b = texture(noise_tex, vec2(uv.x * 1.3 + 0.37, uv.y * drop * 0.09 - TIME * 0.85)).r;
	float strands = floor(smoothstep(0.3, 0.8, a * 0.55 + b * 0.6) * 4.0 + 0.5) / 4.0;
	float side = 1.0 - pow(abs(uv.x * 2.0 - 1.0), 2.5 - uv.y);
	ALBEDO = mix(vec3(0.3, 0.55, 0.58), vec3(0.8, 0.95, 0.95), strands);
	EMISSION = ALBEDO * vec3(0.10, 0.17, 0.18);
	ALPHA = clamp(side, 0.0, 1.0) * mix(0.28, 0.9, strands) * body * smoothstep(0.0, 0.03, uv.y);
}
