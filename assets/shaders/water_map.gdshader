shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, fog_disabled;

uniform sampler2DArray water_texture : filter_linear_mipmap, repeat_enable;
uniform float frame = 0.0;
uniform bool water_lighting = true;
uniform vec3 war3_scene_direction = vec3(-0.3, 0.3, 0.25);
uniform vec3 war3_scene_color = vec3(1.0, 1.0, 1.0);
uniform vec3 war3_scene_ambient = vec3(0.3, 0.3, 0.3);

#include "res://assets/shaders/atmosphere.gdshaderinc"

#include "res://assets/shaders/fog_of_war.gdshaderinc"

varying vec3 world_position;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void vertex() {
	world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {

	vec4 ripple = texture(water_texture, vec3(UV, frame));
	float lambert = clamp(dot(vec3(0.0, 1.0, 0.0), normalize(war3_scene_direction)), 0.0, 1.0);
	vec3 lighting = clamp(war3_scene_color * lambert + war3_scene_ambient, vec3(0.0), vec3(1.0));
	vec3 display_lighting = water_lighting ? lighting : vec3(1.0);
	vec3 rgb = srgb_to_linear(COLOR.rgb * ripple.rgb * display_lighting);

	rgb = war3_apply_fog(rgb, -VERTEX.z);

	// 客户端水面只压 RGB、不动 alpha（对应 FogOfWarCommon 的 ApplyFogOfWarAdditive 口径）。
	rgb = war3_fog_of_war_mask(rgb, world_position.xz);

	ALBEDO = rgb;
	ALPHA = COLOR.a * ripple.a;
}
