class_name Hud
extends Node2D
# 介面：電量、提示、地圖、對話、過場和標題。

const W := 480
const H := 270
# 介面是設計圖的紙：米色方格紙、棕色框、深棕的字
const BLACK := Color('#1c1613')
const TEXT := Color('#fbf3db') # 寫在暗的地方
const SOFT := Color('#cbb794')
const INK := Color('#3a2115') # 寫在紙上
const INK_SOFT := Color('#7a6047')
const GLOW := Color('#ffe594')
const RUST := Color('#c4512a')
const RUST_INK := Color('#9c3f1a')
const RED := Color('#d0432a')
const TAN := Color(0.87, 0.81, 0.72) # 玩的時候的小紙條，暗一點才不會搶
const MAP_COLOR := Color('#93a8a2')
const MAP := Vector2i(5, 3) # 大地圖幾格寬、幾格高
const FONT: Font = preload('res://font/Cubic_11.ttf')
const SIZE := 12 # 這套字型的一格剛好是 12 級，要大就整數倍

var game: Game
var has_save := false
var t := 0.0
var _doors := {} # 地圖上哪一格的哪一邊有開口，牆不會變，算一次就好
var _saves := {} # 哪幾間有充電站
var _tight := FontVariation.new() # 地圖上的房間名字要擠一點


func _ready() -> void:
	_tight.base_font = FONT
	_tight.spacing_glyph = -1


func _process(delta: float) -> void:
	t += delta
	queue_redraw()


# align：-1 靠左、0 置中、1 靠右。y 是字的中線
static func text(on: CanvasItem, s: String, x: float, y: float, color := TEXT, align := -1, big := 1, font: Font = FONT) -> void:
	var wide := font.get_string_size(s, HORIZONTAL_ALIGNMENT_LEFT, -1, SIZE * big).x
	x = roundf(x - (wide * (align + 1) / 2.0))
	on.draw_string(font, Vector2(x, roundf(y) + 5 * big), s, HORIZONTAL_ALIGNMENT_LEFT, -1, SIZE * big, color)


# 一張紙：先鋪方格紙，再畫框，四個角不變形。small 是玩的時候用的，暗一點、單線框
func _panel(x: float, y: float, w: float, h: float, small := false, a := 1.0) -> void:
	var at := Rect2(x, y, w, h).abs()
	at.position = at.position.round()
	at.size = at.size.round()
	draw_rect(Rect2(at.position + Vector2(2, 3), at.size), Color(BLACK, 0.45 * a))
	var from := Vector2(int(at.position.x) / 20 % 4, int(at.position.y) / 20 % 2) * 20 # 格線對齊左上角
	draw_texture_rect_region(Sprites.sheet('paper_plain'), at.grow(-1), Rect2(from, at.size - Vector2(2, 2)), Color(TAN, a) if small else Color(1, 1, 1, a))
	RenderingServer.canvas_item_add_nine_patch(get_canvas_item(), at, Rect2(0, 0, 24, 24), Sprites.sheet('panel' if small else 'panel_paper').get_rid(), Vector2(7, 7), Vector2(7, 7), RenderingServer.NINE_PATCH_STRETCH, RenderingServer.NINE_PATCH_STRETCH, false, Color(1, 1, 1, a))


# 整張的紙：過場、地圖、一段結束的時候用。plain 是沒有草圖的，上面要寫很多字的時候用
func _sheet(a := 1.0, plain := false) -> void:
	draw_texture(Sprites.sheet('paper_plain' if plain else 'paper'), Vector2(0, -1), Color(1, 1, 1, a))
	if plain:
		RenderingServer.canvas_item_add_nine_patch(get_canvas_item(), Rect2(1, 1, W - 2, H - 2), Rect2(0, 0, 24, 24), Sprites.sheet('panel_paper').get_rid(), Vector2(7, 7), Vector2(7, 7), RenderingServer.NINE_PATCH_STRETCH, RenderingServer.NINE_PATCH_STRETCH, false, Color(1, 1, 1, a))


func _shade(a: float) -> void:
	draw_rect(Rect2(0, 0, W, H), Color(BLACK, a))


func _draw() -> void:
	if not game:
		return _title()
	if not game.mode in ['map', 'end']:
		_status()
	if game.fade > 0:
		_shade(ceilf(minf(1, game.fade) * 6) / 6)
	var h := game.hero
	match game.mode:
		'map':
			_map()
		'pause':
			_box('暫停', ['← → 移動　空白鍵 跳　X 攻擊' + ('　C 衝刺' if h.has_dash else ''), '↑ 使用　↓ 從平台往下　M 地圖　N 靜音', 'F11 全螢幕　Esc 繼續'])
		'got':
			_got()
		'dead':
			_shade(minf(0.85, game.mode_t))
			text(self, '沒電了', W / 2.0, H / 2.0, TEXT, 0, 2)
		'tell':
			_tell()
		'end':
			_end()


