// 大气雾：与客户端 AtmosphereCommon.glsl + 各 *.frag 的用法一致。
// fog_params = (style, start, end, density)；style 0 无雾 / 1 线性 / 2 指数 / 3 指数平方。
// 距离取视空间深度（客户端用 1.0 / gl_FragCoord.w，两者等价）。
uniform vec4 fog_color = vec4(0.0, 0.0, 0.0, 1.0);
uniform vec4 fog_params = vec4(0.0);

vec3 war3_fog_linear(vec3 c) {
	return mix(c / 12.92, pow((c + 0.055) / 1.055, vec3(2.4)), step(vec3(0.04045), c));
}

float war3_atmosphere_amount(float distance, vec4 parameters) {
	distance = max(0.0, distance);
	if (parameters.x < 0.5) {
		return 0.0;
	}
	if (parameters.x < 1.5) {
		return clamp((distance - parameters.y) / max(0.001, parameters.z - parameters.y), 0.0, 1.0);
	}
	float optical_depth = max(0.0, parameters.w) * distance;
	if (parameters.x > 2.5) {
		optical_depth *= optical_depth;
	}
	return clamp(1.0 - exp(-optical_depth), 0.0, 1.0);
}

vec3 war3_apply_fog(vec3 linear_rgb, float view_depth) {
	float amount = war3_atmosphere_amount(view_depth, fog_params);
	if (amount <= 0.0) {
		return linear_rgb;
	}
	return mix(linear_rgb, war3_fog_linear(fog_color.rgb), amount);
}
