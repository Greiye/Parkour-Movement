// Every house of the town, in one material. The corner's colour is the paint, its alpha the sheet of the array (tools/town/kit.gd): 0..9 are
// pictures, 14 and 15 window glass that glows by the segment. Nothing see-through, nothing cut out, no normal maps: made for phones.
// Near by, a room is painted behind the glass: a box that isn't there, looked into from where the camera is (interior mapping). No pictures read.
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform sampler2DArray sheets : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec2 glow = vec2(0.0);      // windows of the houses, windows of whoever is up late
uniform vec3 glow_color : source_color = vec3(1.0, 0.66, 0.3);
uniform float rooms_within = 45.0;  // metres, plain glass from there on. 0: no rooms
uniform float daylight = 0.3;       // how much of the day gets into a room
varying flat float sheet;
varying vec3 at;                    // in the house's own metres, and where the camera is in them
varying vec3 eye;
varying vec3 out_of;

void vertex() {
	sheet = round(COLOR.a * 15.0);
	at = VERTEX;
	eye = (inverse(MODEL_MATRIX) * vec4(CAMERA_POSITION_WORLD, 1.0)).xyz;
	out_of = NORMAL;
}

float chance(vec3 of) { return fract(sin(dot(of, vec3(12.99, 78.23, 37.72))) * 4375.85); }
float inside(vec2 p, vec2 low, vec2 high) { vec2 s = step(low, p) * step(p, high); return s.x * s.y; }

// A shelf of books, or a cupboard with two doors. 0.8 m wide, p from the middle of it
vec3 shelves(vec2 p, float a, float b) {
	if (a < 0.4) return vec3(0.26, 0.15, 0.08) * (0.55 + 0.45 * step(0.02, abs(p.x)) * step(0.03, abs(p.y + 0.2)));
	vec2 row = vec2(p.x * 13.0, (p.y + 1.35) * 2.7), book = floor(row), in_row = fract(row);
	float which = chance(vec3(book, a));
	vec3 back = mix(mix(vec3(0.5, 0.16, 0.1), vec3(0.16, 0.32, 0.3), step(0.35, which)), vec3(0.55, 0.45, 0.25), step(0.75, which));
	return in_row.y < 0.12 || abs(p.x) > 0.37 ? vec3(0.28, 0.17, 0.09) : mix(vec3(0.07, 0.04, 0.03), back, step(in_row.y, 0.6 + 0.35 * which) * step(0.1, in_row.x));
}

