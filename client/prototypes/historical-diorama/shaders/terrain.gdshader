shader_type spatial;
render_mode diffuse_burley, specular_disabled;

uniform vec3 grass : source_color;
uniform vec3 grass_dry : source_color;
uniform vec3 field1 : source_color;
uniform vec3 field2 : source_color;
uniform vec3 rock : source_color;
uniform vec3 sand : source_color;
uniform vec3 snow : source_color;
uniform float sea_level = 0.0;
uniform float paintiness = 0.55;
uniform float cloud_strength = 0.2;
uniform sampler2D noise_tex : repeat_enable, filter_linear_mipmap;
uniform vec2 territory_center = vec2(0.0);
uniform float territory_radius = 70.0;
uniform float territory_focus = 1.0;

varying vec3 world_pos;
varying vec3 world_nrm;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

void vertex() {
	world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	world_nrm = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	float n_big = texture(noise_tex, world_pos.xz * 0.012).r;
	float n_mid = texture(noise_tex, world_pos.xz * 0.06).r;
	float n_fine = texture(noise_tex, world_pos.xz * 0.35).r;

	float slope = 1.0 - clamp(world_nrm.y, 0.0, 1.0);
	float h = world_pos.y;

	vec3 base = mix(grass, grass_dry, smoothstep(0.35, 0.75, n_big));
	base = mix(base, base * 0.82, smoothstep(0.4, 0.8, n_mid) * paintiness * 0.6);

	// farmland patchwork: rotated strips with per-parcel tone
	float farm = COLOR.r;
	vec2 fp = mat2(vec2(0.9, -0.43), vec2(0.43, 0.9)) * world_pos.xz;
	vec2 parcel = floor(fp / vec2(9.0, 7.0));
	float tone = hash21(parcel);
	float strip = 0.5 + 0.5 * sin(fp.x * 2.6 + tone * 6.0);
	vec3 field = mix(field1, field2, step(0.5, tone));
	field = mix(field, field * 0.86, strip * 0.35);
	base = mix(base, field, smoothstep(0.45, 0.8, farm) * step(0.12, tone));

	// forest floor
	base = mix(base, base * vec3(0.62, 0.72, 0.5), COLOR.g * 0.8);

	// rock and snow by slope and altitude
	vec3 rock_c = rock * (0.8 + 0.4 * n_mid);
	base = mix(base, rock_c, smoothstep(0.16, 0.34, slope + (h - 12.0) * 0.004));
	base = mix(base, snow, smoothstep(26.0, 31.0, h + (n_mid - 0.5) * 6.0) * (1.0 - smoothstep(0.35, 0.6, slope)));

	// beach and river banks
	base = mix(base, sand, (1.0 - smoothstep(0.1, 1.1, h - sea_level)) * 0.95);

	// dirt around the settlement and along roads
	base = mix(base, vec3(0.62, 0.52, 0.38), COLOR.b * 0.85);

	// painterly breakup
	base *= 1.0 + (n_fine - 0.5) * 0.28 * paintiness;

	// drifting cloud shadows
	vec2 cuv = world_pos.xz * 0.006 + vec2(TIME * 0.004, TIME * 0.002);
	float cloud = smoothstep(0.52, 0.72, texture(noise_tex, cuv).r);
	base *= 1.0 - cloud * cloud_strength;

	// territory emphasis for strategic readability
	float d = distance(world_pos.xz, territory_center);
	float inside = 1.0 - smoothstep(territory_radius - 1.5, territory_radius + 1.5, d);
	float lum = dot(base, vec3(0.299, 0.587, 0.114));
	vec3 outside_col = mix(vec3(lum), base, 0.62) * 0.9;
	base = mix(mix(base, outside_col, territory_focus), base * 1.04, inside);

	ALBEDO = base;
	ROUGHNESS = 0.95;
}
