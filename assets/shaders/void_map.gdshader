shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;

uniform vec3 void_color = vec3(0.027, 0.035, 0.031);
uniform float edge_boost = 5.5;

varying float gradient;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

void vertex() {
	gradient = UV.x;
}

void fragment() {
	float k = 1.0 + edge_boost * (1.0 - smoothstep(0.0, 1.0, gradient));
	ALBEDO = srgb_to_linear(void_color * k);
}
