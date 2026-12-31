class_name Game
extends RefCounted
# 遊戲規則。這個檔案不碰畫面、聲音和鍵盤，所以可以不開視窗直接測。
# 單位：像素和秒。x、y 都是左上角。

const HERO := {
	'w': 10.0, 'h': 18.0, 'speed': 112.0, 'accel': 1100.0, 'air_accel': 800.0, 'gravity': 900.0, 'jump': 316.0, 'fall': 360.0,
	'coyote': 0.09, 'buffer': 0.12, 'dash_speed': 290.0, 'dash_time': 0.18, 'dash_cooldown': 0.4,
	'attack_time': 0.24, 'reach': 25.0, 'safe': 1.1, 'hp': 5,
}
const HITS := { 'crawler': 2, 'moth': 2, 'turret': 3 }
const BOSS_HP := 28
const TILE := World.TILE
const CELL_W := World.CELL_W
const CELL_H := World.CELL_H
const EPS := 0.001

var world := World.new()
var mode := 'play'
var mode_t := 0.0
var hero := {}
var room := {}
var foes: Array[Dictionary] = []
var shots: Array[Dictionary] = []
var drops: Array[Dictionary] = []
var boss := {} # 沒有的時候是空的
var seen := {}
var taken := {}
var broken: Array = []
var boss_dead := false
var done := false
var time := 0.0
var deaths := 0
var respawn := {}
var safe := {}
var prev := {}
var stop_t := 0.0
var shake := 0.0
var fade := 1.0
var msg := {}
var near := ''
var got := ''
var cam_x := 0.0
var cam_y := 0.0
var rng := 7
var scene := ''
var pages: Array = []
var page := 0
var then := Callable()
var fx: Array[Dictionary] = []
var sounds: Array[String] = []
var save_now := false


static func overlap(a: Dictionary, b: Dictionary) -> bool:
	return a.x < b.x + b.w and a.x + a.w > b.x and a.y < b.y + b.h and a.y + a.h > b.y


static func mid_x(e: Dictionary) -> float:
	return e.x + e.w / 2.0


static func mid_y(e: Dictionary) -> float:
	return e.y + e.h / 2.0


static func box(x: float, y: float, w: float, h: float) -> Dictionary:
	return { 'x': x, 'y': y, 'w': w, 'h': h }


# 角色、敵人、頭目都用同一個移動函式。回傳撞到了什麼。
func _move_box(e: Dictionary, dx: float, dy: float, drop_through := false) -> Dictionary:
	var hit := { 'up': false, 'down': false, 'wall': [] }
	e.x += dx
	if dx:
		var tx := floori((e.x + e.w - EPS if dx > 0 else e.x) / TILE)
		for ty in range(floori(e.y / TILE), floori((e.y + e.h - EPS) / TILE) + 1):
			if not world.solid(tx, ty):
				continue
			e.x = tx * TILE - e.w if dx > 0 else (tx + 1) * TILE
			hit.wall = [tx, ty]
	var feet: float = e.y + e.h
	e.y += dy
	if dy:
		var ty := floori((e.y + e.h - EPS if dy > 0 else e.y) / TILE)
		for tx in range(floori(e.x / TILE), floori((e.x + e.w - EPS) / TILE) + 1):
			var platform: bool = dy > 0 and not drop_through and world.tile(tx, ty) == '=' and feet <= ty * TILE + 0.01
			if not world.solid(tx, ty) and not platform:
				continue
			e.y = ty * TILE - e.h if dy > 0 else (ty + 1) * TILE
			hit['down' if dy > 0 else 'up'] = true
	return hit


static func new_hero(x: float, y: float) -> Dictionary:
	return {
		'x': x, 'y': y, 'w': HERO.w, 'h': HERO.h, 'vx': 0.0, 'vy': 0.0, 'face': 1, 'ground': false,
		'coyote': 0.0, 'buffer': 0.0, 'dash_t': 0.0, 'dash_cd': 0.0, 'air_dash': true, 'stun_t': 0.0,
		'attack_t': 0.0, 'swing': 0.0, 'safe_t': 0.0, 'hp': HERO.hp, 'max_hp': HERO.hp, 'has_dash': false, 'struck': [],
	}


