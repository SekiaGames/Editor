#include "res://assets/shaders/atmosphere.gdshaderinc"

uniform sampler2D weather_texture : filter_linear_mipmap;
uniform vec3 weather_color_start = vec3(1.0);
uniform vec3 weather_color_mid = vec3(1.0);
uniform vec3 weather_color_end = vec3(1.0);
uniform vec3 weather_alpha = vec3(1.0);
uniform vec3 weather_scale = vec3(1.0);
uniform vec3 weather_uv_frames = vec3(0.0);
uniform vec2 weather_grid = vec2(1.0, 1.0);
uniform float weather_mid_time = 0.5;

vec3 srgb_to_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

float weather_timeline(vec3 values, float life) {
	float m = clamp(weather_mid_time, 0.001, 0.999);
	float t = clamp(life, 0.0, 1.0);
	return t < m ? mix(values.x, values.y, t / m)
		: mix(values.y, values.z, (t - m) / (1.0 - m));
}

vec3 weather_timeline_color(float life) {
	float m = clamp(weather_mid_time, 0.001, 0.999);
	float t = clamp(life, 0.0, 1.0);
	return t < m ? mix(weather_color_start, weather_color_mid, t / m)
		: mix(weather_color_mid, weather_color_end, (t - m) / (1.0 - m));
}

vec2 weather_uv_at(vec2 base_uv, float life) {
	float frame = floor(clamp(weather_timeline(weather_uv_frames, life), 0.0,
		weather_grid.x * weather_grid.y - 1.0));
	float column = mod(frame, weather_grid.x);
	float row = floor(frame / weather_grid.x);
	return (base_uv + vec2(column, row)) / weather_grid;
}

vec4 weather_surface(vec2 uv, vec4 tint, float view_depth) {
	vec4 texel = texture(weather_texture, uv);
	vec3 rgb = srgb_to_linear(texel.rgb * tint.rgb);
	return vec4(war3_apply_fog(rgb, view_depth), texel.a * tint.a);
}