// The room behind a window. Windows are centred on whole metres and floors are 3 m (tools/town/houses.gd), so each gets a room of its own.
// Returns its colour, and in a how much lamp light falls there
vec4 room(vec3 n, vec3 home) {
	const vec3 HALF = vec3(1.0, 1.35, 1.5);                 // half its width, height and depth
	vec3 side = vec3(n.z, 0.0, -n.x);
	float middle = round(dot(at, side)), low = floor(at.y / 3.0) * 3.0;
	vec3 from = vec3(dot(at, side) - middle, at.y - low - 1.45, HALF.z);
	vec3 ray = at - eye;
	ray = vec3(dot(ray, side), ray.y, dot(ray, n));
	ray.z = min(ray.z, -0.001);
	vec3 safe = mix(ray, vec3(0.0001), lessThan(abs(ray), vec3(0.0001)));
	vec3 far = (sign(safe) * HALF - from) / safe;           // to each wall it is going toward
	float hit = min(far.x, min(far.y, far.z));
	vec3 p = from + ray * hit;
	float a = chance(home + vec3(middle, low, n.x * 3.0 + n.z)), b = fract(a * 17.3), c = fract(a * 91.7);

	float stands = c < 0.5 ? -0.42 : 0.42;                   // which side the furniture is on, the picture is on the other

	vec3 wall = mix(vec3(0.5, 0.4, 0.28), mix(vec3(0.3, 0.38, 0.34), vec3(0.46, 0.27, 0.22), step(0.5, c)), step(0.45, b));
	vec3 color;
	if (hit == far.y) color = ray.y < 0.0 ? vec3(0.3, 0.19, 0.11) * (0.8 + 0.2 * step(0.08, fract(p.x * 4.0))) : vec3(0.24, 0.17, 0.11) * (0.6 + 0.4 * step(0.25, fract(p.z * 1.6)));
	else {
		bool back = hit == far.z;
		vec2 w = back ? p.xy : vec2(p.z - 0.3, p.y);
		color = mix(wall, vec3(0.22, 0.13, 0.08), step(w.y, -0.55));                            // panelling
		vec2 mid = vec2(back ? -stands : 0.55, 0.25);
		float framed = inside(w - mid, vec2(-0.28, -0.35), vec2(0.28, 0.35)), picture = inside(w - mid, vec2(-0.22, -0.29), vec2(0.22, 0.29));
		color = mix(color, mix(vec3(0.16, 0.09, 0.05), vec3(0.35, 0.42, 0.45) * (0.7 + 0.5 * w.y), picture), framed);
		if (!back) color = mix(color, shelves(w + vec2(0.35, 0.0), a, b), inside(w, vec2(-0.75, -1.35), vec2(0.05, 0.3 + b * 0.35)));
	}
	vec3 near = HALF - abs(p);                              // darker into the corners
	color *= 0.45 + 0.55 * smoothstep(0.0, 0.5, near.x + near.y + near.z - max(near.x, max(near.y, near.z)));
	// A cupboard or a shelf of books in the middle of the room, as a flat card: it moves against the wall behind
	float card = (-0.7 - from.z) / safe.z;
	vec3 q = from + ray * card;
	float there = inside(q.xy, vec2(stands - 0.4, -1.35), vec2(stands + 0.4, 0.3 + b * 0.35)) * step(card, hit);
	color = mix(color, shelves(q.xy - vec2(stands, 0.0), a, b), there);
	p = mix(p, q, there);
	// Curtains just behind the glass, on some
	float cloth = step(0.4 - 0.12 * b, abs(from.x + ray.x * 0.12 / -ray.z)) * step(0.35, c);
	color = mix(color, mix(vec3(0.5, 0.16, 0.12), vec3(0.62, 0.56, 0.42), step(0.5, b)) * (0.8 + 0.2 * sin(from.x * 60.0)), cloth);
	vec3 lamp = p - vec3(-stands * 0.5, 0.72, -0.7);
	float bulb = step(length((from + ray * ((-0.9 - from.z) / safe.z)).xy - vec2(-stands * 0.5, 0.72)), 0.1) * (1.0 - cloth) * step(-0.9, max(p.z, -0.9));
	return vec4(mix(color, vec3(1.0, 0.85, 0.6), bulb), mix(1.3 / (0.45 + dot(lamp, lamp)), 0.75, cloth) + bulb);
}

void fragment() {
	ALBEDO = COLOR.rgb * texture(sheets, vec3(UV, min(sheet, 9.0) * step(sheet, 13.0))).rgb;
	if (sheet > 0.5 && sheet < 9.5 && abs(out_of.y) < 0.5) {
		// Wear that no picture can hold, as it goes by the house: the wall is damp at the foot, and in shade under each storey and the eaves
		vec2 spot = floor(vec2(abs(out_of.x) > 0.5 ? at.z : at.x, at.y) * 20.0);
		float ragged = chance(vec3(floor(spot.x / 3.0), floor(spot.x / 11.0), 1.0)) * 0.35 + chance(vec3(floor(spot.x / 11.0), 0.0, 2.0)) * 0.5;
		float foot = spot.y / 20.0 - ragged, under = fract(at.y / 3.0) * 3.0;
		ALBEDO *= foot < 0.0 ? vec3(0.66, 0.72, 0.56) : foot < 0.25 ? vec3(0.84, 0.87, 0.78) : vec3(1.0);
		ALBEDO *= under > 2.8 ? 0.72 : under > 2.6 ? 0.87 : 1.0;
	}
	float lit = sheet > 14.5 ? glow.y : sheet > 13.5 ? glow.x : 0.0;
	EMISSION = glow_color * lit;
	ROUGHNESS = 0.9;
	float away = distance(at, eye);
	if (sheet > 13.5 && away < rooms_within && abs(out_of.y) < 0.5) {
		vec4 seen = room(normalize(vec3(out_of.x, 0.0, out_of.z)), floor(MODEL_MATRIX[3].xyz));
		float near = smoothstep(rooms_within, rooms_within * 0.7, away);
		float sheen = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 3.0);       // the glass itself, seen aslant
		ALBEDO = mix(ALBEDO, mix(seen.rgb * daylight, vec3(0.32, 0.38, 0.44), 0.04 + 0.5 * sheen), near);
		EMISSION = mix(EMISSION, glow_color * lit * seen.rgb * seen.a * 2.4, near);
	}
}
