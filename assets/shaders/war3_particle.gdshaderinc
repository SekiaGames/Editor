#include "res://assets/shaders/atmosphere.gdshaderinc"

uniform sampler2D particle_texture : source_color, filter_linear;
uniform vec3 color_start : source_color = vec3(1.0, 0.9, 0.3);
uniform vec3 color_middle : source_color = vec3(1.0, 0.3, 0.0);
uniform vec3 color_end : source_color = vec3(0.6, 0.0, 0.0);
uniform float alpha_start = 1.0;
uniform float alpha_middle = 1.0;
uniform float alpha_end = 0.0;
uniform float scale_start = 1.0;
uniform float scale_middle = 1.0;
uniform float scale_end = 0.2;
uniform float time_middle = 0.5;
uniform vec2 atlas_columns_rows = vec2(1.0, 1.0);

uniform vec2 interval_first = vec2(0.0, 0.0);
uniform vec2 interval_middle = vec2(0.0, 0.0);
uniform float alpha_cutoff = 0.003;

uniform float tail_stretch = 1.0;
uniform float tail_extent = 0.0;
uniform vec3 tail_direction = vec3(0.0, 0.0, 0.0);
uniform bool custom_velocity = false;
uniform bool flat_quad = false;
uniform bool debug_direction = false;
uniform bool replay_shading = false;
uniform bool coverage = false;
uniform vec4 particle_tint : source_color = vec4(1.0);

varying float v_life;

float particle_middle_time() {
	return clamp(time_middle, 0.001, 0.999);
}

vec3 particle_segment_color(float t) {
	float m = particle_middle_time();
	return t <= m ? mix(color_start, color_middle, t / m)
	              : mix(color_middle, color_end, (t - m) / (1.0 - m));
}

float particle_segment_alpha(float t) {
	float m = particle_middle_time();
	return t <= m ? mix(alpha_start, alpha_middle, t / m)
	              : mix(alpha_middle, alpha_end, (t - m) / (1.0 - m));
}

float particle_segment_scale(float t) {
	float m = particle_middle_time();
	return t <= m ? mix(scale_start, scale_middle, t / m)
	              : mix(scale_middle, scale_end, (t - m) / (1.0 - m));
}

void vertex() {
	if (replay_shading) {
		v_life = 1.0;
	} else {

		v_life = custom_velocity ? INSTANCE_CUSTOM.w : INSTANCE_CUSTOM.y;
		vec2 corner = VERTEX.xy;
		vec2 local = VERTEX.xy * particle_segment_scale(v_life);
		float spin = custom_velocity ? 0.0 : INSTANCE_CUSTOM.x;
		float spin_cos = cos(spin);
		float spin_sin = sin(spin);
		local = mat2(vec2(spin_cos, spin_sin), vec2(-spin_sin, spin_cos)) * local;

		if (tail_stretch > 1.0 && !flat_quad) {
			vec3 stretch_axis = custom_velocity ? INSTANCE_CUSTOM.xyz : tail_direction;
			vec2 projected;
			if (dot(stretch_axis, stretch_axis) < 1e-4) {
				vec3 up_view = (VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz;
				projected = up_view.xy;
			} else {
				projected = vec2(dot(stretch_axis, INV_VIEW_MATRIX[0].xyz),
					dot(stretch_axis, INV_VIEW_MATRIX[1].xyz));
			}
			float axis_squared = dot(projected, projected);
			vec2 dir = axis_squared < 1e-6 ? vec2(0.0, 1.0) : projected * inversesqrt(axis_squared);
			vec2 perp = vec2(-dir.y, dir.x);
			if (custom_velocity) {
				float tail_width = particle_segment_scale(v_life) * 2.0;
				local = perp * (corner.x * tail_width) + dir * ((corner.y - 0.5) * tail_extent);
				UV = vec2(0.5 - corner.y, 0.5 + corner.x);
			} else {
				local = perp * local.x + dir * local.y * tail_stretch;
			}
		}
		if (flat_quad) {
			VERTEX = vec3(local.x, 0.0, -local.y);
		} else {
			VERTEX.xy = local;
		}

		if (flat_quad) {
			MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
				vec4(1.0, 0.0, 0.0, 0.0), vec4(0.0, 1.0, 0.0, 0.0),
				vec4(0.0, 0.0, 1.0, 0.0), MODEL_MATRIX[3]);
		} else {
			MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
				INV_VIEW_MATRIX[0], INV_VIEW_MATRIX[1], INV_VIEW_MATRIX[2], MODEL_MATRIX[3]);
		}
	}
}

void fragment() {
	if (coverage) {
		ALBEDO = vec3(0.1);
		ALPHA = 1.0;
	} else if (replay_shading) {
		vec4 replay_tex = texture(particle_texture, UV);
		float replay_alpha = replay_tex.a * COLOR.a;
		if (replay_alpha < alpha_cutoff) {
			discard;
		}
		ALBEDO = war3_apply_fog(replay_tex.rgb * COLOR.rgb, -VERTEX.z);
		ALPHA = replay_alpha;
	} else if (debug_direction) {
		ALBEDO = COLOR.rgb;
		ALPHA = 1.0;
	} else {

		vec2 uv = UV;
		float columns = max(1.0, atlas_columns_rows.x);
		float rows = max(1.0, atlas_columns_rows.y);
		float m = particle_middle_time();
		bool second = v_life > m;
		float local = second ? (v_life - m) / (1.0 - m) : v_life / m;
		float from = second ? interval_middle.x : interval_first.x;
		float to = second ? interval_middle.y : interval_first.y;
		float frame = floor(mix(from, to, clamp(local, 0.0, 1.0)));
		float column = mod(frame, columns);
		float row = floor(frame / columns);
		uv = (UV + vec2(column, row)) / vec2(columns, rows);
		vec4 tex = texture(particle_texture, uv);
		float alpha = tex.a * particle_segment_alpha(v_life);
		if (alpha < alpha_cutoff) {
			discard;
		}
		ALBEDO = war3_apply_fog(tex.rgb * particle_segment_color(v_life) * particle_tint.rgb, -VERTEX.z);
		ALPHA = alpha * particle_tint.a;
	}
}
