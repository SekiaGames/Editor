shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled, blend_add, fog_disabled;

#include "res://assets/shaders/weather.gdshaderinc"

uniform float weather_life_span = 1.0;
uniform float weather_acceleration = 0.0;

varying vec2 weather_uv;
varying vec4 weather_tint;

void vertex() {
	float life_span = max(weather_life_span, 0.001);
	float age = mod(TIME + INSTANCE_CUSTOM.w, life_span);
	float life = age / life_span;
	float scale = weather_timeline(weather_scale, life);
	vec3 motion = INSTANCE_CUSTOM.xyz * age;
	motion.y -= 0.5 * weather_acceleration * age * age;
	VERTEX = motion + (INV_VIEW_MATRIX[0].xyz * VERTEX.x
		+ INV_VIEW_MATRIX[1].xyz * VERTEX.y) * scale;
	weather_uv = weather_uv_at(UV, life);
	weather_tint = vec4(weather_timeline_color(life), weather_timeline(weather_alpha, life));
}

void fragment() {
	vec4 color = weather_surface(weather_uv, weather_tint, -VERTEX.z);
	if (color.a < 0.002) {
		discard;
	}
	ALBEDO = color.rgb;
	ALPHA = color.a;
}