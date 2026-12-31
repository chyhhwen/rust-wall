extends Node
# 把規則、畫面、聲音和鍵盤接起來。按鍵在 專案設定 > 輸入對應 裡改。
# 這是網頁試玩版，只到水廠。

const KEYS := ['left', 'right', 'up', 'down', 'jump', 'attack', 'dash', 'map', 'pause']
const SAVE := 'user://save.json'

var game: Game
# 按得很快、不到一格畫面就放開的鍵，也要算到
var _tapped := {}

@onready var screen: SubViewportContainer = $Screen
@onready var room_view: RoomView = $Screen/View/RoomView
@onready var hud: Hud = $Screen/View/Hud
@onready var sound: Node = $Sound


func _ready() -> void:
	hud.has_save = not _read_save().is_empty()
	get_window().size_changed.connect(_fit)
	_fit()


# 畫面用整數倍放大、放中間，旁邊是專案設定的底色。視窗比一倍還小才縮，不會切到
func _fit() -> void:
	var room := Vector2(get_window().size)
	var k := minf(room.x / screen.size.x, room.y / screen.size.y)
	screen.scale = Vector2.ONE * (floorf(k) if k >= 1 else k)
	screen.position = ((room - screen.size * screen.scale) / 2).floor()


func _read_save() -> Dictionary:
	if not FileAccess.file_exists(SAVE):
		return {}
	var data: Variant = JSON.parse_string(FileAccess.get_file_as_string(SAVE))
	return data if data is Dictionary else {}


# 先寫到旁邊再換過去，寫到一半當掉也不會把舊的進度弄壞
func _write_save() -> void:
	var file := FileAccess.open(SAVE + '.new', FileAccess.WRITE)
	if file and file.store_string(JSON.stringify(game.save_data())):
		file.close()
		if DirAccess.rename_absolute(SAVE + '.new', SAVE) == OK:
			return
	game.say('存不了檔，關掉網頁進度會不見。', 5)


func _unhandled_key_input(event: InputEvent) -> void:
	if not event.is_pressed() or event.is_echo():
		return
	if event.is_action('mute'):
		sound.toggle()
	if event.is_action('fullscreen'):
		var full := DisplayServer.window_get_mode() == DisplayServer.WINDOW_MODE_FULLSCREEN
		DisplayServer.window_set_mode(DisplayServer.WINDOW_MODE_WINDOWED if full else DisplayServer.WINDOW_MODE_FULLSCREEN)
	if not game:
		if event.is_action('restart'):
			_start({})
		elif event.is_action('jump') or event.is_action('ui_accept'):
			_start(_read_save())
		return
	for k in KEYS:
		if event.is_action(k):
			_tapped[k] = true


func _start(save: Dictionary) -> void:
	_show(Game.new(save))
	game.prev = { 'jump': true }


func _show(what: Game) -> void:
	game = what
	room_view.game = game
	hud.game = game


# 切到別的分頁：遊戲暫停，琴也停。網頁只會收到 WM_WINDOW 這一種
func _notification(what: int) -> void:
	if what == NOTIFICATION_WM_WINDOW_FOCUS_IN:
		sound.hold(false)
	if what == NOTIFICATION_WM_WINDOW_FOCUS_OUT:
		sound.hold(true)
		if game and game.mode == 'play':
			game.mode = 'pause'
			game.mode_t = 0.0


func _physics_process(delta: float) -> void:
	sound.music(game, delta)
	if not game:
		return
	var held := _tapped.duplicate()
	_tapped.clear()
	for k in KEYS:
		if Input.is_action_pressed(k):
			held[k] = true
	game.update(held, delta)
	var played := {}
	for s in game.sounds:
		if not played.has(s):
			sound.play(s)
		played[s] = true
	game.sounds.clear()
	room_view.add_bits()
	if game.save_now:
		game.save_now = false
		_write_save()
	if game.mode == 'title': # 結束頁看完，回標題
		hud.has_save = true
		_show(null)
