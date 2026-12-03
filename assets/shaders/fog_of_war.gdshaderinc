// 战争迷雾：一张 R8 可见度纹理（255 可见 / 128 已探索 / 0 未探索），
// uvp = (scale.xy, offset.zw)，采样与混色口径同客户端 FogOfWarCommon.glsl。
uniform sampler2D fog_of_war_texture : filter_linear, repeat_disable;
uniform vec4 fog_of_war_uvp = vec4(0.0);
uniform float fog_of_war_enable = 0.0;

float war3_fog_of_war_shadow(vec2 world_xy) {
	if (fog_of_war_enable < 0.5) {
		return 0.0;
	}
	vec2 uv = world_xy * fog_of_war_uvp.xy + fog_of_war_uvp.zw;
	if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0) {
		return 0.0;
	}
	return clamp(1.0 - texture(fog_of_war_texture, uv).r, 0.0, 1.0);
}

vec3 war3_fog_of_war_mask(vec3 rgb, vec2 world_xy) {
	return rgb * (1.0 - war3_fog_of_war_shadow(world_xy));
}

void war3_fog_of_war_mix(inout vec3 rgb, inout float alpha, vec2 world_xy) {
	float shadow = war3_fog_of_war_shadow(world_xy);
	rgb = mix(rgb, vec3(0.0), shadow);
	alpha = mix(alpha, 1.0, shadow);
}

void war3_fog_of_war_additive(inout vec3 rgb, inout float alpha, vec2 world_xy) {
	float shadow = war3_fog_of_war_shadow(world_xy);
	rgb *= (1.0 - shadow);
	alpha *= (1.0 - shadow);
}
