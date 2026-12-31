class_name RoomView
extends Node2D
# 房間和裡面的東西。只讀遊戲狀態，不改規則。

const TILE := 16
const W := 480
const H := 270 # 規則裡一個畫面是 272 高，上下各少畫 1 像素，放大四倍剛好是 1920 x 1080
const RUST := Color('#9c532c')
const RUST_LIT := Color('#d08c5a')
const GLOW := Color('#ffe594')
const DARK := Color('#362f2b')
# 主角每一格：身體往右、往下幾像素。背囊照這個跟著動
const MOVES := {
	'idle': [[0, 0], [0, 0], [0, 1], [0, 1], [0, 0], [0, 0], [0, 1], [0, 1]],
	'run': [[0, 0], [0, -1], [0, -1], [0, 0], [0, 0], [0, -1], [0, -1], [0, 0]],
	'air': [[0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0], [0, 0]],
	'swing': [[-1, 1], [-2, 1], [0, 0], [1, 1], [1, 1], [1, 1], [1, 1], [-2, 0]],
	'work': [[1, 5], [1, 5], [1, 6], [1, 6], [1, 6], [1, 6], [1, 5], [1, 5]],
	'dash': [[0, 0]],
}

var game: Game
var calm := false # 系統設定要求少一點動態時，畫面不晃
var t := 0.0
var bits: Array[Dictionary] = []
var _still := 0.0 # 站著不動多久了
var _aside := 0.0 # 修東西時往旁邊站幾像素
var _foot := Vector2.ZERO # 主角畫在哪（腳底中間）
var _face := 1
var _walking := false # 正要走到旁邊，或走回來
var _tiles_of := ''

@onready var _light: ShaderMaterial = $Light.material


func _ready() -> void:
	visible = false # 還在標題
	calm = DisplayServer.accessibility_should_reduce_animation() == 1
	$Back.draw.connect(_draw_back)
	$World/Behind.draw.connect(_draw_behind)
	$World/Tiles.draw.connect(_draw_tiles)
	$World/Things.draw.connect(_draw_things)


func _process(delta: float) -> void:
	visible = game != null
	if not game:
		_tiles_of = '' # 回標題再開始，地圖是新的
		return
	t += delta
	_still = _still + delta if game.hero.ground and absf(game.hero.vx) < 1 else 0.0
	_place(delta)
	_move_bits(delta)
	var quake := 0.0 if calm else game.shake * game.shake * 5
	$World.position = -_cam() + Vector2(randf_range(-0.5, 0.5) * quake, randf_range(-0.5, 0.5) * quake).round()
	var now := '%s %d' % [game.room.id, game.broken.size()]
	if now != _tiles_of: # 牆不會動，換房間或鏽牆碎了才重畫
		_tiles_of = now
		$World/Tiles.queue_redraw()
	$Back.queue_redraw()
	$World/Behind.queue_redraw()
	$World/Things.queue_redraw()
	_set_light()


# 主角畫在哪裡、朝哪邊。跟規則裡的位置只差兩種時候：修東西時站到旁邊、面向它；講話時一定站在地上
func _place(delta: float) -> void:
	var h := game.hero
	var mid := Game.mid_x(h)
	var to := 0.0
	_face = int(h.face)
	if is_working():
		for m in game.world.markers:
			var x: float = m.tx * TILE + 8
			if m.room == game.room and m.ch == 'V' and absf(x - mid) < 40:
				_face = 1
				to = x - 20 - mid
	_aside = move_toward(_aside, to, delta * (90 if to else 240))
	_walking = _aside != to
	if _walking and absf(h.vx) < 20:
		_face = 1 if _aside < to else -1
	_foot = Vector2(roundf(mid + _aside), roundf(h.y + h.h))
	if game.mode == 'tell':
		while not game.world.tile(floori(_foot.x / TILE), floori(_foot.y / TILE)) in '#=X' and _foot.y < _corner().y + game.room.h * World.CELL_H * TILE:
			_foot.y = (floorf(_foot.y / TILE) + 1) * TILE


func _cam() -> Vector2:
	return Vector2(roundf(game.cam_x), roundf(game.cam_y) + 1)


# 每次都一樣的亂數，用在貼圖的變化
static func noise(x: float, y: float) -> float:
	return fposmod(sin(x * 127.1 + y * 311.7) * 43758.5453, 1)


func _frame(speed := 8.0) -> int:
	return int(t * speed)


# 房間左上角的像素座標
func _corner() -> Vector2:
	return Vector2(game.room.x * World.CELL_W, game.room.y * World.CELL_H) * TILE


# ---- 背景 ----

