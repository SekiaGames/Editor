shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, cull_disabled, shadows_disabled, fog_disabled;

uniform sampler2D decal_texture : filter_linear, repeat_disable;
uniform vec4 tint : source_color = vec4(0.0, 0.0, 0.0, 0.5);

varying vec4 decal_color;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void vertex() {
	decal_color = COLOR;
}

void fragment() {
	vec2 size = vec2(textureSize(decal_texture, 0));
	vec2 uv = (UV * (size - vec2(2.0)) + vec2(1.0)) / size;
	if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
		discard;
	}
	vec4 color = decal_color.a > 0.0 ? decal_color : tint;
	vec4 texel = texture(decal_texture, uv);
	float alpha = texel.a * color.a;
	if (alpha < 0.01) {
		discard;
	}
	ALBEDO = srgb_to_linear(texel.rgb * color.rgb);
	ALPHA = alpha;
}