# 只管走、跳、衝刺
func _move_hero(h: Dictionary, inp: Dictionary, dt: float) -> Dictionary:
	var ev := { 'jumped': false, 'landed': false, 'dashed': false, 'rust': [] }
	h.coyote = HERO.coyote if h.ground else maxf(0, h.coyote - dt)
	h.buffer = HERO.buffer if inp.jump_p else maxf(0, h.buffer - dt)
	h.dash_cd = maxf(0, h.dash_cd - dt)
	h.stun_t = maxf(0, h.stun_t - dt)
	var dir := 0 if h.stun_t > 0 else int(inp.right) - int(inp.left)

	if h.has_dash and inp.dash_p and h.dash_cd == 0 and h.air_dash and h.stun_t == 0:
		if dir:
			h.face = dir
		h.dash_t = HERO.dash_time
		h.dash_cd = HERO.dash_time + HERO.dash_cooldown
		h.air_dash = false
		ev.dashed = true
	if h.dash_t > 0:
		h.dash_t = maxf(0, h.dash_t - dt)
		h.vx = h.face * HERO.dash_speed
		h.vy = 0.0
	else:
		if dir and h.attack_t == 0:
			h.face = dir
		if h.stun_t == 0:
			if absf(h.vx) > HERO.speed:
				h.vx = move_toward(h.vx, dir * HERO.speed, 2400 * dt)
			else:
				h.vx = move_toward(h.vx, dir * HERO.speed, (HERO.accel if h.ground else HERO.air_accel) * dt)
		if h.buffer > 0 and h.coyote > 0 and h.stun_t == 0 and not inp.down:
			h.vy = -HERO.jump
			h.buffer = 0.0
			h.coyote = 0.0
			h.ground = false
			ev.jumped = true
		# 提早放開跳躍鍵，就跳得比較低
		var pull := 2.2 if h.vy < 0 and not inp.jump else 1.0
		h.vy = minf(HERO.fall, h.vy + HERO.gravity * pull * dt)

	var was_dash: bool = h.dash_t > 0 or ev.dashed
	var hit := _move_box(h, h.vx * dt, h.vy * dt, inp.down)
	if hit.wall:
		if was_dash and world.tile(hit.wall[0], hit.wall[1]) == 'X':
			ev.rust = hit.wall
		h.vx = 0.0
		h.dash_t = 0.0
	ev.landed = hit.down and not h.ground
	if h.dash_t == 0:
		h.ground = hit.down
	if hit.down or hit.up:
		h.vy = 0.0
	if h.ground:
		h.air_dash = true
	return ev


func _touches_acid(e: Dictionary) -> bool:
	var y := floori((e.y + e.h - 1) / TILE)
	for x in range(floori((e.x + 2) / TILE), floori((e.x + e.w - 2) / TILE) + 1):
		if world.tile(x, y) == '^':
			return true
	return false


# ---- 一局遊戲 ----

func _init(save := {}) -> void:
	for k in save.get('seen', []):
		seen[k] = true
	for k in save.get('taken', []):
		taken[k] = true
	# 存檔讀回來的數字都是小數，格子要用整數
	for b in save.get('broken', []):
		broken.append([int(b[0]), int(b[1])])
	boss_dead = save.get('boss_dead', false)
	done = save.get('done', false)
	time = save.get('time', 0.0)
	deaths = int(save.get('deaths', 0))
	respawn = save.get('respawn', {})
	for b in broken:
		for c in world.rust_cluster(b[0], b[1]):
			world.grid[c[1]][c[0]] = '.'
	var start := _start()
	var at: Dictionary = respawn if respawn else { 'x': start.tx * TILE + 3, 'y': start.ty * TILE - 2 }
	hero = new_hero(at.x, at.y)
	hero.has_dash = save.get('has_dash', false)
	hero.max_hp = int(save.get('max_hp', HERO.hp))
	hero.hp = hero.max_hp
	safe = { 'x': at.x, 'y': at.y }
	_enter_room(World.room_at(mid_x(hero), mid_y(hero)))
	if not save:
		tell('intro', Story.intro)


