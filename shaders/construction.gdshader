// Будівля, що зводиться: видно лише нижню частину моделі до висоти cut_height (світова Y),
// зріз підсвічений свіжим деревом, а зсередини — темна порожнина (видно крізь незведені стіни).
// Матеріал копіює колір, текстуру й normal map з матеріалу моделі (ConstructionReveal).
shader_type spatial;
render_mode cull_disabled, specular_schlick_ggx;

uniform vec4 albedo : source_color = vec4(1.0);
uniform sampler2D albedo_texture : source_color, hint_default_white, filter_linear_mipmap, repeat_enable;
uniform bool use_vertex_color = false;
uniform bool use_normal_map = false;
uniform sampler2D normal_texture : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float normal_scale = 1.0;
uniform float roughness : hint_range(0.0, 1.0) = 0.95;
uniform vec3 uv1_scale = vec3(1.0);
uniform vec3 uv1_offset = vec3(0.0);

uniform float cut_height = 0.0;
uniform float edge_width = 0.05;
uniform vec3 edge_color : source_color = vec3(0.86, 0.7, 0.46);
uniform vec3 inside_color : source_color = vec3(0.2, 0.14, 0.09);

varying float world_y;

void vertex() {
	UV = UV * uv1_scale.xy + uv1_offset.xy;
	world_y = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	if (world_y > cut_height) {
		discard;
	}
	vec3 color = albedo.rgb * texture(albedo_texture, UV).rgb;
	if (use_vertex_color) {
		color *= COLOR.rgb;
	}
	float edge = 1.0 - smoothstep(0.0, edge_width, cut_height - world_y);
	if (FRONT_FACING) {
		ALBEDO = mix(color, edge_color, edge * 0.7);
		if (use_normal_map) {
			NORMAL_MAP = texture(normal_texture, UV).rgb;
			NORMAL_MAP_DEPTH = normal_scale;
		}
	} else {
		ALBEDO = mix(inside_color, edge_color, edge * 0.5);
	}
	ROUGHNESS = roughness;
}
