// Земля одним полотном: трава плямами різного відтінку, темніша підстилка в лісі, ґрунт біля скель,
// пісок на березі. Під водою дно опускається, тож вода має глибину; горби піднімають землю (hill_scale).
shader_type spatial;
render_mode cull_back;

#include "res://shaders/terrain_mask.gdshaderinc"

// Відстань між сусідніми вершинами сітки землі по x і z, м (Nature.VertexStep).
uniform vec2 vertex_step = vec2(0.5);
uniform vec3 grass_light : source_color = vec3(0.50, 0.66, 0.27);
uniform vec3 grass_dark : source_color = vec3(0.33, 0.52, 0.20);
uniform vec3 grass_dry : source_color = vec3(0.66, 0.66, 0.33);
uniform vec3 forest_floor : source_color = vec3(0.26, 0.36, 0.16);
uniform vec3 dirt : source_color = vec3(0.52, 0.46, 0.36);
uniform vec3 sand : source_color = vec3(0.80, 0.72, 0.50);
uniform vec3 wet_sand : source_color = vec3(0.50, 0.46, 0.33);
uniform float water_depth = 0.9;
// Рельєф (WorldMap.Heights): висота в альфа-каналі маски, без хвилястості меж — так само рахує й гра,
// тож будівлі, дерева й люди стоять саме на землі. Альфа 0 — на hill_base нижче рівня води (долина),
// 1 — на hill_scale вище за це. hill_scale 0 — рівнина.
uniform float hill_scale = 0.0;
uniform float hill_base = 0.0;
// Протоптана земля (WorldMap.Wear): 0 — трава, 1 — витоптано до ґрунту. Той самий прямокутник, що й маска місцевості.
uniform sampler2D wear_mask : hint_default_black, filter_linear, repeat_disable;
uniform vec3 trodden : source_color = vec3(0.50, 0.43, 0.31);

varying vec3 world;

float hill_at(vec2 xz) {
	return hill_scale > 0.0 ? textureLod(terrain_mask, (xz - mask_origin) / mask_size, 0.0).a * hill_scale - hill_base : 0.0;
}

// Дно опускається лише у вершини, всі вісім сусідів якої теж у воді (найменша вода серед них).
// Між вершинами земля лінійна, а берег вода вирізає по пікселях: якби вершина опускалася за власною водою,
// схил від сухої сусідки до неї йшов би вниз ще там, де води немає, і з камери на суходолі
// крізь цю щілину за берегом було б видно дно без води — сіру смугу.
void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	// Вода у вершинах зі зсувом -1…2 кроки: вікна 3×3 довкола цієї вершини та сусідніх по x і z (для нормалі).
	float water_c = 1.0, water_x = 1.0, water_z = 1.0;
	for (int i = -1; i <= 2; i++) {
		for (int j = -1; j <= 2; j++) {
			if (i == 2 && j == 2) {
				continue;
			}
			float w = terrain_at(world.xz + vec2(float(i), float(j)) * vertex_step).b;
			if (i <= 1 && j <= 1) {
				water_c = min(water_c, w);
			}
			if (i >= 0 && j <= 1) {
				water_x = min(water_x, w);
			}
			if (i <= 1 && j >= 0) {
				water_z = min(water_z, w);
			}
		}
	}
	float h = hill_at(world.xz) - water_depth * smoothstep(0.45, 0.95, water_c);
	float hx = hill_at(world.xz + vec2(vertex_step.x, 0.0)) - water_depth * smoothstep(0.45, 0.95, water_x);
	float hz = hill_at(world.xz + vec2(0.0, vertex_step.y)) - water_depth * smoothstep(0.45, 0.95, water_z);
	VERTEX.y += h;
	NORMAL = normalize(vec3((h - hx) / vertex_step.x, 1.0, (h - hz) / vertex_step.y));
	world.y += h;
}

void fragment() {
	vec4 t = terrain_at(world.xz);
	float patches = texture(detail_noise, world.xz * 0.02).r;
	float fine = texture(detail_noise, world.xz * 0.21).r;
	float dry = texture(detail_noise, world.xz * 0.045 + vec2(0.5)).r;

	vec3 grass = mix(grass_dark, grass_light, smoothstep(0.3, 0.7, patches));
	grass = mix(grass, grass_dry, smoothstep(0.6, 0.8, dry) * 0.55);
	vec3 color = grass * (0.9 + 0.2 * fine);
	color = mix(color, forest_floor * (0.85 + 0.3 * fine), smoothstep(0.25, 0.65, t.r));
	color = mix(color, dirt * (0.85 + 0.3 * fine), smoothstep(0.3, 0.6, t.g));
	// Стежки: межа трохи хвиляста (пів хвилястості меж місцевості) і рвана дрібним шумом — трава витоптана латками.
	float wear = textureLod(wear_mask, (world.xz + wobble(world.xz) * 0.35 - mask_origin) / mask_size, 0.0).r;
	float trodden_amount = smoothstep(0.12, 0.55, wear + (fine - 0.5) * 0.25);
	color = mix(color, mix(grass_dry, trodden, smoothstep(0.3, 0.8, wear)) * (0.88 + 0.24 * fine), trodden_amount * (1.0 - smoothstep(0.3, 0.6, t.b)));
	color = mix(color, sand * (0.92 + 0.16 * fine), smoothstep(0.22, 0.4, t.b));
	color = mix(color, wet_sand, smoothstep(0.42, 0.62, t.b));

	ALBEDO = color;
	ROUGHNESS = 0.95;
	SPECULAR = 0.2;
}