# ---- 玩的時候 ----

func _status() -> void:
	var h := game.hero
	for i in h.max_hp:
		var low: bool = h.hp == 1 and sin(t * 9) > 0
		Sprites.put(self, 'hud_cell', 14 + i * 12, 28, 1 if i >= h.hp else 2 if low else 0)
	if game.mode != 'play':
		return
	if game.near:
		_label('↑ ' + game.near, Game.mid_x(h) - game.cam_x, h.y - game.cam_y - 48)
	if game.msg:
		_label(game.msg.text, W / 2.0, 58, minf(1, game.msg.t * 2))
	var b := game.boss
	if b and not b.state in ['sleep', 'dying']:
		_panel(106, 243, 268, 16, true)
		draw_rect(Rect2(111, 248, 258, 6), INK)
		draw_rect(Rect2(112, 249, roundf(256 * maxf(0, float(b.hp) / Game.BOSS_HP)), 4), RUST)
		draw_rect(Rect2(112, 249, roundf(256 * maxf(0, float(b.hp) / Game.BOSS_HP)), 1), Color('#e98a56'))
	_cells(W - 12 - MAP.x * 8, 10, 8, 5, false)


func _label(s: String, x: float, y: float, a := 1.0) -> void:
	var w := FONT.get_string_size(s, HORIZONTAL_ALIGNMENT_LEFT, -1, SIZE).x + 16
	x = clampf(x, w / 2 + 6, W - w / 2 - 6)
	_panel(x - w / 2, y - 10, w, 20, true, a)
	text(self, s, x, y, Color(INK, a), 0)


# ---- 地圖 ----

func _cells(x0: float, y0: float, w: float, h: float, big: bool) -> void:
	var here := Vector2i(floori(Game.mid_x(game.hero) / World.TILE / World.CELL_W), floori(Game.mid_y(game.hero) / World.TILE / World.CELL_H))
	for r in World.ROOMS:
		if not _saves.has(r.id):
			_saves[r.id] = game.world.markers.any(func(m): return m.room == r and m.ch == 'S')
		var saves: bool = _saves[r.id]
		for y in range(r.y, r.y + r.h):
			for x in range(r.x, r.x + r.w):
				if not game.seen.has('%d,%d' % [x, y]):
					continue
				var at := Rect2(x0 + x * w, y0 + y * h, w, h)
				var color := MAP_COLOR
				if not big: # 右上角的小地圖貼在暗的畫面上，顏色壓深
					color = color.darkened(0.45)
				draw_rect(at, GLOW if here == Vector2i(x, y) and not big else color.lightened(0.45) if saves else color)
				# 有開口的那一邊留一段缺口
				for d: Vector2i in [Vector2i(-1, 0), Vector2i(1, 0), Vector2i(0, -1), Vector2i(0, 1)]:
					var n := Vector2i(x, y) + d
					if n.x >= r.x and n.x < r.x + r.w and n.y >= r.y and n.y < r.y + r.h:
						continue
					var side := Rect2(at.position + Vector2(maxi(0, d.x) * (w - 1), maxi(0, d.y) * (h - 1)), Vector2(1 if d.x else w, 1 if d.y else h))
					draw_rect(side, INK if big else SOFT)
					if _open(x, y, d):
						var gap := side.size / 3
						draw_rect(Rect2((side.position + Vector2(0 if d.x else gap.x, gap.y if d.x else 0)).round(), Vector2(1 if d.x else ceilf(gap.x), ceilf(gap.y) if d.x else 1)), RUST if big else color)


func _open(x: int, y: int, d: Vector2i) -> bool:
	var key := [x, y, d]
	if not _doors.has(key):
		_doors[key] = _find_open(x, y, d)
	return _doors[key]


func _find_open(x: int, y: int, d: Vector2i) -> bool:
	if y + d.y < 0:
		return false
	for i in World.CELL_H if d.x else World.CELL_W:
		var tx: int = x * World.CELL_W + ((World.CELL_W - 1 if d.x > 0 else 0) if d.x else i)
		var ty: int = y * World.CELL_H + ((World.CELL_H - 1 if d.y > 0 else 0) if d.y else i)
		if game.world.tile(tx, ty) != '#':
			return true
	return false