func _start() -> Dictionary:
	return world.markers.filter(func(m): return m.ch == '@')[0]


func save_data() -> Dictionary:
	return {
		'respawn': respawn, 'seen': seen.keys(), 'taken': taken.keys(), 'broken': broken, 'boss_dead': boss_dead,
		'done': done, 'time': time, 'deaths': deaths, 'has_dash': hero.has_dash,
		'max_hp': hero.max_hp,
	}


# 每次結果都一樣的亂數，測試才能重播
func _rand() -> float:
	rng = (rng * 16807) % 2147483647
	return rng / 2147483647.0


# 一頁一頁講故事，講完回到 next 模式。kind 決定畫什麼背景
func tell(kind: String, text: Array, next := 'play') -> void:
	mode = 'tell'
	mode_t = 0.0
	scene = kind
	pages = text
	page = 0
	then = _go.bind(next)


func _go(next: String) -> void:
	mode = next
	mode_t = 0.0


func say(text: String, t := 3.0) -> void:
	msg = { 'text': text, 't': t }


func _enter_room(next: Dictionary) -> void:
	room = next
	foes.clear()
	shots.clear()
	drops.clear()
	boss = {}
	world.shut.erase('G')
	fade = 1.0
	for m in world.markers:
		if m.room != room:
			continue
		var foot: float = (m.ty + 1) * TILE
		var cx: float = m.tx * TILE + TILE / 2
		match m.ch:
			'c':
				foes.append({ 'kind': 'crawler', 'x': cx - 7, 'y': foot - 11, 'w': 14.0, 'h': 11.0, 'vx': -28.0, 'vy': 0.0, 'hp': HITS.crawler, 't': 0.0, 'hurt_t': 0.0 })
			'm':
				foes.append({ 'kind': 'moth', 'x': cx - 6, 'y': foot - 13, 'w': 12.0, 'h': 10.0, 'vx': 0.0, 'vy': 0.0, 'hx': cx - 6, 'hy': foot - 13, 'hp': HITS.moth, 't': float(m.tx), 'hurt_t': 0.0 })
			't':
				foes.append({ 'kind': 'turret', 'x': cx - 7, 'y': foot - 15, 'w': 14.0, 'h': 15.0, 'vx': 0.0, 'vy': 0.0, 'hp': HITS.turret, 't': 1.0, 'hurt_t': 0.0 })
			'B':
				if not boss_dead:
					boss = { 'x': cx - 26, 'y': foot - 44, 'w': 52.0, 'h': 44.0, 'vx': 0.0, 'vy': 0.0, 'face': -1, 'hp': BOSS_HP, 'state': 'sleep', 't': 0.0, 'hurt_t': 0.0, 'last': '', 'turn': 0, 'asked': false }
	_move_camera(1)


func _move_camera(k: float) -> void:
	var w := CELL_W * TILE
	var h := CELL_H * TILE
	var x := maxf(room.x * w, minf((room.x + room.w - 1) * w, mid_x(hero) + hero.face * 28 - w / 2))
	var y := maxf(room.y * h, minf((room.y + room.h - 1) * h, mid_y(hero) - h / 2))
	cam_x += (x - cam_x) * k
	cam_y += (y - cam_y) * k


