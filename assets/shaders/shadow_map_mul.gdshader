shader_type spatial;
render_mode unshaded, blend_mul, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D decal_texture : filter_linear, repeat_disable;
uniform float mul_factor = 1.0;

varying vec4 decal_color;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void vertex() {
	decal_color = COLOR;
}

void fragment() {
	if (UV.x < 0.0 || UV.x > 1.0 || UV.y < 0.0 || UV.y > 1.0) {
		discard;
	}
	vec4 texel = texture(decal_texture, UV);
	ALBEDO = srgb_to_linear(texel.rgb * decal_color.rgb) * mul_factor;
	ALPHA = 1.0;
}
