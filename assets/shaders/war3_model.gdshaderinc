uniform bool use_base_texture = true;
uniform sampler2D base_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 base_color : source_color = vec4(1.0);

uniform bool use_team_color = false;
uniform vec4 team_color : source_color = vec4(1.0);

uniform bool use_detail = false;
uniform sampler2D detail_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 detail_color : source_color = vec4(1.0);

uniform float layer_alpha = 1.0;
uniform float geoset_alpha = 1.0;
uniform float color_scale = 1.0;
uniform vec4 geoset_tint : source_color = vec4(1.0);

uniform bool use_uv_transform = false;
uniform vec2 uv_offset = vec2(0.0);
uniform vec2 uv_scale = vec2(1.0);
uniform float uv_rotation = 0.0;

uniform bool use_detail_uv_transform = false;
uniform vec2 detail_uv_offset = vec2(0.0);
uniform vec2 detail_uv_scale = vec2(1.0);
uniform float detail_uv_rotation = 0.0;

uniform bool war3_unshaded = false;
uniform sampler2D war3_light_data : filter_nearest, repeat_disable;
uniform int war3_light_count = 0;
uniform vec3 war3_scene_direction = vec3(0.3, 0.8, 0.5);
uniform vec3 war3_scene_color = vec3(1.0);
uniform vec3 war3_scene_ambient = vec3(0.35);

varying vec3 war3_world_position;
varying vec3 war3_world_normal;

vec2 war3_transform_uv(vec2 uv, vec2 offset, vec2 scale, float angle) {
	vec2 point = uv * scale;
	float s = sin(angle);
	float c = cos(angle);
	point = vec2(point.x * c - point.y * s, point.x * s + point.y * c);
	return point + offset;
}

vec4 war3_sample(vec2 uv) {
	vec2 base_uv = use_uv_transform ? war3_transform_uv(uv, uv_offset, uv_scale, uv_rotation) : uv;
	vec4 col = use_base_texture ? texture(base_texture, base_uv) : base_color;

	if (use_team_color) {
		col.rgb = team_color.rgb;
	}

	if (use_detail) {
		vec2 detail_uv = use_detail_uv_transform ? war3_transform_uv(uv, detail_uv_offset, detail_uv_scale, detail_uv_rotation) : uv;
		vec4 detail = texture(detail_texture, detail_uv) * detail_color;

		col.rgb = mix(col.rgb, detail.rgb, detail.a);
		col.a = max(col.a, detail.a);
	}

	col.rgb *= color_scale;
	col.rgb *= geoset_tint.rgb;
	col.a *= layer_alpha * geoset_alpha;
	return col;
}

vec3 war3_shade(vec3 albedo) {
	if (war3_unshaded) {
		return albedo;
	}

	vec3 normal = normalize(war3_world_normal);
	float lambert = clamp(dot(normal, normalize(war3_scene_direction)), 0.0, 1.0);
	vec3 diffuse = min(war3_scene_color * lambert, vec3(1.0));
	vec3 lighting = clamp(diffuse + war3_scene_ambient, vec3(0.0), vec3(1.0));
	vec3 dynamic_add = vec3(0.0);

	int count = min(war3_light_count, 8);
	for (int i = 0; i < 8; i++) {
		if (i >= count) {
			break;
		}

		vec4 head = texelFetch(war3_light_data, ivec2(0, i), 0);
		vec4 color = texelFetch(war3_light_data, ivec2(1, i), 0);
		vec4 ambient = texelFetch(war3_light_data, ivec2(2, i), 0);
		vec4 params = texelFetch(war3_light_data, ivec2(3, i), 0);
		int type = int(head.w + 0.5);

		if (type >= 2) {
			float distance_to_light = length(war3_world_position - head.xyz);
			if (distance_to_light <= params.y) {
				float attenuation = clamp(distance_to_light - params.x, 0.001, max(params.y - params.x, 0.001));
				dynamic_add += (1.0 / attenuation) * ambient.a * ambient.rgb;
			}
		} else if (type == 1) {
			float directional = clamp(dot(normal, normalize(head.xyz)), 0.0, 1.0);
			vec3 contribution = color.a * color.rgb * directional;
			if (any(greaterThan(contribution, vec3(1.0)))) {
				contribution = clamp(contribution, vec3(0.0), vec3(1.0));
			}
			dynamic_add += contribution + ambient.a * ambient.rgb;
		} else {
			vec3 delta = war3_world_position - head.xyz;
			float distance_to_light = length(delta) / 64.0 + 1.0;
			float inverse_square = 1.0 / (distance_to_light * distance_to_light);
			float omni = clamp(dot(normal, normalize(-delta)), 0.0, 1.0);
			vec3 contribution = color.a * inverse_square * color.rgb * omni;
			if (any(greaterThan(contribution, vec3(1.0)))) {
				contribution = clamp(contribution, vec3(0.0), vec3(1.0));
			}
			dynamic_add += contribution + (ambient.a * inverse_square) * ambient.rgb;
		}
	}

	lighting = clamp(lighting + dynamic_add, vec3(0.0), vec3(1.0));
	return albedo * lighting;
}