# held：這一刻按著哪些鍵（left right up down jump attack dash map pause）
func update(held: Dictionary, dt: float) -> void:
	var inp := {}
	for k in ['left', 'right', 'up', 'down', 'jump', 'attack', 'dash', 'map', 'pause']:
		inp[k] = held.has(k)
		inp[k + '_p'] = held.has(k) and not prev.has(k)
	prev = held.duplicate()
	mode_t += dt
	fade = maxf(0, fade - dt * 3.5)
	shake = maxf(0, shake - dt * 2.5)
	if msg:
		msg.t -= dt
		if msg.t <= 0:
			msg = {}

	match mode:
		'map', 'pause':
			if inp.map_p or inp.pause_p or (mode == 'pause' and inp.jump_p):
				_go('play')
			return
		'tell':
			if mode_t > 0.3 and (inp.jump_p or inp.attack_p or inp.dash_p or inp.up_p):
				mode_t = 0.0
				page += 1
				if page >= pages.size():
					_go('play')
					then.call()
			return
		'got', 'end':
			if mode_t > 0.8 and (inp.jump_p or inp.attack_p or inp.dash_p):
				_go('title' if mode == 'end' else 'play') # 試玩到這裡，main.gd 會回標題
			return
		'dead':
			if mode_t > 1.3:
				_revive()
			return
	if inp.map_p:
		return _go('map')
	if inp.pause_p:
		return _go('pause')

	time += dt
	if stop_t > 0:
		stop_t -= dt
		return

	_update_hero(inp, dt)
	if mode != 'play':
		return
	_update_foes(dt)
	if boss:
		_update_boss(dt)
	_update_shots(dt)
	_move_camera(1 - pow(0.0005, dt))


func _update_hero(inp: Dictionary, dt: float) -> void:
	var h := hero
	h.safe_t = maxf(0, h.safe_t - dt)
	h.attack_t = maxf(0, h.attack_t - dt)
	h.swing = maxf(0, h.swing - dt)

	var ev := _move_hero(h, inp, dt)
	if ev.jumped:
		sounds.append('jump')
		_puff('dust', mid_x(h), h.y + h.h)
	if ev.landed:
		_puff('dust', mid_x(h), h.y + h.h)
	if ev.dashed:
		sounds.append('dash')
	if h.dash_t > 0:
		_puff('steam', mid_x(h), mid_y(h))
	if ev.rust:
		_break_rust(ev.rust)

	var next := World.room_at(mid_x(h), mid_y(h))
	if next and next != room:
		# 從下面跳進上一層時多推一把，才不會又掉回去
		if next.y < room.y and h.vy < 0:
			h.vy = minf(h.vy, -250)
		_enter_room(next)
		safe = { 'x': h.x, 'y': h.y }
	seen['%d,%d' % [floori(mid_x(h) / TILE / CELL_W), floori(mid_y(h) / TILE / CELL_H)]] = true
	if mode != 'play':
		return

	# 記住最後一塊站得穩的地，掉進酸水就回到這裡
	if h.ground and not _near_acid(h):
		safe = { 'x': h.x, 'y': h.y }
	if _touches_acid(h):
		_puff('splash', mid_x(h), h.y + h.h)
		_hurt_hero(mid_x(h), true)
		if mode == 'play':
			h.merge({ 'x': safe.x, 'y': safe.y, 'vx': 0.0, 'vy': 0.0, 'stun_t': 0.35, 'dash_t': 0.0 }, true)
			fade = 0.8

	if inp.attack_p and h.attack_t == 0 and h.dash_t == 0 and h.stun_t == 0:
		h.attack_t = HERO.attack_time + 0.06
		h.swing = HERO.attack_time
		h.struck = []
		sounds.append('swing')
	if h.swing > HERO.attack_time - 0.15:
		_strike()

	near = ''
	for m in world.markers:
		if m.room != room or absf(m.tx * TILE + 8 - mid_x(h)) > 18 or absf(m.ty * TILE + 8 - mid_y(h)) > 20:
			continue
		_use(m, inp)


# 站在 m 旁邊時能做的事
func _use(m: Dictionary, inp: Dictionary) -> void:
	var h := hero
	match m.ch:
		'D', 'H':
			_pick_up(m)
		'S':
			near = '休息並存檔'
			if inp.up_p and h.ground:
				_rest(m)
		'N':
			near = '再看一次巡檢卡' if taken.has(m.id) else '看巡檢卡'
			if inp.up_p:
				taken[m.id] = true
				save_now = true
				tell('card', [Story.cards[m.room.id]])
		'V':
			if boss_dead and not done:
				near = '轉開總閥'
				if inp.up_p:
					_finish()


