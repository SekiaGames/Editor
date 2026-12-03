shader_type particles;
render_mode disable_force;

uniform vec3 emit_direction = vec3(0.0, 1.0, 0.0);
uniform float emit_spread = 0.0;
uniform float speed_min = 0.0;
uniform float speed_max = 0.0;
uniform float gravity_accel = 0.0;
uniform vec2 emit_box = vec2(0.0);
uniform bool emit_local = false;

float war3_hash(uint value) {
	value = (value ^ 61u) ^ (value >> 16u);
	value *= 9u;
	value ^= value >> 4u;
	value *= 0x27d4eb2du;
	value ^= value >> 15u;
	return float(value & 0x00ffffffu) / 16777215.0;
}

void start() {
	uint salt = uint(TIME * 13457.0) + INDEX * 7919u;
	float r0 = war3_hash(salt);
	float r1 = war3_hash(salt * 3u + 1u);
	float r2 = war3_hash(salt * 5u + 2u);
	float r3 = war3_hash(salt * 7u + 3u);

	vec3 axis = normalize(emit_direction);
	vec3 helper = abs(axis.y) > 0.99 ? vec3(1.0, 0.0, 0.0) : vec3(0.0, 1.0, 0.0);
	vec3 side = normalize(cross(helper, axis));
	vec3 up = cross(axis, side);

	float half_angle = radians(clamp(emit_spread, 0.0, 360.0) * 0.5);
	float cos_theta = mix(cos(half_angle), 1.0, r0);
	float sin_theta = sqrt(max(0.0, 1.0 - cos_theta * cos_theta));
	float phi = r1 * 6.28318530718;
	vec3 direction = normalize(axis * cos_theta + (side * cos(phi) + up * sin(phi)) * sin_theta);

	TRANSFORM = EMISSION_TRANSFORM;
	TRANSFORM[3].xyz += vec3((r2 - 0.5) * emit_box.x, 0.0, (r3 - 0.5) * emit_box.y);
	VELOCITY = direction * mix(speed_min, speed_max, r2);
	vec3 world_direction = emit_local ? direction : normalize((EMISSION_TRANSFORM * vec4(direction, 0.0)).xyz);
	CUSTOM = vec4(world_direction, 0.0);
	COLOR = vec4(1.0);
}

void process() {
	VELOCITY.y -= gravity_accel * DELTA;
	TRANSFORM[3].xyz += VELOCITY * DELTA;
	vec3 direction = length(VELOCITY) > 0.001 ? normalize(VELOCITY) : CUSTOM.xyz;
	float phase = clamp(CUSTOM.w + DELTA / max(LIFETIME, 0.001), 0.0, 1.0);
	CUSTOM = vec4(direction, phase);
}
