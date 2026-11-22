// Вода на дні криниці й у чаші водограю: темна, блискуча, з легкими брижами.
// Кольори — як у річки (shaders/water.gdshader); брижі — карта нормалей із матеріалу.
shader_type spatial;
render_mode cull_back, specular_schlick_ggx;

uniform vec3 color : source_color = vec3(0.2, 0.45, 0.58);
uniform sampler2D ripples : hint_normal, filter_linear_mipmap, repeat_enable;
uniform float ripple_scale = 2.0;
uniform float ripple_speed = 0.04;

varying vec3 world;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec3 n1 = texture(ripples, world.xz * ripple_scale + TIME * vec2(ripple_speed, ripple_speed * 0.6)).rgb;
	vec3 n2 = texture(ripples, world.xz * ripple_scale * 1.3 - TIME * vec2(ripple_speed * 0.7, ripple_speed)).rgb;
	NORMAL_MAP = normalize(n1 + n2 - 1.0) * 0.5 + 0.5;
	NORMAL_MAP_DEPTH = 0.4;
	ALBEDO = color;
	ROUGHNESS = 0.05;
	SPECULAR = 0.7;
}