func _draw_back() -> void:
	var cam := _cam()
	for x in 2:
		$Back.draw_texture(Sprites.sheet('back_plant_far'), Vector2(x * W - fposmod(roundf(cam.x * 0.25), W), -1))
	# 兩層樓高的房間，往下走時背景慢慢往上
	var down: float = (cam.y - 1 - _corner().y) / (World.CELL_H * TILE)
	var y := roundf(H - 336 + (32 * (1 - down) if game.room.h > 1 else 0.0))
	for x in 2:
		$Back.draw_texture(Sprites.sheet('back_plant_mid'), Vector2(x * W - fposmod(roundf(cam.x * 0.5), W), y))


# ---- 站在角色後面的東西 ----

func _draw_behind() -> void:
	var on: CanvasItem = $World/Behind
	var at := _corner()
	var right: float = at.x + game.room.w * World.CELL_W * TILE
	var ground := at.y + 15 * TILE
	var shut := game.world.shut
	if game.room.id == 'core':
		Sprites.put(on, 'iron_door', right - 16, ground)
	if shut.has('G'):
		Sprites.put(on, 'gate', at.x + 16 if game.room.id == 'core' else right - 16, ground)

	for m in game.world.markers:
		if m.room != game.room:
			continue
		var x: float = m.tx * TILE + 8
		var y: float = (m.ty + 1) * TILE
		match m.ch:
			'L':
				Sprites.put(on, 'lamp', x, y + (8 if game.world.solid(m.tx, m.ty - 1) else -4)) # 頭上就是牆的，掛低一點
			'S':
				var used: bool = game.respawn and absf(game.respawn.x - x) < 12 and absf(game.respawn.y - y) < 40
				Sprites.put(on, 'station_on' if used else 'station', x, y, _frame())
				var near: bool = absf(Game.mid_x(game.hero) - x - 40) < 60 and absf(game.hero.y - y) < 60
				Sprites.put(on, 'cat_sit' if near else 'cat_sleep', x + 44, y, _frame(6))
			'N':
				Sprites.put(on, 'card_read' if game.taken.has(m.id) else 'card_new', x, y - 12)
			'V':
				if game.done: # 總閥打開後，後面流下來的是紅色的水
					for i in 6:
						Sprites.put(on, 'fall', x, y - i * 32, _frame(12))
				if game.done:
					for i in 12:
						var k := fposmod(t * 1.8 + noise(i, 9), 1)
						Sprites.dot(on, x - 18 + noise(i, 1) * 36, y - 2 - sin(k * PI) * 9 * noise(i, 2), 2, 2, Color('#f0b48a') if i % 3 == 0 else Color('#ad4024'))
				Sprites.put(on, 'valve_open' if game.done else 'valve_shut', x, y - 28, _frame(6) if game.done else 0)
				if game.done: # 貓坐在鐵門外面
					Sprites.put(on, 'cat_sit', x - 40, y, _frame(6), true)
			'D', 'H':
				if not game.taken.has(m.id):
					var up := y - 5 - (1 if _frame(4) % 4 > 1 else 0)
					Sprites.put(on, { 'D': 'item_dash', 'H': 'item_battery' }[m.ch], x, up)
					Sprites.put(on, 'sparkle', x + 9, up - 13, _frame())
			'y':
				Sprites.put(on, 'mill_off', x, y)
			'h':
				var hook: float = (m.ty - 5) * TILE - 9
				Sprites.dot(on, x - 1, at.y, 2, hook - at.y, DARK)
				Sprites.put(on, 'hook', x, hook + 6)


# ---- 牆 ----

func _draw_tiles() -> void:
	var on: CanvasItem = $World/Tiles
	var r := game.room
	var sheet := 'tiles_plant'
	for ty in range(r.y * World.CELL_H, (r.y + r.h) * World.CELL_H):
		for tx in range(r.x * World.CELL_W, (r.x + r.w) * World.CELL_W):
			var x := tx * TILE
			var y := ty * TILE
			var kind := int(noise(tx, ty) * 4)
			match game.world.tile(tx, ty):
				'#':
					Sprites.region(on, sheet, x, y, Rect2(posmod(tx, 4) * TILE, posmod(ty, 4) * TILE, TILE, TILE))
					# 露在外面的那幾邊：上、下、左、右
					var sides := [[0, -1], [0, 1], [-1, 0], [1, 0]]
					for i in [2, 3, 1, 0]:
						if game.world.tile(tx + sides[i][0], ty + sides[i][1]) != '#':
							Sprites.region(on, sheet, x, y, Rect2(kind * TILE, 64 + i * TILE, TILE, TILE))
				'=':
					Sprites.put(on, 'platform', x + 8, y, kind)
				'X':
					Sprites.put(on, 'rust_tile', x + 8, y + 16, kind)


