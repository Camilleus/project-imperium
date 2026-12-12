shader_type spatial;
render_mode blend_mix, depth_draw_opaque, specular_schlick_ggx, cull_back;

uniform vec3 shallow : source_color;
uniform vec3 deep : source_color;
uniform sampler2D noise_tex : repeat_enable, filter_linear_mipmap;
uniform float flow_speed = 0.02;
uniform float base_alpha = 0.92;

varying vec3 world_pos;

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	// COLOR.r = depth below surface, normalised (0 shore .. 1 deep); COLOR.g = river flow flag
	float depth = clamp(COLOR.r, 0.0, 1.0);
	vec2 flow = mix(vec2(TIME * 0.006, TIME * 0.004), vec2(TIME * flow_speed, 0.0), COLOR.g);
	float r1 = texture(noise_tex, world_pos.xz * 0.05 + flow).r;
	float r2 = texture(noise_tex, world_pos.xz * 0.11 - flow * 1.4).r;
	vec3 col = mix(shallow, deep, smoothstep(0.0, 0.8, depth));
	float ripple = (r1 + r2) * 0.5;
	col += (ripple - 0.5) * 0.18;
	float foam = (1.0 - smoothstep(0.0, 0.07, depth)) * smoothstep(0.35, 0.65, r2 + sin(TIME * 0.6 + world_pos.x * 0.3) * 0.05);
	col = mix(col, vec3(0.95), foam * 0.7);
	ALBEDO = col;
	ALPHA = mix(0.55, base_alpha, smoothstep(0.0, 0.25, depth)) ;
	ROUGHNESS = 0.18;
	SPECULAR = 0.6;
	NORMAL_MAP = vec3(0.5 + (r1 - 0.5) * 0.35, 0.5 + (r2 - 0.5) * 0.35, 1.0);
	NORMAL_MAP_DEPTH = 1.0;
}
