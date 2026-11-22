// Дерева, кущі, трава й квіти (Visual.Nature): кольори з вершин (sRGB), листя (альфа вершини = 1)
// фарбується відтінком екземпляра з INSTANCE_CUSTOM і гойдається від вітру — що вище, то більше.
// Пориви: шум пливе світом за вітром, тож сусідні дерева й трава хиляться разом — хвиля йде лісом і луками.
shader_type spatial;
render_mode cull_back;

uniform float sway = 0.012;
// Шум поривів (Nature.DetailNoise). Без нього (чорний) — лише рівне гойдання.
uniform sampler2D gust_noise : hint_default_black, filter_linear, repeat_enable;
// Куди дме вітер (світ, площина XZ, одинична довжина) і як швидко пливуть пориви, м/с.
uniform vec2 wind = vec2(0.8, 0.6);
uniform float gust_speed = 3.0;
uniform float gust_size = 60.0;

varying vec3 tint;
varying float leaf;

void vertex() {
	vec3 base = MODEL_MATRIX[3].xyz;
	float gust = textureLod(gust_noise, (base.xz - wind * TIME * gust_speed) / gust_size, 0.0).r;
	gust = smoothstep(0.4, 0.8, gust);
	float t = TIME * 1.4 + base.x * 0.31 + base.z * 0.23;
	float bend = sway * VERTEX.y * VERTEX.y;
	vec3 local = transpose(mat3(MODEL_MATRIX)) * vec3(wind.x, 0.0, wind.y);
	vec2 along = normalize(local.xz + vec2(1e-5));
	float flutter = 1.0 + gust;
	float lean = gust * 1.6;
	VERTEX.x += (sin(t) * flutter + along.x * lean) * bend;
	VERTEX.z += (sin(t * 0.8 + 1.3) * 0.6 * flutter + along.y * lean) * bend;
	tint = INSTANCE_CUSTOM.rgb;
	leaf = COLOR.a;
}

void fragment() {
	vec3 color = pow(COLOR.rgb, vec3(2.2));
	ALBEDO = color * mix(vec3(1.0), tint, leaf);
	ROUGHNESS = 0.9;
	SPECULAR = 0.25;
}