# ---- 會動的東西 ----

func _draw_things() -> void:
	var on: CanvasItem = $World/Things
	_draw_cells(on)
	for f in game.foes:
		_draw_foe(on, f)
	if game.boss:
		_draw_boss(on)
	for d in game.drops:
		if d.t > 2 or int(t * 12) % 2:
			Sprites.put(on, 'charge', Game.mid_x(d), Game.mid_y(d), _frame())
	if game.mode != 'dead':
		_draw_hero(on)
	for s in game.shots:
		if s.kind == 'drop':
			Sprites.put(on, 'drop', Game.mid_x(s), Game.mid_y(s), _frame(12))
		else:
			Sprites.put(on, 'wave', Game.mid_x(s), s.y + s.h, _frame(14), s.vx < 0)
	for b in bits:
		var q := ceilf(b.size * (0.4 + 0.6 * b.t / b.life))
		Sprites.dot(on, b.x - q / 2, b.y - q / 2, q, q, b.color)


# 酸水，一格一格看
func _draw_cells(on: CanvasItem) -> void:
	var r := game.room
	var x0 := floori(game.cam_x / TILE)
	for ty in range(r.y * World.CELL_H, (r.y + r.h) * World.CELL_H):
		for tx in range(maxi(x0, r.x * World.CELL_W), mini(x0 + World.CELL_W + 1, (r.x + r.w) * World.CELL_W)):
			if game.world.tile(tx, ty) == '^':
				Sprites.put(on, 'water_acid', tx * TILE + 8, (ty + 1) * TILE, _frame())


# 被打到時閃一下白
static func _flash(hurt: bool) -> Color:
	return Color(8, 8, 8) if hurt else Color.WHITE


func _draw_foe(on: CanvasItem, f: Dictionary) -> void:
	var x := Game.mid_x(f)
	var y: float = f.y + f.h
	var tint := _flash(f.hurt_t > 0)
	match f.kind:
		'crawler':
			Sprites.put(on, 'crawler', x, y, int(f.t * 10), f.vx < 0, tint)
		'moth':
			Sprites.put(on, 'moth', x, y + 2, int(f.t * 24), game.hero.x < f.x, tint)
		'turret':
			Sprites.put(on, 'turret_spit' if f.t > 1.8 else 'turret', x, y, int(f.t * 12), Game.mid_x(game.hero) < x, tint)


func _draw_boss(on: CanvasItem) -> void:
	var b := game.boss
	var pose: String = { 'sleep': 'sleep', 'wind': 'wind', 'charge': 'charge', 'slam': 'charge', 'dying': 'wind' }.get(b.state, 'idle')
	var tint := _flash(b.hurt_t > 0)
	if b.hurt_t <= 0 and b.hp <= Game.BOSS_HP / 2.0: # 剩一半電，整台燒紅
		tint = Color(1.12, 0.82, 0.78)
	Sprites.put(on, 'gatekeeper_' + pose, Game.mid_x(b), b.y + b.h, _frame({ 'charge': 20, 'wind': 24 }.get(pose, 7)), b.face < 0, tint)


func _draw_hero(on: CanvasItem) -> void:
	var h := game.hero
	if h.safe_t > 0 and int(t * 18) % 2:
		return
	var x := _foot.x
	var y := _foot.y
	var flip := _face < 0
	var pose := 'idle'
	var f := _frame(6)
	if h.dash_t > 0:
		pose = 'dash'
		f = _frame(24)
	elif h.swing > 0:
		pose = 'swing'
		f = [1, 2, 3, 4, 4, 5, 6, 7][int((1 - h.swing / Game.HERO.attack_time) * 8)] # 規則一按就打到，往後拉只留一格
	elif not h.ground and game.mode != 'tell':
		pose = 'air'
		f = _frame(10) % 4 + (0 if h.vy < 0 else 4)
	elif absf(h.vx) > 20:
		pose = 'run'
		f = posmod(int(h.x / 3) * h.face, 8)
	elif _walking:
		pose = 'run'
		f = _frame(14)
	elif is_working():
		pose = 'work'
	var at: Array = MOVES[pose][f % MOVES[pose].size()]
	var pack := 'hero_pack' if h.has_dash else 'hero_bag'
	var sink: int = at[1] if pack == 'hero_bag' else mini(at[1], 3) # 鍋爐比布背囊長，蹲下時不能插進地板
	Sprites.put(on, pack + ('_dash' if pose == 'dash' else ''), x + at[0] * _face, y + sink, 0, flip)
	Sprites.put(on, 'hero_' + pose, x, y, f, flip)
	if pose == 'swing':
		Sprites.put(on, 'slash', x + _face * 2, y - 9, f, flip)