func _map() -> void:
	_sheet(1.0, true)
	var w := 88
	var h := 52
	var x0 := (W - MAP.x * w) / 2.0
	var y0 := 54.0
	text(self, '地圖', x0, 28, INK, -1, 2)
	text(self, '走過 %d / %d 格' % [game.seen.size(), cell_count()], x0 + MAP.x * w, 30, INK_SOFT, 1)
	_cells(x0, y0, w, h, true)
	var at := func(tx: float, ty: float) -> Vector2: return Vector2(x0 + tx / World.CELL_W * w, y0 + ty / World.CELL_H * h).round()
	var seen := func(tx: int, ty: int) -> bool: return game.seen.has('%d,%d' % [floori(tx / float(World.CELL_W)), floori(ty / float(World.CELL_H))])
	for ty in game.world.lines:
		for tx in game.world.cols:
			if game.world.grid[ty][tx] == 'X' and seen.call(tx, ty):
				draw_rect(Rect2(at.call(tx, ty), Vector2(2, 2)), Color('#a4501f'))
	for r in World.ROOMS: # 只寫走過的房間
		var been := range(r.x, r.x + r.w).filter(func(x): return range(r.y, r.y + r.h).any(func(y): return game.seen.has('%d,%d' % [x, y])))
		if been:
			var mid: float = x0 + (been[0] + been[-1] + 1) / 2.0 * w # 名字放在走過的那一段中間
			for d: Vector2 in [Vector2(1, 0), Vector2(-1, 0), Vector2(0, 1), Vector2(0, -1)]:
				text(self, r.name, mid + d.x, y0 + r.y * h + 8 + d.y, MAP_COLOR.lightened(0.45), 0, 1, _tight)
			text(self, r.name, mid, y0 + r.y * h + 8, INK, 0, 1, _tight)
	for m in game.world.markers:
		if not seen.call(m.tx, m.ty):
			continue
		var p: Vector2 = at.call(m.tx, m.ty)
		p.y = maxf(p.y, y0 + m.room.y * h + 18) # 太高的往下移一點，才不會蓋到房間名字
		if m.ch == 'S':
			_mark(p.x, p.y, Color('#efb544'))
		if m.ch in 'DHN' and not game.taken.has(m.id):
			_mark(p.x, p.y, Color('#7f9f52'))
	var me: Vector2 = at.call(Game.mid_x(game.hero) / World.TILE, Game.mid_y(game.hero) / World.TILE)
	var q := 5 + (1 if sin(t * 5) > 0 else 0)
	draw_rect(Rect2(me.x - q, me.y - q, q * 2 + 1, q * 2 + 1), RED, false, 1)
	_mark(me.x, me.y, RED)
	var x := x0
	for pair in [[RED, '你在這裡'], [Color('#efb544'), '充電站'], [Color('#a4501f'), '鏽牆'], [Color('#7f9f52'), '還沒找到的東西']]:
		_mark(x + 3, 236, pair[0])
		text(self, pair[1], x + 11, 236, INK_SOFT)
		x += 30 + pair[1].length() * 13
	text(self, 'M 關閉', x0 + MAP.x * w, 236, INK_SOFT, 1)


func _mark(x: float, y: float, color: Color) -> void:
	draw_rect(Rect2(x - 3, y - 3, 7, 7), INK)
	draw_rect(Rect2(x - 2, y - 2, 5, 5), color)


static func cell_count() -> int:
	return World.ROOMS.reduce(func(n, r): return n + r.w * r.h, 0)


# ---- 跳出來的框 ----

func _box(title: String, lines: Array, icon := '') -> void:
	var h := 58 + lines.size() * 18 + (54 if icon else 0)
	var y := roundf((H - h) / 2.0)
	_shade(0.6)
	_panel(66, y, 348, h)
	draw_rect(Rect2(W / 2.0 - 60, y + (92 if icon else 38), 120, 1), Color(INK_SOFT, 0.6))
	if icon:
		Sprites.put(self, icon, W / 2.0, y + 62)
		y += 54
	text(self, title, W / 2.0, y + 22, INK, 0, 2)
	for i in lines.size():
		text(self, lines[i], W / 2.0, y + 50 + i * 18, INK if i < lines.size() - 1 else INK_SOFT, 0)


func _got() -> void:
	match game.got:
		'D':
			_box('蒸汽推進器', ['按 C 往前衝，跳在空中也可以。', '衝刺時不會受傷，還能撞開鏽牆。', '空白鍵繼續'], 'big_item_dash')
		_:
			_box('備用電瓶', ['電量上限多一格。', '空白鍵繼續'], 'big_item_battery')


# ---- 說故事 ----

