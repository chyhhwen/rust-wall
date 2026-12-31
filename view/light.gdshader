// 光：整個畫面鋪一層暗，有燈的地方挖亮，再補一點燈火的暖色。
// 明暗分成幾階，交界用網點過渡，才跟像素圖合得起來。
shader_type canvas_item;
render_mode blend_premul_alpha, unshaded;

const int MAX = 64;
uniform vec4 lamps[MAX]; // x、y、半徑、多亮
uniform vec4 fires[MAX]; // x、y、半徑、多暖
uniform int lamp_count = 0;
uniform int fire_count = 0;
uniform vec4 beam = vec4(0.0); // 探照燈的光束：x、y、朝哪邊（-1 或 1）、多亮
uniform float tilt = 0.05; // 光束往下斜多少
uniform vec4 shade = vec4(0.0);
uniform vec2 view = vec2(480.0, 270.0);

float step_down(float v, float n, vec2 at) {
	int k = int(mod(at.x, 2.0)) + int(mod(at.y, 2.0)) * 2;
	float net = k == 0 ? 0.125 : k == 1 ? 0.625 : k == 2 ? 0.875 : 0.375;
	return floor(v * n + net) / n;
}

void fragment() {
	vec2 at = floor(UV * view);
	float dark = 1.0;
	for (int i = 0; i < lamp_count; i++) {
		float d = distance(at + 0.5, lamps[i].xy) / lamps[i].z;
		if (d < 1.0) dark *= 1.0 - lamps[i].w * (d < 0.4 ? 1.0 - d * 0.75 : 0.7 * (1.0 - d) / 0.6);
	}
	float warm = 0.0;
	for (int i = 0; i < fire_count; i++) warm += fires[i].w * max(0.0, 1.0 - distance(at + 0.5, fires[i].xy) / fires[i].z);
	// 頭盔上的探照燈往前照出一道錐形的光，跟設計圖「維修／探索」那張一樣
	vec2 off = at + 0.5 - beam.xy;
	float along = off.x * beam.z;
	if (beam.w > 0.0 && along > 0.0) {
		float cone = clamp((1.0 - abs(off.y - along * tilt) / (4.0 + along * 0.3)) * 2.5, 0.0, 1.0) * max(0.0, 1.0 - along / 170.0) * beam.w;
		dark *= 1.0 - 0.85 * cone;
		warm += 0.28 * cone * smoothstep(5.0, 18.0, along); // 從燈前面開始亮，不要洗掉主角自己
	}
	COLOR = vec4(shade.rgb, 1.0) * step_down(dark * shade.a, 18.0, at);
	COLOR.rgb += vec3(1.0, 0.74, 0.36) * step_down(warm, 40.0, at);
}
