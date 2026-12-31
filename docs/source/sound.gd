extends Node
# 聲音。音效當場合成，音樂是 music/ 裡的三首鋼琴。
# [波形, 起始頻率, 結束頻率, 秒數, 音量, 晚幾秒]，波形 noise 是雜訊
const SOUNDS := {
	'jump': [['triangle', 260, 430, 0.12, 0.16]],
	'dash': [['noise', 2600, 500, 0.24, 0.2]],
	'swing': [['noise', 3200, 1400, 0.09, 0.1]],
	'hit': [['square', 210, 90, 0.09, 0.12], ['noise', 2400, 700, 0.07, 0.16]],
	'clank': [['triangle', 1250, 1120, 0.2, 0.12], ['triangle', 1870, 1700, 0.13, 0.07]],
	'break': [['noise', 900, 120, 0.35, 0.3], ['square', 120, 45, 0.25, 0.1]],
	'hurt': [['sawtooth', 330, 110, 0.22, 0.14]],
	'dead': [['sawtooth', 240, 40, 0.8, 0.16]],
	'heal': [['sine', 620, 930, 0.14, 0.16]],
	'spit': [['sine', 180, 420, 0.13, 0.11]],
	'wind': [['sawtooth', 70, 165, 0.42, 0.1]],
	'gate': [['noise', 300, 70, 0.4, 0.34], ['square', 75, 40, 0.3, 0.13]],
	'save': [['sine', 392, 392, 0.3, 0.13], ['sine', 523, 523, 0.45, 0.13, 0.13], ['sine', 659, 659, 0.6, 0.12, 0.26]],
	'item': [['triangle', 330, 330, 0.3, 0.14], ['triangle', 440, 440, 0.3, 0.14, 0.14], ['triangle', 554, 554, 0.3, 0.14, 0.28], ['triangle', 659, 659, 0.8, 0.15, 0.42]],
}
# 曲子彼此的響度、開頭的停頓都做在檔案裡，這裡只有兩個總音量
const MUSIC_DB := -8.0
const SOUND_DB := 6.0
const RATE := 22050

var _songs := {}
var _made := {}
var _players: Array[AudioStreamPlayer] = []
var _piano := AudioStreamPlayer.new()
var _song := ''
var _gain := 0.0


func _ready() -> void:
	for i in 12:
		_players.append(AudioStreamPlayer.new())
		_players[i].volume_db = SOUND_DB
		add_child(_players[i])
	add_child(_piano)
	for id in ['title', 'works', 'boss']:
		_songs[id] = load('res://music/%s.ogg' % id)
		_songs[id].loop = true
	# 網頁只有一條執行緒，趁玩家看標題的時候一格做一樣。
	# 曲子在網頁上是整首先解開才放，先解好，老柵醒來那一下才不會停住
	for id in SOUNDS:
		await get_tree().process_frame
		_made[id] = _make(SOUNDS[id])
	for id in ['works', 'boss']:
		await get_tree().process_frame
		AudioServer.register_stream_as_sample(_songs[id])


func play(id: String) -> void:
	if not _made.has(id):
		return
	for p in _players:
		if not p.playing:
			p.stream = _made[id]
			return p.play()


# 現在該放哪一首，空的就是安靜
func _pick(g: Game) -> String:
	if not g or (g.mode == 'tell' and g.scene == 'intro'):
		return 'title'
	if g.boss:
		return '' if g.boss.state in ['sleep', 'dying'] else 'boss'
	return 'works'


# 每一格叫一次，標題畫面也要。先淡出，再從頭放下一首
func music(g: Game, dt: float) -> void:
	var want := _pick(g)
	var goal := 1.0
	var secs := 0.4
	if want != _song:
		goal = 0.0
		secs = { '': 0.01, 'boss': 0.8 }.get(_song, 2.5)
	elif g and g.mode in ['pause', 'map']:
		goal = 0.4
	_gain = move_toward(_gain, goal, dt / secs)
	if want != _song and _gain == 0:
		_song = want
		_gain = 1.0
		_piano.stop()
		if want:
			_piano.stream = _songs[want]
			_piano.play()
	_piano.volume_linear = _gain * db_to_linear(MUSIC_DB)


func hold(yes: bool) -> void:
	_piano.stream_paused = yes


func toggle() -> void:
	AudioServer.set_bus_mute(0, not AudioServer.is_bus_mute(0))


func _make(tones: Array) -> AudioStreamWAV:
	var secs := 0.0
	for t in tones:
		secs = maxf(secs, t[3] + (t[5] if t.size() > 5 else 0.0))
	var mix := PackedFloat32Array()
	mix.resize(int(secs * RATE) + 1)
	for t in tones:
		var start := int((t[5] if t.size() > 5 else 0.0) * RATE)
		var n := int(t[3] * RATE)
		var turn := 0.0 # 波形走到哪裡，0 到 1
		var low := 0.0
		for i in n:
			var k := float(i) / n
			var hz: float = t[1] * pow(float(t[2]) / t[1], k)
			var v := 0.0
			match t[0]:
				'noise': # 雜訊過一層低通，頻率就是切在哪裡
					low += (randf_range(-1, 1) - low) * (1 - exp(-TAU * hz / RATE))
					v = low * 1.6
				'sine':
					v = sin(turn * TAU)
				'square':
					v = 1.0 if turn < 0.5 else -1.0
				'sawtooth':
					v = turn * 2 - 1
				'triangle':
					v = 1 - 4 * absf(turn - 0.5)
			turn = fposmod(turn + hz / RATE, 1)
			# 一下子衝到最大聲，再慢慢小下去
			var amp: float = t[4] * (i / 176.0 if i < 176 else pow(0.0001 / t[4], float(i - 176) / maxf(1, n - 176)))
			mix[start + i] += v * amp * 0.7
	var bytes := PackedByteArray()
	bytes.resize(mix.size() * 2)
	for i in mix.size():
		bytes.encode_s16(i * 2, int(clampf(mix[i], -1, 1) * 32767))
	var wav := AudioStreamWAV.new()
	wav.format = AudioStreamWAV.FORMAT_16_BITS
	wav.mix_rate = RATE
	wav.data = bytes
	return wav
