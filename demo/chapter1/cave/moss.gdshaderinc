// Moss in three greens with a ragged edge, out of the same noise as the wear. much: how mossy its place is, up: how far it faces up
vec3 mossy(vec3 look, float much, float up, vec2 worn, float overgrown, vec3 cell) {
	float here = 0.3 + up * 0.3 + (worn.g - 0.5) * 1.5 + (worn.r - 0.5) * 0.7 + overgrown;
	float moss = much * smoothstep(0.45, 0.8, here);
	float speck = fract(sin(dot(cell, vec3(41.3, 17.9, 63.1))) * 917.3);
	if (moss < 0.42 + speck * 0.16) return look;
	return (moss > 0.62 + speck * 0.2 ? vec3(0.105, 0.155, 0.04) : vec3(0.065, 0.1, 0.03)) * (speck > 0.86 ? 1.5 : 1.0);
}