func _tell() -> void:
	var lines: Array = game.pages[game.page]
	if game.scene == 'card':
		var h := 52 + lines.size() * 18
		var y := roundf((H - h) / 2.0)
		_shade(0.6)
		_panel(76, y, 328, h)
		text(self, '巡檢卡', 92, y + 16, RUST_INK)
		draw_rect(Rect2(90, y + 26, 300, 1), RUST)
		for i in lines.size():
			text(self, lines[i], 92, y + 40 + i * 18, INK)
		return text(self, '空白鍵', 390, y + h - 14, INK_SOFT, 1)
	_sheet()
	_picture()
	for i in lines.size():
		text(self, lines[i], W / 2.0, 172 + i * 20, Color(INK, minf(1, game.mode_t * 2.5)), 0)
	text(self, '空白鍵', W - 24, H - 18, INK_SOFT, 1)


# 燈後面一圈一圈的光
func _halo(x: float, y: float, r: float, tone := Color('#f5b93e'), a := 0.1) -> void:
	for i in 4:
		draw_circle(Vector2(x, y), roundf(r * (1 - i * 0.22)), Color(tone, a))


func _picture() -> void:
	var p := game.page
	var f := int(t * 6)
	var mid := W / 2.0
	match game.scene:
		'intro':
			if p < game.pages.size() - 1:
				_halo(mid, 84, 96)
				Sprites.put(self, 'big_lamp', mid, 0, f)
			else: # 整個人有 179 高，這裡只露出膝蓋以上
				_halo(mid + 8, 20, 96)
				Sprites.region(self, 'big_hero', mid - 64, 9, Rect2(f % 8 * 130, 0, 128, 143))
				draw_rect(Rect2(mid - 110, 152, 220, 2), INK)
		_: # 總閥打開：第二頁開始，水變成紅的
			for i in 7: # 疊在一起，看起來是一整片
				for k in 5:
					Sprites.put(self, 'fall' if p else 'fall_clean', mid - 78 + i * 26, 24 + k * 32, int(t * 12) + i * 3, i % 2 == 1)
			draw_rect(Rect2(mid - 100, 152, 200, 2), INK)


func _end() -> void:
	_sheet(minf(1, game.mode_t * 1.5), true)
	text(self, Story.over[0], W / 2.0, 62, INK, 0, 2)
	draw_rect(Rect2(W / 2.0 - 90, 84, 180, 1), INK_SOFT)
	var got := func(ch: String) -> String:
		var all := game.world.markers.filter(func(m): return m.ch == ch)
		return '%d / %d' % [all.filter(func(m): return game.taken.has(m.id)).size(), all.size()]
	var rows := [['時間', '%d:%02d' % [int(game.time / 60), int(game.time) % 60]], ['地圖', '%d / %d' % [game.seen.size(), cell_count()]], ['備用電瓶', got.call('H')], ['巡檢卡', got.call('N')], ['倒下', '%d 次' % game.deaths]]
	for i in rows.size():
		text(self, rows[i][0], 80 + i * 80, 108, INK_SOFT, 0)
		text(self, rows[i][1], 80 + i * 80, 126, INK, 0)
	text(self, Story.over[1], W / 2.0, 166, INK, 0)
	text(self, Story.over[2], W / 2.0, 186, INK, 0)
	text(self, '空白鍵　回標題', W / 2.0, 230, RUST_INK, 0)


# ---- 標題 ----

func _title() -> void:
	draw_texture(Sprites.sheet('title'), Vector2(0, -1))
	_halo(341, 59, 80 + roundf(sin(t * 2) * 2), GLOW, 0.05) # 頭盔上的探照燈
	_halo(359, 171, 26) # 腰上的提燈
	Sprites.put(self, 'big_hero', 332, 230, int(t * 6))
	Sprites.put(self, 'cat_sleep', 416, 229, int(t * 6))
	Sprites.put(self, 'logo', 36, 102)
	text(self, '地下水廠停了三十年，', 40, 124, INK)
	text(self, '井口的燈還亮著。', 40, 139, INK)
	var rows := [['← →', '移動'], ['空白鍵', '跳，按久跳得高'], ['X', '用扳手攻擊'], ['↑', '使用'], ['M', '地圖']]
	for i in rows.size():
		text(self, rows[i][0], 78, 160 + i * 14, RUST_INK)
		text(self, rows[i][1], 124, 160 + i * 14, INK)
	_panel(32, 238, 416, 22)
	text(self, '空白鍵　繼續上次的進度　　R　重新開始' if has_save else '空白鍵　開始', W / 2.0, 249, INK, 0)