func _puff(kind: String, x: float, y: float) -> void:
	fx.append({ 'k': kind, 'x': x, 'y': y })


func _near_acid(h: Dictionary) -> bool:
	var y := floori((h.y + h.h + 1) / TILE)
	for x in range(floori((h.x - 6) / TILE), floori((h.x + h.w + 6) / TILE) + 1):
		var ch := world.tile(x, y)
		if not world.solid(x, y) and ch != '=':
			return true
	return false


static func swing_box(h: Dictionary) -> Dictionary:
	return box(h.x + h.w - 4 if h.face > 0 else h.x + 4 - HERO.reach, h.y - 5, HERO.reach, h.h + 8)


func _strike() -> void:
	var h := hero
	var area := swing_box(h)
	for f in foes + ([boss] if boss else []) as Array[Dictionary]:
		if _struck(f) or not overlap(area, f) or f.get('state', '') in ['sleep', 'dying']:
			continue
		h.struck.append(f)
		f.hp -= 1
		f.hurt_t = 0.14
		stop_t = 0.045
		_puff('spark', (mid_x(h) + h.face * 18 + mid_x(f)) / 2, maxf(f.y + 4, minf(f.y + f.h - 4, mid_y(h))))
		sounds.append('hit')
		if is_same(f, boss):
			continue
		if f.kind == 'moth':
			f.vx = h.face * 150.0
			f.vy = -30.0
		if f.kind == 'crawler':
			_move_box(f, h.face * 6, 0)
		if f.hp <= 0:
			_puff('burst', mid_x(f), mid_y(f))
			sounds.append('break')
			if h.hp < h.max_hp and _rand() < 0.4:
				drops.append({ 'x': mid_x(f) - 4, 'y': mid_y(f) - 4, 'w': 8.0, 'h': 8.0, 'vx': 0.0, 'vy': -120.0, 't': 9.0 })
	foes.assign(foes.filter(func(f): return f.hp > 0))

	# 用扳手敲鏽牆只會響，提醒玩家要找別的方法
	var tx := floori((area.x + area.w if h.face > 0 else area.x) / TILE)
	var ty := floori(mid_y(h) / TILE)
	if not _struck('rust') and world.tile(tx, ty) == 'X':
		h.struck.append('rust')
		sounds.append('clank')
		_puff('spark', mid_x(h) + h.face * 20, mid_y(h))
		say('用衝刺撞開它。' if h.has_dash else '鏽得太厚，扳手敲不開，要更大的衝力。')


# 這一次揮扳手已經打過它了沒。要比是不是同一個，不是比內容一不一樣
func _struck(what: Variant) -> bool:
	return hero.struck.any(func(s): return is_same(s, what))


func _break_rust(at: Array) -> void:
	for c in world.rust_cluster(at[0], at[1]):
		world.grid[c[1]][c[0]] = '.'
		_puff('burst', c[0] * TILE + 8, c[1] * TILE + 8)
	broken.append(at)
	shake = 0.6
	stop_t = 0.06
	sounds.append('break')


func _pick_up(m: Dictionary) -> void:
	if taken.has(m.id):
		return
	taken[m.id] = true
	hero.vx = 0.0
	match m.ch:
		'D':
			hero.has_dash = true
		'H':
			hero.max_hp += 1
	hero.hp = hero.max_hp
	got = m.ch
	_go('got')
	save_now = true
	sounds.append('item')


func _rest(m: Dictionary) -> void:
	hero.hp = hero.max_hp
	respawn = { 'x': m.tx * TILE + 3, 'y': (m.ty + 1) * TILE - HERO.h }
	_enter_room(room)
	fade = 0.6
	save_now = true
	_puff('charge', mid_x(hero), mid_y(hero))
	sounds.append('save')
	say('電充飽了，進度已存。')


func _finish() -> void:
	if done:
		return
	done = true
	tell('ending', Story.ending, 'end')
	save_now = true
	sounds.append('item')


