// Вода: біля берега світла й прозора, далі темніша; брижі з двох зсувних карт нормалей
// і піна, що «дихає» біля берега. Берег — за тією ж картою місцевості, що й земля.
shader_type spatial;
render_mode blend_mix, depth_draw_never, cull_back, specular_schlick_ggx;

#include "res://shaders/terrain_mask.gdshaderinc"

uniform sampler2D ripples : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform vec3 shallow_color : source_color = vec3(0.30, 0.62, 0.66);
uniform vec3 deep_color : source_color = vec3(0.12, 0.32, 0.50);
uniform vec3 foam_color : source_color = vec3(0.92, 0.95, 0.95);

varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	float w = terrain_at(world.xz).b;
	float edge = smoothstep(0.4, 0.46, w);
	if (edge < 0.01) {
		discard;
	}
	float depth = smoothstep(0.5, 0.95, w);

	vec3 n1 = texture(ripples, world.xz * 0.07 + TIME * vec2(0.012, 0.007)).rgb;
	vec3 n2 = texture(ripples, world.xz * 0.11 - TIME * vec2(0.009, 0.013)).rgb;
	NORMAL_MAP = normalize(n1 + n2 - 1.0) * 0.5 + 0.5;
	NORMAL_MAP_DEPTH = 0.5;

	float wave = texture(detail_noise, world.xz * 0.25 + vec2(TIME * 0.03, 0.0)).r;
	float band = 1.0 - smoothstep(0.46, 0.58 + 0.04 * sin(TIME * 1.3), w);
	float foam = band * smoothstep(0.42, 0.55, wave + band * 0.3);

	ALBEDO = mix(mix(shallow_color, deep_color, depth), foam_color, foam);
	ROUGHNESS = 0.08;
	SPECULAR = 0.6;
	ALPHA = edge * mix(mix(0.6, 0.9, depth), 1.0, foam);
}
