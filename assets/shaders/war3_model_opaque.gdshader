shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_opaque, shadows_disabled;

#include "res://assets/shaders/war3_model.gdshaderinc"
#include "res://assets/shaders/atmosphere.gdshaderinc"
#include "res://assets/shaders/fog_of_war.gdshaderinc"

uniform float alpha_cutoff : hint_range(0.0, 1.0) = 0.0;

void vertex() {
	war3_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	war3_world_normal = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec4 col = war3_sample(UV);
	if (col.a < 0.004) {
		discard;
	}
	vec3 rgb = war3_apply_fog(war3_shade(col.rgb), -VERTEX.z);
	float alpha = col.a;
	war3_fog_of_war_mix(rgb, alpha, war3_world_position.xz);
	ALBEDO = rgb;
	ALPHA = alpha;
	ALPHA_SCISSOR_THRESHOLD = alpha_cutoff;
}