func _hurt_hero(from_x: float, always := false) -> void:
	var h := hero
	if not always and (h.safe_t > 0 or h.dash_t > 0):
		return
	h.hp -= 1
	h.safe_t = HERO.safe
	h.stun_t = 0.18
	h.dash_t = 0.0
	h.vx = -150.0 if mid_x(h) < from_x else 150.0
	h.vy = -170.0
	h.ground = false
	stop_t = 0.08
	shake = 0.5
	_puff('spark', mid_x(h), mid_y(h))
	sounds.append('hurt')
	if h.hp <= 0:
		_go('dead')
		deaths += 1
		_puff('burst', mid_x(h), mid_y(h))
		sounds.append('dead')


# 倒下後回到上次的充電站，拿到的東西和地圖都留著
func _revive() -> void:
	var start := _start()
	var at: Dictionary = respawn if respawn else { 'x': start.tx * TILE + 3, 'y': start.ty * TILE }
	hero.merge({ 'x': at.x, 'y': at.y, 'vx': 0.0, 'vy': 0.0, 'stun_t': 0.0, 'dash_t': 0.0, 'safe_t': 1.0, 'hp': hero.max_hp }, true)
	mode = 'play'
	safe = { 'x': at.x, 'y': at.y }
	_enter_room(World.room_at(mid_x(hero), mid_y(hero)))


# ---- 敵人 ----

func _update_foes(dt: float) -> void:
	var h := hero
	for f in foes:
		f.t += dt
		f.hurt_t = maxf(0, f.hurt_t - dt)
		if f.kind == 'crawler' and f.hurt_t == 0:
			var ahead := floori((f.x + f.w + 1 if f.vx > 0 else f.x - 1) / TILE)
			var below := floori((f.y + f.h + 2) / TILE)
			var edge := not world.solid(ahead, below) and world.tile(ahead, below) != '='
			if edge or _move_box(f, f.vx * dt, 0).wall:
				f.vx = -f.vx
		if f.kind == 'moth':
			var dx := mid_x(h) - mid_x(f)
			var dy := mid_y(h) - 4 - mid_y(f)
			var d := sqrt(dx * dx + dy * dy)
			if d == 0:
				d = 1.0
			var chase := d < 125
			var tx: float = dx / d * 58 if chase else (f.hx - f.x) * 0.8
			var ty: float = dy / d * 58 if chase else (f.hy - f.y) * 0.8
			f.vx = move_toward(f.vx, tx, 130 * dt)
			f.vy = move_toward(f.vy, ty + sin(f.t * 5) * 22, 170 * dt)
			_move_box(f, f.vx * dt, f.vy * dt)
		if f.kind == 'turret':
			var dx := mid_x(h) - mid_x(f)
			if absf(dx) < 190 and absf(mid_y(h) - mid_y(f)) < 90:
				if f.t > 2.3:
					f.t = 0.0
					_lob(mid_x(f), f.y, dx)
			else:
				f.t = minf(f.t, 1.4)
		if overlap(h, f):
			_hurt_hero(mid_x(f))
	for d in drops:
		d.t -= dt
		d.vy = minf(200, d.vy + 500 * dt)
		if _move_box(d, 0, d.vy * dt).down:
			d.vy = 0.0
		if overlap(h, d):
			d.t = 0.0
			h.hp = mini(h.max_hp, h.hp + 1)
			sounds.append('heal')
			_puff('charge', mid_x(h), mid_y(h))
	drops.assign(drops.filter(func(d): return d.t > 0))


# 拋一滴鏽水，剛好落在 dx 遠的地方
func _lob(x: float, y: float, dx: float) -> void:
	var up := 230.0
	var gravity := 420.0
	shots.append({ 'kind': 'drop', 'x': x - 4, 'y': y - 4, 'w': 8.0, 'h': 8.0, 'vx': dx / (2 * up / gravity), 'vy': -up, 'g': gravity, 't': 4.0 })
	sounds.append('spit')


