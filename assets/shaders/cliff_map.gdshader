shader_type spatial;
render_mode unshaded, depth_draw_opaque, cull_disabled, fog_disabled;

uniform sampler2DArray cliff_texture : filter_linear_mipmap, repeat_disable;

#include "res://assets/shaders/atmosphere.gdshaderinc"
#include "res://assets/shaders/fog_of_war.gdshaderinc"

uniform vec3 war3_scene_direction = vec3(-0.3, 0.3, 0.25);
uniform vec3 war3_scene_color = vec3(1.0, 1.0, 1.0);
uniform vec3 war3_scene_ambient = vec3(0.3, 0.3, 0.3);

uniform sampler2D war3_light_data : filter_nearest, repeat_disable;
uniform int war3_light_count = 0;

uniform sampler2D shadow_map : filter_linear, repeat_disable;
uniform vec2 shadow_scale = vec2(0.0);
uniform vec2 shadow_offset = vec2(0.0);
uniform float shadow_strength = 0.5;
uniform bool shadow_enabled = false;

varying flat float layer_index;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

vec3 war3_dynamic_light(vec3 world_position, vec3 world_normal) {
	vec3 add = vec3(0.0);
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
			float distance_to_light = length(world_position - head.xyz);
			if (distance_to_light <= params.y) {
				float attenuation = clamp(distance_to_light - params.x, 0.001, max(params.y - params.x, 0.001));
				add += (1.0 / attenuation) * ambient.a * ambient.rgb;
			}
		} else if (type == 1) {
			float directional = clamp(dot(world_normal, normalize(head.xyz)), 0.0, 1.0);
			vec3 contribution = color.a * color.rgb * directional;
			if (any(greaterThan(contribution, vec3(1.0)))) {
				contribution = clamp(contribution, vec3(0.0), vec3(1.0));
			}
			add += contribution + ambient.a * ambient.rgb;
		} else {
			vec3 delta = world_position - head.xyz;
			float distance_to_light = length(delta) / 64.0 + 1.0;
			float inverse_square = 1.0 / (distance_to_light * distance_to_light);
			float omni = clamp(dot(world_normal, normalize(-delta)), 0.0, 1.0);
			vec3 contribution = color.a * inverse_square * color.rgb * omni;
			if (any(greaterThan(contribution, vec3(1.0)))) {
				contribution = clamp(contribution, vec3(0.0), vec3(1.0));
			}
			add += contribution + (ambient.a * inverse_square) * ambient.rgb;
		}
	}
	return add;
}

void vertex() {
	layer_index = CUSTOM0.x;
}

void fragment() {
	vec3 color = texture(cliff_texture, vec3(UV, layer_index)).rgb;
	vec3 world = (INV_VIEW_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 world_normal = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz);
	vec3 contribution = war3_scene_color * clamp(dot(world_normal, normalize(war3_scene_direction)), 0.0, 1.0);
	contribution = min(contribution, vec3(1.0));
	vec3 shade = clamp(contribution + war3_scene_ambient
		+ war3_dynamic_light(world, world_normal), vec3(0.0), vec3(1.0));

	float baked_shadow = 0.0;
	if (shadow_enabled) {
		vec2 shadow_uv = vec2(world.x, world.z) * shadow_scale + shadow_offset;
		if (shadow_uv.x >= 0.0 && shadow_uv.y >= 0.0 && shadow_uv.x < 1.0 && shadow_uv.y < 1.0) {
			baked_shadow = texture(shadow_map, shadow_uv).r;
		}
	}

	vec3 lit = war3_apply_fog(srgb_to_linear(color * shade * (1.0 - baked_shadow * shadow_strength)), -VERTEX.z);
	float shadow = war3_fog_of_war_shadow(vec2(world.x, world.z));
	ALBEDO = mix(lit, vec3(0.0), shadow);
}
