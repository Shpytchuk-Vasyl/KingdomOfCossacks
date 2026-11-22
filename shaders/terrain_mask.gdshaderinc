// Карта місцевості для землі й води (WorldMap.BuildVisuals): по пікселю на частину клітинки,
// r — ліс, g — скеля, b — вода. Межі трохи хвилясті від шуму, щоб не було видно клітинок.
uniform sampler2D terrain_mask : filter_linear, repeat_disable;
uniform sampler2D detail_noise : filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec2 mask_origin;
uniform vec2 mask_size = vec2(1.0);

vec2 wobble(vec2 xz) {
	vec2 n = vec2(textureLod(detail_noise, xz * 0.035, 0.0).r, textureLod(detail_noise, xz * 0.035 + vec2(0.37, 0.71), 0.0).r);
	return (n - 0.5) * 1.6;
}

vec4 terrain_at(vec2 xz) {
	return textureLod(terrain_mask, (xz + wobble(xz) - mask_origin) / mask_size, 0.0);
}
