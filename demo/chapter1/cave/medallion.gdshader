shader_type spatial;
// Carved floor disc (rings, spokes, glyph wheels) cut into the blocks, in pixels of 5 cm
#include "res://demo/textures/pixel_ground.gdshaderinc"
#include "moss.gdshaderinc"
uniform sampler2D picture : source_color, filter_nearest_mipmap, repeat_enable;
varying vec2 at;
void vertex() { at = VERTEX.xz; }
float line(float d, float w) { return 1.0 - smoothstep(w, w + 0.035, abs(d)); }
float carve(vec2 p) {
	float r = length(p), a = atan(p.y, p.x), g = 0.0;
	for (int i = 0; i < 7; i++) { float R[7] = {0.7, 1.15, 2.1, 2.45, 4.0, 4.4, 6.0}; g = max(g, line(r - R[i], 0.035)); }
	// spokes between two rings, eight wheels, and teeth on the rim
	float s8 = abs(mod(a + PI / 8.0, PI / 4.0) - PI / 8.0) * r;
	if (r > 1.15 && r < 2.1) g = max(g, line(abs(mod(a, PI / 6.0) - PI / 12.0) * r, 0.03));
	vec2 q = vec2(cos(mod(a + PI / 8.0, PI / 4.0) - PI / 8.0), sin(mod(a + PI / 8.0, PI / 4.0) - PI / 8.0)) * r - vec2(3.22, 0.0);
	float qr = length(q);
	if (r > 2.45 && r < 4.0) { g = max(g, max(line(qr - 0.62, 0.035), line(qr - 0.36, 0.03))); g = max(g, line(qr, 0.09)); g = max(g, line(abs(s8 - r * 0.3927), 0.03)); }
	if (r > 4.4 && r < 6.0) {
		float k = mod(a, PI / 16.0) - PI / 32.0;
		float id = floor(a / (PI / 16.0));
		g = max(g, line(abs(k) * r - r * PI / 32.0, 0.03));
		vec2 c = vec2(k * r, r - 5.2);
		float h = fract(sin(id * 91.7) * 437.5);
		g = max(g, h > 0.66 ? line(max(abs(c.x), abs(c.y)) - 0.26, 0.035) : h > 0.33 ? line(length(c) - 0.27, 0.035) : line(abs(c.x) + abs(c.y) - 0.3, 0.035));
		g = max(g, line(max(abs(c.x), abs(c.y) * 0.4) - 0.09 - 0.05 * h, 0.03));
	}
	return g;
}
void fragment() {
	vec2 cell = floor(at * PIXELS), mid = (cell + 0.5) / PIXELS;
	float cut = step(0.5, carve(mid)), lit = step(0.5, carve(mid - vec2(0.0, 1.0 / PIXELS)));     // the far lip of a cut catches the light
	vec3 look = texture(picture, at * PIXELS / 64.0).rgb * vec3(1.15, 1.09, 0.97);
	look *= cut > 0.5 ? 0.3 : lit > 0.5 ? 1.3 : 1.0;
	vec2 worn = wear(at);
	ALBEDO = min(mossy(look * mix(1.0, shade(worn.r), 0.6), 0.55 + length(at) * 0.05, 0.75, worn, 0.0, vec3(cell.x, 0.0, cell.y)), vec3(1.0));
	ROUGHNESS = 0.9;
	SPECULAR = 0.1;
}