# ---- 粒子 ----

func add_bits() -> void:
	for f in game.fx:
		match f.k:
			'dust':
				_spray(5, f.x, f.y - 1, 35, 0.35, 2, Color('#b3a78c'), 0, 12)
			'steam':
				_spray(2, f.x, f.y, 24, 0.45, 3, Color('#e2d8c4'), -40)
				_spray(3, f.x, f.y, 30, 0.35, 2, Color('#a89c8a'), -40)
			'spark':
				_spray(9, f.x, f.y, 170, 0.28, 2, GLOW)
			'burst':
				_spray(10, f.x, f.y, 150, 0.6, 3, RUST, 420, 40)
				_spray(5, f.x, f.y, 90, 0.5, 2, RUST_LIT, 420, 40)
			'splash':
				_spray(9, f.x, f.y, 90, 0.45, 2, Color('#e6e48e'), 420, 70)
			'charge':
				_spray(16, f.x, f.y, 70, 0.7, 2, GLOW, -80)
	game.fx.clear()


func _spray(n: int, x: float, y: float, speed: float, life: float, size: float, color: Color, pull := 300.0, up := 0.0) -> void:
	for i in n:
		var v := Vector2.from_angle(randf() * TAU) * speed * randf_range(0.4, 1)
		bits.append({ 'x': x, 'y': y, 'vx': v.x, 'vy': v.y - up, 't': life * randf_range(0.6, 1), 'life': life, 'size': size, 'color': color, 'pull': pull })


func _move_bits(dt: float) -> void:
	if randf() < dt * 5: # 天花板滴水
		_spray(1, game.cam_x + randf() * W, game.cam_y + randf() * 90, 1, 1.4, 1, Color('#95c0cf'), 380)
	for b in bits:
		b.t -= dt
		b.vy += b.pull * dt
		b.x += b.vx * dt
		b.y += b.vy * dt
	bits.assign(bits.filter(func(b): return b.t > 0))


# ---- 光 ----

func is_working() -> bool:
	return _still > 0.4 and game.near == '轉開總閥' # 這件事會蹲下來做


func _set_light() -> void:
	var lamps := PackedVector4Array()
	var fires := PackedVector4Array()
	var beam := Vector4.ZERO
	var cam := _cam()
	var add := func(x: float, y: float, r: float, a := 1.0) -> void:
		x -= cam.x
		y -= cam.y
		if x > -r and y > -r and x < W + r and y < H + r and lamps.size() < 64:
			lamps.append(Vector4(x, y, r, a))
	var h := game.hero
	if game.mode != 'dead':
		var lift := -5 if is_working() else -10 # 光從頭盔上的探照燈來
		if is_working():
			add.call(_foot.x + _face * 34, _foot.y - 14, 60.0, 0.7)
		var at := Vector2(_foot.x + _face * 5, _foot.y - h.h + lift)
		add.call(at.x, at.y, 150 + sin(t * 7) * 2, 1.0)
		fires.append(Vector4(at.x - cam.x, at.y - cam.y, 95, 0.05))
		beam = Vector4(at.x + _face * 2 - cam.x, at.y - cam.y, _face, 1.0)
	for m in game.world.markers:
		if m.room != game.room:
			continue
		var x: float = m.tx * TILE + 8
		var y: float = m.ty * TILE + 8
		match m.ch:
			'L':
				add.call(x, y, 92 + sin(t * 3 + m.tx) * 3, 0.85)
				if fires.size() < 64:
					fires.append(Vector4(x - cam.x, y - cam.y, 58, 0.24))
			'S', 'V':
				add.call(x, y - 14, 90.0)
			'N':
				add.call(x, y - 14, 44.0, 0.8)
			'y':
				add.call(x, y - 10, 60.0, 0.8)
			'D', 'H':
				if not game.taken.has(m.id):
					add.call(x, y, 64.0)
	for f in game.foes:
		add.call(Game.mid_x(f), Game.mid_y(f), 48.0, 0.95)
	for s in game.shots + game.drops:
		add.call(Game.mid_x(s), Game.mid_y(s), 36.0, 0.8)
	if game.boss:
		add.call(Game.mid_x(game.boss), Game.mid_y(game.boss), 130.0)
	_light.set_shader_parameter('lamp_count', lamps.size())
	_light.set_shader_parameter('fire_count', fires.size())
	lamps.resize(64)
	fires.resize(64)
	_light.set_shader_parameter('lamps', lamps)
	_light.set_shader_parameter('fires', fires)
	_light.set_shader_parameter('beam', beam)
	_light.set_shader_parameter('shade', Color('#14171a', 0.36))
