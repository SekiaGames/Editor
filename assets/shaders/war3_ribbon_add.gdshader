shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_add;

#include "res://assets/shaders/atmosphere.gdshaderinc"
#include "res://assets/shaders/fog_of_war.gdshaderinc"

uniform sampler2D ribbon_texture : source_color, filter_linear_mipmap, repeat_enable;
uniform vec4 ribbon_color : source_color = vec4(1.0);
uniform float ribbon_alpha = 1.0;
uniform vec4 ribbon_tint : source_color = vec4(1.0);

varying vec3 ribbon_world;

void vertex() {
	ribbon_world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	vec4 tex = texture(ribbon_texture, UV);
	if (tex.a < 0.004) {
		discard;
	}
	vec3 rgb = war3_apply_fog(tex.rgb * ribbon_color.rgb * ribbon_tint.rgb * COLOR.rgb, -VERTEX.z);
	float alpha = tex.a * ribbon_color.a * ribbon_tint.a * ribbon_alpha * COLOR.a;
	war3_fog_of_war_additive(rgb, alpha, ribbon_world.xz);
	ALBEDO = rgb;
	ALPHA = alpha;
}