func _update_shots(dt: float) -> void:
	for s in shots:
		s.t -= dt
		s.vy += s.g * dt
		var hit := _move_box(s, s.vx * dt, s.vy * dt)
		if hit.wall or (hit.down and s.kind == 'drop') or hit.up:
			s.t = 0.0
			_puff('splash', mid_x(s), s.y + s.h)
		if hit.down:
			s.vy = 0.0
		if overlap(hero, s):
			_hurt_hero(mid_x(s))
	shots.assign(shots.filter(func(s): return s.t > 0))


# ---- 頭目：老柵 ----
# 三招都先有預備動作（wind），招式做完會停一下（rest），那時最好打。

func _boss_to(state: String, t: float) -> void:
	boss.state = state
	boss.t = t


func _update_boss(dt: float) -> void:
	var h := hero
	var b := boss
	var half: bool = b.hp <= BOSS_HP / 2.0
	var left: float = room.x * CELL_W * TILE
	b.t -= dt
	b.hurt_t = maxf(0, b.hurt_t - dt)

	if b.state == 'sleep':
		if h.x > left + 4.5 * TILE:
			world.shut['G'] = true
			shake = 0.7
			sounds.append('gate')
			say(Story.boss.wake, 2.6)
			_boss_to('wake', 1.3)
		return
	if b.state == 'dying':
		if floori(b.t * 8) != floori((b.t + dt) * 8):
			_puff('burst', b.x + _rand() * b.w, b.y + _rand() * b.h)
			sounds.append('hit')
		if b.t <= 0:
			boss = {}
			boss_dead = true
			world.shut.erase('G')
			shake = 1.0
			save_now = true
			sounds.append('break')
			say('去右邊轉開總閥。', 5)
		return
	if b.hp <= 0:
		shots.clear()
		b.vx = 0.0
		sounds.append('dead')
		say(Story.boss.down, 3)
		return _boss_to('dying', 2.6)

	if half and not b.asked:
		b.asked = true
		say(Story.boss.half, 2.6)
	b.vy += HERO.gravity * dt
	var hit := _move_box(b, b.vx * dt, b.vy * dt, true)
	if hit.down:
		b.vy = 0.0

	if b.state == 'wake' or b.state == 'rest':
		b.vx = 0.0
		if b.t <= 0:
			var moves := ['charge', 'slam', 'spit'].filter(func(m): return m != b.last)
			b.last = 'charge' if b.turn == 0 else moves[floori(_rand() * moves.size())]
			b.turn += 1
			b.face = -1 if mid_x(h) < mid_x(b) else 1
			_boss_to('wind', 0.48 if half else 0.65)
			sounds.append('wind')
	elif b.state == 'wind':
		if b.t <= 0:
			match b.last:
				'charge':
					b.vx = b.face * (248.0 if half else 205.0)
					_boss_to('charge', 3)
				'slam':
					b.vy = -400.0
					b.vx = (mid_x(h) - mid_x(b)) / (800 / HERO.gravity)
					_boss_to('slam', 3)
				'spit':
					var n := 6 if half else 4
					for i in n:
						_lob(mid_x(b), b.y, mid_x(h) - mid_x(b) + (i - (n - 1) / 2.0) * 48)
					_boss_to('rest', 1.0 if half else 1.3)
	elif b.state == 'charge' and hit.wall:
		shake = 0.7
		sounds.append('gate')
		_puff('dust', b.x + b.w if b.face > 0 else b.x, b.y + b.h)
		_boss_to('rest', 1.3 if half else 1.6)
	elif b.state == 'slam' and hit.down:
		shake = 0.8
		sounds.append('gate')
		for d in [-1, 1]:
			shots.append({ 'kind': 'wave', 'x': mid_x(b) + d * 20 - 5, 'y': b.y + b.h - 11, 'w': 10.0, 'h': 11.0, 'vx': d * 165.0, 'vy': 0.0, 'g': 600.0, 't': 2.4 })
		_boss_to('rest', 1.15 if half else 1.4)
	if overlap(h, box(b.x + 5, b.y + 6, b.w - 10, b.h - 6)):
		_hurt_hero(mid_x(b))
