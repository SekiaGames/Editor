shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_add;

#include "res://assets/shaders/war3_model.gdshaderinc"
#include "res://assets/shaders/atmosphere.gdshaderinc"
#include "res://assets/shaders/fog_of_war.gdshaderinc"

void vertex() {
	war3_world_position = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec4 col = war3_sample(UV);
	if (col.a < 0.004) {
		discard;
	}
	vec3 rgb = war3_apply_fog(col.rgb, -VERTEX.z);
	float alpha = col.a;
	war3_fog_of_war_additive(rgb, alpha, war3_world_position.xz);
	ALBEDO = rgb;
	ALPHA = alpha;
}
